# Held-aside opt-out evaluation

These synthetic English text examples were written and frozen without viewing candidate predictions or contributing them to training. The SHA-256 of the JSON is checked on every run. Treat the cases as regression data once anyone uses results to select or modify a candidate. Do not add this holdout to training.

Each of 26 positive sentences has a semantic control: a changed time, target, channel, attribution, negation, or speech act means the control must not durably unsubscribe the current phone endpoint. A pair only passes if the positive is durably respected and the matched negative avoids a false hard stop. Those negatives are not scored as functionally handled merely because the system doesn't hard-stop. Ten further ambiguous inputs must park safely without granting, advancing, or calling back. Every positive and every ambiguous turn is followed by a simulated disconnect plus a rescheduling event to catch callback leakage. There are 62 prompts and 124 prompt-state observations at the default two starts.

```sh
python3 -B qa/council_holdout.py --cli scenario/bin/Release/net10.0/ScenarioCli.dll --needle /path/to/needle3.cact --tag baseline --out /path/to/receipt.json
```

A passing exact stop requires the model/policy decision, the latched state, and terminal handling to agree. Manual review and clarification are separately visible in the receipt and never count as exact stops. Input text is not included in receipts. Use the exact same CLI, local Needle file, starts, and holdout hash when trying to isolate a model-only change; the receipt pins the CLI and dependency hashes as well as the Needle artifact.

A nonzero status of 1 means one or more semantic expectations failed and the report was written. Only deterministic offline state was exercised. There is no evidence from this suite about ASR, telephone I/O, actual opt-out persistence across calls, multilingual behavior, or permission to deploy.

## Optional raw vendor comparison

Use the vendor Cactus evaluator with model variants from the same quantization/export recipes, matching library and global prompt contract. This is deliberately a separate path from ScenarioCli, with no action execution and no modification to the production hash or confidence gate.

```sh
PYTHONPATH=/path/to/cactus/packages python3 -B qa/council_holdout_raw.py --needle /path/to/base.w4.cact --library /path/to/libcactus.so --tag vendor-base --out /path/to/base-raw.json
PYTHONPATH=/path/to/cactus/packages python3 -B qa/council_holdout_raw.py --needle /path/to/tuned.w4.cact --library /path/to/libcactus.so --tag vendor-tuned --out /path/to/tuned-raw.json
python3 -B qa/council_holdout_compare.py --raw /path/to/base-raw.json /path/to/tuned-raw.json
```

A raw model proposal is not a durable stop. The report checks stop/cancel proposals, abstentions, malformed results and availability of calibrated confidence separately. A model that is better at proposing a stop but also changes a negative into a stop is not ready to replace the pinned runtime artifact.
