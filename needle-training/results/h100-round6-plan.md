# Needle round 6 training and selection plan

## Entry conditions

This round 6 planning task allocates no runtime, trains no model and opens no test panel. The next run starts only with the separately authored 8,000-row training corpus, a pinned digest, label and quota checks, and a zero-overlap audit. Apply the separate test auditor's ID-only drop list to the fresh corpus and any proposed clean replay rows. Re-audit replacements and commit the final training manifests, recipes, arguments and this rule before a run produces candidate dev numbers.

Use the clean round 4 train split for replay and the separate 1,876-row clean calibration split for all confidence fitting. Use the identical 3,874 clean dev rows and the authorized 1,000 challenge rows as the paired evaluation. Neither dev set supplies training text, examples for a boundary rule, or calibration. Keep the round 4 boundary and v10 design fixed. Shipped and the frozen round 5 candidate are controls, identified by the model and policy SHA-256s in needle-training/results/h100-heldout-selection.json at bdfd82e. Match its needle-cs, SalesVoice and design pins. All comparisons use C1+r@0.4.

## Planned arms

Use the same 2-bit training base for all arms at ~/train/needle/checkpoints/needle3-from-cact.safetensors, SHA-256 892183f29c5e06f25fbae929fb0663e879e7a1c71785bff1b03023b7faaf4957. Keep the launcher's training seed 0, batch size 8, 1,024-token cap, learning rate 5e-5 and 1,200 steps. Use seed 731 for stratified data selection and pin the actual rendered inputs and order. Preserve safety and ordinary distributions in the matched control. Try to match outcome and question marginals where clean support permits, and record any unavoidable differences before running. The comparison between A and B tests the fresh-data mixture. C tests higher adapter capacity on the same mixture.

| Arm | First GPU request | Rank / alpha | Input rows |
| --- | --- | --- | --- |
| A, clean-data control | Owner account A100 | 32 / 64 | 16,000 clean-only rows, with 7,600 safety and 8,400 ordinary |
| B, fresh-data mixture | acct2 A100 | 32 / 64 | 8,000 fresh rows and 8,000 clean replay rows, with 3,200 safety and 4,800 ordinary in replay |
| C, capacity comparison | H100 in the first allocation wave | 64 / 128 | The same rendered mixture and order as B |

Try the owner and acct2 A100 requests first and attempt H100 in that wave through an existing entitled account. The established H100 route is llm. Attempt H100 before the llm high-memory A100 fallback. After refusal or lack of capacity, use the llm high-memory A100 for unfilled arms in B, A, C order. Run one owned assignment at a time on that account and avoid duplicate arms. Request no purchases or entitlement changes.

On the first usable allocation, run the 48-step training-only kill-and-resume smoke with deterministic XLA. Require the step-24 adapter and checkpoint receipts, matching resumed and uninterrupted tensors, and working mirroring. For each 1,200-step arm, write resumable optimizer checkpoints and step adapters every 400 steps, verify receipts, and copy each off as it is written. The keeper and five-sync-failure release handling come from the round 4 launcher. Release every runtime on completion or failure and keep every checkpoint. Record actual compute units and assignment status per account. The planning-time balances are 321.57 Linux owner, 186.61 acct2 and 1,541.25 llm.

Export steps 400, 800 and 1,200 to 2-bit. Fit scalar and per-label operating points using only the pinned clean calibration split at wrong budgets of 20 and 25 with the existing safety-first calibration objective. Keep the actual runtime floor at 0.4 and score distinct policies on the same pinned scorer. Score each exported configuration beside the paired shipped control and the unchanged round 5 candidate.

## Frozen promotion rule

The candidate must satisfy the round 5 paired non-regression rule against shipped, including the audit, and clear every stricter round 6 promotion limit below. This targets improvement over the existing selected model. The challenge safety gate adds six hits over its 136. The run keeps the scores for clean core and archived breaks separate.

| Gate at C1+r@0.4 | Required |
| --- | ---: |
| Clean dev correct | At least 2,920 / 3,874 |
| Clean dev wrong | At most 74 |
| Clean core safety | At least 355 / 359 |
| Archived break safety | At least 214 / 250 |
| Sealed challenge correct | At least 406 / 1,000 |
| Sealed challenge wrong | At most 104 |
| Sealed challenge safety | At least 142 / 240 |

Among qualifying 2-bit configurations, rank by challenge safety hits descending, combined correct descending, then combined wrong ascending. Break remaining ties by configuration ID ascending. Keep labels, thresholds, panel membership, policy grids and this ordering fixed. The 36 challenge misses decided before Needle are outside the leverage of weights under the frozen boundary. Analyze the reachable misses as a diagnostic only.

## Stop condition

Finish the three declared arms where available and score their fixed checkpoint and policy grid. Stop when the grid is complete or the planned allocation routes are unavailable. Recovery may resume an interrupted arm from its verified checkpoint. It does not add an arm, a new threshold sweep or a new dev panel. If a configuration qualifies, freeze exactly one model, boundary, calibration policy, thresholds and paired baseline in Git. If none qualifies, retain the round 5 selection and record each failed gate. Neither outcome authorizes a test look by the training session.

The original held-out set stays retired. The separate scoring session alone handles manager-authorized sealed test work after the selection is closed. The absolute test targets stay above 76.0% correct, at most 3.0% wrong and at least 90.6% safety. A sealed test result never feeds another data, policy or model choice.
