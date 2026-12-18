import asyncio
import base64
from collections import deque
import io
import json
import os
import secrets
from pathlib import Path
import sys
import threading
from urllib.request import urlopen
import wave

import numpy as np
from websockets.asyncio.server import serve
from websockets.datastructures import Headers
from websockets.exceptions import ConnectionClosed
from websockets.http11 import Response

from turn_detection import TurnDetection, SileroTurns
from speech import Speech
from recordings import ASSETS, Recordings

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE.parent))
from replay import ReplayError, Soler

CLIPS = Recordings()
ASR_URL = os.environ.get('SOLER_ASR_URL')
SOLER = f'http://127.0.0.1:{int(os.environ.get("SOLER_REALTIME_API_PORT", "8875"))}'
PORT = int(os.environ.get('SOLER_REALTIME_PORT', '8784'))
HOST = '127.0.0.1'
ORIGIN = f'http://{HOST}:{PORT}'
SAMPLE_RATE = 16000
MAX_AUDIO = 30 * SAMPLE_RATE * 4
ATD = TurnDetection(ASSETS)
PIPER = None
VOICE_LOCK = threading.Lock()


def wav_bytes(pcm):
    stream = io.BytesIO()
    with wave.open(stream, 'wb') as wav:
        wav.setparams((1, 2, SAMPLE_RATE, 0, 'NONE', 'not compressed'))
        wav.writeframes((pcm * 32767).astype('<i2').tobytes())
    return stream.getvalue()


def spoken_reply(text):
    global PIPER
    from piper_tts import PiperVoice

    output = io.BytesIO()
    with VOICE_LOCK:
        if PIPER is None:
            PIPER = PiperVoice.load(ASSETS / 'voices/en_US-lessac-medium.onnx')
        with wave.open(output, 'wb') as wav:
            PIPER.synthesize_wav(text, wav)
    return output.getvalue()


SPEECH = Speech(spoken_reply)


def api_ready():
    try:
        with urlopen(SOLER + '/', timeout=1) as response:
            return response.status == 200
    except OSError:
        return False


def recognizers():
    if ASR_URL:
        try:
            with urlopen(ASR_URL + '/health', timeout=1) as response:
                return [n for n in json.load(response)['models'] if n in ('cohere', 'nano', 'whisper')]
        except (OSError, ValueError, KeyError):
            pass
    return []


async def health():
    return {'atd': ATD.status, 'auto': ATD.engine is not None, 'detector': ATD.kind,
            'atd_download': ATD.progress, 'voices': SPEECH.voices,
            'soler': await asyncio.to_thread(api_ready), 'models': await asyncio.to_thread(recognizers)}


async def http_request(connection, request):
    if request.path == '/session':
        return None
    if request.path == '/health':
        body = json.dumps(await health()).encode()
        kind = 'application/json'
    elif request.path in ('/', '/mic.js'):
        name = 'index.html' if request.path == '/' else 'mic.js'
        body = (HERE / name).read_bytes()
        kind = 'text/html; charset=utf-8' if name == 'index.html' else 'text/javascript'
    else:
        return connection.respond(404, 'Not found')
    return Response(200, 'OK', Headers({'Content-Type': kind, 'Content-Length': str(len(body)),
                                       'Cache-Control': 'no-store', 'Connection': 'close'}), body)


class SolarCall:
    def __init__(self):
        self.client = Soler(SOLER)
        self.lock = threading.Lock()
        self.state = None

    def request(self, action, value=None, recognizer='whistle'):
        with self.lock:
            if action == 'close':
                if self.client.cookie:
                    self.client.request('POST', '/logout')
                return None
            if not self.client.cookie:
                password = (ASSETS / 'soler-password').read_text().rstrip('\r\n')
                self.client.request('POST', '/login', {'password': password})
                self.state = self.client.request('GET', '/api/session')
            if action == 'reset':
                self.state = self.client.request('POST', '/api/reset')
            elif action == 'text':
                self.state = self.client.request('POST', '/api/chat', {'revision': self.state['revision'], 'text': value})
            elif action == 'audio':
                url = f'/api/wav?revision={self.state["revision"]}&recognizer={recognizer}'
                self.state = self.client.request('POST', url, wav=value)
            return self.state


class Conversation:
    def __init__(self, socket, public=False):
        self.public = public
        self.voice = next(iter(SPEECH.voices))
        self.opening = ''
        self.socket = socket
        self.call = SolarCall()
        self.call_id = secrets.token_hex(8)
        self.save_clips = False
        self.recognizer = 'whistle'
        self.queue = asyncio.Queue(maxsize=3)
        self.input_lock = asyncio.Lock()
        self.engine = None
        self.listening = False
        self.playing = False
        self.ended = False
        self.pending = bytearray()
        self.recent = deque(maxlen=5)
        self.utterance = bytearray()
        self.in_turn = False
        self.first = True

    async def send(self, kind, **fields):
        await self.socket.send(json.dumps({'kind': kind, **fields}))

    async def submit(self, action, value=None):
        try:
            self.queue.put_nowait((action, value, self.recognizer, self.save_clips, self.voice))
        except asyncio.QueueFull:
            await self.send('error', text='The call is still processing. Wait for the current reply and try again.')

    async def worker(self):
        while True:
            action, value, recognizer, save, key = await self.queue.get()
            try:
                if action in ('preview', 'greet'):
                    if self.opening and (not self.listening or action == 'greet'):
                        await self.speak(key, self.opening)
                        await self.send('status', text='Call ended' if self.ended else 'Listening' if self.listening else 'Ready')
                    continue
                if action in ('text', 'audio') and self.ended:
                    continue
                if action in ('text', 'audio'):
                    await self.send('status', text='Processing the caller’s reply')
                state = await asyncio.to_thread(self.call.request, action, value, recognizer)
                self.ended = state['ended']
                if action in ('open', 'reset'):
                    self.call_id = secrets.token_hex(8)
                    self.opening = state['opening']
                    await self.send('opening', text=state['opening'], state=state['state'])
                    text = state['opening'] if action == 'reset' else None
                else:
                    turn = state['turns'][-1]
                    if action == 'audio' and save and not self.public:
                        try:
                            CLIPS.save(value, turn, self.call_id)
                            await self.send('clips', items=CLIPS.summaries())
                        except OSError:
                            await self.send('clip_error', text='Could not save this recording. Check local storage.')
                    await self.send('turn', turn=turn, ended=self.ended)
                    text = turn['reply']
                if self.ended:
                    async with self.input_lock:
                        if self.listening:
                            self.release()
                            await self.send('stop')
                if text:
                    await self.speak(key, text)
                await self.send('status', text='Call ended' if self.ended else 'Listening' if self.listening else 'Ready')
            except (OSError, ReplayError, RuntimeError, ValueError) as error:
                print(f'Local voice turn failed: {error!r}', flush=True)
                await self.send('error', text='The call could not complete that turn. Try again or start a new call.')

    async def speak(self, key, text):
        await self.send('status', text='Preparing ' + SPEECH.voices[key])
        audio, actual, cached = await SPEECH.speak(key, text)
        await self.send('speech', voice=SPEECH.voices[actual], cached=cached, fallback=actual != key)
        await self.socket.send(audio)

    async def listen(self):
        if self.listening or self.ended:
            return
        if ATD.engine is not None and ATD.kind == 'silero':
            self.engine = await asyncio.to_thread(SileroTurns, ASSETS / 'silero_vad_v6.onnx')
        elif ATD.engine is not None:
            if ATD.lock.locked():
                await self.send('error', text='Turn detection is in use in another tab. Close its microphone and try again.')
                await self.send('stop')
                return
            await ATD.lock.acquire()
            self.engine = ATD.engine
            self.engine.reset()
        self.pending.clear()
        self.utterance.clear()
        self.recent.clear()
        self.first = True
        self.in_turn = False
        self.listening = True
        await self.send('listening', auto=self.engine is not None)
        await self.send('status', text='Listening' if self.engine else 'Recording. Click Stop mic to send.')

    def release(self):
        if self.engine is not None:
            if self.engine is ATD.engine:
                ATD.lock.release()
            self.engine = None
        self.listening = False

    async def commit(self):
        pcm = np.frombuffer(bytes(self.utterance), dtype='<f4')
        self.utterance.clear()
        self.in_turn = False
        if len(pcm) >= SAMPLE_RATE // 4 and np.abs(pcm).max(initial=0) >= 0.003:
            await self.submit('audio', wav_bytes(pcm[:30 * SAMPLE_RATE]))

    async def packet(self, data):
        if not self.listening:
            return
        if len(data) % 4:
            raise ValueError('Expected float32 PCM')
        pcm = np.frombuffer(data, dtype='<f4')
        if not np.isfinite(pcm).all() or np.abs(pcm).max(initial=0) > 1:
            raise ValueError('Invalid PCM')
        if self.engine is None:
            self.utterance.extend(data)
            if len(self.utterance) >= MAX_AUDIO:
                await self.commit()
                self.release()
                await self.send('stop')
            return

        self.pending.extend(data)
        while self.listening and not self.ended and len(self.pending) >= ATD.samples(self.first) * 4:
            size = ATD.samples(self.first) * 4
            chunk = bytes(self.pending[:size])
            del self.pending[:size]
            self.first = False
            result = await asyncio.to_thread(self.engine.step, np.frombuffer(chunk, dtype='<f4'), self.playing)
            label = result.decoded_token.strip('<|>')
            if not label.startswith('background_'):
                await self.send('atd', label=label, milliseconds=round(result.step_ms, 1))
            self.recent.append(chunk)
            if label in ('user_turn_taken', 'user_backchannel') and not self.in_turn:
                if label == 'user_backchannel' and self.playing:
                    continue
                if self.playing:
                    await self.send('interrupt')
                self.in_turn = True
                self.utterance = bytearray(b''.join(self.recent))
            elif self.in_turn:
                self.utterance.extend(chunk)
                if label == 'user_turn_end' or len(self.utterance) >= MAX_AUDIO:
                    await self.commit()
                    self.recent.clear()

    async def command(self, text):
        command = json.loads(text)
        action = command.get('action')
        if action == 'voice':
            voice = command.get('voice')
            if isinstance(voice, str) and voice in SPEECH.voices:
                self.voice = voice
        elif action == 'preview':
            await self.submit('preview')
        elif action == 'listen':
            if self.listening:
                return
            self.save_clips = not self.public and command.get('save') is True
            engine = command.get('recognizer')
            self.recognizer = engine if engine in ('cohere', 'nano', 'whisper') else 'whistle'
            await self.listen()
            if self.listening and self.engine is not None and command.get('greet') is True:
                await self.submit('greet')
        elif action in ('clips', 'play_clip', 'delete_clip', 'clear_clips'):
            if self.public:
                return
            try:
                key = command.get('id')
                keys = CLIPS.keys()
                if action == 'play_clip' and key in keys:
                    wav = CLIPS.path(key, '.wav').read_bytes()
                    await self.send('clip_audio', id=key, wav=base64.b64encode(wav).decode('ascii'))
                    return
                if action == 'delete_clip' and key in keys:
                    CLIPS.delete(key)
                if action == 'clear_clips':
                    for key in keys:
                        CLIPS.delete(key)
                await self.send('clips', items=CLIPS.summaries())
            except OSError:
                await self.send('clip_error', text='Recording unavailable.')
        elif action == 'stop' and self.listening:
            if self.in_turn:
                self.utterance.extend(self.pending)
            await self.commit()
            self.release()
            await self.send('stop')
        elif action == 'playing':
            self.playing = command.get('value') is True
        elif action == 'text':
            text = str(command.get('text', '')).strip()[:512]
            if text:
                await self.submit('text', text)
        elif action == 'reset':
            if self.listening:
                self.release()
                await self.send('stop')
            await self.submit('reset')


async def session(socket, public=False):
    call = Conversation(socket, public)
    await call.submit('open')
    worker = asyncio.create_task(call.worker())
    try:
        async for message in socket:
            try:
                async with call.input_lock:
                    if isinstance(message, bytes):
                        await call.packet(message)
                    else:
                        await call.command(message)
            except (ValueError, RuntimeError, AttributeError) as error:
                call.release()
                print(f'Local voice input failed: {error!r}', flush=True)
                await call.send('error', text='Recording stopped. Start the mic again to retry.')
                await call.send('stop')
    except ConnectionClosed:
        pass
    finally:
        worker.cancel()
        call.release()
        await asyncio.gather(worker, return_exceptions=True)
        try:
            await asyncio.to_thread(call.call.request, 'close')
        except ReplayError:
            pass


async def main():
    prepare = asyncio.create_task(ATD.prepare())
    public = None
    if os.environ.get('SOLER_PUBLIC_HOST'):
        from public_site import start_public
        public = await start_public(session, health)
    warm = None
    if SPEECH.host:
        warm = asyncio.create_task(SPEECH.speak(next(iter(SPEECH.voices)),
            'Hi, this is Emma from the solar assessment team. Am I speaking with Sam Rivera?'))
    try:
        async with serve(session, HOST, PORT, process_request=http_request, max_size=2**21,
                         origins=[ORIGIN, f'http://localhost:{PORT}']):
            print(f'Soler realtime voice at {ORIGIN}', flush=True)
            while True:
                try:
                    CLIPS.keys()
                except OSError:
                    print('Could not remove expired recordings.', flush=True)
                await asyncio.sleep(60)
    finally:
        prepare.cancel()
        if public:
            await public.cleanup()
        if warm:
            warm.cancel()
            await asyncio.gather(warm, return_exceptions=True)
        for key in list(SPEECH.processes):
            await SPEECH.close(key)


if __name__ == '__main__':
    os.environ.setdefault('HF_HUB_OFFLINE', '1')
    asyncio.run(main())
