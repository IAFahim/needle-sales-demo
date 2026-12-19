"""Speak scripted replies using prepared clips, a loopback Ming worker or private CPU voices."""
import asyncio
import base64
from collections import OrderedDict
import hashlib
import io
from pathlib import Path
import json
import os
import shlex
import wave
import aiohttp

VOICES = {'kokoro': ('Kokoro · Heart', 'af_heart'), 'ming': ('Ming 3.0 · Emma', 'US_Emma'),
          'pocket': ('Pocket TTS · Alba', 'alba')}
PIPER = 'Piper · Lessac'
MIKA = 'Breeze TTS 2 · Mika'
MIKA_URL = 'http://127.0.0.1:8303'
CARAMEL_URL = 'http://127.0.0.1:8304'

# The program is constant. Only approved Emma lines travel on stdin as JSON.
WORKER = """
import contextlib, importlib, json, select, sys
out = sys.stdout.buffer
with contextlib.redirect_stdout(sys.stderr):
    engine, voice = sys.argv[1:]
    synth = importlib.import_module("engines." + engine).load()
    while select.select([sys.stdin], [], [], 300)[0]:
        line = sys.stdin.readline()
        if not line:
            break
        text = json.loads(line)
        wav = synth(text, voice)
        out.write(len(wav).to_bytes(4, "big") + wav)
        out.flush()
"""


def spoken_form(text):
    # The booking readback already spells the fictional address. Avoid having
    # the model pronounce the raw punctuation and then repeat the address.
    return (text.replace('sam.rivera@example.test, spelled ', 'spelled ')
            .replace(', via Google Meet.', ' on Google Meet.')
            .replace('PG&E', 'P G and E').replace('True-Up', 'true-up')
            .replace('$1,800', 'eighteen hundred dollars').replace('$150', 'a hundred and fifty dollars')
            .replace('$100', 'a hundred dollars').replace('650', 'six fifty'))


def clip_name(line):
    return hashlib.sha256(spoken_form(line).encode()).hexdigest() + '.wav'


def command(host, engine):
    # No GPU devices, writable host volumes, network access or login material in the container.
    volumes = ' '.join(f'-v "$HOME/tts-lab/{part}:/lab/{part}:ro"' for part in ('app', 'venvs', 'models', 'python', 'src'))
    memory = '8g' if engine == 'ming' else '5g'
    script = (f'docker run --rm -i --network none --cpus 4 --memory {memory} --cpu-shares 128 '
              '--cap-drop ALL --security-opt no-new-privileges --user 1000:100 '
              '-e ENGINE_DEVICE=cpu -e ENGINE_THREADS=4 -e OMP_NUM_THREADS=4 -e OPENBLAS_NUM_THREADS=1 '
              '-e HF_HUB_OFFLINE=1 -e TRANSFORMERS_OFFLINE=1 -e PYTHONPATH=/lab/app -e HOME=/tmp '
              f'{volumes} tts-lab:1 /lab/venvs/{engine}/bin/python -u -c '
              f'{shlex.quote(WORKER)} {engine} {VOICES[engine][1]}')
    return ['ssh', '-T', '-oBatchMode=yes', '-oConnectTimeout=4', '-oStrictHostKeyChecking=yes',
            '-oForwardAgent=no', '--', host, script]


class Speech:
    def __init__(self, fallback):
        self.host = os.environ.get('SOLER_TTS_HOST')
        self.ming_port = int(os.environ.get('SOLER_MING_PORT') or 0)
        if not 0 <= self.ming_port <= 65535:
            raise ValueError('Invalid SOLER_MING_PORT')
        self.clips = {key: Path(os.environ[var]) for key, var in
                      [('ming', 'SOLER_MING_CLIPS'), ('qwen', 'SOLER_QWEN_CLIPS')] if os.environ.get(var)}
        self.fallback = fallback
        self.voices = {k: v[0] for k, v in VOICES.items()} if self.host else {}
        for name in self.clips:
            self.voices[name] = 'Qwen3 · Serena (scripted)' if name == 'qwen' else VOICES['ming'][0]
        self.voices['piper'] = PIPER
        if self.ming_port:
            # Dict order is the default in both the browser and the WebSocket session.
            self.voices = {'ming': VOICES['ming'][0], **self.voices}
        if os.environ.get('SOLER_MIKA_EVAL') == '1':
            self.voices = {'mika': MIKA, **self.voices}
        if os.environ.get('SOLER_CARAMEL') == '1':
            self.voices['caramel'] = 'Caramel 2 · Female'
        self.processes = {}
        self.locks = {k: asyncio.Lock() for k in self.voices}
        self.cache = OrderedDict()
        self.bytes = 0

    async def close(self, name):
        proc = self.processes.pop(name, None)
        if proc and proc.returncode is None:
            proc.stdin.close()
            try:
                await asyncio.wait_for(proc.wait(), 2)
            except asyncio.TimeoutError:
                if proc.returncode is None:
                    proc.kill()
                await proc.wait()

    async def remote(self, name, line):
        proc = self.processes.get(name)
        if not proc or proc.returncode is not None:
            proc = await asyncio.create_subprocess_exec(
                *command(self.host, name), stdin=asyncio.subprocess.PIPE, stdout=asyncio.subprocess.PIPE)
            self.processes[name] = proc
        proc.stdin.write((json.dumps(spoken_form(line)) + '\n').encode())
        await proc.stdin.drain()
        size = int.from_bytes(await proc.stdout.readexactly(4), 'big')
        if not 44 < size <= 4_000_000:
            raise ValueError('Unexpected speech size')
        wav = await proc.stdout.readexactly(size)
        with wave.open(io.BytesIO(wav), 'rb') as check:
            if check.getnframes() < check.getframerate() // 10:
                raise ValueError('Empty speech')
        return wav

    async def local_ming(self, line):
        """Send only the approved reply to the local voice lab, never the caller recording."""
        url = f'http://127.0.0.1:{self.ming_port}/generate'
        job = {'model': 'ming', 'voice': 'US_Emma', 'seed': 1895, 'text': spoken_form(line)}
        async with aiohttp.ClientSession(timeout=aiohttp.ClientTimeout(total=32)) as client:
            async with client.post(url, json=job, allow_redirects=False) as response:
                if response.status != 200:
                    raise ValueError('Local speech service not ready')
                result = await response.json()
        if not isinstance(result, dict) or result.get('model') != 'ming':
            raise ValueError('Wrong local speech model')
        encoded = result.get('wav')
        if not isinstance(encoded, str) or len(encoded) > 5_400_000:
            raise ValueError('Unexpected speech size')
        audio = base64.b64decode(encoded, validate=True)
        with wave.open(io.BytesIO(audio)) as check:
            if (check.getframerate(), check.getnchannels(), check.getsampwidth()) != (44100, 1, 2):
                raise ValueError('Unexpected Ming audio format')
            frames = check.getnframes()
            if not 4410 <= frames <= 44_100 * 40 or len(check.readframes(frames)) != 2 * frames:
                raise ValueError('Invalid Ming audio')
        return audio

    async def local_voice(self, name, line):
        # Full WAV for Preview and text. Open Cascade voice calls stream PCM directly.
        url, rate = (MIKA_URL, 24000) if name == 'mika' else (CARAMEL_URL, 48000)
        async with aiohttp.ClientSession(timeout=aiohttp.ClientTimeout(total=35)) as client:
            async with client.post(url + '/v1/audio/speech', allow_redirects=False,
                    json={'voice': name, 'input': spoken_form(line)}) as response:
                response.raise_for_status()
                pcm = await response.read()
        if not rate // 5 <= len(pcm) <= rate * 120 or len(pcm) % 2:
            raise ValueError('Invalid voice audio')
        out = io.BytesIO()
        with wave.open(out, 'wb') as wav:
            wav.setparams((1, 2, rate, 0, 'NONE', 'not compressed'))
            wav.writeframes(pcm)
        return out.getvalue()

    async def speak(self, name, line):
        if name not in self.voices:
            name = 'piper'
        key = (name, line)
        async with self.locks[name]:
            if key in self.cache:
                self.cache.move_to_end(key)
                return self.cache[key], name, True
            if name in self.clips:
                path = self.clips[name] / clip_name(line)
                try:
                    wav = await asyncio.to_thread(path.read_bytes)
                    with wave.open(io.BytesIO(wav)) as check:
                        if check.getnframes() > 0 and len(wav) <= 4_000_000:
                            return wav, name, True
                except (OSError, EOFError, wave.Error):
                    pass
                if name == 'qwen' or (not self.host and not self.ming_port):
                    return await self.speak('kokoro' if self.host else 'piper', line)
            if name == 'piper':
                wav = await asyncio.to_thread(self.fallback, spoken_form(line))
            elif name in ('mika', 'caramel'):
                try:
                    wav = await self.local_voice(name, line)
                except (aiohttp.ClientError, OSError, ValueError, asyncio.TimeoutError):
                    return await self.speak('ming' if 'ming' in self.voices else 'piper', line)
            elif name == 'ming' and self.ming_port:
                try:
                    wav = await self.local_ming(line)
                except (aiohttp.ClientError, OSError, EOFError, ValueError, wave.Error, asyncio.TimeoutError) as error:
                    print(f'Local Ming unavailable ({type(error).__name__}). Using backup voice.', flush=True)
                    return await self.speak('kokoro' if self.host else 'piper', line)
            else:
                try:
                    wav = await asyncio.wait_for(self.remote(name, line), timeout=36 if name == 'ming' else 18)
                except asyncio.CancelledError:
                    await self.close(name)
                    raise
                except (OSError, EOFError, ValueError, wave.Error, asyncio.TimeoutError) as error:
                    print(f'{name} speech unavailable ({type(error).__name__}). Using local Piper.', flush=True)
                    await self.close(name)
                    return await self.speak('piper', line)
            self.cache[key] = wav
            self.bytes += len(wav)
            while self.bytes > 32 * 1024 * 1024:
                self.bytes -= len(self.cache.popitem(last=False)[1])
            return wav, name, False
