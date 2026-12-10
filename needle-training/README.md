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
