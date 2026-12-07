# Offline voice and call-flow gate

This is an offline fixture harness, not a dialer or a production approval. Wait for the voice and independent release gates before any live deployment. No live calls, customer recordings, verification services, contacts, real quotes, bookings, or payments are required or authorized by this harness.

The original project is split into three responsibilities: Whistle transcribes final WAVs, Needle proposes an intent, and deterministic C# routes only typed labels into the existing generated StateSmith machines. Playback-completion receipts and offline identity, suitability, quote and read-back fixtures come from trusted test-side inputs, not Needle. The post-disclosure continuation is a deterministic fixture oracle, not a newly authored production StateSmith diagram or a certified policy engine.

## Run every gate

From this repo, with a needle-cs checkout beside it:

```sh
qa/gates.sh ../needle-cs /tmp/gates
```

It builds with `-warnaserror`, runs every gate, and ends with `overall: PASS` or `overall: FAIL`. What each gate runs and the last results are in [../docs/handoff/07-checks.md](../docs/handoff/07-checks.md).

## The models

The model gates need Needle 3 and Whistle in the needle-cs checkout: `ref/hf/needle3.cact`, `ref/hf/config.json`, `ref/hf/tokenizer/tokenizer.model` and `ref/hf/whistle/whistle.cact`. Get them with needle-cs `tools/fetch.sh`, or from the [needle-cs pre-release `models-2026-12-07`](https://github.com/IAFahim/needle-cs/releases/tag/models-2026-12-07) when Hugging Face is blocked. Then, in the needle-cs folder:

```sh
awk '$1=="file" && $4!="cactus" && $5!~/whl$/ {print $2"  ref/"$6}' tools/ref.lock | sha256sum -c
```

All four lines must end `OK`. Never use other weights. Without them, `qa/gates.sh` runs the model-free gates and prints `model gates: not run`.

## Reproduce step by step

With .NET 10, Python 3.10+ and FFmpeg built with the `flite` filter, from this repo:

```sh
python3 qa/coverage.py /path/to/needle-sales-learning --run-state-checks
python3 -m unittest discover -s qa -p test_evaluate.py

dotnet build voice/SalesVoice.csproj -c Release -p:NeedleRoot=/path/to/needle-cs
cli=voice/bin/Release/net10.0/SalesVoice.dll
needle=/path/to/needle-cs/ref/hf/needle3.cact
whistle=/path/to/needle-cs/ref/hf/whistle/whistle.cact
dotnet "$cli" selftest

python3 qa/evaluate.py export-train qa/conversations.jsonl > /tmp/needle-train-candidates.jsonl
python3 qa/evaluate.py requests qa/conversations.jsonl > /tmp/needle-requests.jsonl
dotnet "$cli" batch "$needle" </tmp/needle-requests.jsonl >/tmp/needle-predictions.jsonl
python3 qa/evaluate.py score qa/conversations.jsonl /tmp/needle-predictions.jsonl
dotnet run --project checks -c Release --no-build -- --voice-replay /tmp/needle-predictions.jsonl

python3 qa/mutate.py qa/conversations.jsonl >/tmp/needle-mutants.jsonl
python3 qa/audio_fuzz.py /tmp/needle-wav-fixtures
python3 qa/audio_score.py /tmp/needle-wav-fixtures/audio-cases.jsonl >/tmp/needle-wav-requests.jsonl
dotnet "$cli" wav-batch "$needle" "$whistle" </tmp/needle-wav-requests.jsonl >/tmp/needle-wav-predictions.jsonl
python3 qa/audio_score.py /tmp/needle-wav-fixtures/audio-cases.jsonl --predictions /tmp/needle-wav-predictions.jsonl
python3 qa/audio_diagnose.py /tmp/needle-wav-fixtures/audio-cases.jsonl /path/to/needle.dll "$whistle"
```

The evaluation programs return a failure status for misses. A successful state replay means that the supplied voice labels did not grant trusted evidence or a sales effect; it does not turn a missed Stop or Cancel label into a correct prediction. The WAVs are synthetic, generated on the machine running the harness. They test the combined ASR and decision chain, not word-error rate or coverage of real accents, relay speech, impairment, or all acoustic conditions.

## Next training round

1. Keep transcript and WAV labels independent from predictions. Review the train-only export, especially target/scope, quoted commands, late corrections, mixed negatives, requests for a person and explicit opt-outs. Keep all variants of a conversational family on the same side of the split.
2. For failed WAVs, compare a human-reviewed transcript with Whistle's output under the same pinned runtime, then run Needle separately on both. Label whether the first failure is speech recognition, uncertainty calibration, global/local intent, or routing.
3. This repository and the referenced C# runtime run inference; they do not update model weights. Use a dedicated training setup and trainer-compatible checkpoints if changing either model, convert/pin the candidate revision, and rerun exact tests. A family used to change weights, rules, prompts, or thresholds is no longer unseen.
4. Require the exact held-out safety and abstention gates and independent human-audited evaluation before enabling real effects. Never use caller age, accent or an unclear audio signal as a proxy for consent or capacity.

See [evaluation semantics](EVALUATION.md) and [the conversation corpus](conversations.jsonl).

For a local Needle trainer, `python3 qa/export_cactus.py qa/conversations.jsonl` converts only eligible train turns to the [Cactus Needle training format](https://www.cactuscompute.com/blog/finetuning-needle). This is a small synthetic seed set, not enough to release either model. A local LoRA build omits the base confidence head, so do not swap it into the pinned CLI or lower/remove the confidence gate to make it run. Evaluate an experimental build separately and validate abstention before any adoption. For Whistle, start with independently labeled audio partitions following the [Whistle training format](https://www.cactuscompute.com/blog/finetuning-whistle); do not tune on the WAV benchmark above.
