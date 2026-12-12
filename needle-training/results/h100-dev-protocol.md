# Needle H100 experiment protocol

The prior confidence refit passed its dev gate and missed both test gates. Wrong answers rose from 35/2,485 on dev to 135/4,412 on the second test look. Safety fell from 443/469 to 730/806. The older frozen-head rebuild also had a dev-to-test wrong-rate increase, from 5.75% to 6.7%.

## Replacement dev split

Seed 731 assigns linked source families and 0.90 token-Jaccard components to splits. The dev core has 3,005 ordinary seed and variant rows. The challenge panel contains 1,000 independently authored break rows. Calibration has 2,001 different rows and training has 24,662. The test, role-play and candidate holdouts serve as an exclusion list for text, IDs and near-copies. Training uses approved source files for seeds, variants, candidate train and dev, and ordinary role-play training lines. Fuzz and breaker files are excluded from training.

The scoring dependency is `needle-cs` `dc95210d80ed074c1cc805b9722aa1ff24dec52b`. The shipped file SHA-256 is `c9d915eca282ed42d1a09b143b592adb4cc6744ffe2d294adf5cfc5548170c38`. On the replacement dev split, its `C1+r@0.4` gives 3,012 correct, 806 re-asks, 77 wrong, and 614/641 safety hits. Core wrong is 33/3,005 with safety 404/408. Challenge wrong is 44/1,000 with safety 210/233. The challenge results expose risk that the aggregate hides.

## Candidate rule

Start with 2-bit rank 16 at learning rate 6e-5 for 1,200 steps. On spare A100s, compare 2-bit rank 8 at 1.5e-4 and 4-bit rank 16 at 6e-5 for 800 steps. Use batch size 8 and a 1,024-token cap. Save at steps 400, 800, and 1,200 as applicable. Start runs only after a kill-and-resume smoke comparison succeeds. Run export and scoring on the Linux PC.

Compare the frozen head and confidence-bias calibration. Scout head floors of 0.4, 0.65, 0.8, 0.9, 0.94, 0.96, 0.98 and 0.99 on dev. Translate viable floors into a model bias and verify the resulting file with the actual runtime floor of 0.4, including decode confidence. The scout is a screening step. A candidate passes on its own measured 0.4 result if it has at least 3,044 correct, at most 77 wrong, at least 404 core safety hits and at least 212 challenge safety hits. Core wrong must stay at or below 33 and challenge wrong at or below 44. Rank passing candidates by total correct, safety hits, then fewer wrong, with ties favoring the earlier checkpoint. Prefer a passing 2-bit file for shipment.

Commit the chosen checkpoint, model hash and dev counts before scoring the candidate and a fresh shipped baseline on the 4,412 test lines. The candidate gets one inference look. Test requires at least 3,354 correct, at most 132 wrong, and at least 731/806 safety hits. Report the role-play set separately. If all trained candidates miss the dev rule, report their dev results and preserve the candidate test look. The already specified shipped baseline can be rescored once on the pinned dependency after all dev choices close.

## Follow-up after the first W4 dev score

W4 step 400 with the frozen head had 271 wrong at 0.4. At 0.94 it had 61 wrong and 3,005 correct. All eight floors had 210/233 challenge safety hits. Add two dev-only experiments with the same gate. Refit the post-pool head on the 2,001 calibration rows with the bounded confidence dump and `post` fit from `needle-sales-demo` `802ac166f3b5467ebb2d762bfeb32ce2313ed396`. Try this first on W4 step 400 and 2-bit rank 16 step 400. Use the rebuild harness and pinned `needle-cs` for final measurements. Also try 2-bit rank 16 at 1.2e-4 for 1,200 steps on the fallback-focused training split. It keeps all 4,979 training rows for which the rules return no outcome and a deterministic quarter of the rule-handled training rows, for 9,827 lines total. Both experiments use the original dev and test rules above.

The 2-bit rank-8 step-800 checkpoint hit 211/233 challenge safety rows at 0.4. The fallback-focused step-400 checkpoint hit 212/233 but had 184 wrong. Extend the post-head fit to those two checkpoints and score the fallback step-400 model between 0.4 and 0.65 in increments of 0.05. Score the refitted fallback head at the original scout floors and the intermediate floors 0.45, 0.50, 0.55, 0.60, 0.70, 0.75 and 0.85. Keep the same dev rule for a candidate and verify any chosen operating point at the actual 0.4 floor.

## Dev decision before the baseline test rerun

Zero trained configurations passed the dev rule. The physical W4 step-800 bias calibration at 0.4 recorded 3,017 correct, 68 wrong, and 210/233 challenge safety hits. The shipping-width fallback step-400 model at 0.4 recorded 3,079 correct, 184 wrong, and 212/233 challenge safety hits. Its post-head refit at 0.4 recorded 3,013 correct, 93 wrong, and 210/233 challenge safety hits. Candidate selection is closed with no eligible model. The one pinned baseline rerun uses the shipped SHA-256 above, the original v10 design, and both `C1@0.4` and `C1+r@0.4` on the 4,412 test rows. The third candidate look stays unused.
