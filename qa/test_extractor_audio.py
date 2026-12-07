import contextlib
import io
import unittest

import extractor_audio as audio


class ExtractorAudioTests(unittest.TestCase):
    def test_fixture_hashes_match_manifest(self):
        with contextlib.redirect_stdout(io.StringIO()):
            self.assertTrue(audio.check(audio.OUT))


if __name__ == '__main__':
    unittest.main()
