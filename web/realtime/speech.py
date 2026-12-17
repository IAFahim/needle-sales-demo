"""Run existing tts-bakeoff CPU voices through a private SSH pipe, without a public service."""
import asyncio
from collections import OrderedDict
import hashlib
import io
from pathlib import Path
import json
import os
import shlex
import wave

VOICES = {'kokoro': ('Kokoro · Heart', 'af_heart'), 'ming': ('Ming 3.0 · Emma', 'US_Emma'),
          'pocket': ('Pocket TTS · Alba', 'alba')}
PIPER = 'Piper · Lessac'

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
    return (text.replace('PG&E', 'P G and E').replace('True-Up', 'true-up')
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
        self.clips = {key: Path(os.environ[var]) for key, var in
                      [('ming', 'SOLER_MING_CLIPS'), ('qwen', 'SOLER_QWEN_CLIPS')] if os.environ.get(var)}
        self.fallback = fallback
        self.voices = {k: v[0] for k, v in VOICES.items()} if self.host else {}
        for name in self.clips:
            self.voices[name] = 'Qwen3 · Serena (scripted)' if name == 'qwen' else VOICES['ming'][0]
        self.voices['piper'] = PIPER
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
                if name == 'qwen' or not self.host:
                    return await self.speak('kokoro' if self.host else 'piper', line)
            if name == 'piper':
                wav = await asyncio.to_thread(self.fallback, spoken_form(line))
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
