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

Render the training set and train (all 55,576 lines, 2 epochs; drop `--limit` or raise it as you like):

```bash
cd needle-sales-demo
python3 needle-training/tools/render.py needle-training/data/rows-train.jsonl /tmp/needle-train.jsonl
needle finetune /tmp/needle-train.jsonl --checkpoint checkpoints/needle3.safetensors \
  --epochs 2 --batch-size 8 --lr 1e-4 --lora-rank 16 --lora-alpha 32 --max-len 1024 --val-split 0.02 \
  --seed 0 --out needle-sales-lora.safetensors
```

If 12 GB runs out of memory, use `--batch-size 4`. Then merge it into a `.cact` the C# runtime loads. `needle build --lora`
works where Hugging Face is reachable; `tools/build_cact.py` does the same with no download:

```bash
python3 needle-training/tools/build_cact.py checkpoints/needle3.safetensors needle-sales-lora.safetensors \
  /path/to/needle3.cact needle3-sales.cact
```

Local LoRA tuning leaves the confidence head untrained, so the build drops it and the C# runtime falls back to the decode
probability for confidence.

Where Hugging Face can't be reached, rebuild the base from the shipped archive instead of downloading it:
`python3 needle-training/tools/cact_to_checkpoint.py needle3.cact needle3-from-cact.safetensors` (the 2-bit weights,
dequantized; that is what the runtime computes with).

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
