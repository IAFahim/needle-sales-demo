# What did Emma hear?

In the December 19, 2026 trial, Qwen3-ASR 0.6B and Cohere Transcribe 2 each made six word errors on the held-out solar recordings. The difference on development audio did not carry over. Keep Qwen3-ASR as the first pass and use a warm Cohere worker to check ambiguous, consequential fragments. Choosing the transcript agreed on by two recognizers, with Qwen as tiebreaker, also made six errors on the held-out set.

## Trial

Each recognizer received the same 168 mono 16 kHz clips. Each cell gives word error rate, where lower is better.

| Source | Clips | Reference words | Qwen3-ASR | Cohere | Parakeet TDT v2 int8 |
| --- | ---: | ---: | ---: | ---: | ---: |
| Solar development | 36 | 226 | 13.27% | 6.64% | 13.27% |
| Solar held out | 14 | 69 | 8.70% | 8.70% | 13.04% |
| [CALLHOME telephone conversations](https://huggingface.co/datasets/BrunoHays/callhome-telephony) | 18 | 394 | 21.07% | 17.77% | 25.38% |
| [MINDS-14 US English banking calls](https://huggingface.co/datasets/PolyAI/minds14) | 100 | 1,438 | 22.39% | 24.97% | 24.06% |

Solar excerpts are a small hand-labeled sample of intelligible speech. The held-out excerpts came from six different calls outside the development set. The private audio, annotations and predictions stay on the evaluation machine. The public samples have different speakers, domains and transcription conventions. CALLHOME has one short prefix per conversation, with the transcript prefix checked by ear. Endpoints and overlapping speech can affect the scores. MINDS uses the next 100 eligible examples after skipping 140 used in earlier trials.

The scorer lowercases, removes apostrophes and tokenizes letters and digits. It divides the total insertions, deletions and substitutions by reference words. Number formatting and disfluencies count. The paired bootstrap resamples whole solar calls and individual public recordings. On held-out solar speech, the 95% interval for Cohere minus Qwen was −3.45 to +3.33 percentage points. The small sample leaves considerable uncertainty. No models were fine-tuned.

Word accuracy alone cannot tell whether a customer was understood, whether a stop request was honored, or whether the voice sounds natural. Use [live microphone replay](../CASCADE.md) for those checks. Re-run that test after changes to the codec, turn detector or voice. Keep an untouched evaluation set when tuning a new version.

## Reproduce the public splits

Run from `web/realtime/research` on the evaluation host with Python 3.12, Soler on port 8787, the local Qwen3-ASR endpoint on 8301 and the loopback forwarding service for an already loaded Cohere worker on 18879. The runner waits for the voice service to be idle between clips. The [Parakeet model](https://huggingface.co/istupakov/parakeet-tdt-0.6b-v2-onnx) runs on two CPU threads. Only the public data and aggregate results are needed to reproduce those two rows.

```bash
set -e
umask 077
work=$(mktemp -d "$HOME/phone-trial.XXXXXXXX")
uv venv --python 3.12 "$work/env"
py="$work/env/bin/python"
uv pip install --python "$py" numpy==2.3.5 scipy==1.18.1 soundfile==0.14.0 \
    pyarrow==26.0.1 jiwer==4.0.0 onnx-asr==0.13.0 onnxruntime==1.32.0
export OPENBLAS_NUM_THREADS=1 OMP_NUM_THREADS=1

curl -fsSL --retry 3 -o "$work/minds.parquet" \
  https://huggingface.co/datasets/PolyAI/minds14/resolve/40ce77cb32a384e4d50a568e1ec39ac804019d33/en-US/train-00000-of-00001.parquet
curl -fsSL --retry 3 -o "$work/calls.parquet" \
  https://huggingface.co/datasets/BrunoHays/callhome-telephony/resolve/1d5dbbc6b34f9afe00b6f9665c3507499e3a7805/en/test-00000-of-00001.parquet
"$py" prepare_phone.py "$work/minds.parquet" "$work/calls.parquet" "$work/clips"

mkdir "$work/model"
base=https://huggingface.co/istupakov/parakeet-tdt-0.6b-v2-onnx/resolve/41d4fb3bd557d47b9d48e0af8160f2fe7d3c05b9
for file in config.json vocab.txt nemo128.onnx decoder_joint-model.int8.onnx encoder-model.int8.onnx
do
  curl -fsSL --retry 3 "$base/$file" -o "$work/model/$file"
done
for engine in qwen cohere parakeet
do
  "$py" phone_asr.py "$engine" "$work/clips/hometest.jsonl" "$work/clips/minds.jsonl" \
    --model "$work/model" --output "$work/$engine.jsonl"
done
"$py" score.py "$work/clips/hometest.jsonl" "$work/clips/minds.jsonl" \
  --predictions "$work/qwen.jsonl" "$work/cohere.jsonl" "$work/parakeet.jsonl"
```

The preparer verifies both input files by SHA-256. Prediction files resume by clip ID. Use a fresh directory if the clips, recognizer, weights or settings change. Only use trusted local manifests and keep outputs outside Git. An optional `cluster` field in a private manifest groups clips from one call for the bootstrap.
