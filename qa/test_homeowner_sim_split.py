import json
import tempfile
import unittest
from pathlib import Path

from homeowner_sim import select_rows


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
            self.assertEqual(select_rows(corpus, "fix"), rows[2:4])
            self.assertEqual(select_rows(corpus, "held"), rows[:1])


class PinnedHeldTests(unittest.TestCase):
    def test_held_lines_pinned_by_checks_are_not_scored(self):
        from homeowner_sim import check_texts
        pinned = check_texts()
        self.assertIn("tama na ang tawag", pinned)
        row = {"id": "x", "split": "held", "question": "solar", "text": "Tama na ang tawag!"}
        with tempfile.TemporaryDirectory() as directory:
            corpus = Path(directory) / "corpus.jsonl"
            corpus.write_text(json.dumps(row) + "\n", encoding="utf-8")
            self.assertEqual(select_rows(corpus, "held"), [])
