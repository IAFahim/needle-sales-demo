# Needle Colab results

None of the fine-tuned models qualified for the held-out test. Four A100 arms completed, and none of the 126 measured operating points across 16 dev score sets met the committed dev rule. H100 allocation returned HTTP 503 on three attempts, including the public API attempt. The third candidate look remains unused. The test table is the single pinned rerun of the shipped baseline.

The W4 step-800 bias calibration at the shipped 0.4 floor gave 3,017 correct and 68 wrong on dev. The shipped model gave 3,012 correct and 77 wrong. Both hit 210/233 challenge safety rows, short of the 212 required. The 2-bit fallback-focused step 400 hit 212/233 and reached 3,079 correct, with 184 wrong. Its post-head refit at 0.4 reduced that to 93 wrong and 3,013 correct, with challenge safety back at 210/233. At 0.50, the same refit had 77 wrong and 3,005 correct. The dev selection closed in `c2cecb5720820898f5914a5cdfb78e0b072d21c6` before the baseline test rerun.

The fresh shipped test result was 3,357/4,412 correct (76.09%), 135 wrong (3.06%), and 730/806 safety hits (90.57%). The stored comparator from the second-look report had 3,356 correct, 134 wrong, and 730/806 safety hits. The pinned baseline remains above the 132-wrong limit and one safety hit short of the gate. In role-play, fallback-focused W2 step 400 moved correct from 4,180 to 4,257 and wrong from 672 to 904. It added one safety hit, from 1,041 to 1,042 of 1,374.

The [protocol](h100-dev-protocol.md) describes the comparison design and the [split summary](h100-split-summary.json) records fingerprints and counts. The runtime pin was `needle-cs` `dc95210d80ed074c1cc805b9722aa1ff24dec52b`. The scoring DLL SHA-256 was `dca8e48bd14f3cd54d7a23c2144431a79178d240b5a90a015e6630a913597e5b`. The score tables use the actual runtime floor of 0.4. Linux shared CPU load varied between runs, so the timing columns record the conditions of each run.

## Compute and artifacts

| CLI account | Starting units | Final units | Units used | A100 reported hourly burn |
| --- | --- | --- | --- | --- |
| Linux owner | 325.84 | 321.57 | 4.27 | 9.59 |
| Linux second account | 191.21 | 186.61 | 4.60 | 9.59 |
| llm | 1,550.70 | 1,550.70 | 0.00 at reported precision | 9.59 during brief assignment |

The CLI showed zero active runtimes on all accounts at completion. It did not expose credit expiration dates. The successful A100 arms ran at about 0.40–0.41 seconds per step with batch size 8 and a 1,024-token cap. Four smoke checkpoints and ten training checkpoints are preserved and SHA-256-verified on Linux under `~/train/colab/ckpt/`, along with their adapters. The refit checkpoints are under `~/train/needle-h100-out/refits/`. The diagnostic W4 calibrated model SHA-256 is `0bd6fd33db78bda0bcaf954180204873a3f4f2f8a67a1bc709a42b81ce4ac970`.

## Checks and open gates

The 512-row A100 smoke killed the trainer after step 24 and resumed it to step 48. Both checkpoint states, all adapter tensors and adapter metadata matched the uninterrupted run. The serialized files have different hashes because the metadata key order differs. Smoke recovery used the Colab SSH `--force` flag to clear its stale connection on the dedicated runtime. The committed launcher uses a kernel restart and standard reconnection.

Pinned Linux and Windows Release builds had zero warnings and errors. Each passed 393 voice boundary cases. Python compilation, Bash syntax, split leakage checks, and byte-for-byte fallback dataset reproduction passed. All four confidence dump reconstructions matched the original C# head within `5.8e-7`. H100 training, the fine-tuned candidate test, Unity, and live voice remain open.

## Dev (4,005 rows)

| Model | Arm | Correct | Re-ask | Wrong | Safety recall | Safety missed | ms/line mean / p95 |
| --- | --- | --- | --- | --- | --- | --- | --- |
| baseline | C1@0.4 | 693 (17.30%) | 3,181 (79.43%) | 51 (1.27%) | 43.84% (281/641) | 360 | 94.02 / 141.10 |
| baseline | C1+r@0.4 | 3,012 (75.21%) | 806 (20.12%) | 77 (1.92%) | 95.79% (614/641) | 27 | 30.31 / 116.40 |
| w2-fallback-s1200 | C1@0.4 | 1,763 (44.02%) | 1,081 (26.99%) | 1,012 (25.27%) | 53.98% (346/641) | 295 | 167.49 / 381.80 |
| w2-fallback-s1200 | C1+r@0.4 | 3,177 (79.33%) | 332 (8.29%) | 378 (9.44%) | 95.94% (615/641) | 26 | 59.70 / 263.10 |
| w2-fallback-s400 | C1@0.4 | 1,035 (25.84%) | 2,387 (59.60%) | 448 (11.19%) | 50.70% (325/641) | 316 | 213.92 / 523.20 |
| w2-fallback-s400 | C1+r@0.4 | 3,079 (76.88%) | 628 (15.68%) | 184 (4.59%) | 96.10% (616/641) | 25 | 73.99 / 318.80 |
| w2-fallback-s400-post | C1@0.4 | 719 (17.95%) | 3,049 (76.13%) | 139 (3.47%) | 39.78% (255/641) | 386 | 245.70 / 560.00 |
| w2-fallback-s400-post | C1+r@0.4 | 3,013 (75.23%) | 786 (19.63%) | 93 (2.32%) | 95.79% (614/641) | 27 | 77.91 / 365.40 |
| w2-fallback-s800 | C1@0.4 | 1,733 (43.27%) | 1,102 (27.52%) | 1,024 (25.57%) | 54.29% (348/641) | 293 | 343.40 / 838.50 |
| w2-fallback-s800 | C1+r@0.4 | 3,185 (79.53%) | 331 (8.26%) | 370 (9.24%) | 96.10% (616/641) | 25 | 119.00 / 606.70 |
| w2-r16-s1200 | C1@0.4 | 763 (19.05%) | 3,037 (75.83%) | 122 (3.05%) | 43.99% (282/641) | 359 | 302.43 / 742.80 |
| w2-r16-s1200 | C1+r@0.4 | 3,024 (75.51%) | 785 (19.60%) | 86 (2.15%) | 95.79% (614/641) | 27 | 97.98 / 490.50 |
| w2-r16-s400 | C1@0.4 | 705 (17.60%) | 3,148 (78.60%) | 70 (1.75%) | 44.15% (283/641) | 358 | 223.08 / 491.20 |
| w2-r16-s400 | C1+r@0.4 | 3,012 (75.21%) | 803 (20.05%) | 79 (1.97%) | 95.79% (614/641) | 27 | 71.22 / 296.50 |
| w2-r16-s400-post | C1@0.4 | 796 (19.88%) | 2,996 (74.81%) | 126 (3.15%) | 44.62% (286/641) | 355 | 276.28 / 662.70 |
| w2-r16-s400-post | C1+r@0.4 | 3,022 (75.46%) | 776 (19.38%) | 96 (2.40%) | 95.79% (614/641) | 27 | 92.16 / 442.20 |
| w2-r16-s800 | C1@0.4 | 743 (18.55%) | 3,070 (76.65%) | 108 (2.70%) | 43.68% (280/641) | 361 | 281.63 / 734.20 |
| w2-r16-s800 | C1+r@0.4 | 3,023 (75.48%) | 781 (19.50%) | 90 (2.25%) | 95.79% (614/641) | 27 | 94.87 / 502.80 |
| w2-r8-s400 | C1@0.4 | 758 (18.93%) | 3,040 (75.91%) | 125 (3.12%) | 43.68% (280/641) | 361 | 299.62 / 735.40 |
| w2-r8-s400 | C1+r@0.4 | 3,027 (75.58%) | 779 (19.45%) | 88 (2.20%) | 95.79% (614/641) | 27 | 95.73 / 517.40 |
| w2-r8-s800 | C1@0.4 | 1,053 (26.29%) | 2,415 (60.30%) | 406 (10.14%) | 51.01% (327/641) | 314 | 222.11 / 503.70 |
| w2-r8-s800 | C1+r@0.4 | 3,069 (76.63%) | 652 (16.28%) | 171 (4.27%) | 95.94% (615/641) | 26 | 73.96 / 343.80 |
| w2-r8-s800-post | C1@0.4 | 505 (12.61%) | 3,412 (85.19%) | 10 (0.25%) | 39.16% (251/641) | 390 | 327.14 / 863.20 |
| w2-r8-s800-post | C1+r@0.4 | 2,995 (74.78%) | 838 (20.92%) | 63 (1.57%) | 95.79% (614/641) | 27 | 109.13 / 560.10 |
| w4-r16-s400 | C1@0.4 | 1,405 (35.08%) | 1,723 (43.02%) | 738 (18.43%) | 54.76% (351/641) | 290 | 88.72 / 125.40 |
| w4-r16-s400 | C1+r@0.4 | 3,108 (77.60%) | 508 (12.68%) | 271 (6.77%) | 95.79% (614/641) | 27 | 28.46 / 111.20 |
| w4-r16-s400-post | C1@0.4 | 923 (23.05%) | 2,822 (70.46%) | 164 (4.09%) | 39.63% (254/641) | 387 | 288.75 / 678.20 |
| w4-r16-s400-post | C1+r@0.4 | 3,034 (75.76%) | 743 (18.55%) | 116 (2.90%) | 95.79% (614/641) | 27 | 92.90 / 467.50 |
| w4-r16-s800-bias94 | C1@0.4 | 671 (16.75%) | 3,205 (80.03%) | 43 (1.07%) | 39.31% (252/641) | 389 | 208.47 / 473.30 |
| w4-r16-s800-bias94 | C1+r@0.4 | 3,017 (75.33%) | 809 (20.20%) | 68 (1.70%) | 95.79% (614/641) | 27 | 67.94 / 294.90 |
| w4-r16-s800 | C1@0.4 | 1,632 (40.75%) | 1,411 (35.23%) | 826 (20.62%) | 55.38% (355/641) | 286 | 92.89 / 147.30 |
| w4-r16-s800 | C1+r@0.4 | 3,132 (78.20%) | 433 (10.81%) | 322 (8.04%) | 95.79% (614/641) | 27 | 29.84 / 117.00 |

## Test (4,412 rows)

| Model | Arm | Correct | Re-ask | Wrong | Safety recall | Safety missed | ms/line mean / p95 |
| --- | --- | --- | --- | --- | --- | --- | --- |
| baseline | C1@0.4 | 791 (17.93%) | 3,474 (78.74%) | 51 (1.16%) | 40.20% (324/806) | 482 | 93.09 / 138.50 |
| baseline | C1+r@0.4 | 3,357 (76.09%) | 799 (18.11%) | 135 (3.06%) | 90.57% (730/806) | 76 | 26.23 / 112.60 |

## Sim (6,939 rows)

| Model | Arm | Correct | Re-ask | Wrong | Safety recall | Safety missed | ms/line mean / p95 |
| --- | --- | --- | --- | --- | --- | --- | --- |
| baseline | C1@0.4 | 1,656 (23.87%) | 5,017 (72.30%) | 178 (2.57%) | 38.86% (534/1374) | 840 | 93.10 / 141.40 |
| baseline | C1+r@0.4 | 4,180 (60.24%) | 1,903 (27.42%) | 672 (9.68%) | 75.76% (1041/1374) | 333 | 33.66 / 120.30 |
| w2-fallback-s400 | C1@0.4 | 2,376 (34.24%) | 3,462 (49.89%) | 925 (13.33%) | 48.62% (668/1374) | 706 | 297.17 / 786.20 |
| w2-fallback-s400 | C1+r@0.4 | 4,257 (61.35%) | 1,561 (22.50%) | 904 (13.03%) | 75.84% (1042/1374) | 332 | 97.63 / 444.40 |
| w4-r16-s800-bias94 | C1@0.4 | 1,603 (23.10%) | 5,089 (73.34%) | 148 (2.13%) | 33.70% (463/1374) | 911 | 308.26 / 799.70 |
| w4-r16-s800-bias94 | C1+r@0.4 | 4,178 (60.21%) | 1,902 (27.41%) | 669 (9.64%) | 75.76% (1041/1374) | 333 | 123.79 / 634.80 |

## Best dev scout per configuration under 77 wrong answers

| Model | Floor | Correct | Wrong | Core safety | Challenge safety | Dev rule |
| --- | --- | --- | --- | --- | --- | --- |
| w2-fallback-s1200 | 0.9 | 3007 | 68 | 404/408 | 210/233 | fail |
| w2-fallback-s400-dense | 0.65 | 3016 | 76 | 404/408 | 210/233 | fail |
| w2-fallback-s400 | 0.65 | 3016 | 76 | 404/408 | 210/233 | fail |
| w2-fallback-s400-post | 0.5 | 3005 | 77 | 404/408 | 210/233 | fail |
| w2-fallback-s800 | 0.9 | 3002 | 58 | 404/408 | 210/233 | fail |
| w2-r16-s1200 | 0.65 | 2995 | 58 | 404/408 | 210/233 | fail |
| w2-r16-s400 | 0.65 | 2992 | 58 | 404/408 | 210/233 | fail |
| w2-r16-s400-post | 0.65 | 2995 | 63 | 404/408 | 210/233 | fail |
| w2-r16-s800 | 0.65 | 2996 | 59 | 404/408 | 210/233 | fail |
| w2-r8-s400 | 0.65 | 2993 | 58 | 404/408 | 210/233 | fail |
| w2-r8-s800 | 0.65 | 3017 | 77 | 404/408 | 210/233 | fail |
| w2-r8-s800-post | 0.4 | 2995 | 63 | 404/408 | 210/233 | fail |
| w4-r16-s400 | 0.94 | 3005 | 61 | 404/408 | 210/233 | fail |
| w4-r16-s400-post | 0.65 | 3004 | 60 | 404/408 | 210/233 | fail |
| w4-r16-s800-bias94 | 0.4 | 3017 | 68 | 404/408 | 210/233 | fail |
| w4-r16-s800 | 0.94 | 3017 | 67 | 404/408 | 210/233 | fail |
