"""Demand-driven GPU readings shared by signed-in clients."""
import asyncio
import math
import os
from pathlib import Path
import time

QUERY = ('nvidia-smi', '--query-gpu=name,memory.total,memory.used,utilization.gpu,temperature.gpu,power.draw',
         '--format=csv,noheader,nounits')


# These probes run as fixed arguments on the two managed hosts. No browser input
# is used to construct a host name, command or argument.
LINUX = ('sh', '-c', 'head -1 /proc/stat; head -3 /proc/meminfo; exec "$@"', 'soler')
WINDOWS = ('python', '-c', """import ctypes as c, subprocess, sys
k = c.windll.kernel32
times = [c.c_uint64() for _ in range(3)]
memory = (c.c_uint64*8)()
memory[0] = c.sizeof(memory)
if k.GetSystemTimes(*map(c.byref, times)) and k.GlobalMemoryStatusEx(c.byref(memory)):
    print(times[0].value, times[1].value + times[2].value, memory[1] >> 20, memory[2] >> 20, flush=True)
subprocess.run(sys.argv[1:], check=True)""")


def counters(lines):
    if lines[0].startswith('cpu '):
        ticks = [int(t) for t in lines[0].split()[1:9]]
        mem = {k: int(v.split()[0]) // 1024 for k, v in (s.split(':', 1) for s in lines[1:4])}
        return ticks[3] + ticks[4], sum(ticks), mem['MemTotal'], mem['MemAvailable']
    idle, total, ram, available = map(int, lines[0].split())
    return idle, total, ram, available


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
        self.previous = {}
        self.last = -100

    async def sample(self, role, host):
        probe = WINDOWS if role == 'asr' else LINUX
        cmd = (*probe, *QUERY)
        if host:
            cmd = (self.hc, 'exec', '--on', host, *cmd)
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
                lines = raw.decode().strip().splitlines()
                row = dict(role=role, **parse(lines[-1]))
                if len(lines) > 1:
                    try:
                        idle, ticks, ram, available = counters(lines[:-1])
                        now = time.monotonic()
                        last_idle, last_ticks, when = self.previous.get(role, (0, 0, -100))
                        self.previous[role] = (idle, ticks, now)
                        if ram > 0 and 0 <= available <= ram:
                            row.update(ram=ram, ramUsed=ram - available)
                        if now - when < 12 and ticks > last_ticks and 0 <= idle-last_idle <= ticks-last_ticks:
                            row['cpu'] = round(100 * (1 - (idle-last_idle)/(ticks-last_ticks)))
                    except (KeyError, IndexError, ValueError):
                        pass
                return row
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
        if age > 1.2 and (not self.task or self.task.done()):
            self.task = asyncio.create_task(self.update())
        return [dict(self.readings.get(role, {}), age=round(age)) if age < 9 else dict(role=role)
                for role in self.hosts]
