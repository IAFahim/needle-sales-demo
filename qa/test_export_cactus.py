import contextlib
import io
import json
import tempfile
import unittest
from pathlib import Path

import export_cactus as e

def row(event, text="Example synthetic phrase", split="train", final=True, quality=0.9, cid="sample"):
    return {("sample", 0): {"id": cid, "turn": 0, "text": text, "split": split,
                            "final": final, "quality": quality, "expected": event}}

class CactusExportTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.contract = e.runtime_contract(e.VOICE)

    def run_export(self, event, pass_name="both", **fields):
        return list(e.training_rows(row(event, **fields), self.contract, pass_name))

    def test_global_intents_do_not_generate_local_examples(self):
        for event, tool in e.GLOBAL.items():
            with self.subTest(event=event):
                records = self.run_export(event)
                self.assertEqual(len(records), 1)
                self.assertEqual(records[0]["answers"], [{"name": tool, "arguments": {}}])
                self.assertEqual(records[0]["tools"], self.contract[0]["global"])

    def test_local_intents_follow_no_global_and_unclear_refuses(self):
        for event, local in e.LOCAL.items():
            if event == "Unclear":
                continue
            with self.subTest(event=event):
                global_row, local_row = self.run_export(event)
                self.assertEqual(global_row["answers"], [{"name": "no_global", "arguments": {}}])
                self.assertEqual(local_row["answers"], [{"name": local, "arguments": {}}])
                self.assertEqual(local_row["tools"], self.contract[0]["local"])
                self.assertEqual(set(local_row), {"query", "system", "tools", "answers"})

        records = self.run_export("Unclear", text="If I asked to cancel, what happens?")
        self.assertEqual(len(records), 1)
        self.assertEqual(records[0]["answers"], [])
        self.assertEqual(records[0]["tools"], self.contract[0]["global"])

    def test_preflight_inputs_excluded(self):
        for fields in ({"split": "holdout"}, {"final": False}, {"quality": self.contract[2] - 0.01},
                       {"text": ""}, {"text": " "}, {"text": "x" * (self.contract[3] + 1)},
                       {"text": "test@example.test"}, {"text": "Here is 1234"}):
            with self.subTest(fields=fields):
                self.assertEqual(self.run_export("Unclear", **fields), [])

    def test_drift_in_tool_names_fails_before_export(self):
        with tempfile.TemporaryDirectory() as temp:
            voice = Path(temp)
            for file in ("Models.cs", "Boundary.cs"):
                (voice / file).write_text(
                    (e.VOICE / file).read_text(encoding="utf-8").replace('"stop_contact"', '"other_contact"'),
                    encoding="utf-8")
            with self.assertRaisesRegex(ValueError, "global tools"):
                e.runtime_contract(voice)

    def test_cli_keeps_holdout_text_out_and_is_reproducible(self):
        all_rows = [
            {"id": "x", "family": "dev", "split": "train", "rounds": [1],
             "turns": [{"text": "Please repeat the line", "expected": "Repeat", "final": True, "quality": 0.9}]},
            {"id": "y", "family": "unseen", "split": "holdout", "rounds": [1],
             "turns": [{"text": "DO NOT EXPORT THIS", "expected": "Stop", "final": True, "quality": 0.99}]},
        ]
        with tempfile.TemporaryDirectory() as temp:
            path = Path(temp) / "corpus.jsonl"
            path.write_text("\n".join(map(json.dumps, all_rows)), encoding="utf-8")
            observed = []
            for _ in range(2):
                stream = io.StringIO()
                with contextlib.redirect_stdout(stream):
                    self.assertEqual(e.main([str(path), "--pass", "local"]), 0)
                observed.append(stream.getvalue())
        self.assertEqual(observed[0], observed[1])
        self.assertNotIn("DO NOT EXPORT THIS", observed[0])
        self.assertEqual(json.loads(observed[0])["query"], "Please repeat the line")

if __name__ == "__main__":
    unittest.main()
