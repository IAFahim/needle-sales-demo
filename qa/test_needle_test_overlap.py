import contextlib
import io
import tempfile
import unittest
from pathlib import Path
from unittest.mock import patch

import needle_test_overlap as audit


class NeedleOverlapTests(unittest.TestCase):
    def test_all_check_sources_are_audited(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            sources = [
                "checks/ConversationFlow.cs", "checks/OfflineSalesPathChecks.cs",
                "checks/nested/Extra.cs", "voice/Checks.cs", "scenario/NewChecks.cs",
            ]
            for name in sources + ["checks/obj/Generated.cs", "voice/bin/GeneratedChecks.cs", "voice/Boundary.cs"]:
                path = root / name
                path.parent.mkdir(parents=True, exist_ok=True)
                path.write_text('Read("Copper, trim!");', encoding="utf-8")
            test = {audit.fingerprint("copper trim")}
            out = io.StringIO()
            with patch.object(audit, "QA", root / "qa"), patch.object(audit, "read_rows", return_value=[]), \
                    patch.object(audit, "corpus_held_keys", return_value=set()), \
                    patch.object(audit, "exclusion_hashes", return_value=test), \
                    patch("sys.argv", ["needle_test_overlap.py"]), contextlib.redirect_stdout(out):
                self.assertEqual(audit.main(), 1)
            self.assertCountEqual(out.getvalue().splitlines(),
                                  [f"{Path(name)}:1: overlapping fixture" for name in sources])
