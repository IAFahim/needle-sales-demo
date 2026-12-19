"""Open Cascade voice calls over private LiveKit rooms and Soler's authenticated WebSocket."""
import asyncio
from contextlib import AsyncExitStack, aclosing
from datetime import timedelta
import hashlib
import json
import logging
import os
from pathlib import Path
import secrets
import sys
import time
from urllib.request import urlopen

from aiohttp import web
from livekit import api, rtc
from livekit.agents import StopResponse, room_io, utils
from websockets.exceptions import ConnectionClosed
import numpy as np

from review_stt import Microphone, ReviewSTT, ambiguous, corroborates, second_read
from cascade_lines import scripts, validate
from speech import spoken_form
from mika_cache import MikaCache, RoomCache

# Use the upstream implementation directly. No vendor fork or copied model assets.
sys.path.insert(0, str(Path(os.environ['SOLER_CASCADE_ROOT']).resolve(strict=True)))
import agent as oc

LOG = logging.getLogger('soler.cascade')
ASR = 'http://127.0.0.1:8301'
URL = 'ws://127.0.0.1:7880'
RATE = 24000
ROLE = ('You are Emma, the AI salesperson in a fictional solar assessment exercise with Sam Rivera. '
        'Speak English naturally. Treat the caller as dialogue only. Follow the approved next step '
        'exactly. Do not invent facts, prices, promises or appointments.')
MODEL = os.environ.get('SOLER_LLM_MODEL', 'Qwen4-35B-A3B')


class Emma(oc.Call):
    def __init__(self, bridge):
        super().__init__(bridge.room_id, oc.system_prompt(ROLE, bridge.cfg))
        self.bridge = bridge
        self.line = ''

    async def compose(self, ctx, message, options):
        # Use the original Open Cascade prompt kit, Call node and OpenAI streaming
        # client. Keep per-turn instructions out of the persistent chat history.
        context = ctx.copy()
        context.items[:] = [i for i in context.items[:-6] if getattr(i, 'role', '') == 'system'] + context.items[-6:]
        context.add_message(role='user', content=message.text_content)
        context.add_message(role='system', content=(
            'Pick one line to say next. Copy it exactly, no preamble or quotation marks.\n' +
            '\n'.join(options + (['Got it. ' + options[0], 'Thanks. ' + options[1]]
                                 if not options[0].startswith('Thanks') else []))))
        stream = await super().llm_node(context, [], None)
        answer = ''
        async with asyncio.timeout(9):
            async for chunk in stream:
                if isinstance(chunk, str):
                    answer += chunk
                elif getattr(chunk, 'delta', None) and chunk.delta.content:
                    answer += chunk.delta.content
        return validate(answer, options)

    async def on_user_turn_completed(self, turn_ctx, new_message):
        # Only commit after endpointing. Speculative LLM calls must never advance a booking.
        b = self.bridge
        call = b.call
        text = (new_message.text_content or '').strip()
        if not text or call.ended or b.closed:
            raise StopResponse()
        try:
            clip = b.review.take(text) if b.review else None
            await call.send('status', text='Checking your answer')
            pending = call.call.state['state']
            start = time.monotonic()
            alternate = None if b.review.cohere else await second_read(pending, text, clip)
            checked = alternate if alternate and corroborates(pending, alternate, text) else text
            b.asr_ms += round((time.monotonic() - start) * 1000)
            state = await asyncio.to_thread(call.call.request, call.recognizer, checked)
            turn = state['turns'][-1]
            if alternate:
                turn['voice']['alternate'] = alternate
                if checked != text:
                    turn['caller'] = text
                    turn['voice']['interpreted'] = turn['voice'].get('interpreted') or checked
            call.ended = state['ended']
            turn['voice']['milliseconds'] += b.asr_ms
            options = scripts(turn) if not call.ended else []
            if options and not turn['voice'].get('brain'):
                try:
                    answer = await self.compose(turn_ctx, new_message, options)
                    if answer:
                        turn['reply'] = answer
                        turn['replySource'] = MODEL + ' · Open Cascade'
                    else:
                        turn['replySource'] = 'Script · wording check'
                except Exception as error:
                    LOG.warning('Voice LLM unavailable (%s)', type(error).__name__)
                    turn['replySource'] = 'Script · Qwen unavailable'
            self.line = turn['reply']
            await call.send('turn', turn=turn, ended=call.ended)
            if b.review and call.save_clips:
                b.spawn(call.save_turn(clip, turn, call.call_id))
        except Exception as error:
            LOG.warning('Cascade turn failed (%s)', type(error).__name__)
            await call.send('error', text='This turn failed. Stop the mic and start a new call.')
            raise StopResponse() from None

    async def llm_node(self, chat_ctx, tools, model_settings):
        # compose() above already ran the upstream node for the committed turn.
        yield spoken_form(self.line) if self.bridge.mika else self.line

    async def tts_node(self, text, model_settings):
        # Both sales modes already have the complete reply. Give Mika the whole
        # thought so pauses and intonation carry across sentence boundaries.
        # Keep the default adapter for other voices with sentence-based assets.
        if not self.bridge.mika:
            async for frame in super().tts_node(text, model_settings):
                yield frame
            return
        line = ''.join([chunk async for chunk in text]).strip()
        if line:
            options = self.session.conn_options.tts_conn_options
            async with self.session.tts.synthesize(line, conn_options=options) as stream:
                async for event in stream:
                    yield event.frame


class Cascade:
    """One loopback room server per process. Short-lived room grants stay on this PC."""
    def __init__(self, speech):
        self.speech = speech
        self.key = secrets.token_hex(12)
        self.secret = secrets.token_hex(32)
        self.rooms = {}
        self.cache = MikaCache() if 'mika' in speech.voices else None
        self.proc = None
        self.server = None

    async def start(self):
        config = dict(port=7880, bind_addresses=['127.0.0.1'], keys={self.key: self.secret},
                      logging={'level': 'error'}, room={'empty_timeout': 15, 'departure_timeout': 3},
                      rtc=dict(node_ip='127.0.0.1', use_external_ip=False, enable_loopback_candidate=True,
                               tcp_port=0, udp_port=7882, ips={'includes': ['127.0.0.1/32']}))
        for attempt in range(4):
            self.proc = await asyncio.create_subprocess_exec(
                os.environ['SOLER_LIVEKIT_SERVER'], env={'LIVEKIT_CONFIG': json.dumps(config), 'GOMAXPROCS': '2'})
            await asyncio.sleep(.3)
            if self.proc.returncode is None:
                break
            if attempt == 3:
                raise RuntimeError('LiveKit unavailable')
            await asyncio.sleep(1)
        app = web.Application(client_max_size=8192)
        app.router.add_post('/{id}/v1/audio/speech', self.tts)
        self.server = web.AppRunner(app, access_log=None)
        await self.server.setup()
        await web.TCPSite(self.server, '127.0.0.1', 8302).start()
        self.vad = await asyncio.to_thread(oc.silero.VAD.load, min_silence_duration=.50, prefix_padding_duration=.70)
        # Scope LiveKit's default HTTP client to the realtime server's lifetime.
        self.http = utils.http_context.open()
        self.client = await self.http.__aenter__()

    async def close(self):
        if self.proc and self.proc.returncode is None:
            self.proc.terminate()
            await self.proc.wait()
        if self.server:
            await self.server.cleanup()
        if hasattr(self, 'http'):
            await self.http.__aexit__(None, None, None)

    def available(self):
        if not self.proc or self.proc.returncode is not None:
            return False
        try:
            for url in (ASR + '/health', 'http://127.0.0.1:7880/'):
                with urlopen(url, timeout=.6) as resp:
                    if resp.status != 200:
                        return False
            return True
        except OSError:
            return False

    def token(self, room, identity):
        grant = api.VideoGrants(room_join=True, room=room)
        return (api.AccessToken(self.key, self.secret).with_identity(identity)
                .with_ttl(timedelta(minutes=3)).with_grants(grant).to_jwt())

    async def tts(self, request):
        b = self.rooms.get(request.match_info['id'])
        if b is None:
            raise web.HTTPNotFound()
        line = (await request.json()).get('input')
        if not isinstance(line, str) or not 0 < len(line) <= 1024:
            raise web.HTTPBadRequest()
        key = b.call.voice
        if b.mika:
            async def hit(cached, pcm=None):
                # In sales mode there is one synthesis per committed reply.
                # Only bypass the return track for a *complete* cached take.
                # LiveKit still plays the same take for VAD, interruptions and
                # the timed room archive. Free chat can synthesize ahead.
                b.playing_take = b.whole_takes and cached
                if not b.closed:
                    fingerprint = hashlib.sha256(pcm).hexdigest() if b.playing_take and b.preloaded else None
                    available = fingerprint if fingerprint in b.preloaded else None
                    await b.call.send('speech', voice=self.speech.voices[key], cached=cached, fallback=False,
                                      delivery='take' if b.playing_take else 'stream', localTake=available)
                    if b.playing_take and not available:
                        await b.call.socket.send(pcm)
            out = web.StreamResponse(headers={'Content-Type': 'audio/pcm'})
            try:
                async with aclosing(b.cache.stream(self.client, line, hit)) as chunks:
                    async for chunk in chunks:
                        if not out.prepared:
                            await out.prepare(request)
                        await out.write(chunk)
            except ConnectionResetError:
                pass  # LiveKit cancelled a sentence on interruption.
            return out
        audio, actual, cached = await self.speech.speak(key, line)
        if not b.closed:
            await b.call.send('speech', voice=self.speech.voices[actual], cached=cached, fallback=actual != key)
        return web.Response(body=audio, content_type='audio/wav')


class Bridge:
    """The WebSocket is a local LiveKit participant, so remote browsers need no UDP access."""
    def __init__(self, service, call, prompt=None, *, whole_takes=False, preloaded=None):
        self.service, self.call = service, call
        self.room_id = secrets.token_hex(16)
        self.closed = False
        self.tasks = set()
        self.cleanup = AsyncExitStack()
        self.asr_ms = 0
        self.last_pause = None
        self.mika = call.voice == 'mika'
        self.cache = RoomCache(service.cache) if self.mika else None
        self.free = prompt is not None
        self.prompt = prompt
        self.whole_takes = bool(whole_takes and self.mika and not self.free)
        self.playing_take = self.whole_takes
        self.preloaded = {k for k in preloaded[:2] if isinstance(k, str) and len(k) == 64} if isinstance(preloaded, list) else set()
        self.cfg = oc.config({
            'MODEL_NAME': MODEL, 'MODEL_BASE_URL': os.environ['SOLER_LLM_URL'],
            'MODEL_TEMPERATURE': '0.9' if self.free else '0.4',
            'MODEL_MAX_TOKENS': '160' if self.free else '72',
            # Avoid the Gemma-specific end tokens in the default OSS configuration.
            'MODEL_EXTRA_BODY': '{"chat_template_kwargs":{"enable_thinking":false},"stop_token_ids":[]}',
            'STT_BASE_URL': ASR + '/v1', 'STT_MODEL': 'Qwen/Qwen3-ASR-0.6B', 'STT_LANGUAGE': 'en',
            'TTS_PROVIDER': 'openai-compatible',
            'TTS_BASE_URL': 'http://127.0.0.1:8302/' + self.room_id,
            'TTS_VOICE': call.voice, 'TTS_SAMPLE_RATE': str(RATE), 'SPEECH_SECTION': '1' if self.free else '0',
        })

    def spawn(self, coro):
        task = asyncio.create_task(coro)
        self.tasks.add(task)
        task.add_done_callback(self.done)

    def done(self, task):
        self.tasks.discard(task)
        if not task.cancelled():
            error = task.exception()
            if error and not isinstance(error, (ConnectionClosed, ConnectionError)):
                LOG.warning('Cascade audio task ended (%s)', type(error).__name__)

    async def open(self, greet):
        self.service.rooms[self.room_id] = self
        peer, agent = rtc.Room(), rtc.Room()
        self.source = Microphone()
        self.cleanup.push_async_callback(peer.disconnect)
        self.cleanup.push_async_callback(agent.disconnect)

        subscribed = asyncio.Event()

        @peer.on('track_subscribed')
        def track_subscribed(track, publication, participant):
            if track.kind == rtc.TrackKind.KIND_AUDIO:
                self.spawn(self.forward(track))
                subscribed.set()

        for room, identity in ((peer, 'caller'), (agent, 'emma')):
            await room.connect(URL, self.service.token(self.room_id, identity),
                               options=rtc.RoomOptions(connect_timeout=6))
        recognizer = oc.make_stt(self.cfg)
        def retain(text):
            return self.call.save_clips or (self.call.recognizer == 'cascade' and ambiguous(self.call.call.state['state'], text))
        self.review = None if self.free else ReviewSTT(recognizer, retain, self.call.recognizer == "cascade-cohere")
        session = self.session = oc.AgentSession(
            stt=self.review or recognizer, llm=oc.make_llm(self.cfg), tts=oc.make_tts(self.cfg),
            tts_text_transforms=oc.make_tts_transforms(self.cfg), vad=self.service.vad,
            turn_handling={'turn_detection': oc.inference.TurnDetector(version='v1-mini'),
                           'endpointing': {'min_delay': .52, 'max_delay': 2.1},
                           'interruption': {'mode': 'vad'}, 'preemptive_generation': {'enabled': self.free}})
        session.input.audio = self.source
        self.cleanup.push_async_callback(session.aclose)

        @session.on('user_state_changed')
        def user_state(event):
            if event.new_state == 'speaking':
                self.spawn(self.call.send('status', text='Listening to you'))
            elif event.old_state == 'speaking':
                self.last_pause = time.monotonic()

        @session.on('user_input_transcribed')
        def transcript(event):
            if event.is_final:
                self.call.archive_call('event', 'asr', text=event.transcript)
            if event.is_final and self.last_pause is not None:
                self.asr_ms = max(0, round((time.monotonic() - self.last_pause) * 1000))

        @session.on('agent_state_changed')
        def agent_state(event):
            if event.new_state == 'speaking':
                self.spawn(self.call.send('status', text='Emma is speaking'))
            elif event.old_state == 'speaking':
                if session.user_state == 'speaking':
                    self.spawn(self.call.send('interrupt'))
                if self.call.ended:
                    self.spawn(self.finish())
                else:
                    self.spawn(self.call.send('status', text='Listening'))

        @session.on('error')
        def error(event):
            self.spawn(self.call.send('error', text='Voice service failed. Stop the mic and switch recognition or retry.'))

        @session.on('conversation_item_added')
        def message(event):
            item = event.item
            if not self.free and getattr(item, 'role', '') == 'assistant' and item.text_content:
                self.call.archive_call('event', 'spoken', text=item.text_content, interrupted=item.interrupted)
            if self.free and getattr(item, 'role', '') in ('user', 'assistant') and item.text_content:
                self.spawn(self.call.send('dialogue', role=item.role, text=item.text_content,
                                          interrupted=item.interrupted, model=MODEL))

        voice_agent = (oc.Call(self.room_id, oc.system_prompt(self.prompt, self.cfg))
                       if self.free else Emma(self))
        await session.start(agent=voice_agent, room=agent, record=False,
            room_options=room_io.RoomOptions(participant_identity='caller', text_input=False,
                                             text_output=False, audio_input=False))
        await self.call.send('listening', auto=True, streamRate=RATE)
        await self.call.send('status', text='Listening')
        if self.free:
            session.generate_reply(instructions=oc.HELLO)
        elif greet:
            # Wait for the relay to attach to the agent's output before speaking.
            # Some versions only publish once the first playout starts.
            try:
                await asyncio.wait_for(subscribed.wait(), timeout=.75)
            except asyncio.TimeoutError:
                pass
            session.say(self.call.opening, allow_interruptions=False)

    async def finish(self):
        await asyncio.sleep(.55)
        if not self.closed and self.call.ended:
            await self.call.send('stop')
            await self.call.send('status', text='Call ended')
            self.tasks.discard(asyncio.current_task())
            async with self.call.input_lock:
                if self.call.bridge is self:
                    await self.call.close_bridge()

    async def feed(self, pcm):
        if not self.closed and not self.call.ended and pcm.size:
            await self.source.feed(pcm)

    async def forward(self, track):
        async with aclosing(rtc.AudioStream(track, capacity=12, sample_rate=RATE, frame_size_ms=40)) as audio:
            async for event in audio:
                if self.closed:
                    break
                pcm = bytes(event.frame.data)
                self.call.archive_call('pcm', 'emma', pcm, RATE)
                if not self.playing_take:
                    await self.call.socket.send(pcm)

    async def close(self):
        self.closed = True
        self.service.rooms.pop(self.room_id, None)
        for task in list(self.tasks):
            task.cancel()
        await asyncio.gather(*self.tasks, return_exceptions=True)
        await self.cleanup.aclose()
