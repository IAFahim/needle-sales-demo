import json
import tempfile
import unittest
from pathlib import Path
from unittest.mock import patch

from homeowner_sim import select_rows
from utterance_split import fingerprint, utterance_key, write_rows


class HomeownerSplitTests(unittest.TestCase):
    def test_development_excludes_held_utterances(self):
        rows = [
            {"id": "held", "split": "held", "question": "identity", "text": "Example for evaluation"},
            {"id": "same", "split": "fix", "question": "identity", "text": " EXAMPLE  for evaluation "},
            {"id": "other-question", "split": "fix", "question": "utility", "text": "Example for evaluation"},
            {"id": "different", "split": "fix", "question": "identity", "text": "New development sample"},
            {"id": "punctuated", "split": "fix", "question": "identity", "text": "Example, for evaluation!"},
        ]
        with tempfile.TemporaryDirectory() as directory:
            corpus = Path(directory) / "corpus.jsonl"
            corpus.write_text("".join(json.dumps(row) + "\n" for row in rows), encoding="utf-8")
            self.assertEqual(select_rows(corpus, "fix"), rows[3:4])
            self.assertEqual(select_rows(corpus, "held"), rows[:1])
            self.assertEqual(select_rows(corpus, "all"), [rows[0], rows[3]])

    def test_needle_test_rows_cannot_be_written_or_selected(self):
        rows = [
            {"id": "test", "split": "fix", "question": "solar", "text": "Thats a coral fixture!"},
            {"id": "held", "split": "held", "question": "identity", "text": "That's a coral fixture"},
            {"id": "allowed", "split": "fix", "question": "solar", "text": "A separate amber fixture"},
        ]
        hashes = {fingerprint(utterance_key("  THAT’S a coral fixture. "))}
        with tempfile.TemporaryDirectory() as directory, patch("utterance_split.exclusion_hashes", return_value=hashes):
            corpus = Path(directory) / "corpus.jsonl"
            corpus.write_text("".join(json.dumps(row) + "\n" for row in rows), encoding="utf-8")
            self.assertEqual(select_rows(corpus, "fix"), rows[2:])
            self.assertEqual(select_rows(corpus, "held"), [])
            self.assertEqual(select_rows(corpus, "all"), rows[2:])
            self.assertEqual(write_rows(corpus, rows), rows[2:])
            self.assertEqual(json.loads(corpus.read_text(encoding="utf-8")), rows[2])


class PinnedHeldTests(unittest.TestCase):
    def test_scenario_and_nested_checks_exclude_seen_wording_from_held_and_all(self):
        rows = [
            {"id": "scenario", "split": "held", "question": "solar", "text": "Thats a copper fixture!"},
            {"id": "nested", "split": "held", "question": "bill", "text": "Another bronze fixture"},
            {"id": "fresh", "split": "held", "question": "credit", "text": "Distinct pewter fixture"},
        ]
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            for name, text in [("scenario/NewChecks.cs", "That’s a copper fixture"),
                               ("checks/nested/Extra.cs", "Another, bronze fixture.")]:
                source = root / name
                source.parent.mkdir(parents=True, exist_ok=True)
                source.write_text(f'Read("{text}");', encoding="utf-8")
            corpus = root / "lines.jsonl"
            corpus.write_text("".join(json.dumps(row) + "\n" for row in rows), encoding="utf-8")
            with patch("homeowner_sim.QA", root / "qa"):
                for split in ("held", "all"):
                    with self.subTest(split=split):
                        self.assertEqual(select_rows(corpus, split), rows[2:])

    def test_held_lines_pinned_by_checks_are_not_scored(self):
        row = {"id": "x", "split": "held", "question": "solar", "text": "A new example with copper trim!"}
        with tempfile.TemporaryDirectory() as directory, patch("homeowner_sim.check_texts", return_value={utterance_key(row["text"])}):
            corpus = Path(directory) / "corpus.jsonl"
            corpus.write_text(json.dumps(row) + "\n", encoding="utf-8")
            self.assertEqual(select_rows(corpus, "held"), [])
            self.assertEqual(select_rows(corpus, "all"), [])

    def test_replacing_a_check_does_not_restore_exposed_held_rows(self):
        row = {"id": "x", "split": "held", "question": "solar", "text": "A different example with bronze trim"}
        with tempfile.TemporaryDirectory() as directory, patch("homeowner_sim.exclusion_hashes", return_value={fingerprint(utterance_key(row["text"]))}):
            corpus = Path(directory) / "corpus.jsonl"
            corpus.write_text(json.dumps(row) + "\n", encoding="utf-8")
            self.assertEqual(select_rows(corpus, "held"), [])
            self.assertEqual(select_rows(corpus, "all"), [])
