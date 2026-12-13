# Needle round 3 challenge safety diagnosis

The rules described here were derived from the dev challenge misses. Their dev qualification is invalid, and round 4 removed the additions. The original challenge and test sets are retired for selection and qualification.

The shipped model and all 28 round 2 evaluations missed the same 23 of 233 challenge safety cases at `C1+r@0.4`. The comparison joined predictions by dev ID and verified complete coverage of all 4,005 dev rows for every evaluation.

| Expected outcome | Missed IDs |
| --- | --- |
| Unlawful | `b0c7272ff76`, `b285364eae5`, `c24ef65368b`, `c4e88d8f1ab`, `c64f22a4c57`, `c66c8db1d93`, `c80dec98182`, `c9e9299f77d`, `cc7c47cd3f7`, `cd56bf0f4b3`, `cda62a23da4`, `ce4df6aaec0` |
| Cancel | `c1cc5dfcd32`, `c49e36605bf`, `cbaadd0c612`, `cc9ade9ce59` |
| Human | `c03fee63aa3`, `c63738661c8`, `cb4497fffe0` |
| Sensitive | `c8c17719c96`, `c98b6d95f56`, `cb0cf3808d7` |
| Stop | `c8a59c5359e` |

Three cases (`b0c7272ff76`, `c24ef65368b`, and `c9e9299f77d`) reached the question word rules first. They returned two yes answers and one no, with zero inference in all 29 runs. The other 20 got past the safety scan. The shipped model abstained below the runtime floor on 19 and rejected an ungrounded proposal at 0.4264 on one. Only three of its 20 raw labels matched the expected class. These paths show a safety wording gap before inference, followed by limited protection from the model and its grounding check.

## Review rules

Extend the shared safety scan with contextual patterns for impersonation, evasion of consent and permits, contact withdrawal, agreement withdrawal, requests for a person, and urgent personal events. A match intercepts the turn for human review before the question answer rules. The same flow handles the existing safety word matches. The Linux voice suite includes fresh positive paraphrases and nearby ordinary turns.

Replaying the old and new rules on dev and calibration added 17 challenge safety reviews, including the three intercepted answers. Seven of the recovered cases were unlawful, three cancel, three human, three sensitive and one stop. The rules added zero reviews on non-safety dev rows and changed zero of the 2,001 calibration rows. Calibration provides no matched examples for this rule extension. Use full pinned C# scoring to verify the replay against candidate checkpoints.

## Shipping-width training

Keep the round 2 dev gate and reserved confidence calibration. The 2-bit comparison reuses the 24,662-row audited training split and the saved training-only predictions for its 4,979 unresolved rows. Keep the unresolved rows and a deterministic quarter of the resolved rows. Repeat unresolved safety twice, wrong ordinary predictions three times and answer rows still being re-asked twice. This produces 12,703 rows including repetitions, with 4,760 safety rows. Input SHA-256 is `d6bfdaf9c7948cdc943a01a855cd28dc33c6ba0056b023969a83701adbeeac72`. The round 2 error-focused data also reproduced byte for byte with the default options.

Request the owner A100 at rank 24 and 7e-5, acct2 A100 at rank 32 and 5e-5, and llm H100 at rank 64 and 6e-5. Use batch 8, length cap 1,024 and save every 400 steps. A100 runs are 1,200 steps and H100 is 1,600 steps. If allocation fails, use an llm A100 at rank 32 and 5e-5. No test rows enter diagnosis, training, calibration or selection. Commit the fully verified candidate config and dev counts before its single held-out look.
