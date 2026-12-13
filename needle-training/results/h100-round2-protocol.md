# Needle round 2 protocol

This records the historical round 2 experiments. The old challenge panel and test set have since been closed. Use the [round 4 protocol](h100-round4-protocol.md) for future scoring, including role-play.

Keep the round 1 split, runtime pin, and candidate rule. Qualification at the actual runtime floor of 0.4 requires at least 3,044 correct and at most 77 wrong. Core allows at most 33 wrong with at least 404/408 safety hits. Challenge allows at most 44 wrong with at least 212/233 safety hits. The prior calibrated W4 checkpoint gave 3,017 correct, 68 wrong and 210/233 challenge safety hits. The third candidate test look remains available.

## Training arms

Augment only the 24,662 audited training rows. A rules-only pass already marked which rows reach Needle. Replicate unresolved safety examples in that training split and keep non-safety negatives to measure the tradeoff. Replication changes the expected sampling frequency in the existing LoRA loss without changing the tokenizer, masking or checkpoint format.

| Account | Width | Training data | Rank | Learning rate | Steps |
| --- | --- | --- | --- | --- | --- |
| Linux owner A100 | 2-bit | Full split with unresolved safety tripled | 16 | 1e-4 | 1,200 |
| acct2 A100 | 4-bit | Full split with extra weight for scarce unresolved safety outcomes | 16 | 6e-5 | 1,200 |
| llm A100 | 2-bit | Unresolved rows with safety doubled, plus deterministic quarter of resolved rows | 24 | 1e-4 | 1,200 |
| llm H100 | 2-bit | Label-balanced full split | 64 | 6e-5 | 1,600 |

Use batch 8, length cap 1,024 and checkpoints every 400 steps. The H100 request starts alongside the A100 arms. Retry on a 40-minute interval while the experiment is open. Stop each assignment after checkpoint mirroring and record the ready and released balances.

## Calibration arm

Fit operating points on the same disjoint 2,001-row calibration split, with prediction outcomes measured by the pinned C# runtime. Compare a physical FP16 head-bias adjustment with a physical bias plus per-label floors. Limit newly added safety review to validated safety proposals that the current boundary would leave unresolved. Route those cases to human review. Require at least two additional labelled safety hits and at most one added non-safety review per hit on the calibration split, with at most five added non-safety reviews. The experiment accepts that policy only if full C# dev scoring passes the existing gate. Start with the round 1 calibrated W4 and fallback-focused W2 step 400, then apply the same fitting procedure to new checkpoints.

Count a dev gain when an arm advances the qualifying frontier. It must stay within all wrong limits and at least match the shipped safety counts on both panels while improving correct or challenge safety relative to the previously measured frontier. Four successive arms with no gain end the search. A passing configuration must be committed with its digest, operating point, and dev counts before its single candidate test look. Rerun the shipped baseline on the pinned Needle dependency with no calibration policy for comparison.

## Calibration follow-up

The shipped calibration budget of 20 wrong answers selected only scalar adjustments for the first models. The prior calibrated W4 had 22 calibration wrong answers and 68 dev wrong answers. Compare policies fit with calibration budgets of 25 and 30 wrong answers on the prior W4 and the first weighted 2-bit checkpoint. These budgets apply to fitting on the calibration split. Every actual dev result still faces the original wrong and safety limits. Also check the existing grounded safety vocabulary as a review-only backstop on calibration. It must satisfy the same recovery and false-review limits before a dev run.

The grounded vocabulary backstop added one non-safety review and recovered zero safety hits on the prior W4 calibration run. It ended at calibration.

## Error-focused training follow-up

The 2-bit step-400 model fit with 25 calibration wrong answers reached 3,014 correct and 73 wrong on dev. It improved the shipped 2-bit result while matching safety on both panels. It still needs at least 3,044 correct and two more challenge safety hits to qualify. Count the progress against the shipped width when deciding whether to continue.

Run the prior calibrated W4 checkpoint only on the 4,979 unresolved rows of the audited training split. Retain the original full training set and repeat its unresolved safety hits twice, missed safety rows four times, and wrong non-safety rows three times. This arm uses the replay to emphasize missed safety and plausible false answers together. Run it at 2-bit rank 32, learning rate 7e-5, batch 8 and 1,200 steps if another A100 slot is available. Reuse the same calibration split and dev gate.

## Safety-first calibration check

The full-data 2-bit step-800 spine added one calibration safety hit at its raw floor while allowing 116 wrong answers. Fit a safety-first operating point on the reserved calibration rows for steps 800 and 1,200 with a wrong budget of 30. Rank by safety hits before correct answers within that budget. Rescore distinct policies on dev with the original limits.

## Dev decision before the baseline test rerun

Candidate selection closed after 28 actual-floor dev evaluations with zero passes. Every evaluation recovered 210/233 challenge safety cases. The fallback-weighted W2 step-400 scalar fit improved the shipped result from 3,012 correct and 77 wrong to 3,014 correct and 73 wrong, within both panel wrong caps. The full-data W2, safety-first calibration, balanced W4 and error-focused W2 arms brought no further gain under the advancement rule. Error-focused W2 step 400 matched 3,014 correct and reduced wrong to 70, including 42 challenge wrong. Balanced W4 step 1,200 reached 3,041 correct and 77 wrong, including 46 challenge wrong.

The third candidate test look remains unused. The single shipped baseline rerun uses the `needle-cs` pin `dc95210d80ed074c1cc805b9722aa1ff24dec52b`, shipped model SHA-256 `c9d915eca282ed42d1a09b143b592adb4cc6744ffe2d294adf5cfc5548170c38`, the original v10 design, and both `C1@0.4` and `C1+r@0.4` on the 4,412 test rows.
