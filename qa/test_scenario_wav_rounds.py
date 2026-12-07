import contextlib
import io
from pathlib import Path
import sys
import tempfile
import unittest
from unittest.mock import patch

import scenario_wav_rounds as wav


class WavSelectionTests(unittest.TestCase):
    def setUp(self):
        workspace = tempfile.TemporaryDirectory()
        self.addCleanup(workspace.cleanup)
        root = Path(workspace.name)
        self.corpus = root / "corpus"
        self.output = root / "output"
        artifact = root / "artifact"
        artifact.write_bytes(b"fixture artifact")
        self.paths = [str(self.corpus), str(self.output), sys.executable, *[str(artifact)] * 3]
        with patch.object(wav, "synth", return_value=bytes(32000)):
            wav.make(self.corpus, ["B"], ["slt"], ["clean"])

    def assert_no_cases(self, action, options, message):
        stdout, stderr = io.StringIO(), io.StringIO()
        with patch.object(sys, "argv", ["scenario_wav_rounds.py", action, *self.paths, *options]):
            with contextlib.redirect_stdout(stdout), contextlib.redirect_stderr(stderr):
                with self.assertRaises(SystemExit) as error:
                    wav.main()
        self.assertEqual(error.exception.code, 2)
        self.assertIn(message, stderr.getvalue())
        self.assertEqual(stdout.getvalue(), "")
        self.assertFalse(self.output.exists())

    def test_run_rejects_unmatched_suite(self):
        self.assert_no_cases("run", ["--suites", "A"], "no WAV cases match the selected suites")

    def test_dialogs_reject_manifest_without_dialog_cases(self):
        self.assert_no_cases("dialogs", [], "no WAV dialog cases match the manifest")
