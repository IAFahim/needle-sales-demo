import json
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest
from unittest.mock import patch

TOOLS = Path(__file__).resolve().parents[1] / "tools"
sys.path.insert(0, str(TOOLS))
import head_features


class HeadFeaturesTests(unittest.TestCase):
    def setUp(self):
        directory = tempfile.TemporaryDirectory()
        self.addCleanup(directory.cleanup)
        self.root = Path(directory.name)
        self.out = self.root / "out"
        self.out.mkdir()
        self.args = [
            "--out-dir", str(self.out), "--cact", str(self.root / "model.cact"),
            "--rows", str(self.root / "rows.jsonl"), "--salesvoice-dll", str(self.root / "SalesVoice.dll"),
            "--dotnet", str(self.root / "dotnet"), "--design", str(self.root / "design.json"),
            "--shards", "2",
        ]

    def test_missing_inputs_cannot_reuse_old_floor(self):
        stamp = self.out / "summary.json"
        original = '{"table":{"0.4":{"lines":1,"correct":1}}}'
        stamp.write_text(original, encoding="utf-8")
        result = subprocess.run(
            [sys.executable, str(TOOLS / "head_features.py"), *self.args, "--floors", "0.8"],
            capture_output=True, text=True, check=False,
        )
        self.assertEqual(result.returncode, 2)
        self.assertIn("cannot fingerprint scoring inputs", result.stderr)
        self.assertEqual(result.stdout, "")
        self.assertEqual(stamp.read_text(encoding="utf-8"), original)

    def generate_fixture(self):
        for name in ("model.cact", "SalesVoice.dll", "Needle.Inference.dll", "SalesVoice.deps.json",
                     "SalesVoice.runtimeconfig.json", "dotnet", "design.json"):
            (self.root / name).write_bytes(name.encode())
        rows = [
            {"id": "one", "q": "solar", "text": "Yes.", "expect": "yes"},
            {"id": "two", "q": "solar", "text": "No.", "expect": "no"},
        ]
        (self.root / "rows.jsonl").write_text(
            "".join(json.dumps(row) + "\n" for row in rows), encoding="utf-8",
        )

        def run_fixture(cmd, *, input, stdout, **kwargs):
            for line in input.splitlines():
                row = json.loads(line)
                result = {"arm": "C1+r@0.4", "outcome": row["text"][:-1].lower(), "passes": 0}
                stdout.write(json.dumps({"id": row["id"], "result": result}) + "\n")

        with patch.object(head_features, "head_rows_of", return_value=84):
            self.invoke("0.4", run_fixture)

    def invoke(self, floor, runner=None):
        with patch.object(sys, "argv", ["head_features.py", *self.args, "--floors", floor]):
            with patch.object(head_features.subprocess, "check_output", return_value="Microsoft.NETCore.App 10\n"):
                with patch.object(head_features.subprocess, "run", side_effect=runner) as run:
                    with patch("builtins.print"):
                        head_features.main()
                    return run.call_count

    @unittest.skipUnless(sys.platform == "win32", "Windows file locking")
    def test_windows_lock_waits_past_ten_retries(self):
        import msvcrt

        with (self.out / ".head.lock").open("a+b") as holder:
            msvcrt.locking(holder.fileno(), msvcrt.LK_NBLCK, 1)
            with patch.object(head_features.time, "sleep") as wait:
                def release_after_contention(_):
                    if wait.call_count == 12:
                        msvcrt.locking(holder.fileno(), msvcrt.LK_UNLCK, 1)
                    self.assertLessEqual(wait.call_count, 12)

                wait.side_effect = release_after_contention
                with head_features.lock_output(self.out):
                    self.assertEqual(wait.call_count, 12)

    def test_matching_summary_reuses_outputs(self):
        self.generate_fixture()
        self.assertEqual(self.invoke("0.4"), 0)

    def test_summary_rejects_a_different_floor(self):
        self.generate_fixture()
        with self.assertRaisesRegex(SystemExit, r"summary.json: cached inputs do not match"):
            self.invoke("0.8")

    def test_partial_run_rejects_a_different_runtime(self):
        self.generate_fixture()
        (self.out / "summary.json").unlink()
        (self.root / "Needle.Inference.dll").write_bytes(b"new Needle runtime")
        with self.assertRaisesRegex(SystemExit, r"shard00.done: cached inputs do not match"):
            self.invoke("0.4")

    def test_matching_shard_can_resume(self):
        self.generate_fixture()
        summary = (self.out / "summary.json").read_bytes()
        (self.out / "summary.json").unlink()
        with patch.object(head_features, "head_rows_of", return_value=84):
            self.assertEqual(self.invoke("0.4"), 0)
        self.assertEqual((self.out / "summary.json").read_bytes(), summary)

    def test_corrupt_shard_cannot_be_reused(self):
        self.generate_fixture()
        (self.out / "shard01.results.jsonl").write_text("", encoding="utf-8")
        with self.assertRaisesRegex(SystemExit, r"shard01.done: cached outputs do not match"):
            self.invoke("0.4")


if __name__ == "__main__":
    unittest.main()
