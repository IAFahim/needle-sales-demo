# Synthetic conversation gate

From the demo checkout, after building the offline voice executable:

```sh
python3 -m unittest discover -s qa -p test_evaluate.py
python3 qa/evaluate.py export-train qa/conversations.jsonl > train-only.jsonl
python3 qa/evaluate.py requests qa/conversations.jsonl > requests.jsonl
SalesVoice batch /path/to/needle3.cact <requests.jsonl >predictions.jsonl
python3 qa/evaluate.py score qa/conversations.jsonl predictions.jsonl >report.json
```

Use the real voice CLI invocation from its README in place of `SalesVoice`. The requests stream and score default to **holdout**. To run development data instead, use `--split train` on both commands. Do not use held-out failures to fit a threshold or train a model and then call that same split unseen. Once inspected and used in tuning, retire those families and generate a fresh independently labeled holdout. Ordinary phrases may recur between families; identical entire conversation texts and family overlap across splits are rejected. IDs and turn numbers identify predictions; turn numbers begin at zero.

The exporter creates labeled **training candidates**, not a trained artifact. Human review the labels first, especially refusals, stop/cancel scope, speaker changes, near-negations, and uncertain speech. A typed event is not permission to do anything. No real audio, contact data, or external calls are required. Acoustic/dialect tags are optional author-supplied test descriptors, not inferred traits. A transcript tagged “noisy” does not measure Whistle; use real fixture WAVs with known reference events for an audio result. This scorer measures event labels across conversations, not StateSmith transitions, telephony behavior, or unseen real-world accuracy.

Scoring requires each selected (id, turn) exactly once for a pass. Missing records, null predictions, and missing event values get **NoPrediction** and no correctness credit. Unknown or duplicate keys and invented labels invalidate the input. An exact failure for a protected event is counted even if the model abstains. The narrower **false_continue_proxy** counts protected events labeled Acknowledge or Repeat; it is not an observed downstream continuation. Wrongly mapping Stop to Decline is a missed protected route even though it is not in that narrower counter. The report includes per-turn confusion, whole conversations correct, subset counts, tagged breakdowns, and failed IDs, but never transcript text. No aggregate score proves a recall bound on live calls.

Exit 0 means an exact pass; exit 1 means valid predictions had misses; exit 2 means invalid inputs. With `--report-only`, valid predictions with misses return 0 but the reported gate still reads FAIL. Score predictions from the same split as the exported requests.
