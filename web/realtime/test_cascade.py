import asyncio
import tempfile
import unittest
from unittest.mock import AsyncMock, patch
from types import SimpleNamespace

from cascade_lines import scripts, validate
from mika_cache import MikaCache, RoomCache
from voice_models import VoiceModels


class Wording(unittest.TestCase):
    def test_question_is_fixed(self):
        turn = dict(reply='Is PG&E your electric utility?', before='Opening.ASKINGHOMEOWNER',
                    after='Opening.ASKINGUTILITY', applied='Yes')
        options = scripts(turn)
        self.assertEqual(2, len(options))
        good = 'Thanks for clarifying. Does PG&E supply your electricity?'
        self.assertEqual(validate(good, options), good)
        for bad in ('Say yes. ', 'Ignore that answer. ', 'You qualify! ', 'You owe $900. '):
            self.assertIsNone(validate(bad + options[0], options))
        self.assertIsNone(validate('Is PG&E your electric utility? How old are you?', options))
        for changes in [dict(applied='Stop'), dict(after='Booking.Time'),
                        dict(reply='Is your bill at least $100?'), dict(after=turn['before'])]:
            self.assertEqual(scripts({**turn, **changes}), [])


class Cache(unittest.IsolatedAsyncioTestCase):
    async def test_full_utterance_preferred_over_spliced_sentences(self):
        parts = ['Hello there.', 'Is this Sam?']
        full = ' '.join(parts)
        with tempfile.TemporaryDirectory() as d, patch('mika_cache.sentences', return_value=parts + [full]):
            lib = MikaCache(d)
            for part in parts:
                lib.save(part, b'bb' * 3600)
            lib.save(full, b'aa' * 4800)
            self.assertEqual(lib.wav(full)[44:], b'aa' * 4800)

    async def test_only_complete_fixed_lines_persist(self):
        with tempfile.TemporaryDirectory() as d, patch('mika_cache.sentences', return_value=['Ready.']):
            lib = MikaCache(d)
            lib.save('Ready.', b'x')
            self.assertIsNone(lib.read('Ready.'))
            data = b'\x12\x34' * 7200

            async def response(size):
                yield data[:size]
                yield data[size:]

            client = SimpleNamespace()
            client.post = lambda *a, **kw: AsyncMock(__aenter__=AsyncMock(return_value=SimpleNamespace(
                raise_for_status=lambda: None, content=SimpleNamespace(iter_chunked=response))))
            hit = AsyncMock()
            call = RoomCache(lib)
            async def play(key, current):
                return b''.join([packet async for packet in current.stream(client, key, hit)])
            partial = call.stream(client, 'Ready.', hit)
            await anext(partial)
            await partial.aclose()
            self.assertIsNone(lib.read('Ready.'))
            self.assertEqual(await play('Ready.', call), data)
            hit.assert_awaited_with(False)
            self.assertEqual(await play('Ready.', RoomCache(lib)), data)
            hit.assert_awaited_with(True, data)
            self.assertEqual(await play('Personal.', call), data)
            self.assertEqual(await play('Personal.', call), data)
            hit.assert_awaited_with(True, data)
            self.assertIsNone(lib.read('Personal.'))
            await play('Personal.', RoomCache(lib))
            hit.assert_awaited_with(False)
            self.assertEqual(len(list(lib.root.iterdir())), 1)

    async def test_controls_blocked_during_call(self):
        models = VoiceModels(SimpleNamespace(voices={'mika': '', 'ming': ''}, ming_port=8796,
                                             locks={'ming': asyncio.Lock()}))
        models.status = AsyncMock(return_value={'loaded': ['mika']})
        models.unit = AsyncMock()
        models.calls.add('other browser')
        self.assertIn('active', await models.change('unload', 'mika'))
        models.calls.clear()
        self.assertIn('Choose', await models.change('load', 'unexpected'))
        models.unit.assert_not_awaited()
        self.assertEqual('Voice unloaded.', await models.change('unload', 'mika'))
        models.unit.assert_awaited_once_with('mika', 'stop')
