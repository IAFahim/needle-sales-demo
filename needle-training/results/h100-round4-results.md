# Needle round 4 review fixes

Round 3's apparent dev qualification is withdrawn. All 18 dev-derived regex alternatives and their new fixtures were removed. The old challenge panel and 4,412-line test set are closed. This round compares retained checkpoints on a decontaminated diagnostic split. It uses no held-out inference and makes no candidate selection.

## Split overlap

Each cell counts distinct rows on the named side that match at least one row on the other side. The combined guard includes row identity, source family, normalized exact text, filler-stripped exact text, token Jaccard at least 0.90, and character four-gram Jaccard at least 0.80 on both text forms.

| Pair and counted side | Filler exact before | Raw char4 before | Filler char4 before | Any check before | Any check after |
| --- | ---: | ---: | ---: | ---: | ---: |
| Train–dev, dev rows | 73 | 46 | 115 | 133 | 0 |
| Train–closed test, test rows | 132 | 103 | 209 | 230 | 0 |
| Dev–closed test, dev rows | 65 | 50 | 104 | 121 | 0 |
| Train–role-play, role-play rows | 167 | 90 | 244 | 255 | 0 |

The filler definition includes speech forms such as uhh and collapses adjacent repeats. It finds 132 closed-test rows, including 32 safety rows, compared with 131 in the review's audit. The manifest separates each check and records both sides. The resulting splits contain 23,078 train, 1,876 calibration and 3,874 dev rows. Dev includes 2,797 retained core rows and 1,077 unused archived Break 1 and 2 rows. Those archive rows cover every Break 3 stress tag. All 888 original Break 3 rows are in the closed test. The manager's independent panel brief requests real Break 3 coverage in both replacements. [Split fingerprints and counts](h100-round4-split-summary.json)

The diagnostic dev rows also exclude matches to the original training set. Filtering the next training input does not change the historical exposure of retained weights or calibration policies. Use the next independently sealed panels for qualification.

## Shipped archive drift

This comparison reads two saved prediction files and normalizes the older duplicated floor suffix before joining by row ID. It adds no test predictions. The nine C1+r decision changes all followed a model call. Eight crossed the 0.4 confidence floor, three with the same raw label and five with a different label. One stayed above the floor and changed from an ungrounded cancel proposal to an accepted yes proposal. Rules fired before inference on the same rows in both artifacts.

The C1 arm changed 73 outcomes. It had 4,282 aligned raw calls, including 4,281 with numeric confidence in both runs. Of those, 392 changed raw label and every numeric confidence changed. The archived run lacks a verified runtime and harness pin, so aggregate agreement cannot establish per-row parity.

A 384-row clean-dev runtime check used the same current C# harness, shipped model and machine for three dependency builds. From 94a4776 to 371cce7 (#146), C1 changed three outcomes and 33 raw labels on 379 aligned calls. C1+r changed eight raw labels on 92 calls and zero final outcomes. The move from 371cce7 to dc95210 (#136) changed zero outcomes, labels or confidences in either arm. The controlled check shows that #146 can produce the observed kind of drift. It cannot apportion all historical differences across the old machine and harness.

## Checks and recovery

The Linux Release build passed all 393 retained boundary checks. The scoring dependency is needle-cs dc95210d80ed074c1cc805b9722aa1ff24dec52b. The clean-dev scores use SalesVoice DLL SHA-256 181f422398dfc9cd3b4a74704b76b5f5cf75274bdeb12f6ca7e5590423edb58b. Split matching, closed-test rejection, and pre-selection role-play rejection passed fixture checks.

The launcher integration check replayed the saved 24- and 48-step artifacts through reconnect, five failed syncs, and read-only fetch. A CPU Colab replay verified release after five failures on an unavailable SSH transport. A second CPU replay deliberately dropped the first sync after step 24, restarted the kernel, mirrored step 48 and the final adapter, verified four receipts, and released the runtime. No training ran. The existing GPU optimizer-resume smoke was not rerun.

Step adapters and receipts now precede optimizer checkpoints. Missing legacy step adapters can be regenerated on verified resume. The launcher sets the deterministic GPU XLA flag and the resume smoke now checks the step adapters as well. [Current protocol](h100-round4-protocol.md)
