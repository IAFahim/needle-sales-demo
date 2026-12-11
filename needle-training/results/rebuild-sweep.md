# Needle Rebuild Sweep Results

Budget: 200 steps per run, batch 8, scored on exported quantized `.cact` against `rows-dev.jsonl` (2485 lines).

## Part A: W4 Learning Rate x LoRA Rank (seed 0)

| Run | LR | Rank/Alpha | Loss | `C1+r@0.4` Correct | Wrong | Safety | Gate | `C1@0.4` Correct | Best Floor | sec/step | Model SHA-256 |
|---|---|---|---|---|---|---|---|---|---|---|---|
| `sweep-w4-1e-5-r8-s0` | 1e-05 | r8/a16 | 1.0713 | 73.9% | 1.4% | 94.5% | Pass | 17.6% | @0.4: 73.9%/1.4% | 1.88 | `2b2d1e60b758` |
| `sweep-w4-1e-5-r16-s0` | 1e-05 | r16/a32 | 1.0702 | 74.1% | 1.4% | 94.5% | Pass | 17.6% | @0.4: 74.1%/1.4% | 1.96 | `52353743c059` |
| `sweep-w4-3e-5-r8-s0` | 3e-05 | r8/a16 | 0.9574 | 74.0% | 1.6% | 94.5% | Pass | 18.2% | @0.4: 74.0%/1.6% | 1.94 | `7c0b5b90f649` |
| `sweep-w4-3e-5-r16-s0` | 3e-05 | r16/a32 | 0.9352 | 74.1% | 1.5% | 94.5% | Pass | 18.6% | @0.4: 74.1%/1.5% | 1.98 | `6cef99c0c157` |
| `sweep-w4-1e-4-r8-s0` | 0.0001 | r8/a16 | 0.5100 | 75.5% | 3.3% | 94.7% | Fail | 27.8% | @0.5: 75.0%/2.1% | 1.94 | `46f1428c90c6` |
| `sweep-w4-1e-4-r16-s0` | 0.0001 | r16/a32 | 0.3859 | 76.6% | 3.7% | 94.7% | Fail | 32.2% | @0.5: 76.0%/2.8% | 1.91 | `50be13efd2f4` |
| `sweep-w4-2e-4-r8-s0` | 0.0002 | r8/a16 | 0.2220 | 76.7% | 6.3% | 95.1% | Fail | 35.6% | @0.9: 73.4%/1.2% | 1.88 | `99e7f2a3b213` |
| `sweep-w4-2e-4-r16-s0` | 0.0002 | r16/a32 | 0.1599 | 77.3% | 6.5% | 94.5% | Fail | 37.9% | @0.9: 74.3%/1.6% | 1.92 | `9d546e4e415a` |

Part A Winner: `lr=3e-05`, `rank=16`.

## Part B: 2-bit vs W4 across Seeds 0, 1, 2

| Run | Mode | Seed | Loss | `C1+r@0.4` Correct | Wrong | Safety | Gate | `C1@0.4` Correct | Best Floor | sec/step | Model SHA-256 |
|---|---|---|---|---|---|---|---|---|---|---|---|
| `sweep-w4-3e-5-r16-s0` | w4 | 0 | 0.9352 | 74.1% | 1.5% | 94.5% | Pass | 18.6% | @0.4: 74.1%/1.5% | 1.98 | `6cef99c0c157` |
| `sweep-w4-3e-5-r16-s1` | w4 | 1 | 0.8171 | 74.2% | 1.5% | 94.5% | Pass | 18.8% | @0.4: 74.2%/1.5% | 1.95 | `f75b871f0b7d` |
| `sweep-w4-3e-5-r16-s2` | w4 | 2 | 0.8929 | 74.0% | 1.5% | 94.5% | Pass | 18.2% | @0.4: 74.0%/1.5% | 1.94 | `67b6d831f792` |
| `sweep-2bit-3e-5-r16-s0` | 2bit | 0 | 1.0606 | 73.8% | 1.4% | 94.5% | Pass | 17.2% | @0.4: 73.8%/1.4% | 2.09 | `a7eeade5b614` |
| `sweep-2bit-3e-5-r16-s1` | 2bit | 1 | 0.9404 | 73.9% | 1.3% | 94.5% | Pass | 17.3% | @0.4: 73.9%/1.3% | 1.95 | `d556de2a10be` |
| `sweep-2bit-3e-5-r16-s2` | 2bit | 2 | 1.0167 | 73.8% | 1.3% | 94.5% | Pass | 17.3% | @0.4: 73.8%/1.3% | 1.82 | `6c25328821e8` |

Long-run selection: `w4`, `lr=3e-05`, `rank=16` (Part B w4 scored gate_passes=3/3, mean C1+r@0.4 correct=74.12%, wrong=1.50%, C1@0.4 correct=18.51%).
Long-run budget: 6,174 steps (~3.35 hours at 1.96 s/step).
