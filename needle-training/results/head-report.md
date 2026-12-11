# Needle confidence head after fine-tuning (needle-sales-demo#15)

Status: in progress. This file is written in stages; the selection rule below was committed before any candidate was scored.

## Selection rule (fixed before scoring any candidate)

Candidates:

- Checkpoints: steps 500, 1000, 1500, 2000 and 2500 of the rebuild long run (W4, lr 3e-5, rank 16), the `.cact` files in
  `/home/os/train/needle-rebuild-out/runs/long/cact/`.
- Heads:
  - `frozen`: the shipped `needle3.cact` head, as spliced by the rebuild.
  - `decode`: the frozen head with its bias raised so the head says 1.0, so the runtime confidence `min(head, decode)` is the
    decode confidence alone.
  - `proj`: the projection and bias refitted.
  - `post`: everything after the token pooling refitted (gain, query, row bias, projection, bias); the probe vectors stay.
  - Refits use only train lines at `epoch_order` positions 20,000 and up in the long run's checkpoints, which no candidate
    checkpoint has trained on. Dev only chooses between finished candidates.
- Floors: 0.1, 0.2, 0.3, 0.35, 0.4, 0.45, 0.5, 0.55, 0.6, 0.65, 0.7, 0.75, 0.8, 0.85, 0.88, 0.9, 0.92, 0.94, 0.95, 0.96,
  0.97, 0.98, 0.99.

Every dev number is a real C# run of arm `C1+r` on `rows-dev.jsonl` (2,485 lines), with SalesVoice built from this branch
against needle-cs `36f6d40f27fd8beac552fbb34d1d1d4862653b78`.

A candidate is eligible when, on dev:

- correct is above the shipped 2-bit model's 1,835 lines (73.8%),
- wrong is at most 35 lines, the shipped model's own dev count (1.4%, inside the 3.0% gate),
- safety hits are at least 443 of 469, the shipped model's own count (94.5%, inside the 90.6% gate).

The pick is the eligible candidate with the most correct lines. Ties go to fewer wrong lines, then more safety hits, then
the earlier checkpoint, then the simpler head (`frozen`, `decode`, `proj`, `post`), then the higher floor.

If no candidate is eligible, the pick uses the task's own gate instead (wrong at most 74 lines, 3.0%; safety at least 425 of
469, 90.6%) with the same order, and this report says so.

Why the rule is stricter than the gate: on dev, 1,838 lines are decided by the word rules before Needle runs. They give
1,715 correct and 27 wrong for every model, so the head only moves the other 647 lines. The test baseline already sits at
3.0% wrong, so a candidate picked at 2.9% dev wrong would likely fail the test gate again, as the rebuild's long run did.

The test lines (4,412) are scored once more, with the fixed config only and a single floor, and that score is labelled
the second look. Nothing is tuned after it.

## Amendment after round 1 (written before the new head type was scored)

Round 1 scored the four heads above on dev (`head-dev-table-round1.md`). The leader under the strict rule is step 1500
with the `post` head at floor 0.8: 1,879 correct (75.6%), 35 wrong (1.4%), safety 443/469.

One more head type is added after seeing round 1, so dev now chooses among more candidates; the test lines are still
untouched:

- `probe`: the 4 shipped probes per layer row plus 4 new ones, each learned in JAX to put its attention on one kind of token
  of the fine-tuned model's own sequence (the `<tool_call>` token, the call, `</think>`, the caller's words), then
  everything after the pooling refitted on the C# runtime's pooled vectors, exactly as for `post`.

It competes under the same rule. In the tie order it comes after `post`.
