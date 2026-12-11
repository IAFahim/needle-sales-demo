# Whistle training on the made-up homeowner lines

Whistle is the speech-to-text model in the voice demo (`voice/`, pinned as `whistle.cact`, sha256 `b6e02f04…ffeb`). It
turns the caller's audio into the text that Boundary and Needle then read. This folder fine-tunes it on the made-up
homeowner lines with Cactus's own trainer (`needle whistle finetune`, package `cactus-needle` 3.2.10): LoRA adapters on
the attention projections, base frozen, merged at export.

Every line is invented, and every clip is synthetic flite speech. No recording or real caller is in here.

## Results (full run, RTX 3060, 2026-12-11)

Every eligible `fix` line: 41,368 training clips (32.9 hours of speech), 400 validation, the same 600 held test clips and
50 control sentences as run 1 (`build_dataset.py --train 0 --validation 400 --test 600`, seed 7, manifest in
`results/full/data-manifest.json`). 3 epochs, batch 16, learning rate 1e-4, LoRA rank 16 and alpha 32, 12-second window,
7,758 steps from the full-precision base on Hugging Face, 36 minutes on the GPU (`results/full/train-full.log`).
Validation loss 0.315, 0.293, 0.294 after epochs 1 to 3.

Adapter: `adapters/full-whistle-lora.safetensors` (sha256 `33f27f98…f794`). Merged with
`tools/build_cact.py checkpoints/whistle.safetensors adapters/full-whistle-lora.safetensors whistle-sales-full.cact`
it gives a 29.35 MB 4-bit archive, sha256 `1b3f1ed55a12416413a04198a60ddff053c698975281da3ac26317ea5e50333e`.

Scored in **needle-cs**, the C# engine the voice app runs, on the real `.cact` files with `tools/cs_score.py`
(`needle transcribe` per clip, Whistle's own word error count). This needs needle-cs with IAFahim/needle-cs#136: before
it, every 4-bit file decoded to garbage in needle-cs.

**Held test lines** (600):

| measure | current Whistle | run 1 (CPU) | full run | n |
|---|---|---|---|---|
| word error rate | 30.6% | 17.6% | **12.6%** | 600 |
| clips exactly right | 17.5% | 34.3% | **44.0%** | 600 |
| stop words kept | 88.8% | 95.5% | 96.6% | 89 |
| person words kept | 84.2% | 97.4% | 94.7% | 38 |
| yes/no words kept | 72.0% | 90.5% | 91.9% | 296 |
| numbers words kept | 38.2% | 84.0% | 90.8% | 131 |

Full run against the current Whistle: clips better 388, worse 48, same 164. No clip loops (the run 1 "s s s s" loop
was in the JAX scoring and does not occur in needle-cs for either tuned file), and no empty transcripts.

**Control** (50 everyday sentences): word error rate 13.0% current, 11.8% full run; clips exactly right 60% and 58%;
clips better 15, worse 11. Plain English did not get worse. The trainer's own end-of-run check printed 16.0% on the
control set; that number is JAX greedy decoding on fake-quantized weights, not the exported file.

Cost: the tuned file is 4-bit (29 MB against 16.9 MB) and so decodes somewhat slower than the 2-bit shipped file.
To run it in the voice app, change the pin in `voice/Models.cs` on purpose, as before.

## Results (CPU run, 2026-12-10)

Run 1: 7,994 training clips (6.9 hours of speech), 2 epochs, batch 16, learning rate 1e-4, LoRA rank 16 and alpha 32,
1,000 steps on a 4-core CPU in 2 hours (log in `results/train-run1.log`). Validation loss 0.46 after epoch 1, 0.42 after epoch 2.

**Held test lines** (600 `held` lines in a voice training never heard):

| measure | current Whistle | tuned | n |
|---|---|---|---|
| word error rate | 31.1% | 24.2% | 600 |
| clips exactly right | 16.7% | 32.8% | 600 |
| stop words kept | 87.6% | 95.5% | 89 |
| person words kept | 84.2% | 97.4% | 38 |
| yes/no words kept | 73.3% | 90.5% | 296 |
| numbers words kept | 44.3% | 82.4% | 131 |

clips better 347, worse 54, same 199

One clip of the 600 (`offscript-r3-00398`, "that wassss the radio") sent the tuned model into a loop of "s s s s",
303 wrong words on its own. Without that clip the tuned word error rate is **18.5%** against 31.1%. A loop like that is
a new failure the current Whistle did not show, so the full run should be checked for it before anything is swapped in.

Examples, current Whistle then tuned: "Nope but quit calling me." became "Nope, but could call me" and is now right;
"So please quit calling me." was "So please click calling me".

**Control** (50 everyday sentences, same unseen voice):

| measure | current Whistle | tuned | n |
|---|---|---|---|
| word error rate | 12.8% | 9.2% | 50 |
| clips exactly right | 56.0% | 64.0% | 50 |
| numbers words kept | 71.4% | 85.7% | 7 |

clips better 12, worse 7, same 31

Plain English did not get worse. Both sets use flite voices, so part of the gain is the model getting used to flite.

The tuned archive (`whistle-sales-run1.cact`, 29 MB, sha256 `dad2cb2a…8769`) is in the project's shared files, not in
git. Rebuild it from the adapter with `tools/build_cact.py`. Turned back into weights and scored on the first 48 test
clips, it makes 76 word errors against the adapter's 72 and the current Whistle's 138, so the export keeps the gain.

## What is in the folder

| path | what it is |
|---|---|
| `tools/cact_to_whistle_checkpoint.py` | rebuilds the float training checkpoint from the shipped `whistle.cact` (Hugging Face was blocked here) |
| `tools/build_dataset.py` | speaks the lines with flite through ffmpeg and writes the train / validation / test / control splits |
| `tools/short_window.py`, `tools/train.py` | the stock trainer with 10-second padding instead of 30, for CPUs |
| `tools/score.py`, `tools/compare.py` | transcribe a split with base or tuned weights, and compare the two |
| `tools/cs_score.py` | transcribe a split with a `.cact` through needle-cs (`cs_score.py CLI MODEL SPLIT OUT [JOBS]`), same row format as `score.py` |
| `tools/build_cact.py` | merges an adapter into a `.cact` without Hugging Face |
| `data/*.jsonl` | the split manifests (text, voice, speed, phone or noise); the WAVs are rebuilt by `build_dataset.py` |
| `results/` | every transcript, base and tuned, on the test and control splits, plus the training log |
| `adapters/run1-whistle-lora.safetensors` | the tuned LoRA adapter from the CPU run |
| `adapters/full-whistle-lora.safetensors`, `results/full/` | the full GPU run: adapter, training log, needle-cs transcripts |

## The data

Source: `qa/homeowner-sim/lines.jsonl` and `qa/breakers/{answers,offscript,adversarial}-r*.jsonl` at commit `cb132b7`
(branch `claude/project-thread-jv98y4`). Format in `qa/breakers/README.md` there.

- **train**: `fix` lines only, spoken by flite voices slt, rms and kal16, at a random speed from 0.9 to 1.15, clean, through
  a phone band, or with light noise.
- **validation**: other `fix` lines, voice kal. Used for the loss after each epoch only.
- **test**: `held` lines only, voice awb, which training never hears, half clean and half through a phone band.
- **control**: 50 everyday sentences that have nothing to do with sales calls, voice awb. This checks that the tuned
  model did not get worse at plain English.
- Any line whose normalized text is also in test or control is dropped from train and validation.
- `qa/breakers/asr-*.jsonl` is left out on purpose: those lines are deliberate speech-to-text mistakes and typos
  ("thississss", "reel human"). As reference transcripts they would teach Whistle to make them.
- Targets get Whistle's own shape: sentence case, `I` capitalized, end punctuation added when missing.

## Limits

- All speech is flite. It is robotic, so the gain here is partly learning flite. Real phone audio from real people,
  recorded with consent, is what would show whether it helps on calls.
- Scores come from Cactus's JAX model at export numerics (4-bit weights, 8-bit activations), greedy decoding, the same
  path the trainer scores with, for base and tuned alike. The C# runtime in `voice/` is a different engine; run the
  test clips through it before swapping anything in.
- The shipped `whistle.cact` keeps most projections at 2 bits (16.9 MB). Cactus's build writes 4-bit weights, so a
  tuned `.cact` is about 29 MB.
- The rebuilt base is the shipped archive dequantized, not Cactus's full-precision checkpoint. Where Hugging Face is
  reachable, the trainer downloads the real one; use that for the full run.
- `voice/Models.cs` pins Whistle's sha256, so the voice CLI refuses a tuned `.cact` until that pin is changed on purpose.

## Full run on the RTX 3060 (Linux or WSL2)

JAX's CUDA build needs Linux; on Windows use WSL2 with the NVIDIA driver installed on Windows.

```sh
sudo apt install ffmpeg            # Ubuntu's ffmpeg includes the flite filter
python3 -m venv ~/whistle && . ~/whistle/bin/activate
pip install "cactus-needle[train,gpu]==3.2.10"

git clone https://github.com/IAFahim/needle-sales-demo && cd needle-sales-demo
git checkout claude/project-thread-u3yqus
git fetch origin claude/project-thread-jv98y4
mkdir -p ~/whistle-src && git archive cb132b7 qa/homeowner-sim qa/breakers | tar -x -C ~/whistle-src

# every eligible fix line (about 41,000 clips), 600 held test clips, 50 control clips
python3 whistle-training/tools/build_dataset.py ~/whistle-src ~/whistle-data --train 0 --validation 400 --test 600

# Hugging Face works at home, so the trainer fetches the full-precision base into checkpoints/
export NEEDLE_TELEMETRY=0 DO_NOT_TRACK=1
python3 whistle-training/tools/train.py ~/whistle-data/train.jsonl ~/whistle-data/validation.jsonl \
  ~/whistle-data/control.jsonl --epochs 3 --batch-size 16 --lr 1e-4 --seconds 12 \
  --out ~/whistle-full-lora.safetensors
# out of GPU memory: --batch-size 8

# score base and tuned on the same held clips
python3 whistle-training/tools/score.py checkpoints/whistle.safetensors ~/whistle-data/test.jsonl base-test.jsonl --seconds 12
python3 whistle-training/tools/score.py checkpoints/whistle.safetensors ~/whistle-data/test.jsonl tuned-test.jsonl \
  --seconds 12 --lora ~/whistle-full-lora.safetensors
python3 whistle-training/tools/compare.py base-test.jsonl tuned-test.jsonl
# same two score lines with control.jsonl, to check plain English did not get worse

needle whistle build --lora ~/whistle-full-lora.safetensors --out whistle-sales.cact
```

Without Hugging Face, rebuild the base first and pass it to every step:

```sh
curl -LO https://github.com/IAFahim/needle-cs/releases/download/models-2026-12-07/whistle.cact
curl -LO https://github.com/IAFahim/needle-cs/releases/download/models-2026-12-07/tokenizer.model
cp tokenizer.model "$(python3 -c 'import needle.model, os; print(os.path.dirname(needle.model.__file__))')/"
python3 whistle-training/tools/cact_to_whistle_checkpoint.py whistle.cact checkpoints/whistle.safetensors
python3 whistle-training/tools/build_cact.py checkpoints/whistle.safetensors ~/whistle-full-lora.safetensors whistle-sales.cact
```

On the 3060 the 30-second padding of the stock trainer is affordable too:
`needle whistle finetune train.jsonl validation.jsonl control.jsonl --epochs 3 --out adapter.safetensors`.
