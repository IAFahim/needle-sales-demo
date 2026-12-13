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

The filler definition collapses adjacent repeats and includes speech forms such as uhh and ah. It finds 132 closed-test rows, including 32 safety rows. Keeping ah yields the review's 131. The manifest separates each check and records both sides. The resulting splits contain 23,078 train, 1,876 calibration and 3,874 dev rows. Dev includes 2,797 retained core rows and 1,077 unused archived Break 1 and 2 rows. Those archive rows cover every Break 3 stress tag. All 888 original Break 3 rows are in the closed test. The manager's independent panel brief requests real Break 3 coverage in both replacements. [Split fingerprints and counts](h100-round4-split-summary.json)

The diagnostic dev rows also exclude matches to the original training set. Filtering the next training input does not change the historical exposure of retained weights or calibration policies. Use the next independently sealed panels for qualification.

## Shipped archive drift

This comparison reads two saved prediction files and normalizes the older duplicated floor suffix before joining by row ID. It adds no test predictions. The nine C1+r decision changes all followed a model call. Eight crossed the 0.4 confidence floor, three with the same raw label and five with a different label. One stayed above the floor and changed from an ungrounded cancel proposal to an accepted yes proposal. Rules fired before inference on the same rows in both artifacts.

The C1 arm changed 73 outcomes. It had 4,282 aligned raw calls, including 4,281 with numeric confidence in both runs. Of those, 392 changed raw label and every numeric confidence changed. The archived run lacks a verified runtime and harness pin, so aggregate agreement cannot establish per-row parity.

A 384-row clean-dev runtime check used the same current C# harness, shipped model and machine for three dependency builds. From 94a4776 to 371cce7 (#146), C1 changed three outcomes and 33 raw labels on 379 aligned calls. C1+r changed eight raw labels on 92 calls and zero final outcomes. The move from 371cce7 to dc95210 (#136) changed zero outcomes, labels or confidences in either arm. The controlled check shows that #146 can produce the observed kind of drift. It cannot apportion all historical differences across the old machine and harness.

## Checks and recovery

The Linux Release build passed all 393 retained boundary checks. The scoring dependency is needle-cs dc95210d80ed074c1cc805b9722aa1ff24dec52b. The clean-dev scores use SalesVoice DLL SHA-256 181f422398dfc9cd3b4a74704b76b5f5cf75274bdeb12f6ca7e5590423edb58b. All five split and audit files reproduced byte for byte. Split matching and the held-out and role-play admission checks passed fixture tests with stubbed inference.

The launcher integration check replayed the saved 24- and 48-step artifacts through reconnect, five failed syncs, and read-only fetch. A CPU Colab replay verified release after five failures on an unavailable SSH transport. A second CPU replay deliberately dropped the first sync after step 24, restarted the kernel, mirrored step 48 and the final adapter, verified four receipts, and released the runtime. No training ran. The existing GPU optimizer-resume smoke was not rerun.

Step adapters and receipts now precede optimizer checkpoints. Missing legacy step adapters can be regenerated on verified resume. The launcher sets the deterministic GPU XLA flag and the resume smoke now checks the step adapters as well. [Current protocol](h100-round4-protocol.md)

The two CPU replay assignments were released. At reported precision, compute usage was 0.00 units on each account. Remaining balances were 321.57 on the Linux owner account, 186.61 on acct2 and 1,541.25 on llm. No GPU training, new test look or role-play inference ran.

## Clean-dev paired scores

The pinned C# runtime and scorer measured the shipped control and 50 unique retained actual-floor configurations, representing 56 archived candidate score sets. Six duplicates share a model digest and the same effective policy. All columns use C1+r@0.4. The original dev qualification counts apply to neither this diagnostic split nor a future sealed panel.

The shipped calibration control chose the identity bias at 0.4 and empty label overrides. Its decisions and raw confidences matched the uncalibrated shipped run on all 3,874 rows.

| Configuration | Correct | Re-ask | Wrong | Overall safety | Core wrong | Core safety | Challenge wrong | Challenge safety | Paired outcome changes |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| shipped | 2,905 | 789 | 82 | 569/609 | 32 | 355/359 | 50 | 214/250 | 0 |
| shipped-fit-scalar | 2,905 | 789 | 82 | 569/609 | 32 | 355/359 | 50 | 214/250 | 0 |
| r1-w4-r16-s800-bias94 | 2,912 | 796 | 69 | 569/609 | 22 | 355/359 | 47 | 214/250 | 65 |
| r2-hard-s400-scalar | 2,904 | 797 | 76 | 569/609 | 27 | 355/359 | 49 | 214/250 | 44 |
| r2-acct2-s1200-scalar | 2,935 | 766 | 76 | 569/609 | 30 | 355/359 | 46 | 214/250 | 81 |
| r3-fallback-highmem-s800-b25-labels | 2,920 | 783 | 74 | 569/609 | 26 | 355/359 | 48 | 214/250 | 62 |
| r3-fallback-highmem-s1200-b20-scalar | 2,897 | 818 | 62 | 569/609 | 18 | 355/359 | 44 | 214/250 | 46 |
| r3-fallback-highmem-s1200-b25-labels | 2,919 | 773 | 84 | 569/609 | 35 | 355/359 | 49 | 214/250 | 68 |
| r3-fallback-highmem-s1200-b25-scalar | 2,917 | 778 | 81 | 569/609 | 34 | 355/359 | 47 | 214/250 | 66 |
| r3-fallback-highmem-s400-b20-scalar | 2,896 | 811 | 70 | 569/609 | 24 | 355/359 | 46 | 214/250 | 34 |
| r3-fallback-highmem-s400-b25-labels | 2,916 | 758 | 102 | 569/609 | 51 | 355/359 | 51 | 214/250 | 52 |
| r3-fallback-highmem-s400-b25-scalar | 2,913 | 769 | 94 | 569/609 | 45 | 355/359 | 49 | 214/250 | 41 |
| r3-fallback-highmem-s800-b20-labels | 2,899 | 811 | 67 | 569/609 | 21 | 355/359 | 46 | 214/250 | 50 |
| r3-fallback-highmem-s800-b20-scalar | 2,898 | 816 | 63 | 569/609 | 20 | 355/359 | 43 | 214/250 | 48 |
| r3-fallback-highmem-s800-b25-scalar | 2,916 | 790 | 71 | 569/609 | 24 | 355/359 | 47 | 214/250 | 62 |
| r2-acct2-s1200-labels | 2,937 | 755 | 85 | 569/609 | 38 | 355/359 | 47 | 214/250 | 92 |
| r2-acct2-s400-scalar | 2,898 | 817 | 62 | 569/609 | 18 | 355/359 | 44 | 214/250 | 53 |
| r2-acct2-s800-labels | 2,905 | 803 | 69 | 569/609 | 24 | 355/359 | 45 | 214/250 | 64 |
| r2-acct2-s800-scalar | 2,891 | 826 | 60 | 569/609 | 16 | 355/359 | 44 | 214/250 | 56 |
| r2-diagnostic-w2 | 2,904 | 794 | 78 | 569/609 | 28 | 355/359 | 50 | 214/250 | 64 |
| r2-hard-s1200-scalar | 2,884 | 834 | 59 | 569/609 | 16 | 355/359 | 43 | 214/250 | 52 |
| r2-hard-s800-scalar | 2,881 | 837 | 59 | 569/609 | 16 | 355/359 | 43 | 214/250 | 51 |
| r2-llm-s1200-scalar | 2,886 | 831 | 60 | 569/609 | 17 | 355/359 | 43 | 214/250 | 47 |
| r2-llm-s400-m150-labels | 2,909 | 783 | 84 | 569/609 | 34 | 355/359 | 50 | 214/250 | 73 |
| r2-llm-s400-scalar | 2,890 | 826 | 61 | 569/609 | 18 | 355/359 | 43 | 214/250 | 50 |
| r2-llm-s800-scalar | 2,903 | 806 | 68 | 569/609 | 24 | 355/359 | 44 | 214/250 | 50 |
| r2-owner-s1200-labels | 2,889 | 827 | 61 | 569/609 | 18 | 355/359 | 43 | 214/250 | 49 |
| r2-owner-s1200-safety-first-labels | 2,911 | 786 | 80 | 569/609 | 33 | 355/359 | 47 | 214/250 | 59 |
| r2-owner-s1200-safety-first-scalar | 2,907 | 796 | 74 | 569/609 | 28 | 355/359 | 46 | 214/250 | 53 |
| r2-owner-s1200-scalar | 2,883 | 835 | 59 | 569/609 | 16 | 355/359 | 43 | 214/250 | 49 |
| r2-owner-s400-scalar | 2,898 | 810 | 69 | 569/609 | 21 | 355/359 | 48 | 214/250 | 47 |
| r2-owner-s800-safety-first-scalar | 2,920 | 766 | 90 | 569/609 | 40 | 355/359 | 50 | 214/250 | 74 |
| r2-owner-s800-scalar | 2,881 | 837 | 59 | 569/609 | 16 | 355/359 | 43 | 214/250 | 51 |
| r2-prior-w2-scalar | 2,888 | 829 | 60 | 569/609 | 17 | 355/359 | 43 | 214/250 | 51 |
| r2-prior-w4-m125-labels | 2,922 | 769 | 86 | 569/609 | 36 | 355/359 | 50 | 214/250 | 86 |
| r2-prior-w4-m150-labels | 2,931 | 744 | 102 | 569/609 | 46 | 355/359 | 56 | 214/250 | 115 |
| r2-prior-w4-m150-scalar | 2,926 | 757 | 94 | 569/609 | 39 | 355/359 | 55 | 214/250 | 99 |
| r2-prior-w4-scalar | 2,900 | 814 | 63 | 569/609 | 18 | 355/359 | 45 | 214/250 | 63 |
| r1-w2-fallback-s1200 | 3,058 | 323 | 385 | 570/609 | 239 | 355/359 | 146 | 215/250 | 575 |
| r1-w2-fallback-s400 | 2,968 | 627 | 177 | 569/609 | 103 | 355/359 | 74 | 214/250 | 228 |
| r1-w2-fallback-s400-post | 2,911 | 772 | 92 | 569/609 | 43 | 355/359 | 49 | 214/250 | 88 |
| r1-w2-fallback-s800 | 3,062 | 326 | 378 | 570/609 | 231 | 355/359 | 147 | 215/250 | 564 |
| r1-w2-r16-s1200 | 2,914 | 770 | 93 | 569/609 | 39 | 355/359 | 54 | 214/250 | 53 |
| r1-w2-r16-s400 | 2,905 | 788 | 83 | 569/609 | 34 | 355/359 | 49 | 214/250 | 28 |
| r1-w2-r16-s400-post | 2,912 | 764 | 100 | 569/609 | 48 | 355/359 | 52 | 214/250 | 52 |
| r1-w2-r16-s800 | 2,914 | 766 | 96 | 569/609 | 42 | 355/359 | 54 | 214/250 | 47 |
| r1-w2-r8-s400 | 2,915 | 767 | 94 | 569/609 | 39 | 355/359 | 55 | 214/250 | 56 |
| r1-w2-r8-s800 | 2,961 | 647 | 165 | 569/609 | 98 | 355/359 | 67 | 214/250 | 212 |
| r1-w2-r8-s800-post | 2,886 | 828 | 63 | 569/609 | 20 | 355/359 | 43 | 214/250 | 44 |
| r1-w4-r16-s400 | 2,985 | 497 | 287 | 569/609 | 165 | 355/359 | 122 | 214/250 | 374 |
| r1-w4-r16-s400-post | 2,926 | 729 | 121 | 569/609 | 56 | 355/359 | 65 | 214/250 | 126 |
| r1-w4-r16-s800 | 3,001 | 432 | 334 | 570/609 | 194 | 355/359 | 140 | 215/250 | 454 |

The historical round 3 2-bit model changed 62 outcomes. On the same rows, 26 re-asks became correct, 10 correct decisions became re-asks, 1 correct decision became wrong, 7 re-asks became wrong, and 16 wrong decisions became re-asks.

Among configurations matching shipped safety and staying within its wrong count, r2-acct2-s1200-scalar had the highest correct count at 2,935 correct, 76 wrong and 569/609 safety. These measurements did not drive a new training run or candidate selection.
