# Needle qualification protocol after round 4

The round 3 dev qualification is invalid because its safety scan was derived from the measured challenge misses. The round 3 additions and examples were removed in full. There are no retained round 3 safety alternatives to justify. For any future boundary change, record the training row IDs and rule rationale before looking at dev outcomes. Use a separate calibration split for confidence fitting.

## Dataset boundaries

The original 4,412-line test set and the old dev challenge panel are retired. Use the original test data only for exclusion checks. All 888 original Break 3 rows belong to that closed test set. The round 4 diagnostic comparison uses surviving historical dev core rows and archived Break 1 and 2 rows absent from the training, dev and calibration history. The archived challenge covers all 16 available Break 3 stress tags. Independent Break 3 examples and fresh qualification still require the manager's sealed panels.

The split audit checks IDs, source families, normalized text, filler-stripped text with at least four words, token-set Jaccard at 0.90, and character four-gram Jaccard at 0.80 on both normalized forms. It excludes adjacent repeats and specified filler words before filler comparisons. The old test, role-play and candidate holdouts are exclusion inputs. Reproduce the diagnostic split with prepare_h100_data.py and the original historical split directory. Record the resulting fingerprints. These diagnostics compare retained models and policies. They cannot undo contamination of their original training inputs or qualify a model.

## Scoring and selection

Freeze the qualification rule before inspecting outcomes on the sealed challenge. Choose checkpoints, confidence floors and policies on the approved calibration and dev splits. Commit the selection, measured dev counts and acceptance limits before starting either test or role-play. Role-play stays separate from the primary test and cannot feed a choice. The current harness rejects original test IDs and requires a closed-selection commit for known role-play IDs.

For a sealed evaluation, commit needle-training/results/h100-heldout-selection.json with selection_closed set to true, sealed_dataset_sha256 as the list of allowed dataset digests, and model_sha256, policy_sha256, salesvoice_sha256, needle_inference_sha256, design_sha256, arms and floors matching the frozen configuration. Record baseline_model_sha256 and baseline_policy_sha256 for the paired shipped comparator. Use null for an unused policy. Pass the full commit SHA with --selection-commit. Score the pair on the same rows, arms, floors, design and binary pins. Use compare_eval_runs.py to verify their fingerprints and emit paired changes by ID. Record available controls before seeing held-out output.

The round 1 post-head AUC was lower for three checkpoints and improved for one W4 checkpoint. Those fits selected on only 11 to 69 validation rows, and the 0.94 threshold was scouted and verified on the same dev rows. They remain historical diagnostics. The original threshold rules were committed before first candidate dev output, but the later protocol commits recorded runs already in flight. Freeze new arms and evaluation rules before executing a sweep. Include shipped weights with the same reserved calibration procedure as a control.

## Runtime and checkpoints

Use one pinned Needle dependency and one scoring harness for paired model comparisons. Record binary hashes with each score. The historical pre-pin archive serves only to trace drift. Paired results must use the same scorer and boundary.

The Colab launcher owns and releases runtimes it creates, including after five consecutive mirror failures. Use --fetch-only SESSION to mirror verified files from an existing owned session after its prior SSH connection is closed. This mode leaves the runtime assigned. Use --watch-and-release SESSION to take responsibility for monitoring and releasing an existing owned session. Neither attach path creates a new runtime or starts training. Preserve verified files and inspect reported release failures. The production GPU launcher enables the deterministic XLA setting used by the resume smoke. Each published optimizer checkpoint is preceded by a verified step adapter, and a legacy missing adapter can be restored from a verified checkpoint on resume.
