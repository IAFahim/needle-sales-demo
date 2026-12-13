# Needle training set and fine-tune

Every line here is made up (test profile Sam Rivera). This folder gathers all generated caller lines into one
deduplicated training set for Needle 3, and holds the scripts to fine-tune and score it. Work in progress; results land in
`results/` as runs finish.

## Data

| file | what it is |
|---|---|
| `data/rows-train.jsonl` | the training set: one row per line, `q` (question id), `text`, `outcome`, `src`, `id`, `family` |
| `data/rows-test.jsonl` | PR 11's held-out and fresh lines (4,412), never trained on |
| `data/rows-test-sim.jsonl` | the role-play thread's `held` lines, never trained on |
| `data/manifest.json` | sources with SHA-256, counts by source and outcome, and every dropped line by reason |

Rebuild with `python3 needle-training/tools/build_dataset.py --sim-root <checkout of claude/project-thread-jv98y4>`.

Sources: PR 11's `voice/Experiment/data` (split `dev` only), `data/candidate` (train, dev, break, residual; question-free
intents paired with a random question), and the role-play thread's `qa/homeowner-sim/lines.jsonl` and
`qa/breakers/*-r*.jsonl` (split `fix` only). A training line whose text matches any test line is dropped, and so is a
second copy of the same question and text.

`tools/render.py` turns rows into the Needle finetune format for the merged per-question label sets of
`voice/Experiment/designs/v10.json` (the C1 arm): system prompt with the question, the caller's words, the question's
tools, the one call for the outcome, and a one-line reasoning (the C# runtime always opens a think block).

`data/test-sim-experiment.jsonl` is the role-play `held` set in the experiment's test format (q, text, expect), for the
lines that map to a design question (6,939 of 14,369).

## Fine-tune on the RTX 3060

JAX's CUDA build needs Linux or WSL2. Install the trainer in a fresh virtual environment:

```bash
python3 -m venv ~/needle-train && . ~/needle-train/bin/activate
pip install "cactus-needle[train,gpu]"
needle download needle3.safetensors          # the full-precision base, from Hugging Face
```

Rebuild the base from the shipped archive rather than starting from the full-precision download. The C# runtime
reads the 2-bit file, and this gives training exactly those weights:

```bash
python3 needle-training/tools/cact_to_checkpoint.py /path/to/needle3.cact checkpoints/needle3-from-cact.safetensors
```

Render the training set and train (all 55,576 lines, 2 epochs; drop `--limit` or raise it as you like):

```bash
cd needle-sales-demo
python3 needle-training/tools/render.py needle-training/data/rows-train.jsonl /tmp/needle-train.jsonl
python3 needle-training/tools/finetune_shipped_bits.py /tmp/needle-train.jsonl \
  --checkpoint checkpoints/needle3-from-cact.safetensors \
  --epochs 2 --batch-size 8 --lr 2e-4 --lora-rank 16 --lora-alpha 32 --max-len 1024 --val-split 0.02 \
  --seed 0 --out needle-sales-lora.safetensors
```

`finetune_shipped_bits.py` is `needle finetune` with one change: it trains under the widths needle3.cact ships
(2-bit projections and engram tables, 4-bit embedding and mHC) instead of W4 throughout. Its log still prints "W4";
that line is hard-coded. If 12 GB runs out of memory, use `--batch-size 4`.

Then merge the adapter into a `.cact` the C# runtime loads, and copy the confidence head back in:

```bash
python3 needle-training/tools/build_cact.py checkpoints/needle3-from-cact.safetensors needle-sales-lora.safetensors \
  /path/to/needle3.cact /tmp/needle3-sales-nohead.cact --match-bits
python3 needle-training/tools/splice_head.py /path/to/needle3.cact /tmp/needle3-sales-nohead.cact needle3-sales.cact
```

The voice app checks Needle's SHA-256. Set `SALESVOICE_NEEDLE_SHA256` to the tuned file's hash to run it.

For a 4-bit file, train with plain `needle finetune` and the same flags, then run the same two steps with `--w4-ls` in
place of `--match-bits` (every quantized matrix at 4 bits, least-squares scale per group).

Why it's done this way:

- **4-bit files need IAFahim/needle-cs#136.** A W4 file (what `needle build` and plain `needle finetune` produce) used
  to give no single call on any line in needle-cs, on every CPU tier. The cause: needle-cs prepared projection
  activations in a hard-coded 2-bit layout, so every 4-bit projection read them wrong. #136 prepares them at the
  model's projection width. Until it merges, build the voice app with `NeedleRoot` pointing at its branch
  `claude/w4-projection-layout`. A W4 file costs about 18% more time per Needle call than the 2-bit file on the
  training PC.
- **4-bit training is lost at 2-bit.** An adapter trained under W4 almost entirely rounds away when saved at 2-bit, which
  is why training runs at the shipped widths.
- **The export is exact.** `--match-bits` uses a least-squares scale per group. With no adapter, the two steps above
  rebuild needle3.cact byte for byte (`build_cact.py base.safetensors none needle3.cact out.cact --match-bits`).
- **The confidence head is not retrained.** Local LoRA tuning leaves it out, and `splice_head.py` copies the shipped
  head back in. It still fits the tuned backbone closely. Retraining it needs the platform fine-tune.

## Train on Colab

Google's Colab CLI (`google-colab-cli`) gets a GPU from the terminal, with no notebook tab open. On Colab Pro an A100
costs about 9.6 compute units an hour.

```bash
uv tool install google-colab-cli
colab usage
ssh-keygen -t ed25519 -N "" -f ~/.ssh/id_ed25519_colab
needle-training/colab/start.sh needle-w4 needle-w4-e1 w4 /tmp/needle-train.jsonl
needle-training/colab/fetch.sh needle-w4 needle-w4-e1 colab-out
colab stop -s needle-w4
```

`colab usage` signs in the first time: open the link it prints and paste back the code Google shows. `start.sh SESSION
NAME MODE DATA` takes an A100 (set `GPU` for another), uploads the base checkpoint, the rendered data and the two
training tools, installs `colab/requirements.txt` (the RTX 3060 venv, pinned) under Python 3.11, checks the SHA-256 of
every input and of the tokenizer, checks that JAX sees the GPU, and starts `colab/train.sh` with the same flags as above.
Both modes run `tools/finetune_resumable.py`, which is `needle finetune` with checkpoints; mode `2bit` adds
`--shipped-bits`. The run's log and `chain.log` are in `/content/run`. Once `chain.log` has `NAME end rc=0`, `fetch.sh`
downloads the adapter and the logs, checks the adapter's hash and saves the checked hash next to it. Colab may refuse a
second premium GPU while one is running.

Colab takes a runtime back when its notebook kernel looks idle, and a run driven over SSH looks idle: that lost a
4-bit run on 11 Dec. So `start.sh` also starts two helpers on this PC. `colab/keep.py` runs in the kernel and prints the
run's progress every 30 seconds until the adapter is fetched. `colab/sync.sh` copies every checkpoint to
`~/train/colab/ckpt/NAME/` as soon as it is written, checks its SHA-256, adds it to `SHA256SUMS` there, and also copies
the run's log; it deletes nothing on either side. `finetune_resumable.py` saves a checkpoint every 400 steps
(`SAVE_EVERY`) and after the last step: the LoRA, the full optimizer state and the step. If a runtime is lost, run the
same `start.sh` command again: it uploads the newest local checkpoint, and the run picks up from that step, with the
data order rebuilt from the seed. A checkpoint from another run (other data, base, mode, rank or step count) is refused.
Outside Colab, pass `--checkpoint-dir DIR --save-every 400 --resume` to `finetune_resumable.py` to get the same.

## Score it

```bash
dotnet build voice -c Release -p:NeedleRoot=/path/to/needle-cs
python3 -c "import json;[print(l,end='') for l in open('needle-training/data/rows-test.jsonl')]" > /tmp/test.jsonl
for m in base:/path/to/needle3.cact tuned:needle3-sales.cact; do
  NEEDLE=${m#*:} voice/Experiment/tools/run.sh /tmp/test.jsonl /tmp/out-${m%%:*}.jsonl "C1@0.4,C1+r@0.4" \
    voice/Experiment/designs/v10.json "--floors 0.4"
  python3 voice/Experiment/tools/score.py /tmp/test.jsonl /tmp/out-${m%%:*}.jsonl --split all --md /tmp/${m%%:*}.md
done
```

`C1@0.4` is Needle alone with the question's own label set, the cleanest view of what training changed; `C1+r@0.4` is the
PR 11 pipeline (word reading and safety scan first, Needle when the words find nothing).
