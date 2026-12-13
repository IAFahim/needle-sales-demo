import hashlib
import json
import os
from pathlib import Path
import struct
import subprocess
import sys
import tempfile
import unittest

TRAINING = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(TRAINING / "tools"))
from head_cact import HEADER_FORMAT, RECORD_FORMAT, head_record_slice, parse_cact

ROOT = TRAINING.parent
MODEL = TRAINING / "runs/run2/needle3-sales-run2.cact"
DESIGN = ROOT / "voice/Experiment/designs/v10.json"


class HeadDumpTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.dll = Path(os.environ.get("SALESVOICE_TEST_DLL", ROOT / "voice/bin/Release/net10.0/SalesVoice.dll"))
        cls.dotnet = os.environ.get("SALESVOICE_TEST_DOTNET", "dotnet")
        if not cls.dll.is_file():
            raise FileNotFoundError(f"Build SalesVoice Release first: {cls.dll}")
        raw = MODEL.read_bytes()
        header, codebook, _, records = parse_cact(raw)
        confidence = head_record_slice(records)
        cls.rows, cls.hidden_size = records[confidence + 1][0][3:5]
        header[1] = confidence + 1
        headless = bytearray(raw)
        struct.pack_into(HEADER_FORMAT, headless, 0, *header)
        record_offset = struct.calcsize(HEADER_FORMAT) + len(codebook)
        struct.pack_into(RECORD_FORMAT, headless, record_offset + confidence * struct.calcsize(RECORD_FORMAT), *records[-1][0])
        folder = tempfile.TemporaryDirectory()
        cls.addClassCleanup(folder.cleanup)
        cls.headless = Path(folder.name) / "headless.cact"
        cls.headless.write_bytes(headless)

    def run_dump(self, model, rows, dump, lines=""):
        with model.open("rb") as source:
            pin = hashlib.file_digest(source, "sha256").hexdigest()
        return subprocess.run(
            [self.dotnet, str(self.dll), "experiment", str(model), "C1+r", str(DESIGN),
             "--head-dump", str(dump), "--head-rows", str(rows)],
            input=lines, env=dict(os.environ, SALESVOICE_NEEDLE_SHA256=pin),
            capture_output=True, text=True, check=False,
        )

    def assert_rejected(self, model, rows, error):
        with tempfile.TemporaryDirectory() as folder:
            dump = Path(folder) / "dump"
            result = self.run_dump(model, rows, dump)
            self.assertEqual(result.returncode, 2, result.stderr)
            self.assertIn(f"({error})", result.stderr)
            self.assertEqual(result.stdout, "")
            self.assertEqual(list(Path(folder).iterdir()), [])

    def test_oversized_head_rows_are_rejected_before_opening_files(self):
        self.assert_rejected(MODEL, self.rows * 2, "ArgumentOutOfRangeException")

    def test_headless_model_is_rejected_before_opening_files(self):
        self.assert_rejected(self.headless, self.rows, "InvalidOperationException")

    def test_matching_shape_opens_both_files(self):
        with tempfile.TemporaryDirectory() as folder:
            dump = Path(folder) / "dump"
            result = self.run_dump(MODEL, self.rows, dump)
            self.assertEqual(result.returncode, 0, result.stderr)
            self.assertEqual(result.stdout, "")
            self.assertEqual(sorted(path.name for path in Path(folder).iterdir()), ["dump.f32", "dump.jsonl"])

    def test_one_line_dumps_one_full_confidence_record(self):
        with tempfile.TemporaryDirectory() as folder:
            dump = Path(folder) / "dump"
            line = {"id": "one", "q": "solar", "text": "We never got around to it."}
            result = self.run_dump(MODEL, self.rows, dump, json.dumps(line) + "\n")
            self.assertEqual(result.returncode, 0, result.stderr)
            self.assertEqual(json.loads(result.stdout)["id"], line["id"])
            record = json.loads(dump.with_suffix(".jsonl").read_text(encoding="utf-8"))
            self.assertEqual((record["id"], record["record"], record["pass"]), (line["id"], 0, "question"))
            data = dump.with_suffix(".f32").read_bytes()
            self.assertEqual(len(data), self.rows * self.hidden_size * struct.calcsize("<f"))
            self.assertTrue(any(data), "dumped confidence rows are all zero")


if __name__ == "__main__":
    unittest.main()
