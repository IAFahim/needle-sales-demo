# Results, 10 Dec 2026 (cloud computer, CPU only)

Every line is made up (test profile Sam Rivera). Arms: `C1@0.4` is Needle alone with the question's own label set;
`C1+r@0.4` is the PR 11 pipeline (word reading and safety scan first, Needle only when the words find nothing).
Scored with `voice/Experiment/tools/score.py`, needle-cs pinned at fb51f0bf.

## Held-back lines (`data/rows-test.jsonl`, 4,412 lines, 806 safety)

| Model | Arm | Correct | Re-ask | Wrong | Safety recall | Safety missed |
|---|---|---|---|---|---|---|
| needle3.cact | C1+r@0.4 | 76.0% | 18.2% | 3.0% | 90.6% | 76 |
| run2 | C1+r@0.4 | 76.1% | 18.1% | 3.1% | 90.6% | 76 |
| needle3.cact | C1@0.4 | 17.9% | 78.8% | 1.1% | 40.4% | 480 |
| run2 | C1@0.4 | 18.1% | 78.4% | 1.2% | 40.2% | 482 |

## Role-play held lines (`data/test-sim-experiment.jsonl`, 6,939 lines, 1,374 safety)

| Model | Arm | Correct | Re-ask | Wrong | Safety recall | Safety missed |
|---|---|---|---|---|---|---|
| needle3.cact | C1+r@0.4 | 60.4% | 27.3% | 9.7% | 75.8% | 333 |
| run2 | C1+r@0.4 | 60.3% | 27.3% | 9.7% | 75.8% | 333 |
| needle3.cact | C1@0.4 | 24.0% | 72.2% | 2.6% | 39.0% | 838 |
| run2 | C1@0.4 | 24.0% | 72.0% | 2.7% | 38.9% | 839 |

Full tables: `base-*.md`, `run2-*.md`.

## What run2 was, and why it changed nothing

run2 (`runs/run2/`): LoRA rank 16 on q/k/v/gate/out, 800 balanced lines (`render.py --limit 800 --seed 11 --balance`),
1 epoch, 100 steps, batch 8, lr 3e-4, trained with `tools/finetune_shipped_bits.py` from the base rebuilt out of
needle3.cact. Loss went from 1.00 to about 0.9 and stayed noisy. That is about 3% of one pass over the training set, on
CPU, at 2-bit numerics.

- **Too little training.** 800 lines is a sliver of the 55,576. On CPU a step took 40 to 50 seconds, so nothing bigger
  fit in one night. The RTX 3060 recipe in the main README runs the whole set.
- **2-bit leaves an adapter little room.** At 2-bit a small weight change mostly rounds back to the same codes. The
  model only shifts where a whole group's scale moves or a code flips. The run1 attempt trained under W4 and its loss fell
  faster (0.99 to 0.69 in 32 steps), but a W4 file didn't run in needle-cs then (fixed since, below), and a W4 adapter
  rounds away at 2-bit.
- **Needle alone mostly re-asks.** With the shipped confidence head, most of its answers fall under the 0.4 floor (78%
  re-ask on the held-back lines). Teaching it which labels to choose doesn't lift that unless the confidence head is
  retrained too, and only the platform fine-tune (cactuscompute.com) does that.

## W4 files in needle-cs: found and fixed

A W4 export of the untouched base gave "not_one_call" on every line in needle-cs, on the AVX-512, AVX2 and no-VNNI
tiers alike, with or without the confidence head, while Python running the same W4 weights answered with one proper
call. The cause: needle-cs prepared projection activations in a hard-coded 2-bit layout, so every 4-bit projection
matrix read them wrong. The shipped file's 4-bit embedding and mHC matrices were not affected: their paths did not use
that 2-bit preparation. IAFahim/needle-cs#136 prepares the activations at the model's projection width. With it, the
untrained W4 file scores within half a point of needle3.cact (11 Dec results above), at about 18% more time per Needle
call on the training PC. Test file: `python3 tools/build_cact.py base.safetensors none needle3.cact w4.cact --w4-ls`,
then `tools/splice_head.py`.
