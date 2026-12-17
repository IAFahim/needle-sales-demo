import io
import os
from pathlib import Path
from tempfile import TemporaryDirectory
import unittest
from unittest.mock import AsyncMock, Mock, patch
import wave

from speech import clip_name, Speech


class SpeechTests(unittest.IsolatedAsyncioTestCase):
    def setUp(self):
        buf = io.BytesIO()
        with wave.open(buf, 'wb') as wav:
            wav.setparams((1, 2, 16000, 0, 'NONE', 'NONE'))
            wav.writeframes(bytes(16000))
        self.wav = buf.getvalue()
        directory = TemporaryDirectory()
        self.addCleanup(directory.cleanup)
        self.path = Path(directory.name)
        self.fallback = Mock(return_value=self.wav)
        with patch.dict(os.environ, SOLER_TTS_HOST='example', SOLER_MING_CLIPS=str(self.path)):
            self.speech = Speech(self.fallback)
        self.speech.remote = AsyncMock(return_value=self.wav)

    async def test_shared_cache_is_scoped_to_voice_and_line(self):
        self.assertEqual(await self.speech.speak('kokoro', 'Hello'), (self.wav, 'kokoro', False))
        self.assertEqual(await self.speech.speak('kokoro', 'Hello'), (self.wav, 'kokoro', True))
        self.assertEqual(await self.speech.speak('pocket', 'Hello'), (self.wav, 'pocket', False))
        self.assertEqual(await self.speech.speak('kokoro', 'Hi'), (self.wav, 'kokoro', False))
        self.assertEqual(self.speech.remote.await_count, 3)

    async def test_ming_prerender_and_changed_prompt(self):
        (self.path / clip_name('Hello')).write_bytes(self.wav)
        self.assertEqual(await self.speech.speak('ming', 'Hello'), (self.wav, 'ming', True))
        self.speech.remote.assert_not_awaited()
        await self.speech.speak('ming', 'Hello again')
        self.speech.remote.assert_awaited_once_with('ming', 'Hello again')

    async def test_scripted_voice_only_uses_matching_clip(self):
        with patch.dict(os.environ, SOLER_QWEN_CLIPS=str(self.path), SOLER_TTS_HOST=''):
            speech = Speech(self.fallback)
        (self.path / clip_name('Hi')).write_bytes(self.wav)
        self.assertEqual(await speech.speak('qwen', 'Hi'), (self.wav, 'qwen', True))
        self.assertEqual(await speech.speak('qwen', 'Different'), (self.wav, 'piper', False))

    async def test_remote_failure_reports_actual_voice(self):
        self.speech.remote.side_effect = EOFError()
        result = await self.speech.speak('kokoro', 'PG&E')
        self.assertEqual(result, (self.wav, 'piper', False))
        self.fallback.assert_called_with('P G and E')
        self.speech.remote.side_effect = None
        self.assertEqual(await self.speech.speak('kokoro', 'PG&E'), (self.wav, 'kokoro', False))


if __name__ == '__main__':
    unittest.main()
