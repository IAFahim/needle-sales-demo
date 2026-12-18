import argparse
import base64
import asyncio
import io
import json
from urllib.request import urlopen
import wave

import numpy as np
from scipy.signal import resample_poly
import soundfile
from websockets.asyncio.client import connect

from server import SAMPLE_RATE, SolarCall, spoken_reply, wav_bytes
from recordings import Recordings


RECOGNIZERS = {
    'cascade': 'Qwen3-ASR 0.6B', 'cascade-cohere': 'Cohere Transcribe 2',
    'whistle': 'Whistle', 'cohere': 'Cohere Transcribe 2',
    'nano': 'Cohere Transcribe 2 Nano', 'whisper': 'Whisper large-v3-turbo',
}


def check_audio_retries(recognizer='whistle'):
    # Automatic turn detection filters silence before upload. Exercise the WAV endpoint directly so
    # this also checks empty transcriptions without depending on a GPU or voice.
    call = SolarCall()
    silence = wav_bytes(np.zeros(SAMPLE_RATE, dtype=np.float32))
    try:
        state = call.request('open')
        for expected, following in [('Opening.CONFIRMINGNAME', 'Opening.ASKINGHOMEOWNER'),
                                    ('Opening.ASKINGHOMEOWNER', 'Opening.ASKINGUTILITY')]:
            assert state['state'] == expected
            for _ in range(2):
                state = call.request('audio', silence, recognizer)
                turn = state['turns'][-1]
                assert not state['ended'] and turn['before'] == turn['after'] == expected, turn
                assert turn['applied'] == 'Retry audio' and turn['voice']['input'] == RECOGNIZERS[recognizer], turn
            state = call.request('text', 'Yes.')
            assert state['state'] == following, state['turns'][-1]
        print('Two missed recordings preserved each question. A clear yes advanced the call.')
    finally:
        call.request('close')


async def command(socket, action, **values):
    await socket.send(json.dumps({'action': action, **values}))


async def wait_for(socket, kind):
    while True:
        packet = await asyncio.wait_for(socket.recv(), timeout=50)
        if isinstance(packet, bytes):
            if kind == 'audio':
                with wave.open(io.BytesIO(packet), 'rb') as audio:
                    assert audio.getnframes() > 0
                return
            continue
        result = json.loads(packet)
        if result['kind'] == 'error':
            raise RuntimeError(result['text'])
        if result['kind'] == kind:
            return result


async def check_capture(port, recognizer):
    """Create and remove exactly one synthetic clip, preserving other sessions."""
    host = f'127.0.0.1:{port}'
    store = Recordings()
    async with connect(f'ws://{host}/session', origin=f'http://{host}', max_size=2**21) as socket:
        await wait_for(socket, 'opening')
        await command(socket, 'text', text='Yes.')
        await wait_for(socket, 'turn')
        await wait_for(socket, 'audio')
        original = set(store.keys())
        await command(socket, 'listen', recognizer=recognizer, save=True)
        listening = await wait_for(socket, 'listening')
        audio, rate = soundfile.read(io.BytesIO(spoken_reply('I own the home.')), dtype='float32')
        pcm = np.pad(resample_poly(audio, SAMPLE_RATE, rate).clip(-1, 1), (8000, 32000))
        await socket.send(pcm.astype('<f4').tobytes())
        if not listening['auto']:
            await command(socket, 'stop')
        clips = (await wait_for(socket, 'clips'))['items']
        turn = (await wait_for(socket, 'turn'))['turn']
        await wait_for(socket, 'audio')
        if listening['auto']:
            await command(socket, 'stop')
            await wait_for(socket, 'stop')
        keys = [c['id'] for c in clips if c['id'] not in original and store.read(c['id'])['turn'] == turn]
        assert len(keys) == 1, 'The synthetic capture was missing or ambiguous.'
        key = keys[0]
        try:
            await command(socket, 'play_clip', id=key)
            item = await wait_for(socket, 'clip_audio')
            assert item['id'] == key and base64.b64decode(item['wav']) == store.path(key, '.wav').read_bytes()
            assert turn['voice']['input'] == RECOGNIZERS[recognizer], turn
            assert turn['after'] == 'Opening.ASKINGUTILITY', turn
        finally:
            await command(socket, 'delete_clip', id=key)
            await wait_for(socket, 'clips')
        assert all(not store.path(key, ext).exists() for ext in ('.wav', '.json'))
        print(f'Captured and replayed {turn["caller"]!r} at the homeowner step and removed the test clip.')


async def check_cascade(host, health, statesmith=True, recognizer='cascade'):
    """Send microphone-paced audio, require real ASR, a state change and audible PCM."""
    if recognizer not in health['models']:
        raise RuntimeError('Open Cascade is offline')
    gpu = health.get('gpu')
    key = next(iter(gpu['loaded']), 'piper') if gpu else next(iter(health['voices']))
    async with connect(f'ws://{host}/session', origin=f'http://{host}') as socket:
        await wait_for(socket, 'opening')
        if not statesmith:
            await command(socket, 'reset', statesmith=False)
            assert (await wait_for(socket, 'opening'))['statesmith'] is False
        await command(socket, 'voice', voice=key)
        await command(socket, 'listen', recognizer=recognizer, save=False)
        assert (await wait_for(socket, 'listening'))['streamRate'] == 24000
        greeting = 'Yes, sir.' if health.get('brain') == 'qwen' else 'Yes, this is Sam.'
        for line, expected in [(greeting, 'Opening.ASKINGHOMEOWNER' if statesmith else 'Qwen4 only'),
                               ('Please do not call again.', 'Stop')]:
            audio, rate = soundfile.read(io.BytesIO(spoken_reply(line)), dtype='float32')
            pcm = np.pad(resample_poly(audio, SAMPLE_RATE, rate).clip(-1, 1), (8000, 32000))
            async def send_audio():
                for start in range(0, pcm.size, 1280):
                    await socket.send(pcm[start:start+1280].astype('<f4').tobytes())
                    await asyncio.sleep(.08)
            sender = asyncio.create_task(send_audio())
            try:
                async with asyncio.timeout(45):
                    result = await wait_for(socket, 'turn')
                    turn = result['turn']
                    assert turn['voice']['input'] == RECOGNIZERS[recognizer], turn
                    if health.get('brain') == 'qwen':
                        assert turn['voice']['modelPasses'] == 0, turn
                        if not result['ended']:
                            assert 'qwen4' in turn['voice']['brain'].lower(), turn
                    assert (turn['applied'] if result['ended'] else turn['after']) == expected, turn
                    audible = False
                    while True:
                        packet = await socket.recv()
                        if isinstance(packet, bytes):
                            audible |= bool((np.abs(np.frombuffer(packet, '<i2')) > 300).any())
                            continue
                        event = json.loads(packet)
                        if event['kind'] == 'error':
                            raise RuntimeError(event['text'])
                        if event['kind'] == 'stop' or (audible and event.get('text') == 'Listening'):
                            break
                    assert audible
                    print(f'{RECOGNIZERS[recognizer]} heard {turn["caller"]!r} → {expected} → {turn["replySource"]} → {key}')
            finally:
                sender.cancel()
                await asyncio.gather(sender, return_exceptions=True)


async def run(port, require_atd, recognizer='whistle', statesmith=True):
    host = f'127.0.0.1:{port}'
    with urlopen(f'http://{host}/health', timeout=5) as response:
        health = json.load(response)
    if recognizer.startswith('cascade'):
        return await check_cascade(host, health, statesmith, recognizer)
    if require_atd and not health['auto']:
        raise RuntimeError(health['atd'])
    await asyncio.to_thread(check_audio_retries, recognizer)
    async with connect(f'ws://{host}/session', origin=f'http://{host}') as socket:
        opening = await wait_for(socket, 'opening')
        if health.get('gpu'):
            await command(socket, 'voice', voice=next(iter(health['gpu']['loaded']), 'piper'))
        assert opening['state'] == 'Opening.CONFIRMINGNAME'
        await command(socket, 'listen', recognizer=recognizer, save=False)
        listening = await wait_for(socket, 'listening')
        for line in ('Yes, this is Sam.', 'Yes.'):
            audio, rate = soundfile.read(io.BytesIO(spoken_reply(line)), dtype='float32')
            pcm = resample_poly(audio, SAMPLE_RATE, rate).clip(-1, 1)
            if listening['auto']:
                pcm = np.concatenate((np.zeros(SAMPLE_RATE // 2), pcm, np.zeros(2 * SAMPLE_RATE)))
            await socket.send(pcm.astype('<f4').tobytes())
            if not listening['auto']:
                await command(socket, 'stop')
            result = await wait_for(socket, 'turn')
            turn = result['turn']
            assert not result['ended'] and turn['voice']['input'] == RECOGNIZERS[recognizer] and turn['voice']['language'] == 'en', turn
            await wait_for(socket, 'audio')
            print(f'{RECOGNIZERS[recognizer]} heard {turn["caller"]!r} → {turn["applied"]}')
            if turn['after'] == 'Opening.ASKINGHOMEOWNER':
                break
            assert turn['after'] == 'Opening.CONFIRMINGNAME' and turn['applied'] in ('Confirm name', 'Retry audio'), turn
            if not listening['auto']:
                await command(socket, 'listen', recognizer=recognizer, save=False)
                listening = await wait_for(socket, 'listening')
        assert turn['after'] == 'Opening.ASKINGHOMEOWNER', turn
        await command(socket, 'text', text='Yes, I own the home.')
        turn = (await wait_for(socket, 'turn'))['turn']
        assert turn['after'] == 'Opening.ASKINGUTILITY', turn
        spoken = await wait_for(socket, 'speech')
        await wait_for(socket, 'audio')
        print(f'Mic path: {health["detector"] if listening["auto"] else "manual"} → {RECOGNIZERS[recognizer]} → {turn["before"]}. '
              f'Text path: {turn["applied"]} → {turn["after"]}. Reply: {turn["replySource"]} → {spoken["voice"]}.')
        await command(socket, 'text', text='Do not call me again.')
        closing = await wait_for(socket, 'turn')
        assert closing['ended'] and closing['turn']['applied'] == 'Stop', closing
        await wait_for(socket, 'audio')
        print('Opt-out ended the simulated call and produced a spoken closing.')


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description='Replay a Soler call through the realtime browser API.')
    parser.add_argument('--port', type=int, default=8784)
    parser.add_argument('--require-atd', action='store_true')
    parser.add_argument('--recognizer', choices=RECOGNIZERS, default='whistle')
    parser.add_argument('--capture', action='store_true', help='Also save, replay and delete a synthetic homeowner clip')
    parser.add_argument('--direct', action='store_true', help='Test the Qwen4-only solar flow with Open Cascade')
    args = parser.parse_args()
    if args.direct and not args.recognizer.startswith('cascade'):
        parser.error('--direct requires --recognizer cascade')
    if args.capture and args.recognizer.startswith('cascade'):
        parser.error('The Cascade smoke check runs with recording off.')
    asyncio.run(run(args.port, args.require_atd, args.recognizer, not args.direct))
    if args.capture:
        asyncio.run(check_capture(args.port, args.recognizer))
