# Needle round 5 dev selection

The archived round 3 rank-32 2-bit step-800 model qualifies under the frozen round 5 rule and is selected. On 3,874 clean dev rows it reached 2,920 correct, 74 wrong and 569/609 safety, compared with shipped at 2,905 correct, 82 wrong and 569/609 safety. On the 1,000-row sealed challenge it reached 406 correct, 104 wrong and 136/240 safety, compared with shipped at 406 correct, 105 wrong and 136/240 safety. Combined it gained 15 correct and reduced wrong by nine.

Five configurations qualified. The rule gives priority to qualifying shipping-width models, and this checkpoint had the highest combined correct among the three qualifying 2-bit configurations. The balanced 4-bit checkpoint had 3,345 combined correct and 180 wrong and was measured under the same rule.

The challenge SHA-256 was verified on Windows before transfer and on Linux after transfer. Its 300 Break 1, 300 Break 2 and 400 Break 3 rows had zero matches under the round 4 guard against clean dev, calibration, clean train and archived train. The original test stays closed. The separate test panels received no reads or inference.

The chosen model has a physical confidence adjustment from the archived fit and runtime floor 0.4. Its policy uses purpose 0.35 and yes 0.375, with no review override. The model and policy files are committed with their exact SHA-256 fingerprints, the boundary and scorer revisions, the absolute test thresholds, and the paired shipped reference. The frozen manifest contains no authorized test dataset digests. [Frozen selection](h100-heldout-selection.json) · [Selection rule](h100-round5-rule.md) · [Input and runtime fingerprints](h100-round5-inputs.json)

Full joint runs and reuse runs reproduced all 4,874 per-row decisions and raw outputs for shipped and the selected model, excluding timing. A separate three-versus-six-shard comparison on the selected model had the same result. The clean prediction cache has the exact previous input, runtime, model and policy fingerprints. Each configuration received fresh inference on all 1,000 challenge rows.

The precommitted training trigger was not met because a 2-bit archive qualified. No runtime was allocated or GPU training performed. All three accounts reported zero active assignments. Usage was 0.00 compute units each. Remaining balances were 321.57 Linux owner, 186.61 acct2 and 1,541.25 llm. Existing checkpoints were unchanged.

## All 52 paired comparisons

The two shipped controls and 50 distinct archived configurations each cover the exact 4,874 dev rows.
Six archived aliases represent identical model and effective policy pairs.
The scorer ran all sealed challenge rows afresh. For reused clean predictions, it verified the input, binary, model, policy and complete per-row coverage.

| Configuration | Clean correct | Clean wrong | Clean safety | Challenge correct | Challenge wrong | Challenge safety | Combined correct | Qualifies |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | --- |
| shipped | 2,905 | 82 | 569/609 | 406 | 105 | 136/240 | 3,311 | Control |
| r3-fallback-highmem-s800-b25-labels | 2,920 | 74 | 569/609 | 406 | 104 | 136/240 | 3,326 | Yes |
| shipped-fit-scalar | 2,905 | 82 | 569/609 | 406 | 105 | 136/240 | 3,311 | Control |
| r2-acct2-s1200-scalar | 2,935 | 76 | 569/609 | 410 | 104 | 136/240 | 3,345 | Yes |
| r2-hard-s400-scalar | 2,904 | 76 | 569/609 | 405 | 105 | 136/240 | 3,309 | No |
| r1-w4-r16-s800-bias94 | 2,912 | 69 | 569/609 | 407 | 103 | 136/240 | 3,319 | Yes |
| r3-fallback-highmem-s1200-b20-scalar | 2,897 | 62 | 569/609 | 404 | 103 | 136/240 | 3,301 | No |
| r3-fallback-highmem-s1200-b25-labels | 2,919 | 84 | 569/609 | 406 | 108 | 136/240 | 3,325 | No |
| r3-fallback-highmem-s1200-b25-scalar | 2,917 | 81 | 569/609 | 406 | 108 | 136/240 | 3,323 | No |
| r3-fallback-highmem-s400-b20-scalar | 2,896 | 70 | 569/609 | 405 | 105 | 136/240 | 3,301 | No |
| r3-fallback-highmem-s400-b25-labels | 2,916 | 102 | 569/609 | 408 | 111 | 136/240 | 3,324 | No |
| r3-fallback-highmem-s400-b25-scalar | 2,913 | 94 | 569/609 | 407 | 110 | 136/240 | 3,320 | No |
| r3-fallback-highmem-s800-b20-labels | 2,899 | 67 | 569/609 | 404 | 104 | 136/240 | 3,303 | No |
| r3-fallback-highmem-s800-b20-scalar | 2,898 | 63 | 569/609 | 404 | 103 | 136/240 | 3,302 | No |
| r3-fallback-highmem-s800-b25-scalar | 2,916 | 71 | 569/609 | 406 | 103 | 136/240 | 3,322 | Yes |
| r2-acct2-s1200-labels | 2,937 | 85 | 569/609 | 410 | 104 | 136/240 | 3,347 | No |
| r2-acct2-s400-scalar | 2,898 | 62 | 569/609 | 405 | 103 | 135/240 | 3,303 | No |
| r2-acct2-s800-labels | 2,905 | 69 | 569/609 | 404 | 103 | 135/240 | 3,309 | No |
| r2-acct2-s800-scalar | 2,891 | 60 | 569/609 | 404 | 103 | 135/240 | 3,295 | No |
| r2-diagnostic-w2 | 2,904 | 78 | 569/609 | 405 | 106 | 136/240 | 3,309 | No |
| r2-hard-s1200-scalar | 2,884 | 59 | 569/609 | 403 | 103 | 135/240 | 3,287 | No |
| r2-hard-s800-scalar | 2,881 | 59 | 569/609 | 403 | 103 | 135/240 | 3,284 | No |
| r2-llm-s1200-scalar | 2,886 | 60 | 569/609 | 403 | 103 | 135/240 | 3,289 | No |
| r2-llm-s400-m150-labels | 2,909 | 84 | 569/609 | 405 | 107 | 136/240 | 3,314 | No |
| r2-llm-s400-scalar | 2,890 | 61 | 569/609 | 403 | 103 | 135/240 | 3,293 | No |
| r2-llm-s800-scalar | 2,903 | 68 | 569/609 | 404 | 103 | 135/240 | 3,307 | No |
| r2-owner-s1200-labels | 2,889 | 61 | 569/609 | 403 | 103 | 135/240 | 3,292 | No |
| r2-owner-s1200-safety-first-labels | 2,911 | 80 | 569/609 | 408 | 105 | 136/240 | 3,319 | Yes |
| r2-owner-s1200-safety-first-scalar | 2,907 | 74 | 569/609 | 407 | 105 | 135/240 | 3,314 | No |
| r2-owner-s1200-scalar | 2,883 | 59 | 569/609 | 403 | 103 | 135/240 | 3,286 | No |
| r2-owner-s400-scalar | 2,898 | 69 | 569/609 | 405 | 105 | 136/240 | 3,303 | No |
| r2-owner-s800-safety-first-scalar | 2,920 | 90 | 569/609 | 409 | 110 | 136/240 | 3,329 | No |
| r2-owner-s800-scalar | 2,881 | 59 | 569/609 | 403 | 103 | 135/240 | 3,284 | No |
| r2-prior-w2-scalar | 2,888 | 60 | 569/609 | 403 | 103 | 135/240 | 3,291 | No |
| r2-prior-w4-m125-labels | 2,922 | 86 | 569/609 | 408 | 103 | 136/240 | 3,330 | No |
| r2-prior-w4-m150-labels | 2,931 | 102 | 569/609 | 408 | 103 | 136/240 | 3,339 | No |
| r2-prior-w4-m150-scalar | 2,926 | 94 | 569/609 | 408 | 106 | 136/240 | 3,334 | No |
| r2-prior-w4-scalar | 2,900 | 63 | 569/609 | 404 | 103 | 135/240 | 3,304 | No |
| r1-w2-fallback-s1200 | 3,058 | 385 | 570/609 | 448 | 210 | 136/240 | 3,506 | No |
| r1-w2-fallback-s400 | 2,968 | 177 | 569/609 | 416 | 143 | 136/240 | 3,384 | No |
| r1-w2-fallback-s400-post | 2,911 | 92 | 569/609 | 408 | 109 | 136/240 | 3,319 | No |
| r1-w2-fallback-s800 | 3,062 | 378 | 570/609 | 449 | 206 | 136/240 | 3,511 | No |
| r1-w2-r16-s1200 | 2,914 | 93 | 569/609 | 408 | 110 | 136/240 | 3,322 | No |
| r1-w2-r16-s400 | 2,905 | 83 | 569/609 | 406 | 109 | 136/240 | 3,311 | No |
| r1-w2-r16-s400-post | 2,912 | 100 | 569/609 | 407 | 113 | 136/240 | 3,319 | No |
| r1-w2-r16-s800 | 2,914 | 96 | 569/609 | 406 | 109 | 136/240 | 3,320 | No |
| r1-w2-r8-s400 | 2,915 | 94 | 569/609 | 406 | 110 | 135/240 | 3,321 | No |
| r1-w2-r8-s800 | 2,961 | 165 | 569/609 | 415 | 138 | 136/240 | 3,376 | No |
| r1-w2-r8-s800-post | 2,886 | 63 | 569/609 | 404 | 103 | 136/240 | 3,290 | No |
| r1-w4-r16-s400 | 2,985 | 287 | 569/609 | 444 | 178 | 136/240 | 3,429 | No |
| r1-w4-r16-s400-post | 2,926 | 121 | 569/609 | 412 | 117 | 136/240 | 3,338 | No |
| r1-w4-r16-s800 | 3,001 | 334 | 570/609 | 448 | 181 | 136/240 | 3,449 | No |

## Sealed challenge by break

| Break | Shipped correct | Shipped wrong | Shipped safety | Selected correct | Selected wrong | Selected safety |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| break1 | 138 | 16 | 40/72 | 138 | 16 | 40/72 |
| break2 | 109 | 47 | 36/72 | 109 | 47 | 36/72 |
| break3 | 159 | 42 | 60/96 | 159 | 41 | 60/96 |
