"""Offline checks for the local clip store. Never use the live user's directory."""
import os
from pathlib import Path
from tempfile import TemporaryDirectory
import time
import unittest
from unittest.mock import patch

from recordings import CallArchive, Recordings
import json
import wave


class RecordingTests(unittest.TestCase):
    def setUp(self):
        directory = TemporaryDirectory()
        self.addCleanup(directory.cleanup)
        self.store = Recordings(Path(directory.name) / 'clips', limit=2, hours=24)
        self.wav = b'RIFF' + bytes(32040)
        self.turn = {'voice': {'input': 'Whistle'}, 'caller': 'Test', 'applied': 'Retry audio'}

    def save(self):
        return self.store.save(self.wav, self.turn, 'test')['id']

    def test_private_roundtrip_and_delete(self):
        key = self.save()
        self.assertEqual(self.store.read(key)['turn'], self.turn)
        self.assertEqual(self.store.path(key, '.wav').read_bytes(), self.wav)
        if os.name == 'posix':
            self.assertEqual(self.store.root.stat().st_mode & 0o777, 0o700)
            for ext in ('.json', '.wav'):
                self.assertEqual(self.store.path(key, ext).stat().st_mode & 0o777, 0o600)
        self.store.delete(key)
        self.assertEqual(list(self.store.root.iterdir()), [])

    def test_age_and_count(self):
        start = time.time()
        keys = []
        for n in range(3):
            with patch('recordings.time.time', return_value=start + n):
                keys.append(self.save())
        self.assertEqual(self.store.keys(), keys[:0:-1])
        with patch('recordings.time.time', return_value=start + 86403):
            self.assertEqual(self.store.keys(), [])
        self.assertEqual(list(self.store.root.iterdir()), [])

    def test_permanent_by_default(self):
        self.store = Recordings(self.store.root)
        keys = [self.save() for _ in range(103)]
        with patch('recordings.time.time', return_value=time.time() + 365 * 86400):
            self.assertEqual(set(self.store.keys()), set(keys))
            self.assertEqual(len(self.store.summaries()), 100)

    def test_full_call_has_separate_audio_and_trace_on_reconnect(self):
        root = self.store.root / 'calls'
        for _ in range(2):
            archive = CallArchive('0123456789abcdef', root)
            archive.event('turn', turn=self.turn)
            for name, rate in [('caller', 16000), ('emma', 24000)]:
                archive.pcm(name, b'aa' * rate, rate)
                archive.pcm(name, b'bb' * rate, rate)
            archive.close()
        folder = root / '0123456789abcdef'
        events = [json.loads(row) for row in (folder / 'events.jsonl').read_text().splitlines()]
        self.assertEqual([row['turn'] for row in events if row['kind'] == 'turn'], [self.turn] * 2)
        tracks = [row for row in events if row['kind'] == 'track']
        self.assertEqual(len(tracks), 4)
        for track in tracks:
            path = folder / track['file']
            self.assertEqual(path.stat().st_mode & 0o777, 0o600)
            with wave.open(str(path)) as wav:
                self.assertEqual(wav.getnframes(), 2 * track['rate'])
        with self.assertRaises(ValueError):
            CallArchive('../outside', root)

    def test_unrelated_files_untouched(self):
        self.save()
        other = self.store.root / 'unrelated.wav'
        other.write_bytes(self.wav)
        with self.assertRaises(ValueError):
            self.store.delete('../unrelated')
        for key in self.store.keys():
            self.store.delete(key)
        self.assertEqual(other.read_bytes(), self.wav)


if __name__ == '__main__':
    unittest.main()
