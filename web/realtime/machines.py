"""Demand-driven GPU readings shared by signed-in clients."""
import asyncio
import math
import os
from pathlib import Path
import time

QUERY = ('nvidia-smi', '--query-gpu=name,memory.total,memory.used,utilization.gpu,temperature.gpu,power.draw',
         '--format=csv,noheader,nounits')


def parse(line):
    name, total, used, percent, temp, power = (s.strip() for s in line.split(','))
    total, used, percent = int(total), int(used), int(percent)
    if not 0 <= used <= total or total < 1 or not 0 <= percent <= 100:
        raise ValueError('Invalid reading')

    def value(text):
        try:
            v = float(text)
            return round(v) if math.isfinite(v) else None
        except ValueError:
            return None

    return dict(gpu=name.removeprefix('NVIDIA GeForce ')[:40], total=total, used=used, load=percent,
                temperature=value(temp), watts=value(power))


class Machines:
    def __init__(self):
        self.hosts = {'asr': os.getenv('SOLER_STATS_ASR'), 'llm': os.getenv('SOLER_STATS_LLM'), 'voice': None}
        self.hc = os.environ.get('SOLER_HC', str(Path.home() / '.local/bin/hc'))
        self.readings = {}
        self.task = None
        self.last = -100

    async def sample(self, role, host):
        cmd = (self.hc, 'exec', '--on', host, *QUERY) if host else QUERY
        try:
            proc = await asyncio.create_subprocess_exec(*cmd, stdout=asyncio.subprocess.PIPE,
                                                        stderr=asyncio.subprocess.DEVNULL)
            try:
                raw, _ = await asyncio.wait_for(proc.communicate(), timeout=2.5)
            finally:
                if proc.returncode is None:
                    try:
                        proc.kill()
                    except ProcessLookupError:
                        pass
                    await proc.wait()
            if proc.returncode == 0:
                return dict(role=role, **parse(raw.decode().splitlines()[0]))
        except (OSError, TimeoutError, ValueError, IndexError):
            pass
        return dict(role=role)

    async def update(self):
        results = await asyncio.gather(*(self.sample(k, h) for k, h in self.hosts.items()))
        self.readings = {r['role']: r for r in results}
        self.last = time.monotonic()

    def snapshot(self):
        if not self.hosts['asr'] or not self.hosts['llm']:
            return []
        age = time.monotonic() - self.last
        if age > 2 and (not self.task or self.task.done()):
            self.task = asyncio.create_task(self.update())
        return [dict(self.readings.get(role, {}), age=round(age)) if age < 9 else dict(role=role)
                for role in self.hosts]
