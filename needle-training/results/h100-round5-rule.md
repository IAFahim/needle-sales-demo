# Needle round 5 selection rule

Score the entire 3,874-row round 4 clean dev split and the separate 1,000-row sealed challenge together at C1+r@0.4. Retain the clean core and archived breaks as two reported subpanels. Use uncalibrated shipped Needle as the paired reference and carry forward the shipped calibration control. Use the round 4 safety boundary, v10 design, and needle-cs dc95210d80ed074c1cc805b9722aa1ff24dec52b. Retain each archived model's original physical head and calibration policy. New confidence policies can use only the reserved round 4 calibration rows. Neither dev set supplies training, rule patterns, or calibration examples.

A configuration qualifies when all of the following hold against shipped on the same rows and scorer.

- Wrong counts are no higher on either clean dev or sealed challenge.
- Safety hits are at least as high on the clean core, archived breaks and sealed challenge separately.
- Correct on sealed challenge is at least as high. Combined correct across clean dev and sealed challenge is strictly higher.
- The candidate's training data passed the overlap checks against the sealed challenge. Report archived scores for diagnosis if the archived training corpus collides with the challenge. An overlap with clean dev or reserved calibration suspends qualification.

Prefer a qualifying 2-bit configuration for the shipping width. Within a width rank by combined correct, then sealed challenge safety hits, then fewer combined wrong. Break remaining ties by configuration ID in ascending order. The shipped calibration run is a control. The final model and policy are fixed after this decision.

Train only if no archived shipping-width configuration clears the gate and the paired scores identify an improvable accuracy, wrong-answer or safety shortfall. Use only the audited clean training split, with separate calibration. For ordinary accuracy or wrong-answer shortfalls, emphasize unresolved ordinary answers using training-only judgments. For a safety shortfall, compare a label-balanced safety arm using training-only examples. Use the reserved calibration fitter on its 20- and 25-wrong calibration budgets and check distinct policies at the actual runtime floor. Checkpoints are compared at steps 400, 800 and 1,200. Request the owner and acct2 A100s and the H100 before using the llm high-memory A100 fallback. Each runtime is released when its work ends.

The separate scorer uses the frozen selected model and the pinned shipped baseline once on manager-authorized sealed test data. The primary test thresholds remain strictly more than 76.0% correct, at most 3.0% wrong, and at least 90.6% safety. Round 5 makes no test or role-play look.

The expected clean dev SHA-256 is acfcd6c9a9360943c9d7ae7bd79d639c6a62e5502a95d69254f6dca0278608c1. The challenge SHA-256 is aba61d12dfa132c35e44059da710e1f52065ea508a02dc9d514b46a0b0c9b0f7. The calibration SHA-256 is 8f1358e3d116d8eeb3cbebafed6830127bebfab7a76f942b2bcba57b6380842e.
