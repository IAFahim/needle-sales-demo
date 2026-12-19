import asyncio
import base64
from collections import deque
import io
import json
import os
import secrets
import signal
from pathlib import Path
import sys
import threading
from urllib.request import urlopen
import wave

import numpy as np
import aiohttp
from websockets.asyncio.server import serve
from websockets.datastructures import Headers
from websockets.exceptions import ConnectionClosed
from websockets.http11 import Response

from turn_detection import TurnDetection, SileroTurns
from speech import Speech
from mika_cache import OPENING, PREVIEW
from voice_models import VoiceModels
from machines import Machines
from recordings import ASSETS, CallArchive, Recordings

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE.parent))
from replay import ReplayError, Soler

CLIPS = Recordings()
MACHINES = Machines()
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
CASCADE = None
CONTROL = VoiceModels(SPEECH) if os.environ.get('SOLER_GPU_CONTROL') == '1' else None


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
    models = await asyncio.to_thread(recognizers)
    if CASCADE and await asyncio.to_thread(CASCADE.available):
        models.insert(0, 'cascade')
        if 'cohere' in models:
            models.insert(1, 'cascade-cohere')
    return {'machines': MACHINES.snapshot(), 'brain': os.getenv('SOLER_BRAIN'),
            'atd': ATD.status, 'auto': ATD.engine is not None, 'detector': ATD.kind,
            'gpu': await CONTROL.status() if CONTROL else None,
            'atd_download': ATD.progress, 'voices': SPEECH.voices,
            'soler': await asyncio.to_thread(api_ready), 'models': models}


async def starter(name):
    if CASCADE and CASCADE.cache:
        return await asyncio.to_thread(CASCADE.cache.starter, name)
    return None


async def http_request(connection, request):
    if request.path == '/session':
        return None
    if request.path == '/health':
        body = json.dumps(await health()).encode()
        kind = 'application/json'
    elif request.path in ('/takes/hello', '/takes/intro'):
        body = await starter(request.path.split('/')[-1])
        if not body:
            return connection.respond(404, 'Not found')
        kind = 'application/octet-stream'
    elif request.path in ('/nunito.woff2', '/studio.css', '/character.js'):
        body = (HERE / request.path[1:]).read_bytes()
        kind = {'/nunito.woff2': 'font/woff2', '/studio.css': 'text/css', '/character.js': 'text/javascript'}[request.path]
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
                path = '/api/reset'
                if isinstance(value, bool):
                    path += '?statesmith=' + str(value).lower()
                self.state = self.client.request('POST', path)
            elif action in ('text', 'cascade', 'cascade-cohere'):
                self.state = self.client.request('POST', '/api/chat', {'revision': self.state['revision'],
                    'text': value, 'cascade': action != 'text', 'cohere': action == 'cascade-cohere'})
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
        self.bridge = None
        self.preview = {}
        self.call = SolarCall()
        self.call_id = secrets.token_hex(8)
        self.save_clips = False
        self.archive = None
        self.archive_error = False
        self.guided = True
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

    def archive_call(self, method, *args, **fields):
        if not self.archive:
            return
        try:
            getattr(self.archive, method)(*args, **fields)
        except (OSError, wave.Error):
            self.archive_error = True
            self.close_archive()

    def close_archive(self):
        if self.archive:
            archive, self.archive = self.archive, None
            try:
                archive.close()
            except OSError:
                self.archive_error = True

    def configure_archive(self, command):
        requested = command.get('archive') == 'full-call'
        if not requested or command.get('action') == 'listen':
            self.archive_call('event', 'capture_stopped')
            self.close_archive()
        if not requested or self.archive:
            return
        try:
            self.archive = CallArchive(self.call_id)
            free = command.get('chat') is True
            self.archive.event('start', mode='free' if free else 'guided' if self.guided else 'direct',
                               voice=self.voice, recognizer=self.recognizer,
                               opening=None if free else self.opening, model=os.getenv('SOLER_LLM_MODEL'))
        except OSError:
            self.archive_error = True
            self.close_archive()

    async def send(self, kind, **fields):
        if kind in ('turn', 'dialogue', 'status', 'speech', 'interrupt', 'error', 'stop',
                    'atd', 'listening', 'clip_error'):
            self.archive_call('event', kind, **fields)
        if self.archive_error:
            self.archive_error = False
            await self.socket.send(json.dumps({'kind': 'archive_error', 'text': 'Could not save the full call. Check storage on the host PC.'}))
        await self.socket.send(json.dumps({'kind': kind, **fields}))

    async def save_turn(self, wav, turn, call_id):
        if not wav:
            await self.send('clip_error', text='No matching audio for this turn. Recording skipped.')
            return
        try:
            await asyncio.to_thread(CLIPS.save, wav, turn, call_id)
            await self.send('saved')
            if not self.public:
                await self.send('clips', items=await asyncio.to_thread(CLIPS.summaries))
        except OSError:
            await self.send('clip_error', text='Could not save this recording. Check local storage.')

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
                        if action == 'preview' and CONTROL and key in CONTROL.managed:
                            await self.send('status', text='Preparing ' + SPEECH.voices[key])
                            line = value or PREVIEW
                            previous, wav = self.preview.get(key, (None, None))
                            cached = line == previous
                            if not cached:
                                async with SPEECH.locks[key]:
                                    if key == 'ming':
                                        wav = await SPEECH.local_ming(line)
                                    else:
                                        wav = await SPEECH.local_voice(key, line)
                                self.preview[key] = (line, wav)
                            await self.send('speech', voice=SPEECH.voices[key], cached=cached, fallback=False)
                            await self.socket.send(wav)
                        else:
                            await self.speak(key, self.opening, log=action == 'greet')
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
                    self.guided = state.get('stateSmith', True)
                    self.opening = OPENING if CASCADE else state['opening']
                    await self.send('opening', text=self.opening, state=state['state'],
                                    statesmith=state.get('stateSmith', True))
                    text = self.opening if action == 'reset' and not CASCADE else None
                else:
                    turn = state['turns'][-1]
                    if action == 'audio' and save:
                        await self.save_turn(value, turn, self.call_id)
                    await self.send('turn', turn=turn, ended=self.ended)
                    text = turn['reply']
                if self.bridge and text:
                    self.bridge.session.say(text)
                    continue
                if self.ended:
                    async with self.input_lock:
                        if self.listening:
                            self.release()
                            await self.send('stop')
                if text:
                    await self.speak(key, text)
                await self.send('status', text='Call ended' if self.ended else 'Listening' if self.listening else 'Ready')
            except (OSError, ReplayError, RuntimeError, ValueError, aiohttp.ClientError, wave.Error) as error:
                print(f'Local voice turn failed: {error!r}', flush=True)
                await self.send('error', text='The call could not complete that turn. Try again or start a new call.')

    async def speak(self, key, text, *, log=True):
        await self.send('status', text='Preparing ' + SPEECH.voices[key])
        prepared = (await asyncio.to_thread(CASCADE.cache.wav, text)
                    if key == 'mika' and CASCADE and CASCADE.cache else None)
        audio, actual, cached = (prepared, key, True) if prepared else await SPEECH.speak(key, text)
        await self.send('speech', voice=SPEECH.voices[actual], cached=cached, fallback=actual != key)
        if log:
            self.archive_call('reply', audio)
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
        if CONTROL:
            CONTROL.calls.discard(self)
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
        if self.archive:
            self.archive_call('pcm', 'caller', (pcm * 32767).astype('<i2').tobytes(), SAMPLE_RATE)
        if self.bridge:
            if len(pcm) > SAMPLE_RATE:
                raise ValueError('Expected short frames')
            await self.bridge.feed(pcm)
            return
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

    async def close_bridge(self):
        if self.bridge:
            bridge, self.bridge = self.bridge, None
            self.release()
            await bridge.close()

    async def command(self, text):
        command = json.loads(text)
        action = command.get('action')
        if CONTROL and action in ('load', 'unload'):
            notice = await CONTROL.change(action, self.voice)
            await self.send('model', text=notice)
            return
        if CONTROL and action in ('listen', 'preview', 'text') and self.voice in CONTROL.managed:
            if CONTROL.switching or (not self.listening and self.voice not in (await CONTROL.status())['loaded']):
                await self.send('error', text='Load the selected voice before starting.')
                if action == 'listen':
                    await self.send('stop')
                return
        if action == 'voice' and not self.listening:
            voice = command.get('voice')
            if isinstance(voice, str) and voice in SPEECH.voices:
                self.voice = voice
        elif action == 'preview' and not self.bridge:
            await self.submit('preview', str(command.get('line', '')).strip()[:300])
        elif action == 'listen':
            if self.listening or (self.ended and command.get('chat') is not True):
                return
            if CONTROL:
                CONTROL.calls.add(self)
            if command.get('chat') is True and command.get('recognizer') == 'cascade':
                self.ended = False
            self.save_clips = (command.get('save') is True and command.get('chat') is not True
                               and (not self.public or command.get('review') == 'voice-and-transcript'))
            engine = command.get('recognizer')
            if engine == 'cascade-cohere' and command.get('chat') is True:
                engine = 'cascade'
            if engine in ('cascade', 'cascade-cohere'):
                if not CASCADE or not await asyncio.to_thread(CASCADE.available):
                    raise RuntimeError('Open Cascade unavailable')
                from cascade import Bridge
                self.recognizer = engine
                if command.get('chat') is True:
                    self.call_id = secrets.token_hex(8)
                self.configure_archive(command)
                prompt = str(command.get('prompt', ''))[:8000] if command.get('chat') is True else None
                self.bridge = Bridge(CASCADE, self, prompt, whole_takes=command.get('wholeTakes') is True,
                                     preloaded=command.get('preloaded'))
                await self.send('status', text='Connecting to Open Cascade')
                try:
                    await asyncio.wait_for(self.bridge.open(command.get('greet') is True), 16)
                    self.listening = True
                except Exception as error:
                    await self.close_bridge()
                    raise RuntimeError('Open Cascade failed to connect: ' + type(error).__name__) from error
                return
            self.recognizer = engine if engine in ('cohere', 'nano', 'whisper') else 'whistle'
            self.configure_archive(command)
            await self.listen()
            if not self.listening and CONTROL:
                CONTROL.calls.discard(self)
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
            if self.bridge:
                await self.close_bridge()
                await self.send('stop')
                return
            if self.in_turn:
                self.utterance.extend(self.pending)
            await self.commit()
            self.release()
            await self.send('stop')
        elif action == 'playout' and self.listening:
            # Only aggregate timing, never accept client log records or text.
            ms = command.get('milliseconds')
            if command.get('event') in ('take', 'underrun') and type(ms) is int and 0 <= ms <= 60000:
                self.archive_call('event', 'playout', event=command['event'], milliseconds=ms)
        elif action == 'greeting_playback':
            self.archive_call('event', 'greeting_playback')
        elif action == 'repeat_opening' and self.listening and not self.ended:
            if self.call.state and not self.call.state.get('turns'):
                self.archive_call('event', 'repeat_opening')
                if self.bridge and not self.bridge.free:
                    self.bridge.session.say(self.opening, allow_interruptions=False)
                elif not self.bridge:
                    await self.submit('greet')
        elif action == 'playing':
            self.playing = command.get('value') is True
        elif action == 'text':
            text = str(command.get('text', '')).strip()[:512]
            if text:
                if not self.listening:
                    self.configure_archive(command)
                self.archive_call('event', 'typed', text=text)
                if self.bridge and self.bridge.free:
                    self.bridge.session.generate_reply(user_input=text)
                else:
                    await self.submit('text', text)
        elif action == 'reset':
            if self.bridge:
                await self.close_bridge()
                await self.send('stop')
            if self.listening:
                self.release()
                await self.send('stop')
            self.archive_call('event', 'reset')
            self.close_archive()
            await self.submit('reset', command.get('statesmith'))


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
                await call.close_bridge()
                call.release()
                print(f'Local voice input failed: {error!r}', flush=True)
                await call.send('error', text='Recording stopped. Start the mic again to retry.')
                await call.send('stop')
    except ConnectionClosed:
        pass
    finally:
        worker.cancel()
        await call.close_bridge()
        call.release()
        await asyncio.gather(worker, return_exceptions=True)
        call.archive_call('event', 'disconnect')
        call.close_archive()
        try:
            await asyncio.to_thread(call.call.request, 'close')
        except ReplayError:
            pass


async def warm_answers():
    """Populate Qwen's short-answer cache through an isolated synthetic call."""
    call = SolarCall()
    try:
        for replies in (
            ('Yes.', 'I own the home.', 'Yes.', 'Yes.', 'They are owned.', 'Yes.', 'Yes.'),
            ('Yes.', 'Yes.', 'Yes.', 'No.', 'Yes.'),
            ('Yes.', 'Yes.', 'Yes.', 'Yes.', 'They are leased.'),
        ):
            await asyncio.to_thread(call.request, 'reset', True)
            for text in replies:
                if CONTROL and CONTROL.calls:
                    return
                state = await asyncio.to_thread(call.request, 'cascade', text)
                if state['ended'] or state['turns'][-1]['voice']['label'] == 'unavailable':
                    return
                await asyncio.sleep(.1)
    except (ReplayError, OSError):
        pass  # The regular on-demand path can populate it later.
    finally:
        try:
            await asyncio.to_thread(call.request, 'close')
        except (ReplayError, OSError):
            pass


async def main():
    global CASCADE
    asyncio.get_running_loop().add_signal_handler(signal.SIGTERM, asyncio.current_task().cancel)
    if os.environ.get('SOLER_CASCADE_ROOT'):
        try:
            from cascade import Cascade
            CASCADE = Cascade(SPEECH)
            await CASCADE.start()
        except Exception as error:
            print(f'Open Cascade unavailable ({type(error).__name__})', flush=True)
            if CASCADE:
                await CASCADE.close()
                CASCADE = None
    prepare = asyncio.create_task(ATD.prepare())
    public = None
    if os.environ.get('SOLER_PUBLIC_HOST'):
        from public_site import start_public
        public = await start_public(session, health, starter)
    prime = None
    if CASCADE and os.getenv('SOLER_BRAIN') == 'qwen' and os.getenv('SOLER_WARM_ANSWERS', '1') == '1':
        prime = asyncio.create_task(warm_answers())
    warm = None
    if SPEECH.host and 'mika' not in SPEECH.voices:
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
        if prime:
            prime.cancel()
            await asyncio.gather(prime, return_exceptions=True)
        if CASCADE:
            await CASCADE.close()
        if public:
            await public.cleanup()
        if warm:
            warm.cancel()
            await asyncio.gather(warm, return_exceptions=True)
        for key in list(SPEECH.processes):
            await SPEECH.close(key)


if __name__ == '__main__':
    os.environ.setdefault('HF_HUB_OFFLINE', '1')
    try:
        asyncio.run(main())
    except asyncio.CancelledError:
        pass
