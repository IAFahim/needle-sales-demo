"""Local checks with generated audio, no calls, models or microphones."""
import io
import json
import unittest
import wave
from unittest.mock import AsyncMock, patch

try:
    from livekit import rtc
    from livekit.agents import stt

    from review_stt import (
        Microphone,
        ReviewSTT,
        ambiguous,
        corroborates,
        fresh_pcm,
        pcm16,
    )
except ModuleNotFoundError as exc:
    if exc.name != 'livekit':
        raise
    rtc = None
import numpy as np

from mika_cache import trim_pause
from rehearse import divide, script
from server import Conversation
from speech import spoken_form


class ReviewTests(unittest.IsolatedAsyncioTestCase):
    @unittest.skipIf(rtc is None, 'Needs the Open Cascade runtime')
    def test_remove_only_exact_shared_mic_samples(self):
        rng = np.random.default_rng(42)
        def noise(n):
            return rng.integers(-4000, 4000, size=n, dtype='<i2').tobytes()
        old, shared, new = noise(4800), noise(11136), noise(16384)
        self.assertEqual(fresh_pcm(old + shared, shared + new), new)
        # Two separate words with the same beginning must both be kept.
        repeat = shared[:5500] + noise(6000) + new
        self.assertEqual(fresh_pcm(old + shared, repeat), repeat)
        self.assertEqual(fresh_pcm(old + bytes(4000), bytes(4000) + new), bytes(4000) + new)
        self.assertEqual(fresh_pcm(old + shared, shared), shared)

    def test_repeated_silence_before_shared_syllable(self):
        def voiced(ms):
            return np.arange(16 * ms, dtype='<i2').tobytes()
        silence = bytes(120 * 32)
        shared = silence + voiced(80) + bytes(500 * 32)
        previous = voiced(40) + silence + voiced(140) + shared
        fresh = voiced(450)
        self.assertEqual(fresh_pcm(previous, shared + fresh), fresh)
        # Silence on its own is not evidence that a syllable was repeated.
        self.assertEqual(fresh_pcm(previous, silence + fresh), silence + fresh)
        self.assertEqual(fresh_pcm(previous, shared), shared)

    def test_rehearsal_boundaries(self):
        syllable = b'\x11\x20' * 9600
        pcm = syllable + bytes(9600) + syllable
        self.assertEqual(b''.join(divide(pcm, [.5], 2)), pcm)
        for cuts in ([], [.2], [.95], [2]):
            with self.assertRaises(ValueError):
                divide(pcm, cuts, 2)

    def test_booking_voice_keeps_time_and_uses_spoken_preposition(self):
        text = 'Wednesday at 7:15 PM Pacific, via Google Meet. Is that right?'
        self.assertEqual(spoken_form(text), 'Wednesday at 7:15 PM Pacific on Google Meet. Is that right?')
        self.assertEqual(len(script('booking')), 3)
        self.assertIn('Google Meet', script('booking')[-1])

    def test_trim_does_not_cut_speech(self):
        a = b'\x11\x20' * 4800
        self.assertEqual(trim_pause(a), a)
        self.assertEqual(trim_pause(a + bytes(48000)), a + bytes(7200))
        self.assertEqual(trim_pause(a + bytes(48000) + a), a + bytes(48000) + a)

    @unittest.skipIf(rtc is None, 'Needs the Open Cascade runtime')
    async def test_mic_preserves_samples_across_packet_boundaries(self):
        source = Microphone()
        pcm = np.linspace(-1, 1, 1421, dtype='<f4')
        for part in (pcm[:1280], pcm[1280:]):
            await source.feed(part)
        frames = [await anext(source) for _ in range(5)]
        self.assertTrue(all(f.sample_rate == 16000 and f.num_channels == 1 for f in frames))
        self.assertEqual(b''.join(bytes(f.data) for f in frames), (pcm * 32767).astype('<i2').tobytes())

    @unittest.skipIf(rtc is None, 'Needs the Open Cascade runtime')
    async def test_quiet_mic_with_a_loud_transient(self):
        source = Microphone()
        soft = np.full(320, .01, dtype='<f4')
        loud = np.full(320, -.95, dtype='<f4')
        await source.feed(np.concatenate([soft, loud, soft]))
        quiet, transient, after = [await anext(source) for _ in range(3)]
        self.assertEqual(bytes(quiet.data), (soft * 4 * 32767).astype('<i2').tobytes())
        self.assertEqual(bytes(transient.data), (loud * 32767).astype('<i2').tobytes())
        self.assertEqual(bytes(after.data), (soft * 32767).astype('<i2').tobytes())

    @unittest.skipIf(rtc is None, 'Needs the Open Cascade runtime')
    def test_affirmed_provider_recheck_needs_clear_second_read(self):
        state = 'Opening.ASKINGUTILITY'
        for fragment in ["We're still with P G N.", "Yeah, I'm with P Genie.", 'We have PJN.']:
            self.assertTrue(ambiguous(state, fragment))
            self.assertTrue(corroborates(state, 'We still use PG&E.', fragment))
            for alternate in ['Yes.', 'We use another utility.', 'We stopped using PG&E.']:
                self.assertFalse(corroborates(state, alternate, fragment))
        for other in ['We use PG&E.', 'We are with Edison.', "I'm with PGN, stop calling.", 'P G N?']:
            self.assertFalse(ambiguous(state, other))
        self.assertFalse(ambiguous('Opening.ASKINGHOMEOWNER', "I'm with P Genie."))

    @unittest.skipIf(rtc is None, 'Needs the Open Cascade runtime')
    def test_only_conservative_second_reads(self):
        self.assertTrue(ambiguous('Qualify.ASKINGSOLAR', "I'm not interrupted."))
        self.assertTrue(corroborates('Qualify.ASKINGSOLAR', "I'm not interested.", "I'm not interrupted."))
        self.assertFalse(corroborates('Opening.ASKINGUTILITY', 'Yes.', "No I don't."))
        self.assertFalse(ambiguous('Qualify.ASKINGSOLAR', "I'm not interested."))
        self.assertFalse(ambiguous('Booking.Time', "Not before 6."))
        phase = 'Qualify.ASKINGSOLAR'
        for request in ['So you need to start colony.', 'Could you start calling me?']:
            self.assertTrue(ambiguous(phase, request))
            self.assertTrue(corroborates(phase, 'So you need to stop calling me.', request))
            self.assertFalse(corroborates(phase, 'You need to start calling me.', request))
        self.assertFalse(ambiguous(phase, 'What time does it start?'))
        self.assertTrue(corroborates(phase, "I don't want to install solar.", "I don't want to store solar."))
        self.assertFalse(corroborates(phase, "I don't want to install solar.", "I don't have solar yet."))
        self.assertFalse(corroborates(phase, "I want solar.", "I don't want solar."))
        self.assertTrue(ambiguous('Opening.ASKINGUTILITY', 'DNA.'))
        self.assertTrue(corroborates('Opening.ASKINGUTILITY', 'PDNA, yes.'))
        self.assertFalse(corroborates('Opening.ASKINGUTILITY', 'No, yes.'))
        self.assertFalse(ambiguous('Booking.Confirm', 'DNA.'))
        self.assertFalse(ambiguous('Opening.ASKINGUTILITY', 'DNA, stop calling.'))
        self.assertFalse(corroborates('Qualify.ASKINGOWNERSHIP', 'They are leased.'))
        self.assertTrue(corroborates('Opening.ASKINGHOMEOWNER', 'I own the home.'))

    @unittest.skipIf(rtc is None, 'Needs the Open Cascade runtime')
    def test_name_fragment_needs_positive_second_hearing(self):
        state = 'Opening.CONFIRMINGNAME'
        for fragment in ['In it.', 'Is me.', 'Uh, similar.']:
            self.assertTrue(ambiguous(state, fragment))
            self.assertTrue(corroborates(state, "It's me.", fragment))
            self.assertTrue(corroborates(state, 'This is Sam.', fragment))
            for guess in ['Yes.', "I'm his wife.", 'Is it me?', "It's me, don't call again."]:
                self.assertFalse(corroborates(state, guess, fragment))
        for first in ['No.', "No, he isn't here.", 'Wrong number.', 'Hello.', 'Is it?', 'Call later.']:
            self.assertFalse(corroborates(state, 'Speaking.', first))
        self.assertFalse(ambiguous('Opening.ASKINGHOMEOWNER', 'In it.'))

    @unittest.skipIf(rtc is None, 'Needs the Open Cascade runtime')
    async def test_match_only_opted_in_audio(self):
        frame = rtc.AudioFrame(np.zeros(48000, dtype='<i2').tobytes(), 48000, 1, 48000)
        self.assertLess(abs(len(pcm16(frame)) - 32000), 200)
        inner = AsyncMock()
        inner.model, inner.provider = 'example', 'local'
        inner.capabilities = stt.STTCapabilities(streaming=False, interim_results=False)
        wrapper = ReviewSTT(inner, lambda text: text != 'private')
        for text in ['private', 'Yes,', 'this is Sam.']:
            inner.recognize.return_value = stt.SpeechEvent(type=stt.SpeechEventType.FINAL_TRANSCRIPT,
                alternatives=[stt.SpeechData(language='en', text=text)])
            await wrapper.recognize([frame])
        inner.recognize.return_value = stt.SpeechEvent(type=stt.SpeechEventType.FINAL_TRANSCRIPT,
            alternatives=[stt.SpeechData(language='en', text='...')])
        bump = await wrapper.recognize([frame])
        self.assertEqual(bump.alternatives[0].text, '')
        self.assertIsNone(wrapper.segments[0][1])
        with wave.open(io.BytesIO(wrapper.take('Yes, this is Sam.'))) as wav:
            self.assertEqual(wav.getframerate(), 16000)
            self.assertLess(abs(wav.getnframes() - 32000), 200)
        self.assertIsNone(wrapper.take('Yes, this is Sam.'))
        wrapper.segments.append(('Another turn', b'xx'))
        self.assertIsNone(wrapper.take('Mismatched audio'))
        await wrapper.aclose()
        cohere = ReviewSTT(inner, lambda _: False, cohere=True)
        with patch('review_stt.cohere_audio', new=AsyncMock(return_value='What is solar?')) as asr:
            event = await cohere.recognize([frame])
            self.assertEqual(event.alternatives[0].text, 'What is solar?')
            self.assertFalse(asr.call_args.kwargs['warm_only'])
            self.assertIsNone(cohere.take('What is solar?'))
        await cohere.aclose()

    async def test_public_capture_needs_explicit_consent_and_is_write_only(self):
        call = Conversation(AsyncMock(), public=True)
        call.listen = AsyncMock()
        with patch('server.CLIPS') as store:
            await call.command(json.dumps({'action':'listen', 'save':True, 'review':'voice-and-transcript'}))
            self.assertTrue(call.save_clips)
            await call.save_turn(b'bytes', {}, 'test')
            store.save.assert_called_once()
            store.summaries.assert_not_called()
            self.assertEqual(json.loads(call.socket.send.call_args.args[0]), {'kind':'saved'})
            await call.command(json.dumps({'action':'listen', 'chat':True, 'save':True, 'review':'voice-and-transcript'}))
            self.assertFalse(call.save_clips)
