# Whistle and Earlybird on short caller turns

December 18, 2026. Local CPU comparison for the Soler simulation. Both recognizers decoded the same 356 input arrays. No live callers were recorded. Qwen3-ASR remains the deployed microphone default.

| Audio | Clips | Whistle WER | Earlybird WER | Whistle exact | Earlybird exact | Whistle median | Earlybird median |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Synthetic solar answers | 108 | 8.42% | 7.19% | 81 | 89 | 16.8 ms | 78.7 ms |
| Same answers with band limiting and noise | 108 | 12.53% | 11.29% | 70 | 76 | 16.7 ms | 73.0 ms |
| Recorded US English phone speech | 140 | 30.79% | 34.30% | 41 | 38 | 37.9 ms | 161.1 ms |

WER is total word insertions, deletions and substitutions divided by total reference words. Lower is better. Exact means the entire normalized line matched. The timing measures a complete utterance after it was available in memory. It excludes file I/O, endpointing, network, dialogue and voice synthesis. Whistle produced aligned word scores. The Earlybird file method produced text. One warm pass per model, one inference thread each, with overlapping processes for part of the run.

The clean set and its noisy copy share a single synthetic voice. A paired clip bootstrap with 4,000 samples gave a 95% interval of −5.25 to +2.68 percentage points for clean Earlybird minus Whistle WER, −5.53 to +3.11 on its noisy copy and +0.90 to +6.20 on the recorded sample. The phone sample is a different domain and uses dataset-provided transcriptions. These estimates cannot predict performance on any particular speaker.

## What changed for Emma

The same Qwen4-backed API received the final transcripts as text with a speech flag. This isolates the effect of wording and excludes recognizer quality gates.

- Both versions of “Yes, sir” advanced to the homeowner question. The earlier identity loop came from the dialogue logic.
- For “The panels are leased,” Whistle wrote “least” and Earlybird wrote “leased.” Qwen4 routed both to the battery question.
- For “Stop calling me,” Earlybird preserved the request. Whistle produced unintelligible text, so Emma asked for clarification. Keep the explicit stop control available.
- On a separate clip of “They are leased,” Earlybird printed “leased” in a partial and changed it to “least” in the final transcript. Avoid dispatching call actions from partial words.

Earlybird also streamed all 108 clean clips with 80 ms updates and next-word guessing disabled. Every normalized final transcript matched its file decode. The median CPU processing time was 0.26 seconds per second of input. The [author's benchmark](https://huggingface.co/sahilmahendrakar/Earlybird-29M) measures first correct word appearance against annotated word endings. The local experiment has no such alignments.

## Reproduction notes

- Use the English path in [SalesVoice.Models.Listen](../../voice/Models.cs) with Whistle archive SHA-256 `b6e02f048568ac5d01a2042556c658061e699acbc0aa2a1439f52f3d461dffeb`. Load only Whistle. Use [Earlybird's pinned Python loader and weights](https://huggingface.co/sahilmahendrakar/Earlybird-29M/tree/b24d6bd6b92ab2a0ef31e438b775662d495c0860) with PyTorch 2.16.0 CPU and Transformers 5.27.1. Warm with four utterances.
- For the 108 clean clips, render each answer from [answer-cases.json](answer-cases.json) in file order, then the 24 lines from [compare_asr.py](compare_asr.py), then the eight lines below. Use that script's Piper Lessac generator including silence padding. Pass identical 16 kHz mono float32 arrays to both engines.
- For the noisy copy, use a fourth-order SciPy Butterworth bandpass from 300 to 3,400 Hz, then add white Gaussian noise at 15 dB SNR using NumPy default_rng seeded with the zero-based clip index. Compute power over each padded clip.
- For recorded speech, use [PolyAI MINDS-14, US English](https://huggingface.co/datasets/PolyAI/minds14/tree/40ce77cb32a384e4d50a568e1ec39ac804019d33/en-US) (CC BY 4.0). Shuffle the Parquet rows with Python Random(2431), take the first 140 nonempty transcripts lasting 1–20 seconds, resample to 16 kHz and compare against the transcription field.
- Lowercase, remove apostrophes, map PG&E variants to “p g and e” and 6:30 to “six thirty,” then tokenize ASCII words and digits. Score with jiwer. No customer or session data is included.

```text
Yes, sir.
Yeah, it is.
They are owned.
They are leased.
Yes, speaking.
Yes, thank you.
Six thirty in the evening.
No, no, not yet.
```
