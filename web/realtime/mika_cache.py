"""Utterance and sentence cache for Open Cascade's 24 kHz mono Mika stream.

Only the fixed simulation script can be written to disk. Other lines live
in the current call's bounded cache and disappear when the room closes.
"""
import asyncio
from collections import OrderedDict
import hashlib
import json
import io
import os
from pathlib import Path
import secrets
import time
import wave

import aiohttp
import numpy as np

from speech import MIKA_URL, spoken_form

NATURAL = json.loads(Path(__file__).with_name('natural-lines.json').read_text(encoding='utf-8'))
OPENING = NATURAL['Opening']
PREVIEW = "Hi, it's me. This is how I sound on a call. Not bad, right?"
VERSION = 'breeze2-mika-98c86c8-pcm24k-v1'
LIMIT = 48000 * 60


def sentences():
    from livekit.agents import tokenize
    from render_voices import prompts
    from cascade_lines import ALTERNATIVES
    splitter = tokenize.blingfire.SentenceTokenizer(retain_format=True)
    example = 'Tuesday at 6:30 PM Pacific, via Google Meet. '
    readbacks = [example + ending for ending in ('Is that right?', NATURAL['Goodbye'])]
    readbacks.append(f"We'll plan on {example}Take care.")
    lines = [*NATURAL.values(), *readbacks, OPENING, PREVIEW, 'Thanks, Sam.', *ALTERNATIVES, *ALTERNATIVES.values(),
             'Understood. The simulated call will stop here. Goodbye.',
             "Thanks, Sam. I'm following up about a solar assessment for homes on Maple Court. Do you own or co-own the home?",
             'For this simulation, would Tuesday or Wednesday work for an assessment?',
             'What exact time works for you?', 'Would you prefer a home visit or Google Meet?',
             'Got it.', 'Okay.', 'Thanks.', 'I see.', 'Thanks for clarifying.', 'That helps.', 'Thank you.',
             'Is this Sam Rivera?', "Hi, it's Emma.", "I'm with the solar assessment team."]
    # Sales replies use an unbroken take, free conversation may use sentences.
    yield from (spoken_form(line) for line in (*NATURAL.values(), *readbacks))
    yield spoken_form(NATURAL['Intro'] + ' ' + NATURAL['Homeowner'])
    yield PREVIEW
    for line in lines + list(prompts()):
        for piece in splitter.tokenize(spoken_form(line)):
            if piece.strip():
                yield piece.strip()


def valid(pcm):
    return 4800 <= len(pcm) <= LIMIT and len(pcm) % 2 == 0


def trim_pause(pcm):
    """Keep at least 150 ms of release after the last non-quiet 10 ms block."""
    samples = np.frombuffer(pcm, dtype='<i2')
    blocks = samples[:len(samples) // 240 * 240].reshape(-1, 240)
    active = np.flatnonzero(np.max(np.abs(blocks.astype(np.int32)), axis=1) > 110)
    if active.size:
        end = (int(active[-1]) + 16) * 480
        if len(pcm) - end > 4800:
            return pcm[:end]
    return pcm


class MikaCache:
    def __init__(self, root=None):
        self.fixed = dict.fromkeys(sentences())
        self.root = Path(root or os.environ['SOLER_MIKA_CACHE']) / VERSION
        self.root.mkdir(mode=0o700, parents=True, exist_ok=True)

    def path(self, text):
        return self.root / (hashlib.sha256(text.encode()).hexdigest() + '.pcm')

    def read(self, text):
        if text in self.fixed:
            try:
                value = self.path(text).read_bytes()
                return trim_pause(value) if valid(value) else None
            except OSError:
                pass
        return None

    def save(self, text, data):
        if text not in self.fixed or not valid(data):
            return
        path = self.path(text)
        temp = path.with_suffix('.' + secrets.token_hex(8))
        try:
            with temp.open('xb') as f:
                f.write(data)
            os.replace(temp, path)
        finally:
            temp.unlink(missing_ok=True)

    def starter(self, name):
        # Only these two non-personal, scripted lines may be prefetched.
        line = {'hello': OPENING, 'intro': NATURAL['Intro'] + ' ' + NATURAL['Homeowner']}.get(name)
        return self.read(spoken_form(line)) if line else None

    def wav(self, text):
        """Use the same sentence bank for the full-WAV browser and MCP clients."""
        from livekit.agents import tokenize
        line = spoken_form(text)
        pcm = self.read(line)
        if not pcm:
            parts = tokenize.blingfire.SentenceTokenizer(retain_format=True).tokenize(line)
            pieces = [self.read(part.strip()) for part in parts]
            if not pieces or not all(pieces):
                return None
            pcm = bytes(4800).join(pieces)
        result = io.BytesIO()
        with wave.open(result, 'wb') as audio:
            audio.setparams((1, 2, 24000, 0, 'NONE', 'not compressed'))
            audio.writeframes(pcm)
        return result.getvalue()


class RoomCache:
    def __init__(self, library):
        self.library = library
        self.recent = OrderedDict()
        self.lock = asyncio.Lock()

    async def stream(self, client, text, hit):
        # Preserve punctuation and case. Only remove inter-sentence whitespace.
        text = text.strip()
        async with self.lock:
            pcm = self.recent.get(text) or await asyncio.to_thread(self.library.read, text)
            if pcm:
                await hit(True, pcm)
                yield pcm
                return
            async with client.post(MIKA_URL + '/v1/audio/speech', json={'voice': 'mika', 'input': text},
                                   timeout=aiohttp.ClientTimeout(total=30), allow_redirects=False) as response:
                response.raise_for_status()
                data = bytearray()
                async for chunk in response.content.iter_chunked(4096):
                    if not data:
                        await hit(False)
                    data.extend(chunk)
                    if len(data) > LIMIT:
                        raise ValueError('Oversized synthesis')
                    yield chunk
            if valid(data):
                self.recent[text] = bytes(data)
                while sum(map(len, self.recent.values())) > 8 * 1024**2:
                    self.recent.popitem(last=False)
                try:
                    await asyncio.to_thread(self.library.save, text, data)
                except OSError:
                    pass


async def warm():
    import argparse
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--limit', type=int)
    parser.add_argument('--status', action='store_true')
    parser.add_argument('--delay', type=float, default=.25)
    parser.add_argument('--idle-port', type=int, help='Pause while the loopback simulator is using the GPU')
    args = parser.parse_args()
    cache = MikaCache()
    todo = [s for s in cache.fixed if not cache.read(s)]
    print(f'{len(cache.fixed) - len(todo)}/{len(cache.fixed)} prepared', flush=True)
    if args.status:
        return
    async with aiohttp.ClientSession() as client:
        for index, line in enumerate(todo[:args.limit]):
            if cache.read(line):
                continue
            if args.idle_port:
                while True:
                    try:
                        url = f'http://127.0.0.1:{args.idle_port}/health'
                        async with client.get(url, timeout=aiohttp.ClientTimeout(total=3)) as r:
                            gpu = (await r.json()).get('gpu') or {}
                        if 'mika' in gpu.get('loaded', []) and not gpu.get('inUse') and not gpu.get('switching'):
                            break
                    except (OSError, aiohttp.ClientError, asyncio.TimeoutError):
                        pass
                    await asyncio.sleep(3)
            start = time.monotonic()
            async with client.post(MIKA_URL + '/v1/audio/speech', json={'voice': 'mika', 'input': line},
                                   timeout=aiohttp.ClientTimeout(total=50)) as response:
                response.raise_for_status()
                pcm = await response.read()
            cache.save(line, pcm)
            print(index+1, 'of', len(todo), round(len(pcm) / 48000, 2), 's in',
                  round(time.monotonic() - start, 2), 's', flush=True)
            await asyncio.sleep(args.delay)


if __name__ == '__main__':
    asyncio.run(warm())
