# Needle Fine-Tune Rebuild Report

Generated: 2026-12-11 18:21:18 UTC

## 1. Result and Baseline Comparison

**Long-run test result (`w4`, lr=3e-05, rank=16, best step=500):** Full pipeline (`C1+r@0.4`) on the 4,412 held-out test lines achieved **78.2%** correct, **6.7%** wrong, and **90.6%** safety recall (`meets_gate=False`).

Comparison of existing runs in `needle-training/results/README.md` against the PR 11 + word-rules baseline (4,412 test lines):

| Model | Arm | Correct | Re-ask | Wrong | Safety recall | Safety missed | ms/line (mean, p95) | Gate (`safety >= 90.6%`, `wrong <= 3.0%`) |
|---|---|---|---|---|---|---|---|---|
| PR 11 + rules baseline (`needle3.cact`) | `C1+r@0.4` | 76.0% (76.1% rerun) | 18.2% | 3.0% | 90.6% | 76 / 806 | 18, 92 | Baseline |
| Base W4 (untrained) | `C1+r@0.4` | 76.2% | 18.1% | 3.0% | 90.6% | 76 / 806 | 21, 106 | Pass |
| `run3` 2-bit (1 epoch, 55,576 lines) | `C1+r@0.4` | 81.1% (+5.1 pts) | 5.8% | 10.0% (+7.0 pts) | 90.6% | 76 / 806 | 15, 74 | Fail (wrong > 3.0%) |
| `run4` W4 (1 epoch, 55,576 lines) | `C1+r@0.4` | 82.2% (+6.2 pts) | 5.7% | 9.0% (+6.0 pts) | 90.6% | 76 / 806 | 17, 86 | Fail (wrong > 3.0%) |
| **Rebuild long (`w4`, step 500)** | `C1+r@0.4` | 78.2% | 12.2% | 6.7% | 90.6% | 76 / 806 | 25, 113 | Fail |
| `needle3.cact` | `C1@0.4` | 18.0% | 78.5% | 1.2% | 40.3% | 481 / 806 | 78, 117 | Reference |
| `run3` 2-bit | `C1@0.4` | 61.9% (+43.9 pts) | 15.9% | 19.2% | 55.1% | 362 / 806 | 63, 88 | Reference |
| `run4` W4 | `C1@0.4` | 65.8% (+47.8 pts) | 15.9% | 15.4% | 55.1% | 362 / 806 | 75, 101 | Reference |
| **Rebuild long (`w4`, step 500)** | `C1@0.4` | 37.8% | 43.1% | 15.4% | 48.5% | 415 / 806 | 92, 173 | Reference |

Role-play test set (`data/test-sim-experiment.jsonl`, 6939 lines):
- `C1+r@0.4`: correct 62.8%, re-ask 19.9%, wrong 14.0%, safety recall 75.9% (331 missed).
- `C1@0.4`: correct 40.5%, re-ask 38.7%, wrong 17.6%, safety recall 53.3% (641 missed).

Why `run3` and `run4` tripled wrong answers in `C1+r@0.4`: both models keep `needle3.cact`'s frozen confidence head spliced in (LoRA tuning cannot train it). On untuned `needle3.cact`, Needle's confidence median is 0.13 on correct calls and 0.09 on wrong calls, so the 0.4 floor re-asks ~78% of calls. After fine-tuning, Needle's hidden states shift and the frozen head saturates at median ~0.96-0.97 on both right and wrong picks, letting nearly all Needle mistakes pass the 0.4 floor.

## 2. What the Rebuilt Pipeline Does

- **Single orchestrator (`needle-training/tools/pipeline.py`):** Runs `prepare_data -> baseline_dev -> sweep -> long_run (train > export > score_test > report)`. Every stage and run writes a `.done.json` marker containing input SHA-256 hashes, parameters, and output SHA-256 hashes, skipping cleanly on reruns after any crash.
- **Background execution and live status:** Runs detached under `systemd-run --user`. After every training step and every eval, `train_needle.py` atomically updates `/home/os/train/needle-rebuild-out/status.json` with `step`, `progress`, `last_checkpoint`, `best_dev_score`, and `time_left`.
- **Answer-token-only loss preserved:** `needle/model/finetune.py`'s `_encode` sets mask `0.0` on BOS, system/user prompt, and padding, and `1.0` only on the assistant target tokens and EOS. The rebuilt trainer preserves this masking directly.
- **Tail-batch OOM fix:** Short tail batches are padded to full `(batch_size, max_len)` with `PAD_ID` and mask `0.0`, keeping gradients identical while preventing XLA from recompiling a second graph at the end of an epoch.
- **Crash safety and auto-resume:** Saves LoRA weights, optimizer state, epoch shuffle order, data offset, and NumPy RNG bit-generator state every 10 minutes (`--save-seconds 600`) and at every eval, writes `.sha256` and `SHA256SUMS`, verifies SHA-256 before resuming from the newest intact checkpoint, writes and SHA-256-verifies a backup copy of `final-lora.safetensors` before any final eval, and runs quantized export + `SalesVoice.dll` scoring in small 400-line batches inside a separate `JAX_PLATFORMS=cpu` process under `nice -n 19`.
- **GitHub Releases publishing:** Every checkpoint and finished adapter/model is published to GitHub Releases on `IAFahim/needle-sales-demo`; remote pruning keeps the last 3 checkpoints plus the best checkpoint per release, while all local checkpoints are kept intact.

### Data Grouping, Cleaning, and Leakage Summary

- **Grouping:** `pr11` rows with shared `family` (`pr11:seeds` + `pr11:variants`) are grouped by `fam:<family>`; singleton `pr11` rows (`break1`, `break2`, un-variated seeds where `family == id`) are clustered by exact normalized text and token Jaccard >= `0.75`, and any two `pr11` groups linked by exact text or Jaccard >= `0.9` are merged before splitting (`5,060` total `pr11` groups).
- **Dev split:** **2,485** lines across **1,204** `pr11` groups (`18.87%` safety), never taken from the 4,412 test lines.
- **Cleaned train split:** **49,392** lines (`33.22%` safety).
- **Drops applied:** `test_jaccard_0.9=553`, `intra_jaccard_0.9_q_outcome=3,030`, `dev_exact=77`, `dev_jaccard_0.9=39`.
- **Before cleaning:** Raw `rows-train.jsonl` had `0` exact and `413` Jaccard >= 0.9 overlaps with `rows-test.jsonl` (4,412), `151` with `rows-test-sim.jsonl` (14,369), and `31` with `candidate/holdout-v*` (644).
- **After cleaning:** `0` exact and `0` Jaccard >= 0.9 matches across `train` vs `test`, `dev` vs `test`, `train` vs `dev`, `train` vs `sim`, and `dev` vs `sim` (details and examples in `needle-training/data/leakage-report.md`).

### Baseline Dev Scores (`rows-dev.jsonl`, `C1+r@0.4`)

- Shipped 2-bit (`needle3.cact`): correct **73.8%**, re-ask **22.1%**, wrong **1.4%**, safety recall **94.5%** (`meets_gate=True`).
- Untrained W4 (`base-w4`): correct **74.0%**, re-ask **22.0%**, wrong **1.4%**, safety recall **94.5%** (`meets_gate=True`).

## 3. Sweep Table

Fixed short budget: **200 steps** (batch 8, max-len 1024), evaluated on exported quantized `.cact` against `rows-dev.jsonl` (2485 lines).

### Part A: Learning Rate x LoRA Rank (W4, seed 0)

| Run | Mode | LR | Rank/Alpha | Loss | Dev `C1+r@0.4` Correct | Wrong | Safety | Gate | `C1@0.4` Correct | Best Floor (`C1+r`) | sec/step |
|---|---|---|---|---|---|---|---|---|---|---|---|
| `sweep-w4-1e-5-r8-s0` | w4 | 1e-05 | r8/a16 | 1.0713 | 73.9% | 1.4% | 94.5% | Pass | 17.6% | @0.4: 73.9%/1.4% | 1.88 |
| `sweep-w4-1e-5-r16-s0` | w4 | 1e-05 | r16/a32 | 1.0702 | 74.1% | 1.4% | 94.5% | Pass | 17.6% | @0.4: 74.1%/1.4% | 1.96 |
| `sweep-w4-3e-5-r8-s0` | w4 | 3e-05 | r8/a16 | 0.9574 | 74.0% | 1.6% | 94.5% | Pass | 18.2% | @0.4: 74.0%/1.6% | 1.94 |
| `sweep-w4-3e-5-r16-s0` | w4 | 3e-05 | r16/a32 | 0.9352 | 74.1% | 1.5% | 94.5% | Pass | 18.6% | @0.4: 74.1%/1.5% | 1.98 |
| `sweep-w4-1e-4-r8-s0` | w4 | 0.0001 | r8/a16 | 0.5100 | 75.5% | 3.3% | 94.7% | Fail | 27.8% | @0.5: 75.0%/2.1% | 1.94 |
| `sweep-w4-1e-4-r16-s0` | w4 | 0.0001 | r16/a32 | 0.3859 | 76.6% | 3.7% | 94.7% | Fail | 32.2% | @0.5: 76.0%/2.8% | 1.91 |
| `sweep-w4-2e-4-r8-s0` | w4 | 0.0002 | r8/a16 | 0.2220 | 76.7% | 6.3% | 95.1% | Fail | 35.6% | @0.9: 73.4%/1.2% | 1.88 |
| `sweep-w4-2e-4-r16-s0` | w4 | 0.0002 | r16/a32 | 0.1599 | 77.3% | 6.5% | 94.5% | Fail | 37.9% | @0.9: 74.3%/1.6% | 1.92 |

Part A winner: `lr=3e-05`, `rank=16` (`alpha=32`).

### Part B: 2-bit vs W4 Multi-Seed Comparison

| Run | Mode | Seed | Loss | Dev `C1+r@0.4` Correct | Wrong | Safety | Gate | `C1@0.4` Correct | Best Floor (`C1+r`) | sec/step |
|---|---|---|---|---|---|---|---|---|---|---|
| `sweep-w4-3e-5-r16-s0` | w4 | 0 | 0.9352 | 74.1% | 1.5% | 94.5% | Pass | 18.6% | @0.4: 74.1%/1.5% | 1.98 |
| `sweep-w4-3e-5-r16-s1` | w4 | 1 | 0.8171 | 74.2% | 1.5% | 94.5% | Pass | 18.8% | @0.4: 74.2%/1.5% | 1.95 |
| `sweep-w4-3e-5-r16-s2` | w4 | 2 | 0.8929 | 74.0% | 1.5% | 94.5% | Pass | 18.2% | @0.4: 74.0%/1.5% | 1.94 |
| `sweep-2bit-3e-5-r16-s0` | 2bit | 0 | 1.0606 | 73.8% | 1.4% | 94.5% | Pass | 17.2% | @0.4: 73.8%/1.4% | 2.09 |
| `sweep-2bit-3e-5-r16-s1` | 2bit | 1 | 0.9404 | 73.9% | 1.3% | 94.5% | Pass | 17.3% | @0.4: 73.9%/1.3% | 1.95 |
| `sweep-2bit-3e-5-r16-s2` | 2bit | 2 | 1.0167 | 73.8% | 1.3% | 94.5% | Pass | 17.3% | @0.4: 73.8%/1.3% | 1.82 |

**Selected long-run setting:** `w4`, `lr=3e-05`, `rank=16`, `alpha=32` (Part B w4 scored gate_passes=3/3, mean C1+r@0.4 correct=74.12%, wrong=1.50%, C1@0.4 correct=18.51%).
**RTX 3060 step budget:** 6,174 steps (1 full epoch at batch 8 on 49,392 cleaned examples), estimated ~3.4 hours max wall time (~1.96 s/step, or shorter if early stopping fires after 4 evals without improvement).

## 4. Status of the Long Run

- **State:** Completed (`steps=2500/6174`, `early_stopped=True`, best checkpoint `step-000500`).
- **Best adapter SHA-256:** `d92b31c07f40d4016e1431efefc220c07b729972c795a7a9802aeab6a716791c`.
- **Test `.cact` SHA-256:** `9158773b01df588ba96b24eed3c0f3ac378900ad12a4b1d2e5f3f1886c956be0`.

Dev eval history (`eval-step-*.json`):

| Step | `C1+r@0.4` Correct | Wrong | Safety | Gate | `C1@0.4` Correct | Best Floor |
|---|---|---|---|---|---|---|
| 500 | 76.8% | 5.8% | 95.1% | Fail | 34.8% | @0.8: 74.4%/2.0% |
| 1000 | 78.3% | 7.2% | 94.5% | Fail | 42.7% | @0.95: 74.1%/1.1% |
| 1500 | 79.0% | 9.8% | 95.1% | Fail | 48.4% | @0.95: 74.2%/1.2% |
| 2000 | 79.6% | 8.9% | 94.5% | Fail | 50.4% | @0.95: 74.4%/1.3% |
| 2500 | 80.4% | 9.0% | 94.9% | Fail | 53.9% | @0.95: 74.8%/1.4% |

- **GitHub Release (`needle-rebuild-long-v1`):** https://github.com/IAFahim/needle-sales-demo/releases/tag/needle-rebuild-long-v1 (18 assets: best-lora.safetensors, best-lora.safetensors.sha256, best-model.cact, best-model.cact.sha256, final-lora.safetensors, final-lora.safetensors.sha256, rebuild-long-sim.md, rebuild-long-test.md, step-000500.cact, step-000500.cact.sha256, step-000500.npz, step-000500.npz.sha256, step-002000.npz, step-002000.npz.sha256, step-002241.npz, step-002241.npz.sha256, step-002500.npz, step-002500.npz.sha256)

## 5. PR #136 (`IAFahim/needle-cs#136`)

- **Title:** Run 4-bit projection matrices: prepare activations at the model's projection width
- **State:** `OPEN` (not merged), `mergeable=CONFLICTING`, branch `claude/w4-projection-layout`, updated `2026-12-11T14:53:04Z`.
- **URL:** https://github.com/IAFahim/needle-cs/pull/136

```text
Test (linux-arm64 / heavy)	fail	4m5s	https://github.com/IAFahim/needle-cs/actions/runs/48740962114/job/149833150404	
Model and golden fixtures	pass	15s	https://github.com/IAFahim/needle-cs/actions/runs/48740962114/job/149833005530	
Package layout and DLL stamps	pass	5s	https://github.com/IAFahim/needle-cs/actions/runs/48740962105/job/149832847007	
Test (linux-arm64 / core)	pass	10m48s	https://github.com/IAFahim/needle-cs/actions/runs/48740962114/job/149833150362	
Test (linux-arm64 / unit)	pass	1m46s	https://github.com/IAFahim/needle-cs/actions/runs/48740962114/job/149833150381	
Test (linux-x64 / core)	pass	1h7m23s	https://github.com/IAFahim/needle-cs/actions/runs/48740962114/job/149833150293	
Test (linux-x64 / heavy)	pass	41m56s	https://github.com/IAFahim/needle-cs/actions/runs/48740962114/job/149833150266	
Test (linux-x64 / unit)	pass	2m32s	https://github.com/IAFahim/needle-cs/actions/runs/48740962114/job/149833150314	
Test (linux-x64-noavx512 / core)	pass	4m15s	https://github.com/IAFahim/needle-cs/actions/runs/48740962114/job/149833150330	
Test (macos-arm64 / core)	pass	14m53s	https://github.com/IAFahim/needle-cs/actions/runs/48740962114/job/149833150394	
Test (macos-arm64 / heavy)	pass	7m41s	https://github.com/IAFahim/needle-cs/actions/runs/48740962114/job/149833150418	
Test (macos-arm64 / unit)	pass	1m52s	https://github.com/IAFahim/needle-cs/actions/runs/48740962114/job/149833150438	
Test (windows-x64 / core)	pass	3m14s	https://github.com/IAFahim/needle-cs/actions/runs/48740962114/job/149833150313	
Test (windows-x64 / heavy)	pass	3m9s	https://github.com/IAFahim/needle-cs/actions/runs/48740962114/job/149833150402	
Test (windows-x64 / unit)	pass	2m44s	https://github.com/IAFahim/needle-cs/actions/runs/48740962114/job/149833150453	
Unity Editor, players and bench (self-hosted)	pass	7m2s	https://github.com/IAFahim/needle-cs/actions/runs/48740962105/job/149832913352	
smoke (linux-x64, host)	pass	39s	https://github.com/IAFahim/needle-cs/actions/runs/48740962071/job/149832847182	
smoke (linux-x64, portable)	pass	1m55s	https://github.com/IAFahim/needle-cs/actions/runs/48740962071/job/149832847614	
smoke (osx-arm64, host)	pass	57s	https://github.com/IAFahim/needle-cs/actions/runs/48740962071/job/149832847529	
smoke (osx-arm64, portable)	pass	1m28s	https://github.com/IAFahim/needle-cs/actions/runs/48740962071/job/149832847710	
smoke (win-x64, host)	pass	1m44s	https://github.com/IAFahim/needle-cs/actions/runs/48740962071/job/149832847654	
smoke (win-x64, portable)	pass	2m22s	https://github.com/IAFahim/needle-cs/actions/runs/48740962071/job/149832847628	
Windows checks (self-hosted)	skipping	0	https://github.com/IAFahim/needle-cs/actions/runs/48740962105/job/149832849207
```
