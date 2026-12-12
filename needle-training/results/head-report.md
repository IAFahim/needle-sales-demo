# Needle confidence head after fine-tuning (needle-sales-demo#15)

Status: config fixed on dev (round 2); the test second look comes after this commit. This file is written in stages; the
selection rule below was committed before any candidate was scored.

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

## Round 2: probe head (written after the dev runs, before any test line)

Round 1's probe stage ran out of GPU memory. `head_fit` copied the masked train rows to the card again for each neutral
weight (6,944 x 168 x 768 fp32, 3.34 GiB) while the last copy was still held (`logs/probe.log`).

- Fix (`5092296`): the train rows go to the GPU once, and every batch and validation chunk is gathered by index.
- Same result: with `XLA_FLAGS=--xla_gpu_deterministic_ops=true`, the old and the new code give bit-identical heads for
  step 1500 `post` (all three neutral weights). `proj` is bit-identical even without the flag. Runs:
  `/home/os/train/needle-head-out/check/round2-regress`.
- Before: out of memory at step 1500. After: all five steps in 43 min, card peak 8,881 MiB of 12,288 (about 545 MiB of it
  is the desktop). Logs: `logs/probe2.log`, `logs/probe2-gpu.csv`.

Probe head on dev, best eligible floor per checkpoint (real C# runs). AUC is on the dev Needle calls where answering or
re-asking changes the result.

| Step | Floor | Correct | Wrong | Safety | AUC probe / post / frozen |
|---|---|---|---|---|---|
| 500 | - | - | - | - | 0.711 / 0.706 / 0.554 |
| 1000 | 0.85 | 1,855 (74.6%) | 30 (1.2%) | 443/469 | 0.725 / 0.713 / 0.605 |
| 1500 | 0.85 | 1,867 (75.1%) | 32 (1.3%) | 443/469 | 0.761 / 0.756 / 0.618 |
| 2000 | 0.85 | 1,862 (74.9%) | 31 (1.2%) | 443/469 | 0.727 / 0.704 / 0.624 |
| 2500 | 0.85 | 1,862 (74.9%) | 31 (1.2%) | 443/469 | 0.711 / 0.692 / 0.611 |

The probe head ranks right picks above wrong ones a little better than `post` at every step, but on the committed floors
none beats the round 1 leader. The pick under the rule is unchanged: step 1500, `post`, floor 0.8.

The full table has 575 candidates (5 checkpoints x 5 heads x 23 floors): `head-dev-table-round2.md`. The pick:
`head-dev-pick-round2.json`.

Also tried, not in the table:

- Three trial fits at step 500 in round 1 (`proj` on labelled lines only, then `proj` and `post` with the neutral-weight
  choice). They ran while the fit code was being written, before the fit stage, and were checked only with the numpy
  copy of the C# decision on dev. Best eligible: `proj` on labelled lines only @0.8, 1,836 correct, 31 wrong. The other
  two have no eligible floor.
- One earlier probe design for step 1500 (`probe-trial/`). It was never scored.

The fit does not repeat on the GPU without the deterministic flag. Four fits of the pick's head land between 1,866 and
1,879 correct at 0.8 on dev, with 33 to 35 wrong (numpy copy of the C# decision). Round 1's head is the best of those four.
Its 1,879 is a real C# number for that exact head file, but part of its lead over the other candidates is noise.

## Fixed config (pushed before the test second look)

- Checkpoint: the rebuild long run (W4, lr 3e-5, rank 16) at step 1500.
  - Adapter `/home/os/train/needle-rebuild-out/runs/long/adapters/adapter-step-001500.safetensors`, sha256
    `4013548926b6a7a95ce48ee53b45e0f974e2503f767fb69e762df10d919e2064`.
  - Its `.cact` `/home/os/train/needle-rebuild-out/runs/long/cact/step-001500.cact`, sha256
    `72bd9b198d8d817585a419d8e23577701c0e255fb29c16cc9ac53ec2ad30f7e3`.
- Head: the `post` refit `/home/os/train/needle-head-out/fits/step-001500-post/head.npz`, sha256
  `93c1ef6e2cc84c4e3ff96920f2ec0c2f47cdc3fe25aab2b8f87ce26dc29b99b9`. It is written into
  `/home/os/train/needle-head-out/cact/step-001500-post.cact`, sha256
  `871335b410be72edab3a4221e89dbc34ce77553cd31c5eb7fc33de3f570e0363`.
- Floor: 0.8 in arm `C1+r`. The word rules go first. Needle's call is used when `min(head, decode)` is at least 0.8;
  otherwise the caller is asked again.
- Dev: 1,879 correct (75.6%), 504 re-ask, 67 review, 35 wrong (1.4%), safety 443/469 (94.5%).
- Harness:
  - `voice/bin/Release/net10.0/SalesVoice.dll` from this branch, sha256
    `1b4f68af0957cdef5b164570d3d573c1d07228eb825255b5356d0e4b50d81906`.
  - `Needle.Inference.dll`, built from needle-cs `36f6d40f27fd8beac552fbb34d1d1d4862653b78`, sha256
    `171550cad24d3c64278d59474746f1576bd3c5a66982e510664645c28852570b`.
  - Design `voice/Experiment/designs/v10.json`, sha256 `568e597bffd75cf1fe21bc37f46c587e7f9afe4009f955e083473927bacc77d7`.
- Test lines: `needle-training/data/rows-test.jsonl`, 4,412 lines, sha256
  `6c10bc2405becf4d58de441a0da83080703528b08cc4411fa39b57fa07ffb686`. This is the same file the rebuild scored (`test_ds` in
  its `long_score_test.done.json`).
- The one test command, at floor 0.8 only:

  ```
  python needle-training/tools/head_features.py --cact /home/os/train/needle-head-out/cact/step-001500-post.cact \
    --rows needle-training/data/rows-test.jsonl --out-dir /home/os/train/needle-head-out/second-look/test --floors 0.8 --shards 10
  ```

- To compare: the shipped `needle3.cact` at `C1+r@0.4` on test gets 76.0% correct, 3.0% wrong and 90.6% safety
  (`base-test.md`). The gate: wrong at most 3.0%, safety at least 90.6%.
- Nothing is tuned after the second look. Whatever it shows goes into this report.
