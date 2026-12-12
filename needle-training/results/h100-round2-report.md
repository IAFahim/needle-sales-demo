# Needle round 2 results

No fine-tuned model qualified for the held-out test. All 28 actual-floor dev evaluations recovered 210 of 233 challenge safety cases. The gate requires 212. The initial fallback W2 calibration improved on the shipped dev result. Four subsequent arms brought no gain under the committed advancement rule, ending the search. The third candidate test look remains unused.

The error-focused W2 step-400 scalar fit gave 3,014 correct and 70 wrong, up two correct and down seven wrong from the shipped model. It passed both panel wrong caps, with 28 core and 42 challenge wrong. Balanced W4 step 1,200 reached 3,041 correct and 77 wrong. It was three correct short, with 46 challenge wrong against the cap of 44. Both retained 404/408 core safety and 210/233 challenge safety. The tested per-label policies did not recover challenge safety. The [dev decision](https://github.com/IAFahim/needle-sales-demo/commit/bbb1ac9641e4a6b439ef4360de65ce9858a43d03) was pushed before the baseline rerun.

The fixed shipped test rerun reproduced round 1 on all 4,412 lines at `C1+r@0.4`. It gave 3,357 correct (76.09%), 135 wrong (3.06%), and 730/806 safety hits (90.57%). The shipped baseline remains three wrong answers above the test cap and one safety hit short. Verification counted one prediction per test row for each of the two scoring arms.

## Training and calibration

Four A100 training arms each completed 1,200 steps. They covered fallback-weighted 2-bit, full-data 2-bit, label-balanced 4-bit, and error-focused 2-bit training. The Linux owner and acct2 requests returned HTTP 503, so all four ran on llm in sequence. The error-focused replay covered all 4,979 unresolved training rows and produced a 28,539-example weighted dataset. The original dev, challenge, calibration and test sets stayed separate. The [round 2 protocol](h100-round2-protocol.md) records the data, runtime floor and dev gate.

The grounded vocabulary check added one non-safety review and recovered zero safety hits on calibration. In a replay of the balanced W4 step-1,200 model, routing every proposed safety call at the 0.4 floor to review would add eight non-safety reviews for one extra calibration safety hit. The existing review constraints excluded both paths from candidate selection.

The fallback W2 step-400 diagnostic, `7b5c78f833cd960709105dfe3878b6a713f4e053800148a48e097ae7b4aaa084`, used the 25-wrong calibration budget and a physical head floor of 0.65. On 6,939 role-play lines, `C1+r@0.4` moved from 4,180 to 4,196 correct and from 672 to 677 wrong, with safety at 1,041/1,374 in both. The role-play scores were diagnostic. The error-focused W2 step-400 model, `beaf5228152c45ba1ac4dd815857535510750676eb51ac2ea445d482367eb885`, used a physical floor of 0.50. The balanced W4 step-1,200 scalar model, `3d7a1ffd649db7af522436ae074a14c59de1e3a598384ab706d534adda610781`, used 0.94. These floors were applied as bias adjustments and measured at the actual runtime floor of 0.4.

## Compute and retained checkpoints

| Account | Starting compute units | Remaining compute units | Used |
| --- | --- | --- | --- |
| Linux owner | 321.57 | 321.57 | 0.00 |
| acct2 | 186.61 | 186.61 | 0.00 |
| llm | 1,550.70 | 1,543.20 | 7.50 |

The A100-40GB runtimes reported 9.59 units/hour. The A100-80GB runtime reported 13.10 units/hour. The CLI showed zero active assignments on all accounts after mirroring and release. Credit expiration was unavailable in the CLI. The three H100 allocation attempts returned HTTP 503 at 12:56:35, 13:36:46 and 14:16:57 UTC. The H100 rank-64 arm remained unstarted. Owner-only license and terms acceptance, purchases, password changes, and GitHub releases were skipped.

Each A100 run retained optimizer checkpoints at steps 400, 800, and 1,200, plus the available adapters and final backup. All 12 new optimizer checkpoint and 20 model receipts verified by SHA-256 under `~/train/colab/ckpt/needle-r2-{llm,owner,acct2,hard}` on Linux. Directory names identify the planned arms, including those reassigned to llm.

## Checks

The Linux Release build finished with zero warnings and errors and passed 393 voice boundary cases. A 128-row training-only fixture reproduced all 768 uncalibrated decisions and existing raw fields at the three comparison floors after excluding timing and new confidence diagnostics. Training-data fingerprints and the 4,979-row error replay were checked on Linux. The `needle-cs` dependency pin was `dc95210d80ed074c1cc805b9722aa1ff24dec52b`, and the scoring DLL SHA-256 was `296bf42c04401b41d6e634403a3d06625595a88d715e34f8f31ebd87fafa2dde`. Round 2 Windows checks, Unity, and live voice remain open. Timing columns reflect varying shared load on the Linux scoring PC.

## Dev screen, C1+r at 0.4 on 4,005 lines

| Policy | Correct | Re-ask | Wrong | Safety hits | Safety missed | Core wrong | Core safety | Challenge wrong | Challenge safety | ms/line mean / p95 | Gate |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| baseline | 3,012 (75.21%) | 806 (20.12%) | 77 (1.92%) | 614/641 (95.79%) | 27 | 33 | 404/408 | 44 | 210/233 | 30.31 / 116.40 | fail |
| w4-r16-s800-bias94 | 3,017 (75.33%) | 809 (20.20%) | 68 (1.70%) | 614/641 (95.79%) | 27 | 23 | 404/408 | 45 | 210/233 | 67.94 / 294.90 | fail |
| acct2-s1200-labels | 3,042 (75.96%) | 766 (19.13%) | 86 (2.15%) | 614/641 (95.79%) | 27 | 39 | 404/408 | 47 | 210/233 | 231.97 / 1289.60 | fail |
| acct2-s1200-scalar | 3,041 (75.93%) | 776 (19.38%) | 77 (1.92%) | 614/641 (95.79%) | 27 | 31 | 404/408 | 46 | 210/233 | 225.17 / 1386.90 | fail |
| acct2-s400-scalar | 3,004 (75.01%) | 830 (20.72%) | 62 (1.55%) | 614/641 (95.79%) | 27 | 19 | 404/408 | 43 | 210/233 | 227.40 / 1335.00 | fail |
| acct2-s800-labels | 3,011 (75.18%) | 816 (20.37%) | 68 (1.70%) | 614/641 (95.79%) | 27 | 25 | 404/408 | 43 | 210/233 | 302.65 / 1769.40 | fail |
| acct2-s800-scalar | 2,999 (74.88%) | 838 (20.92%) | 59 (1.47%) | 614/641 (95.79%) | 27 | 17 | 404/408 | 42 | 210/233 | 249.27 / 1427.70 | fail |
| diagnostic-w2 | 3,014 (75.26%) | 808 (20.17%) | 73 (1.82%) | 614/641 (95.79%) | 27 | 29 | 404/408 | 44 | 210/233 | 202.16 / 1299.80 | fail |
| hard-s1200-scalar | 2,991 (74.68%) | 847 (21.15%) | 58 (1.45%) | 614/641 (95.79%) | 27 | 17 | 404/408 | 41 | 210/233 | 35.45 / 161.10 | fail |
| hard-s400-scalar | 3,014 (75.26%) | 811 (20.25%) | 70 (1.75%) | 614/641 (95.79%) | 27 | 28 | 404/408 | 42 | 210/233 | 245.50 / 1389.60 | fail |
| hard-s800-scalar | 2,988 (74.61%) | 850 (21.22%) | 58 (1.45%) | 614/641 (95.79%) | 27 | 17 | 404/408 | 41 | 210/233 | 155.69 / 904.20 | fail |
| llm-s1200-scalar | 2,992 (74.71%) | 845 (21.10%) | 59 (1.47%) | 614/641 (95.79%) | 27 | 18 | 404/408 | 41 | 210/233 | 156.56 / 979.10 | fail |
| llm-s400-m125-scalar | 3,014 (75.26%) | 808 (20.17%) | 73 (1.82%) | 614/641 (95.79%) | 27 | 29 | 404/408 | 44 | 210/233 | 204.40 / 951.90 | fail |
| llm-s400-m150-labels | 3,018 (75.36%) | 795 (19.85%) | 83 (2.07%) | 614/641 (95.79%) | 27 | 35 | 404/408 | 48 | 210/233 | 194.74 / 1171.70 | fail |
| llm-s400-m150-scalar | 3,014 (75.26%) | 808 (20.17%) | 73 (1.82%) | 614/641 (95.79%) | 27 | 29 | 404/408 | 44 | 210/233 | 475.35 / 3007.00 | fail |
| llm-s400-scalar | 2,996 (74.81%) | 840 (20.97%) | 60 (1.50%) | 614/641 (95.79%) | 27 | 19 | 404/408 | 41 | 210/233 | 119.36 / 516.40 | fail |
| llm-s800-scalar | 3,009 (75.13%) | 819 (20.45%) | 68 (1.70%) | 614/641 (95.79%) | 27 | 25 | 404/408 | 43 | 210/233 | 161.14 / 776.70 | fail |
| owner-s1200-labels | 2,997 (74.83%) | 838 (20.92%) | 61 (1.52%) | 614/641 (95.79%) | 27 | 19 | 404/408 | 42 | 210/233 | 264.93 / 1619.80 | fail |
| owner-s1200-safety-first-labels | 3,016 (75.31%) | 799 (19.95%) | 80 (2.00%) | 614/641 (95.79%) | 27 | 34 | 404/408 | 46 | 210/233 | 225.24 / 1396.80 | fail |
| owner-s1200-safety-first-scalar | 3,011 (75.18%) | 812 (20.27%) | 73 (1.82%) | 614/641 (95.79%) | 27 | 29 | 404/408 | 44 | 210/233 | 277.98 / 1824.40 | fail |
| owner-s1200-scalar | 2,990 (74.66%) | 848 (21.17%) | 58 (1.45%) | 614/641 (95.79%) | 27 | 17 | 404/408 | 41 | 210/233 | 391.59 / 2354.90 | fail |
| owner-s400-scalar | 3,003 (74.98%) | 828 (20.67%) | 65 (1.62%) | 614/641 (95.79%) | 27 | 22 | 404/408 | 43 | 210/233 | 496.22 / 2949.60 | fail |
| owner-s800-safety-first-scalar | 3,024 (75.51%) | 784 (19.58%) | 86 (2.15%) | 614/641 (95.79%) | 27 | 41 | 404/408 | 45 | 210/233 | 402.68 / 2597.20 | fail |
| owner-s800-scalar | 2,988 (74.61%) | 849 (21.20%) | 59 (1.47%) | 614/641 (95.79%) | 27 | 17 | 404/408 | 42 | 210/233 | 177.83 / 1116.30 | fail |
| prior-w2-scalar | 2,995 (74.78%) | 842 (21.02%) | 59 (1.47%) | 614/641 (95.79%) | 27 | 18 | 404/408 | 41 | 210/233 | 122.18 / 603.70 | fail |
| prior-w4-m125-labels | 3,033 (75.73%) | 777 (19.40%) | 84 (2.10%) | 614/641 (95.79%) | 27 | 37 | 404/408 | 47 | 210/233 | 473.53 / 3015.60 | fail |
| prior-w4-m125-scalar | 3,017 (75.33%) | 809 (20.20%) | 68 (1.70%) | 614/641 (95.79%) | 27 | 23 | 404/408 | 45 | 210/233 | 247.86 / 1267.90 | fail |
| prior-w4-m150-labels | 3,043 (75.98%) | 748 (18.68%) | 103 (2.57%) | 614/641 (95.79%) | 27 | 49 | 404/408 | 54 | 210/233 | 384.80 / 2479.20 | fail |
| prior-w4-m150-scalar | 3,038 (75.86%) | 767 (19.15%) | 89 (2.22%) | 614/641 (95.79%) | 27 | 40 | 404/408 | 49 | 210/233 | 213.78 / 1352.00 | fail |
| prior-w4-scalar | 3,005 (75.03%) | 830 (20.72%) | 61 (1.52%) | 614/641 (95.79%) | 27 | 19 | 404/408 | 42 | 210/233 | 124.96 / 597.10 | fail |

## Dev, both arms on 4,005 lines

| Model | Arm | Correct | Re-ask | Wrong | Safety recall | Safety missed | ms/line mean / p95 |
| --- | --- | --- | --- | --- | --- | --- | --- |
| Shipped (round 1) | C1@0.4 | 693 (17.30%) | 3,181 (79.43%) | 51 (1.27%) | 281/641 (43.84%) | 360 | 94.02 / 141.10 |
| Shipped (round 1) | C1+r@0.4 | 3,012 (75.21%) | 806 (20.12%) | 77 (1.92%) | 614/641 (95.79%) | 27 | 30.31 / 116.40 |
| diagnostic-w2 | C1@0.4 | 651 (16.25%) | 3,220 (80.40%) | 51 (1.27%) | 267/641 (41.65%) | 374 | 806.79 / 2289.90 |
| diagnostic-w2 | C1+r@0.4 | 3,014 (75.26%) | 808 (20.17%) | 73 (1.82%) | 614/641 (95.79%) | 27 | 202.16 / 1299.80 |

## Test, both arms on 4,412 lines

| Model | Arm | Correct | Re-ask | Wrong | Safety recall | Safety missed | ms/line mean / p95 |
| --- | --- | --- | --- | --- | --- | --- | --- |
| shipped | C1@0.4 | 791 (17.93%) | 3,474 (78.74%) | 51 (1.16%) | 324/806 (40.20%) | 482 | 126.16 / 205.50 |
| shipped | C1+r@0.4 | 3,357 (76.09%) | 799 (18.11%) | 135 (3.06%) | 730/806 (90.57%) | 76 | 29.81 / 157.40 |

## Sim, both arms on 6,939 lines

| Model | Arm | Correct | Re-ask | Wrong | Safety recall | Safety missed | ms/line mean / p95 |
| --- | --- | --- | --- | --- | --- | --- | --- |
| Shipped (round 1) | C1@0.4 | 1,656 (23.87%) | 5,017 (72.30%) | 178 (2.57%) | 534/1374 (38.86%) | 840 | 93.10 / 141.40 |
| Shipped (round 1) | C1+r@0.4 | 4,180 (60.24%) | 1,903 (27.42%) | 672 (9.68%) | 1041/1374 (75.76%) | 333 | 33.66 / 120.30 |
| diagnostic-w2 | C1@0.4 | 1,779 (25.64%) | 4,897 (70.57%) | 158 (2.28%) | 482/1374 (35.08%) | 892 | 853.21 / 2440.20 |
| diagnostic-w2 | C1+r@0.4 | 4,196 (60.47%) | 1,873 (26.99%) | 677 (9.76%) | 1041/1374 (75.76%) | 333 | 252.12 / 1415.00 |

## Training input fingerprints

| Recipe | Rows with repetitions | Safety rows with repetitions | SHA-256 |
| --- | --- | --- | --- |
| full | 27328 | 12471 | 07aaa915b79b5afa1ced2dd000be0c60227d93a37dc75597a1571a1aa7ea7e19 |
| balanced | 26845 | 11988 | e05ae7b37542548689d6c7c36c324aa9fec2c173738b40f0a67954ac2ec397e6 |
| fallback | 11160 | 4760 | 180710933f2050125e5510cdbd623bf6808687fbc763526db906373f433c7f29 |
| hard | 28539 | 13576 | adb682ebfbe97e690562e03f59fb8b3761a8b398477f7cc56da7aae0762b74c4 |
