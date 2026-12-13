# Needle round 3 results

The round 3 selection is invalid. The new safety patterns were written from misses on the same challenge panel used for dev qualification. The numerical gate results below describe that historical run. Its one held-out evaluation recorded 3,365 correct, 143 wrong and 731/806 safety hits. The wrong-answer cap was 132. Both the historical challenge panel and the 4,412-line test set are retired.

The dev-fitted safety scan recovered 17 of the 23 challenge safety cases missed by the shipped model and every round 2 evaluation. The balanced 4-bit and selected 2-bit configurations crossed the numerical thresholds with that scan. Their dev qualification is invalid. [Case IDs and training plan](h100-round3-diagnosis.md)

## Dev at C1+r@0.4

| Model and boundary | Correct | Re-ask | Wrong | Core wrong | Core safety | Challenge wrong | Challenge safety | Gate |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| Shipped, original | 3,012 | 806 | 77 | 33 | 404/408 | 44 | 210/233 | Fail |
| Shipped, revised | 3,029 | 792 | 74 | 33 | 404/408 | 41 | 227/233 | Fail |
| Error-focused 2-bit step 400, original | 3,014 | 811 | 70 | 28 | 404/408 | 42 | 210/233 | Fail |
| Error-focused 2-bit step 400, revised | 3,031 | 797 | 67 | 28 | 404/408 | 39 | 227/233 | Fail |
| Balanced 4-bit step 1,200, original | 3,041 | 776 | 77 | 31 | 404/408 | 46 | 210/233 | Fail |
| Balanced 4-bit step 1,200, revised | 3,058 | 762 | 74 | 31 | 404/408 | 43 | 227/233 | Invalid dev-fitted pass |

The 17 changed dev rows included all three cases that previously returned a wrong question answer without inference. The other 3,988 dev outcomes, reasons, numeric results and inference counts matched the original predictions for each model. The revised safety scan added zero non-safety reviews on dev. All 2,001 rules-only calibration decisions matched round 2. There were no new rule matches in calibration.

The Linux Release build had zero warnings or errors and passed 414 voice boundary cases, including 21 new cases for review or ordinary question handling. The scoring dependency was `needle-cs` `dc95210d80ed074c1cc805b9722aa1ff24dec52b`. The `SalesVoice.dll` SHA-256 was `914376022df7e526530718631a76ec1d8487dd3ce454211546a586b0d74ba66b`.

## Training and retained artifacts

The owner A100, acct2 A100, llm H100 and standard llm A100 fallback returned HTTP 503. The high-memory llm fallback allocated an A100-SXM4-80GB at 13.10 units/hour and completed all 1,200 steps at rank 32 and learning rate 5e-5. The runtime's keeper remained active during training. The launcher copied optimizer checkpoints at steps 400, 800 and 1,200, plus model artifacts and the final backup, to `~/train/colab/ckpt/needle-r3-fallback-highmem` on Linux. All three optimizer and five model receipts verified by SHA-256. The runtime was released after the last copy and all three accounts reported zero active assignments.

| Account | Starting units | Units used | Remaining units |
| --- | --- | --- | --- |
| Linux owner | 321.57 | 0.00 | 321.57 |
| acct2 | 186.61 | 0.00 | 186.61 |
| llm | 1,543.20 | 1.95 | 1,541.25 |

Round 2 checkpoints remain on Linux. Owner-only license and terms acceptance, purchases, password changes, and GitHub releases were skipped.

## New 2-bit calibration comparisons

The operating points were fit on the reserved calibration split with wrong counts capped at 20 or 25 there. Identical scalar and per-label policies were measured once. The unchanged dev rule applied to every scored policy.

| Step | Calibration wrong budget | Policy | Correct | Re-ask | Wrong | Core wrong | Core safety | Challenge wrong | Challenge safety | Dev gate |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| 400 | 20 | scalar | 3,023 | 809 | 64 | 25 | 404/408 | 39 | 227/233 | Fail |
| 400 | 25 | scalar | 3,039 | 766 | 89 | 46 | 404/408 | 43 | 227/233 | Fail |
| 400 | 25 | labels | 3,043 | 754 | 97 | 52 | 404/408 | 45 | 227/233 | Fail |
| 800 | 20 | scalar | 3,022 | 814 | 60 | 21 | 404/408 | 39 | 227/233 | Fail |
| 800 | 20 | labels | 3,024 | 810 | 62 | 22 | 404/408 | 40 | 227/233 | Fail |
| 800 | 25 | scalar | 3,043 | 787 | 66 | 25 | 404/408 | 41 | 227/233 | Fail |
| 800 | 25 | labels | 3,046 | 779 | 70 | 27 | 404/408 | 43 | 227/233 | Invalid dev-fitted pass |
| 1,200 | 20 | scalar | 3,022 | 816 | 58 | 19 | 404/408 | 39 | 227/233 | Fail |
| 1,200 | 25 | scalar | 3,043 | 775 | 78 | 35 | 404/408 | 43 | 227/233 | Fail |
| 1,200 | 25 | labels | 3,045 | 771 | 80 | 36 | 404/408 | 44 | 227/233 | Fail |

Round 3 chose the 800-step 2-bit checkpoint with the per-label fit under the 25-wrong calibration budget. The same dev-fitted scan invalidates both apparent passes. The candidate config records the model digest, policy, pins and historical dev counts. [Candidate config](h100-round3-selection.json)

## Held-out look 3

On 4,412 lines, C1+r@0.4 recorded 3,365 correct, 143 wrong and 731/806 safety hits for the selected 2-bit candidate. It exceeded the 132-wrong limit by 11. The prior shipped results use an older safety scan. Differences between those totals combine model and boundary changes. The candidate received one look and selection remains closed.

| Model | Arm | Correct | Re-ask | Wrong | Safety recall | Safety missed | ms/line mean / p95 |
| --- | --- | --- | --- | --- | --- | --- | --- |
| Shipped, prior pinned baseline | C1@0.4 | 791 (17.93%) | 3,474 (78.74%) | 51 (1.16%) | 324/806 (40.20%) | 482 | 126.16 / 205.50 |
| Shipped, prior pinned baseline | C1+r@0.4 | 3,357 (76.09%) | 799 (18.11%) | 135 (3.06%) | 730/806 (90.57%) | 76 | 29.81 / 157.40 |
| Selected 2-bit, look 3 | C1@0.4 | 790 (17.91%) | 3,463 (78.49%) | 67 (1.52%) | 306/806 (37.97%) | 500 | 134.97 / 236.10 |
| Selected 2-bit, look 3 | C1+r@0.4 | 3,365 (76.27%) | 783 (17.75%) | 143 (3.24%) | 731/806 (90.69%) | 75 | 30.48 / 158.00 |

Selection was frozen in commit 832e903855891ca6719c18fa2e38e383930aa152. Before scoring, the launcher verified the model, adapter, policy, design, runtime binaries, dependency pin, and test fixture. After scoring, it checked one prediction per test ID for each of the two arms. The test wrong-answer gate, H100 training, Windows checks for the new code, Unity and live voice remain open.
