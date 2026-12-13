# Results, 11 Dec 2026 (trained on Colab A100s, scored on the RTX 3060 PC)

Two fine-tunes on all 55,576 lines:
- **run3 (2-bit):** shipped widths, `runs/run3/`.
- **run4 (4-bit, W4):** `runs/run4/`.

Both learned the labels, so far fewer lines are re-asked. But wrong answers rose about threefold in the full pipeline (`C1+r`), and safety recall there did not change. Neither is ready to replace needle3.cact yet.

## Held-back lines (`data/rows-test.jsonl`, 4,412 lines, 806 safety)

| Model | Arm | Correct | Re-ask | Wrong | Safety recall | Safety missed | ms/line (mean, p95) |
|---|---|---|---|---|---|---|---|
| needle3.cact | C1+r@0.4 | 76.1% | 18.2% | 3.0% | 90.6% | 76 | 18, 92 |
| base W4 (untrained) | C1+r@0.4 | 76.2% | 18.1% | 3.0% | 90.6% | 76 | 21, 106 |
| run3 2-bit | C1+r@0.4 | 81.1% | 5.8% | 10.0% | 90.6% | 76 | 15, 74 |
| run4 W4 | C1+r@0.4 | 82.2% | 5.7% | 9.0% | 90.6% | 76 | 17, 86 |
| needle3.cact | C1@0.4 | 18.0% | 78.5% | 1.2% | 40.3% | 481 | 78, 117 |
| base W4 (untrained) | C1@0.4 | 18.3% | 78.3% | 1.2% | 40.8% | 477 | 91, 133 |
| run3 2-bit | C1@0.4 | 61.9% | 15.9% | 19.2% | 55.1% | 362 | 63, 88 |
| run4 W4 | C1@0.4 | 65.8% | 15.9% | 15.4% | 55.1% | 362 | 75, 101 |

## Role-play lines (`data/test-sim-experiment.jsonl`, 6,939 lines, 1,374 safety)

| Model | Arm | Correct | Re-ask | Wrong | Safety recall | Safety missed | ms/line (mean, p95) |
|---|---|---|---|---|---|---|---|
| needle3.cact | C1+r@0.4 | 60.3% | 27.3% | 9.8% | 75.8% | 333 | 24, 96 |
| base W4 (untrained) | C1+r@0.4 | 60.3% | 27.3% | 9.7% | 75.8% | 333 | 28, 110 |
| run3 2-bit | C1+r@0.4 | 68.2% | 10.8% | 17.4% | 76.2% | 327 | 21, 80 |
| run4 W4 | C1+r@0.4 | 69.8% | 10.3% | 16.2% | 76.2% | 327 | 22, 86 |
| needle3.cact | C1@0.4 | 23.8% | 72.3% | 2.6% | 38.8% | 841 | 77, 117 |
| base W4 (untrained) | C1@0.4 | 23.4% | 72.6% | 2.7% | 39.4% | 832 | 91, 131 |
| run3 2-bit | C1@0.4 | 59.6% | 15.8% | 20.6% | 56.3% | 601 | 67, 94 |
| run4 W4 | C1@0.4 | 63.9% | 13.7% | 18.4% | 56.2% | 602 | 73, 102 |

Full tables: `run3-2bit-*.md`, `run4-w4-*.md`, `base-w4-*.md`; needle3.cact as before in `base-*.md`.

## What it means

- **Full pipeline (`C1+r`).** Correct answers rose 5.0 points (2-bit) and 6.1 points (W4) on the held-back lines. Re-asks fell from 18.2% to under 6%. Wrong answers rose from 3.0% to 10.0% and 9.0%. Safety recall stayed at 90.6%: the same 76 safety lines are missed, because the word scan catches the rest before Needle is asked.
- **Needle alone (`C1`).** Correct answers went from 18% to 62% (2-bit) and 66% (W4), and safety recall from 40% to 55%. Wrong answers went from 1.2% to 19.2% and 15.4%.
- **Why wrong answers rise.** Each model carries needle3.cact's confidence head, spliced in, because local tuning can't train it. The 0.4 floor was set for the untuned model. The tuned models clear the floor far more often, and so do their wrong picks. This was not tested here; it is the likely cause.
- **Next steps:**
  - tune the floor on the dev split, never on these test lines;
  - or retrain the head;
  - then compare again. For a sales call a wrong answer costs more than a re-ask.
- **W4 against 2-bit.** W4 is a little better: 1.1 points more correct and 1.0 point fewer wrong on the held-back lines. Each Needle call takes about 18% longer on this PC: 75 against 63 ms mean for `C1` on the held-back lines, and 91 against 78 ms for the untrained files. A W4 file also needs IAFahim/needle-cs#136.
- **Timing caveat.** The ms/line numbers were taken while a training run used the GPU and part of the CPU. Compare them only within one table.

## Settings and files

| | run3 2-bit | run4 W4 |
|---|---|---|
| Lines, epochs, steps | 55,576, 1, 6,809 | same |
| Batch, lr, LoRA, max-len, seed | 8, 2e-4, r16/a32, 1024, 0 | same |
| Base | `checkpoints/needle3-from-cact.safetensors` | same |
| Trainer | `tools/finetune_resumable.py --shipped-bits` (the `tools/finetune_shipped_bits.py` patch, checkpoints every 400 steps) | plain `needle finetune` |
| GPU | Colab A100 40 GB, second account | Colab A100 40 GB |
| Final loss, validation loss | 0.0152 at step 6,800; validation not run (see below) | 0.0118, 0.0186; 887/1,111 held-out calls exact |
| Adapter sha256 | `bc781905505e48c04706f93f1d20ffa76bc5a5b04a4b9a25a7b657d79806631a` | `7c1b023628c6efb6f3e427ebd7ecd9f3495ae020e91d2b8043628c76c7451dfb` |
| Model file sha256 (not committed) | `needle-2bit-e1.cact` `0070ba9a93481f181702cc5b1ed8eb4e1bb63221b4580351da15890c9fbbc363` | `needle-w4-e1.cact` `1e1c6895740545bf546e7037d331c86d1e53b18e4168815c73b5e9d3822769bf` |
| Rebuild | `~/train/tools/needle_post.sh needle-2bit-e1 <adapter> 2bit` | `~/train/tools/needle_post.sh needle-w4-e1 <adapter> w4` |

Both model files carry needle3.cact's confidence head. Run one in the voice app with `SALESVOICE_NEEDLE_SHA256` set to its hash.

What went wrong on the way:
- **The local 2-bit run on the RTX 3060** ran out of GPU memory at step 6,800 of 6,809. The last batch holds one line, and compiling for its new shape needed memory the 12 GB card no longer had. That trainer kept no checkpoints, so the run was lost.
- **The A100 rerun** finished all steps and saved its final checkpoint. It then ran out of memory compiling the validation step, before the adapter was written. The adapter was written on the CPU from that checkpoint (`runs/run3/export.log`). The trainer now writes the adapter before validation.
- **The first W4 A100 session** was reclaimed by Colab and lost. A kernel keeper now holds the session.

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
