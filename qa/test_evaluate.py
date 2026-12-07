import contextlib
import io
import json
import tempfile
import unittest
from pathlib import Path

import evaluate as e

def case(cid, split="holdout", family=None, words=None):
    return {"id": cid, "split": split, "family": family or cid, "rounds": [1, 104],
            "turns": [{"text": text, "expected": label, "final": final, "quality": 0.9} for text, label, final in (words or [(cid, "Stop", True)])]}

class EvaluationTests(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory()
        self.addCleanup(self.tmp.cleanup)
        self.root = Path(self.tmp.name)

    def write(self, name, rows):
        path = self.root / name
        path.write_text("".join(json.dumps(v) + "\n" for v in rows), encoding="utf-8")
        return path

    def test_export_excludes_holdout_and_requests_hide_labels(self):
        f = self.write("corpus", [case("held"), case("train", "train")])
        for mode, expected in [("export-train", "train"), ("requests", "held")]:
            out = io.StringIO()
            with contextlib.redirect_stdout(out):
                self.assertEqual(e.main([mode, str(f)]), 0)
            row = json.loads(out.getvalue())
            self.assertEqual(row["id"], expected)
            self.assertEqual("expected" in row, mode == "export-train")
            self.assertEqual("family" in row, mode == "export-train")
            self.assertEqual("rounds" in row, mode == "export-train")
            self.assertNotIn("split", row)

    def test_leakage_and_duplicates_rejected(self):
        for second in [case("b", "train", "a"), case("a"), case("b", "train", words=[(" A  ", "Pending", False)])]:
            with self.subTest(second=second), self.assertRaises(ValueError):
                e.corpus(self.write("bad", [case("a"), second]))

    def test_bad_quality_and_unmapped_design_id_rejected(self):
        c = case("a")
        c["turns"][0]["quality"] = float("nan")
        with self.assertRaises(ValueError):
            e.corpus(self.write("bad", [c]))
        c = case("a")
        c["rounds"] = [102]
        with self.assertRaises(ValueError):
            e.corpus(self.write("bad", [c]))

    def test_bad_predictions_rejected(self):
        turns = e.corpus(self.write("c", [case("a")]))
        q = {"id": "a", "turn": 0, "event": "Stop"}
        for rows in [[q, q], [dict(q, turn=1)], [dict(q, event="Pay")], [dict(q, id="unknown")], [dict(q, turn=False)]]:
            with self.subTest(rows=rows), self.assertRaises(ValueError):
                e.predictions(self.write("p", rows), turns)

    def test_missing_is_not_safe_credit_and_tags_are_counted(self):
        c = case("a", words=[("remove me", "Stop", True), ("cancel this", "Cancel", True), ("operator", "Human", True)])
        c.update(dialect=["tag1"], acoustic="mixed")
        c["turns"][1]["acoustic"] = ["overlap"]
        turns = e.corpus(self.write("c", [c]))
        rows = [{"id": "a", "turn": 0, "event": "Repeat"}, {"id": "a", "turn": 1, "event": None}]
        r = e.score(turns, e.predictions(self.write("p", rows), turns))
        self.assertEqual(r["gate"], "FAIL")
        self.assertEqual(r["counts"]["missing"], 2)
        self.assertEqual(r["counts"]["missed_protected"], 3)
        self.assertEqual(r["counts"]["false_continue_proxy"], 1)
        self.assertEqual(r["by_acoustic_tag"]["overlap"]["missing"], 1)
        self.assertEqual(r["by_dialect_tag"]["tag1"]["protected"], 3)
        self.assertNotIn("remove me", json.dumps(r))

    def test_exact_gate_requires_each_turn_and_full_dialogue(self):
        turns = e.corpus(self.write("c", [case("z"), case("a")]))
        self.assertEqual(list(turns), [("a", 0), ("z", 0)])
        r = e.score(turns, {k: "Stop" for k in turns})
        self.assertEqual((r["gate"], r["all_turns_correct"], r["counts"]["exact"]), ("PASS", 2, 2))

if __name__ == "__main__":
    unittest.main()
