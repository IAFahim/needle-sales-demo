"""Pair short-lived ASR segments with committed turns. Persist only opted-in clips."""
import asyncio
import io
import os
import re
import wave
from collections import deque

import aiohttp
import numpy as np
from livekit import rtc
from livekit.agents import io as voice_io
from livekit.agents import stt

# A second hearing can recover a missed opt-out. A negative answer by
# itself never ends the call. Require an explicit request in the audio.
NEGATIVE = re.compile(r"\b(?:no|not|never|stop|remove)\b|n['’]t\b", re.IGNORECASE)
OPT_OUT = re.compile(r"\b(?:not interested|no thanks|no thank you|stop calling|do not call|don['’]t call|remove my (?:name|number)|take (?:me|my name|my number) off)\b", re.IGNORECASE)


NO_INSTALL = re.compile(r"\b(?:do not|don['’]t) want to (?:install|get|buy) (?:solar(?: panels)?|panels|any ?more)\b", re.IGNORECASE)


# Start/stop can be confused on the phone. A request only triggers
# a second listen. Only an explicit opt-out can replace the first read.
REQUEST = re.compile(r"\b(?:need to|please|can you|could you|would you|have to|should|must) (?:start|stop|quit)\b", re.IGNORECASE)


def verify_negative(text):
    return (2 <= len(text.split()) <= 10 and not OPT_OUT.search(text)
            and not re.search(r"[\d@]", text) and bool(NEGATIVE.search(text) or REQUEST.search(text)))


# The utility name can come back as fragments or an unrelated proper name.
# Check a short positive answer on the original audio before guessing a name.
WITH_PROVIDER = re.compile(
    r"^(?:(?:yes|yeah|yep|uh|um)[, ]+)*(?:(?:i['’]m|i am|we['’]re|we are) (?:still )?with|"
    r"(?:i|we) (?:still )?(?:use|have)) p(?:[a-z]{1,9}| [a-z]{2,8}|(?:[. ]*[a-z&]){1,4})[.! ]*$", re.IGNORECASE)
WITH_PGE = re.compile(
    r"^(?:(?:yes|yeah|yep|uh|um)[, ]+)*(?:(?:i['’]m|i am|we['’]re|we are) (?:still )?with|"
    r"(?:i|we) (?:still )?(?:use|have)) p[. ]*g[. ]*(?:&|and|n)?[. ]*e[.! ]*$", re.IGNORECASE)


RECHECK = {
    # Short function-word fragments sometimes replace "it's me". Only an
    # explicit self-identification on the same audio can resolve them.
    'Opening.CONFIRMINGNAME': (
        r"(?:(?:uh|um|yeah|yes)[, ]+)?(?:similar|(?:it['’]s|its|it|that|this|is|in|at|me)(?:[, ]+(?:it|is|me|he|she)){0,2})",
        r"(?:(?:yes|yeah|yep)[, ]+)?(?:(?:it['’]s|it is|that['’]s|this is) me|this is (?:he|she)|speaking|(?:it['’]s|this is|i['’]m) sam(?: rivera)?|sam(?: rivera)? speaking)"),
    'Opening.ASKINGUTILITY': (
        r'(?:dna|p[gd](?:n| and )a)',
        r'(?:(?:p[gd]\s*(?:&|n|and)\s*[ae]|dna)[,. ]+)?(?:yes|yeah|correct)'),
    'Opening.ASKINGHOMEOWNER': (
        r"(?:i'm|i am) on (?:the|my) phone",
        r'(?:yes[, ]+)?(?:i|we) own (?:my|our|the) (?:house|home)'),
    'Qualify.ASKINGOWNERSHIP': (
        r"(?:they are|they're|the panels are) on",
        r"(?:they are|they're|the panels are) owned"),
}


def ambiguous(state, text):
    if (state == 'Opening.ASKINGUTILITY' and not OPT_OUT.search(text)
            and WITH_PROVIDER.fullmatch(text) and not WITH_PGE.fullmatch(text)):
        return True
    return verify_negative(text) or (state in RECHECK and bool(re.fullmatch(RECHECK[state][0], text.lower().rstrip('!,. '))))


def corroborates(state, text, original=''):
    if verify_negative(original):
        return bool(OPT_OUT.search(text) or
                    (re.search(r"\b(?:do not|don['’]t) want\b", original, re.IGNORECASE) and NO_INSTALL.search(text)))
    if state == 'Opening.ASKINGUTILITY' and not OPT_OUT.search(original) and WITH_PROVIDER.fullmatch(original):
        return bool(WITH_PGE.fullmatch(text))
    if state == 'Opening.CONFIRMINGNAME' and not ambiguous(state, original):
        return False
    return state in RECHECK and bool(re.fullmatch(RECHECK[state][1], text.lower().rstrip('!,. ')))


async def second_read(state, text, wav):
    """Retry through a warm Cohere process only. A miss falls back to clarification."""
    if not wav or not ambiguous(state, text):
        return None
    with wave.open(io.BytesIO(wav)) as audio:
        if audio.getnframes() > 16000 * 6:
            return None
        return await cohere_audio(audio.readframes(audio.getnframes()), warm_only=True)


async def cohere_audio(samples, *, warm_only):
    url = os.environ.get('SOLER_ASR_URL', '').rstrip('/')
    if not samples or not re.fullmatch(r'http://127\.0\.0\.1:\d{1,5}', url):
        return None
    try:
        async with asyncio.timeout(1.5 if warm_only else 20), aiohttp.ClientSession() as client:
            if warm_only:
                async with client.get(url + '/health', allow_redirects=False) as response:
                    if (await response.json()).get('active') != 'cohere':
                        return None
            pcm = np.frombuffer(samples, dtype='<i2').astype('<f4') / 32768
            async with client.post(url + '/asr/cohere', data=pcm.tobytes(), allow_redirects=False) as response:
                result = await response.json()
                if result.get('model') == 'cohere' and isinstance(result.get('text'), str):
                    return result['text'].strip()[:512]
    except (TimeoutError, aiohttp.ClientError, ValueError, wave.Error, OSError):
        pass
    return None


def pcm16(buffer):
    frame = rtc.combine_audio_frames(buffer)
    if frame.num_channels != 1 or frame.duration > 30:
        return None
    if frame.sample_rate == 16000:
        return bytes(frame.data)
    convert = rtc.AudioResampler(input_rate=frame.sample_rate, output_rate=16000)
    return b''.join(bytes(x.data) for x in convert.push(frame) + convert.flush())


class Microphone(voice_io.AudioInput):
    """Feed the browser's 16 kHz PCM directly to LiveKit's turn detector and STT.

    The socket is already paced by the mic. A second trip through Opus can
    change short words. Keep at most 320 ms queued and bound a stalled write.
    """
    def __init__(self):
        super().__init__(label='Soler microphone')
        self.frames = asyncio.Queue(maxsize=16)
        self.peak = 0.0

    async def feed(self, samples):
        async with asyncio.timeout(2):
            for i in range(0, len(samples), 320):
                # Give soft consonants a chance to trigger VAD. Limit the gain
                # before conversion, with immediate attack and slow release.
                # The caller archive upstream retains the untouched signal.
                block = samples[i:i + 320]
                self.peak = max(self.peak * .98, float(np.max(np.abs(block))))
                gain = max(1., min(4., .25 / max(.001, self.peak)))
                part = (block * gain * 32767).astype('<i2')
                await self.frames.put(rtc.AudioFrame(part.tobytes(), 16000, 1, len(part)))

    async def __anext__(self):
        return await self.frames.get()


def fresh_pcm(tail, current):
    """Remove a sample-exact shared VAD prefix, never a similar spoken word."""
    if not tail or not current:
        return current
    # Two pauses can begin with the same 100 ms of silence. Anchor the
    # search on changing samples, then try candidates longest overlap first.
    limit = min(len(tail), len(current))
    if limit < 3200:
        return current
    samples = np.frombuffer(current[:limit], '<i2').astype(np.int32)
    changes = np.flatnonzero(np.abs(samples - samples[0]) >= 50)
    if not changes.size:
        return current
    offset = max(0, int(changes[0]) * 2 + 2 - 3200)
    anchor = current[offset:offset + 3200]
    pos = tail.find(anchor, offset)
    while pos >= 0:
        start = pos - offset
        overlap = len(tail) - start
        if start % 2 == 0 and tail[start:] == current[:overlap]:
            # Keep at least 100 ms of fresh audio. Never trim quiet padding
            # alone, even when it is byte-identical across segments.
            if overlap + 3200 > len(current) or np.ptp(samples[:overlap // 2]) < 100:
                return current
            return current[overlap:]
        pos = tail.find(anchor, pos + 1)
    return current


class ReviewSTT(stt.STT):
    """The local OpenAI-compatible recognizer consumes one VAD segment per request."""
    def __init__(self, inner, retain, cohere=False):
        super().__init__(capabilities=inner.capabilities)
        self.inner = inner
        self.cohere = cohere
        self.retain = retain
        self.segments = deque(maxlen=6)
        self.tail = b''

    @property
    def model(self):
        return 'Cohere Transcribe 2' if self.cohere else self.inner.model

    @property
    def provider(self):
        return 'local' if self.cohere else self.inner.provider

    async def _recognize_impl(self, buffer, *, language, conn_options):
        # Silero can pad consecutive segments with the same tail. Sending
        # that tail twice creates an extra syllable in both ASR and replay.
        original = pcm16(buffer)
        samples = fresh_pcm(self.tail, original)
        self.tail = original[-32000:] if original else b''
        if samples is not original:
            buffer = rtc.AudioFrame(samples, 16000, 1, len(samples) // 2)
        if self.cohere:
            recognized = await cohere_audio(samples, warm_only=False)
            if recognized is None:
                raise RuntimeError('Cohere transcription unavailable')
            event = stt.SpeechEvent(type=stt.SpeechEventType.FINAL_TRANSCRIPT,
                                    alternatives=[stt.SpeechData(language='en', text=recognized)])
        else:
            event = await self.inner.recognize(buffer, language=language, conn_options=conn_options)
        if event.alternatives and (text := event.alternatives[0].text.strip()):
            # A mic bump can yield only punctuation. Don't spend a turn on it.
            if not any(c.isalnum() for c in text):
                event.alternatives[0].text = ''
                return event
            try:
                self.segments.append((text, samples if self.retain(text) else None))
            except (TypeError, ValueError, RuntimeError, AttributeError):
                self.segments.clear()
        return event

    def take(self, text):
        # The turn detector may join more than one chunk. Never attach an
        # unrelated segment just because it was the last one received.
        parts = list(self.segments)
        self.segments.clear()
        for i in range(len(parts) - 1, -1, -1):
            suffix = parts[i:]
            if ' '.join(chunk for chunk, _ in suffix).split() != text.split():
                continue
            if all(buf for _, buf in suffix):
                data = b''.join(buf for _, buf in suffix)
                if len(data) <= 30 * 32000:
                    return rtc.AudioFrame(data, 16000, 1, len(data) // 2).to_wav_bytes()
            break
        return None

    async def aclose(self):
        self.segments.clear()
        self.tail = b''
        await self.inner.aclose()
