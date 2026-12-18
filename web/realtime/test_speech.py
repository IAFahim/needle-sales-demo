import base64
import io
import os
from pathlib import Path
from tempfile import TemporaryDirectory
import unittest
from unittest.mock import AsyncMock, Mock, patch
import wave
from aiohttp import web

from speech import clip_name, spoken_form, Speech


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
        with patch.dict(os.environ, SOLER_TTS_HOST='example', SOLER_MING_CLIPS=str(self.path), SOLER_MING_PORT=''):
            self.speech = Speech(self.fallback)
        self.speech.remote = AsyncMock(return_value=self.wav)

    async def test_shared_cache_is_scoped_to_voice_and_line(self):
        self.assertEqual(await self.speech.speak('kokoro', 'Hello'), (self.wav, 'kokoro', False))
        self.assertEqual(await self.speech.speak('kokoro', 'Hello'), (self.wav, 'kokoro', True))
        self.assertEqual(await self.speech.speak('pocket', 'Hello'), (self.wav, 'pocket', False))
        self.assertEqual(await self.speech.speak('kokoro', 'Hi'), (self.wav, 'kokoro', False))
        self.assertEqual(self.speech.remote.await_count, 3)

    def test_confirmation_keeps_time_and_reads_sample_address_once(self):
        line = 'Tuesday at 6:30 PM. The sample email is sam.rivera@example.test, spelled S A M dot R I V E R A at example dot test.'
        self.assertEqual(spoken_form(line), 'Tuesday at 6:30 PM. The sample email is spelled S A M dot R I V E R A at example dot test.')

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


    async def test_ming_first_clip_then_loopback_and_cache(self):
        seen = []
        buf = io.BytesIO()
        with wave.open(buf, 'wb') as output:
            output.setparams((1, 2, 44100, 0, 'NONE', 'NONE'))
            output.writeframes(bytes(44100))

        async def generate(request):
            seen.append(await request.json())
            return web.json_response({'model': 'ming', 'wav': base64.b64encode(buf.getvalue()).decode()})

        app = web.Application()
        app.router.add_post('/generate', generate)
        runner = web.AppRunner(app)
        self.addAsyncCleanup(runner.cleanup)
        await runner.setup()
        await web.TCPSite(runner, '127.0.0.1', 0).start()
        with patch.dict(os.environ, SOLER_MING_PORT=str(runner.addresses[0][1]),
                        SOLER_MING_CLIPS=str(self.path), SOLER_TTS_HOST=''):
            speech = Speech(self.fallback)
        self.assertEqual(next(iter(speech.voices)), 'ming')
        (self.path / clip_name('Hello')).write_bytes(self.wav)
        self.assertEqual(await speech.speak('ming', 'Hello'), (self.wav, 'ming', True))
        for cached in (False, True):
            self.assertEqual(await speech.speak('ming', 'PG&E?'), (buf.getvalue(), 'ming', cached))
        self.assertEqual(seen, [{'model': 'ming', 'voice': 'US_Emma', 'seed': 1895, 'text': 'P G and E?'}])

    async def test_failed_worker_does_not_poison_ming_cache(self):
        with patch.dict(os.environ, SOLER_MING_PORT='8796', SOLER_TTS_HOST=''):
            speech = Speech(self.fallback)
        speech.local_ming = AsyncMock(side_effect=[ValueError(), self.wav])
        self.assertEqual((await speech.speak('ming', 'A new line'))[1], 'piper')
        self.assertEqual((await speech.speak('ming', 'A new line'))[1:], ('ming', False))


if __name__ == '__main__':
    unittest.main()
