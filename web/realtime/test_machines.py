import unittest
from unittest.mock import AsyncMock, patch

from machines import Machines, parse


class MachineTests(unittest.IsolatedAsyncioTestCase):
    def test_measurements(self):
        self.assertEqual(parse('NVIDIA GeForce RTX 3060, 12288, 11083, 30, 52, 13.82\r\n'),
                         dict(gpu='RTX 3060', total=12288, used=11083, load=30, temperature=52, watts=14))
        self.assertIsNone(parse('GPU, 8192, 3000, 0, N/A, [Not Supported]')['watts'])
        with self.assertRaises(ValueError):
            parse('GPU, 8192, 10000, 30, 50, 12')

    async def test_shared_and_expired(self):
        with patch.dict('os.environ', SOLER_STATS_ASR='worker-a', SOLER_STATS_LLM='worker-b'):
            sampler = Machines()
        async def reading(role, host):
            return dict(role=role, used=123, total=8192, load=0)
        sampler.sample = AsyncMock(side_effect=reading)
        self.assertFalse(any('used' in r for r in sampler.snapshot()))
        sampler.snapshot()
        await sampler.task
        self.assertEqual(sampler.sample.await_count, 3)
        self.assertEqual([r['used'] for r in sampler.snapshot()], [123] * 3)
        sampler.last -= 15
        self.assertFalse(any('used' in r for r in sampler.snapshot()))
        await sampler.task

    async def test_unreachable_host(self):
        with patch('asyncio.create_subprocess_exec', side_effect=FileNotFoundError):
            self.assertEqual(await Machines().sample('llm', 'missing'), {'role': 'llm'})

    async def test_optional(self):
        with patch.dict('os.environ', SOLER_STATS_LLM=''):
            sampler = Machines()
            self.assertEqual(sampler.snapshot(), [])
            self.assertIsNone(sampler.task)
