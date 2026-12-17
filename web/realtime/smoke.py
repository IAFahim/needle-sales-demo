import argparse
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


def check_audio_retries():
    # Fish filters silence before upload. Exercise the WAV endpoint directly so
    # this also checks empty transcriptions without depending on a GPU or voice.
    call = SolarCall()
    silence = wav_bytes(np.zeros(SAMPLE_RATE, dtype=np.float32))
    try:
        state = call.request('open')
        for expected, following in [('Opening.CONFIRMINGNAME', 'Opening.ASKINGHOMEOWNER'),
                                    ('Opening.ASKINGHOMEOWNER', 'Opening.ASKINGUTILITY')]:
            assert state['state'] == expected
            for _ in range(2):
                state = call.request('audio', silence)
                turn = state['turns'][-1]
                assert not state['ended'] and turn['before'] == turn['after'] == expected, turn
                assert turn['applied'] == 'Retry audio', turn
            state = call.request('text', 'Yes.')
            assert state['state'] == following, state['turns'][-1]
        print('Two missed recordings preserved each question. A clear yes advanced the call.')
    finally:
        call.request('close')


async def command(socket, action, **values):
    await socket.send(json.dumps({'action': action, **values}))


async def wait_for(socket, kind):
    while True:
        packet = await asyncio.wait_for(socket.recv(), timeout=30)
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


async def run(port, require_atd):
    host = f'127.0.0.1:{port}'
    with urlopen(f'http://{host}/health', timeout=5) as response:
        health = json.load(response)
    if require_atd and not health['auto']:
        raise RuntimeError(health['atd'])
    await asyncio.to_thread(check_audio_retries)
    async with connect(f'ws://{host}/session', origin=f'http://{host}') as socket:
        opening = await wait_for(socket, 'opening')
        assert opening['state'] == 'Opening.CONFIRMINGNAME'
        await command(socket, 'listen')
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
            assert not result['ended'] and turn['voice']['input'] == 'Whistle' and turn['voice']['language'] == 'en', turn
            await wait_for(socket, 'audio')
            print(f'Whistle heard {turn["caller"]!r} → {turn["applied"]}')
            if turn['after'] == 'Opening.ASKINGHOMEOWNER':
                break
            assert turn['after'] == 'Opening.CONFIRMINGNAME' and turn['applied'] in ('Confirm name', 'Retry audio'), turn
            if not listening['auto']:
                await command(socket, 'listen')
                listening = await wait_for(socket, 'listening')
        assert turn['after'] == 'Opening.ASKINGHOMEOWNER', turn
        await command(socket, 'text', text='Yes, I own the home.')
        turn = (await wait_for(socket, 'turn'))['turn']
        assert turn['after'] == 'Opening.ASKINGUTILITY', turn
        await wait_for(socket, 'audio')
        print(f'Mic path: {"Fish ATD" if listening["auto"] else "manual"} → Whistle → {turn["before"]}. '
              f'Text path: {turn["applied"]} → {turn["after"]}. Reply: {turn["replySource"]} → Piper.')
        await command(socket, 'text', text='Do not call me again.')
        closing = await wait_for(socket, 'turn')
        assert closing['ended'] and closing['turn']['applied'] == 'Stop', closing
        await wait_for(socket, 'audio')
        print('Opt-out ended the simulated call and produced a spoken closing.')


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description='Replay a Soler call through the realtime browser API.')
    parser.add_argument('--port', type=int, default=8784)
    parser.add_argument('--require-atd', action='store_true')
    args = parser.parse_args()
    asyncio.run(run(args.port, args.require_atd))
