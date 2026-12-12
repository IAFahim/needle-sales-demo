# Needle confidence head after fine-tuning (needle-sales-demo#15)

The fixed config (step 1500, refitted `post` head, floor 0.8) passes on dev and fails both second-look test gates.
It has 135 wrong where at most 132 are allowed and 730 safety hits where at least 731 are required. It gets 77.1%
correct on the test lines. The shipped model gets 76.1% correct, 134 wrong, and 730/806 safety hits.
The selection rule was committed before candidate scoring, and the fixed config was pushed (`6d9353d`) before the test run.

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
- Harness used for scoring at `129a318`:
  - `voice/bin/Release/net10.0/SalesVoice.dll`, sha256
    `1b4f68af0957cdef5b164570d3d573c1d07228eb825255b5356d0e4b50d81906`.
  - `Needle.Inference.dll`, built from needle-cs `36f6d40f27fd8beac552fbb34d1d1d4862653b78`, sha256
    `171550cad24d3c64278d59474746f1576bd3c5a66982e510664645c28852570b`.
  - Design `voice/Experiment/designs/v10.json`, sha256 `568e597bffd75cf1fe21bc37f46c587e7f9afe4009f955e083473927bacc77d7`.
  - `head_features.py` now rejects old score caches without input fingerprints and caches whose fingerprints do not match the scoring inputs.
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

## Second look on the test lines

The 4,412 test lines were scored once with the fixed config, after `6d9353d` was pushed, with the one command above. This
is the second look. Nothing was tuned after it. Tables: `head-second-look-test.md`.

| Model and arm | Correct | Re-ask | Review | Wrong | Safety |
|---|---|---|---|---|---|
| Shipped `needle3.cact`, `C1+r@0.4` (stored run) | 3,356 (76.1%) | 801 | 121 | 134 (3.04%) | 730/806 (90.57%) |
| Rebuild step 500, frozen head, `C1+r@0.4` (first look) | 3,448 (78.2%) | 537 | 132 | 295 (6.69%) | 730/806 (90.57%) |
| Rebuild step 500, frozen head, `C1+r@0.8` (first look) | 3,373 (76.5%) | 744 | 121 | 174 (3.94%) | 730/806 (90.57%) |
| **Step 1500, refitted `post` head, `C1+r@0.8` (second look)** | **3,402 (77.1%)** | 751 | 124 | **135 (3.06%)** | **730/806 (90.57%)** |

- Against the shipped model: 46 more correct lines (+1.0 point), 1 more wrong line, and the same 730 safety lines hit (the
  same set of lines). Dev showed the same pattern: 44 more correct, the same 35 wrong.
- The refitted head removes most of the extra wrong answers that fine-tuning brought. With the frozen head, the fine-tuned
  model (step 500) gave 295 wrong at 0.4 and 174 at 0.8. Step 1500 with the refitted head gives 135.
- The gate in the rebuild's code is wrong at most 0.030 and safety at least 0.906, unrounded. The second look misses
  both: 135 wrong lines where 132 are allowed, and 730/806 is 0.9057. The shipped model misses the same check: 134 wrong
  and 730/806. The 3.0% and 90.6% in the task are its rounded numbers. Rounded to one decimal, the second look is 3.1%
  wrong.

## Method in short

1. Labels: train lines that no checkpoint saw (`epoch_order` 20,000 and up in the long run). Each Needle call is run in C#
   twice: once forced to answer (floor 0) and once forced to re-ask (floor 1.01). The label says whether answering helped
   or hurt.
2. Inputs: the C# runtime's own pooled head inputs, dumped per call (`--head-dump`). The fit sees exactly what the C# head
   sees.
3. Fit: JAX, with the 4-bit fake quantization the `.cact` stores.
   - `proj` refits the projection and bias.
   - `post` refits gain, query, row bias, projection and bias.
   - `probe` adds 4 learned probes per layer row, then refits like `post`.
   - The neutral-line weight is chosen on a group-held validation split of train. Resumable checkpoints are saved every
     5 epochs.
4. Selection on dev only: real C# runs of `C1+r`, under the rule committed before scoring.
5. Test: one second look with the fixed config.

## Output paths

All under `/home/os/train/needle-head-out`:

- `data/` holds the unseen train lines.
- `features/` holds the C# head inputs and the forced accept and reject runs.
- `fits/` holds the fitted heads and their checkpoints.
- `cact/` holds the candidate `.cact` files; the fixed one is `cact/step-001500-post.cact`.
- `scores/` holds the dev runs.
- `second-look/test/` holds the test run (`results.jsonl` sha256
  `83a70a531325e0ea9c71084611f01ba1a5f0fa309fae2c6727e40bd198e6f13c`).
- `check/round2-regress/` holds the equality checks.
- `logs/` holds `probe.log`, `probe2.log`, `probe2-gpu.csv` and `second-look.log`.

Code: `needle-training/tools/head_*.py`. Every number above uses needle-cs `36f6d40f27fd8beac552fbb34d1d1d4862653b78`.

## Not verified

- The shipped model's test numbers come from a stored run (`~/train/scores/needle/base-shipped-test.jsonl`). They were not
  rescored on needle-cs 36f6d40, so the test lines got only this one more look. On dev, the shipped model was rescored on
  36f6d40, and its numbers match the rebuild's exactly.
- The fixed config needs a needle-cs that runs 4-bit `.cact` files. It was scored on 36f6d40, an earlier commit of
  IAFahim/needle-cs#136, which is still open; that PR's head has moved on since. It was not rescored on the newer head.
- Without `XLA_FLAGS=--xla_gpu_deterministic_ops=true`, a refit gives a slightly different head (1,866 to 1,879 dev
  correct at 0.8). The fixed head file is pinned by its sha256.
- The ms/line column in `head-second-look-test.md` does not measure latency: 10 shards ran in parallel at nice 19.
- Only `C1+r` on the dev and test lines was scored. The role-play set (`test-sim-experiment.jsonl`) and the voice app were
  not run with the new head.
