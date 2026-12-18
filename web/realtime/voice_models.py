"""Allowlisted local voice controls. No browser-supplied command, path or URL."""
import asyncio

import aiohttp

from speech import MIKA_URL, CARAMEL_URL

UNITS = {'mika': 'soler-mika.service', 'caramel': 'soler-caramel.service'}
ENDPOINTS = {'mika': MIKA_URL, 'caramel': CARAMEL_URL}


class VoiceModels:
    def __init__(self, speech):
        self.speech = speech
        self.managed = [k for k in ('mika', 'ming', 'caramel') if k in speech.voices]
        self.switching = None
        self.calls = set()
        self.lab = f'http://127.0.0.1:{speech.ming_port}'

    async def status(self):
        async with aiohttp.ClientSession(timeout=aiohttp.ClientTimeout(total=.8)) as client:
            async def probe(name):
                try:
                    url = self.lab + '/status' if name == 'ming' else ENDPOINTS[name] + '/health'
                    async with client.get(url, allow_redirects=False) as response:
                        if name == 'ming':
                            return (await response.json()).get('model') == 'ming'
                        return response.status == 200
                except (aiohttp.ClientError, OSError, asyncio.TimeoutError, ValueError):
                    return False
            flags = await asyncio.gather(*(probe(k) for k in self.managed))
        return dict(loaded=[k for k, flag in zip(self.managed, flags) if flag],
                    managed=self.managed, switching=self.switching, inUse=bool(self.calls))

    async def unit(self, name, action):
        proc = await asyncio.create_subprocess_exec('systemctl', '--user', action, UNITS[name],
                                                     stdout=asyncio.subprocess.DEVNULL)
        if await proc.wait():
            raise RuntimeError('Could not switch the voice worker.')

    async def unload(self, name):
        if name == 'ming':
            async with aiohttp.ClientSession(timeout=aiohttp.ClientTimeout(total=10)) as client:
                async with client.post(self.lab + '/release', json={}, allow_redirects=False) as r:
                    r.raise_for_status()
        else:
            await self.unit(name, 'stop')

    async def change(self, action, name):
        if action not in ('load', 'unload') or name not in self.managed:
            return 'Choose an installed local model.'
        if self.switching or self.calls or any(lock.locked() for lock in self.speech.locks.values()):
            return 'A call or preview is active. Finish it before switching models.'
        self.switching = name
        try:
            loaded = (await self.status())['loaded']
            if action == 'unload':
                if name in loaded:
                    await self.unload(name)
                return 'Voice unloaded.'
            if name not in loaded:
                for old in loaded:
                    await self.unload(old)
                if name == 'ming':
                    await self.speech.local_ming('Hi, this is Emma.')
                else:
                    await self.unit(name, 'start')
                for _ in range(110):
                    if name in (await self.status())['loaded']:
                        break
                    await asyncio.sleep(1)
                else:
                    return 'The voice did not start. Check the GPU and retry.'
            return 'Voice loaded.'
        except (OSError, ValueError, RuntimeError, asyncio.TimeoutError, aiohttp.ClientError):
            return 'The voice could not switch. Check the local worker and retry.'
        finally:
            self.switching = None
