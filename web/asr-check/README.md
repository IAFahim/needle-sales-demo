# ASR check: Gemini Transcribe Live 1, Gemini Transcribe 1 and Whisper

A small test that sends real speech to both Gemini transcription models and to Whisper, at 16 kHz and at phone quality (8 kHz). It is milestone 0 of [the plan](../PLAN.md).

## What it sends

The clips are 8 public clips with reference transcripts, never call audio:
- 4 read-speech clips from LibriSpeech test-clean (CC BY 4.0);
- 4 conversational clips from public earnings calls in Earnings-22 (CC BY-SA 4.0).

`fetch_clips.py` downloads them from the Hugging Face rows service. [clips.json](clips.json) lists each clip's source, row, licence, length, SHA-256 and reference text. The audio itself is not committed.

The phone-quality copy is made in two steps:
1. Band-pass the 16 kHz clip to 300 to 3,400 Hz and resample it to 8 kHz.
2. Encode it with G.711 mu-law and decode it again, as a phone line does.

## What it runs

| System | How |
|---|---|
| `gemini-transcribe-live-1` | One WebSocket session per rate, all clips in a row at real-time pace in 100 ms chunks. After each clip: 300 ms of silence, then `audioStreamEnd`, as the app's local VAD will do. |
| `gemini-transcribe-live-1`, server VAD | Same session setup, but 2.5 s of silence and no `audioStreamEnd`, so Gemini's own VAD ends the turn (16 kHz only). |
| `gemini-transcribe-1` | `generateContent` on API version `v1beta`, one WAV per request. |
| Whisper `large-v3-turbo` | faster-whisper on the CPU, int8, beam 5, English. |

Word error rate uses Whisper's English text normalizer on both sides.

Turn-boundary failures are counted apart from word errors. A boundary failure is a clip whose final transcript never came; its words then arrive glued to the next clip.

## Run it

```sh
cd web/asr-check
python3 -m venv .venv && .venv/bin/pip install -r requirements.txt
.venv/bin/python fetch_clips.py --out data/clips
.venv/bin/python asr_check.py --clips data/clips --out data/out
```

It needs `ffmpeg` and a Gemini API key:
- **Key:** set `GEMINI_API_KEY`, or put a `GEMINI_API_KEY=...` line in `~/.config/needle-voice/keys.env` (another path can be given in `NEEDLE_VOICE_KEYS`). The key is sent only in the `x-goog-api-key` header and is never printed, logged or written to the report.
- **Exit code:** non-zero when a Gemini system returns an empty transcript for any clip.

Use only public or synthetic audio with a free-tier key: on the free tier Google may use the content to improve its products. Real call audio needs the paid tier.

## Results

[results/2026-12-11.md](results/2026-12-11.md) holds the run from 11 December 2026: the tables, every transcript and the notes.
