"""Replay a private manifest of caller clips through the local, live mic path."""
import argparse
import asyncio
import json
from pathlib import Path
import time

import numpy as np
from scipy.signal import resample_poly
import soundfile as sf
from websockets.asyncio.client import connect

from smoke import command, wait_for


def read_clip(directory, step):
    with sf.SoundFile(directory / step['file']) as file:
        start = round(step.get('start', 0) * file.samplerate)
        end = round(step.get('end', file.frames / file.samplerate) * file.samplerate)
        if not 0 <= start < end <= file.frames or end - start > 30 * file.samplerate:
            raise ValueError('Select a valid span of up to 30 seconds')
        file.seek(start)
        data = file.read(end - start, dtype='float32', always_2d=True)
        channel = step.get('channel', 0)
        return resample_poly(data[:, channel], 16000, file.samplerate).clip(-1, 1)


async def play(socket, pcm):
    audio = np.pad(pcm, (6400, 32000)).astype('<f4')
    for index in range(0, len(audio), 1280):
        await socket.send(audio[index:index+1280].tobytes())
        await asyncio.sleep(.08)


async def receive(socket, directory, name):
    result = None
    frames = []
    first = None
    while True:
        data = await socket.recv()
        if isinstance(data, bytes):
            if result:
                frames.append(data)
                if not first and np.max(np.abs(np.frombuffer(data, '<i2').astype(int)), initial=0) > 300:
                    first = time.monotonic()
            continue
        event = json.loads(data)
        if event['kind'] == 'turn':
            if result:
                raise RuntimeError('More than one turn detected for this clip')
            result = event
        if event['kind'] in ('saved', 'error'):
            raise RuntimeError(event.get('text', 'Unexpected recording'))
        if result and (event['kind'] == 'stop' or event.get('text') == 'Listening'):
            if not first:
                raise RuntimeError('No audible response')
            # Agent state can change before the WebRTC jitter buffer drains.
            if event['kind'] != 'stop':
                try:
                    async with asyncio.timeout(.35):
                        while True:
                            tail = await socket.recv()
                            if isinstance(tail, bytes):
                                frames.append(tail)
                            elif json.loads(tail)['kind'] == 'turn':
                                raise RuntimeError('Unexpected second turn')
                except TimeoutError:
                    pass
            if directory:
                sf.write(directory / name, np.frombuffer(b''.join(frames), '<i2'), 24000)
            return result, first


async def run(args):
    host = '127.0.0.1:' + str(args.port)
    if args.output:
        args.output.mkdir(mode=0o700, parents=True, exist_ok=False)
    failures = 0
    for case_id, case in enumerate(json.loads(args.manifest.read_text()), 1):
        async with connect('ws://' + host + '/session', origin='http://' + host) as socket:
            await wait_for(socket, 'opening')
            if args.direct:
                await command(socket, 'reset', statesmith=False)
                await wait_for(socket, 'opening')
            await command(socket, 'voice', voice=args.voice)
            for answer in case.get('setup', []):
                await command(socket, 'text', text=answer)
                if (await wait_for(socket, 'turn'))['ended']:
                    raise RuntimeError('Setup ended the call')
                await wait_for(socket, 'audio')
            await command(socket, 'listen', recognizer=args.recognizer, save=False)
            await wait_for(socket, 'listening')
            for index, step in enumerate(case['steps'], 1):
                pcm = read_clip(args.manifest.parent, step)
                start = time.monotonic()
                sender = asyncio.create_task(play(socket, pcm))
                try:
                    async with asyncio.timeout(50):
                        result, first = await receive(socket, args.output, f'{case_id}-{index}.wav')
                finally:
                    sender.cancel()
                    await asyncio.gather(sender, return_exceptions=True)
                turn = result['turn']
                ok = (turn['voice'].get('label') != 'unavailable'
                      and 'unavailable' not in turn['replySource'].lower()
                      and turn['voice']['input'] == ('Cohere Transcribe 2' if args.recognizer == 'cascade-cohere' else 'Qwen3-ASR 0.6B')
                      and (args.direct or step.get('after', turn['after']) == turn['after'])
                      and step.get('ended', result['ended']) == result['ended']
                      and (not result['ended'] or index == len(case['steps'])))
                failures += int(not ok)
                print(case_id, index, 'OK' if ok else 'CHECK', turn['after'],
                      'first_audio_ms', round((first - start) * 1000), flush=True)
                if args.transcripts:
                    print(turn['caller'], '→', turn['reply'], flush=True)
                if result['ended']:
                    break
    if failures:
        raise SystemExit(f'{failures} unexpected turns')


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('manifest', type=Path)
    parser.add_argument('--port', type=int, default=8787)
    parser.add_argument('--recognizer', choices=['cascade', 'cascade-cohere'], default='cascade')
    parser.add_argument('--voice', default='mika')
    parser.add_argument('--direct', action='store_true')
    parser.add_argument('--output', type=Path, help='New private directory for the generated replies')
    parser.add_argument('--transcripts', action='store_true', help='Include caller and reply text on stdout')
    asyncio.run(run(parser.parse_args()))
