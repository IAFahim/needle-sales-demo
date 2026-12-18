import unittest
from unittest.mock import AsyncMock, patch

from machines import Machines, counters, parse


class MachineTests(unittest.IsolatedAsyncioTestCase):
    def test_measurements(self):
        self.assertEqual(parse('NVIDIA GeForce RTX 3060, 12288, 11083, 30, 52, 13.82\r\n'),
                         dict(gpu='RTX 3060', total=12288, used=11083, load=30, temperature=52, watts=14))
        self.assertIsNone(parse('GPU, 8192, 3000, 0, N/A, [Not Supported]')['watts'])
        with self.assertRaises(ValueError):
            parse('GPU, 8192, 10000, 30, 50, 12')

    def test_linux_and_windows_memory(self):
        self.assertEqual(counters(['cpu  10 5 10 70 5 0 0 0 15 0', 'MemTotal: 204800 kB',
                                   'MemFree: 8192 kB', 'MemAvailable: 71680 kB']), (75, 100, 200, 70))
        self.assertEqual(counters(['75 100 200 70']), (75, 100, 200, 70))

    async def test_interval_cpu_and_bad_probe(self):
        sampler = Machines()
        proc = AsyncMock()
        proc.returncode = 0
        gpu = b'RTX 3060, 12288, 7528, 25, 55, 18.2\n'
        proc.communicate.side_effect = [(c + gpu, None) for c in
                                       (b'75 100 200 70\n', b'95 200 200 65\n', b'unavailable\n')]
        with patch('asyncio.create_subprocess_exec', return_value=proc):
            first = await sampler.sample('asr', 'admin')
            second = await sampler.sample('asr', 'admin')
            third = await sampler.sample('asr', 'admin')
        self.assertNotIn('cpu', first)
        self.assertEqual(second['cpu'], 80)
        self.assertEqual(second['ramUsed'], 135)
        self.assertEqual(third['load'], 25)
        self.assertNotIn('cpu', third)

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
