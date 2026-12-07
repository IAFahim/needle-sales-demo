# Local Needle training smoke test

This is for synthetic event labels only. It does not train Whistle, automate any real call, calibrate confidence, or qualify a model for release. Run the exporter from the demo checkout:

```sh
python3 -m unittest discover -s qa -p 'test_*.py'
python3 qa/export_cactus.py qa/conversations.jsonl > /tmp/needle-sales-train.jsonl
```

The exporter reads the runtime tool names, descriptions, and system prompt from `voice/Models.cs`. Stop, cancel, and other protected intents get a global target and no local row. Ordinary labeled responses get `no_global`, then their local target as a separate row. Any `Unclear` turn has no permission to open the local pass: it uses the global empty-answer refusal target and makes no local row. Holdout, partial, low-quality, empty, overlength and obvious numeric/private-like rows are not exported. Tool arguments stay empty; nothing here grants consent, makes promises, or performs external work.

Install `cactus-compute[train]==4.3.1` in an isolated environment and run the **local** `cactus finetune` command only. The trainer may fetch the base weights from Hugging Face; it does not need to upload the training data. Do not use the hosted commands, generator, or upload flags. Start with a bounded one-epoch dry engineering check, not an accuracy claim:

```sh
JAX_PLATFORMS=cpu timeout --kill-after=15s 10m cactus finetune /tmp/needle-sales-train.jsonl \
  --epochs 1 --batch-size 4 --max-len 768 --lora-rank 4 --lora-alpha 8 \
  --seed 0 --val-split 0 --generate 0 --out /tmp/needle-sales-pilot.safetensors
```

The adapter is deliberately not a release artifact. [Cactus's guide](https://www.cactuscompute.com/blog/finetuning-needle) documents that a locally tuned export lacks the calibrated confidence head; the pinned voice demo uses an exact model hash and abstains without confidence. Keep any result isolated. The trainer's automatic row-wise validation is a smoke signal only, not a family-isolated evaluation. Do not tune on the held-out report. Review the synthetic labels, grow development families, and measure any candidate with a fresh, independently labeled holdout plus model-specific refusal/calibration checks. Real Whistle robustness needs licensed or synthetic labeled audio and separate acoustic evaluation.

The reference smoke export contained 93 records: 63 global (including 10 explicit refusals) and 30 local. Cactus accepted all 93, with 512-token padding. The selected run uses 20 layers, rank 4, batch 4, and 24 optimizer steps in one epoch with deliberately no in-training validation. The pinned base revision is `d6c7d6a2e9655505e0f8e23339356dd1705900eb`; its full-precision checkpoint SHA-256 is `c234c70dccc7a9115e7c41ac2e41d3655fea3b85c245dd898b46179fb90c6c0c`. For a read-only home, set `XDG_CACHE_HOME` and `HF_HOME` to a local writable scratch directory. SOCKS-proxy environments can need `socksio==1.0.0` for the public checkpoint download.

## Observed CPU pilot

The 93-record attempt reached 13 of 24 steps before the cloud computer disconnected, so it produced no adapter. A shortened repeat selected the first 24 entries by round-robin over lexically sorted target labels (empty answers grouped as `refusal`), preserving source order within each label. It completed one epoch and six training steps on CPU. The result was a 1,977,664-byte adapter; all ten matrices were finite and each of the five learned update matrices had a nonzero value. The selected data hash was `fbaaf3531c062a68ff09cdce99c252fc7d9928edffd3e9fe25fde2192e0f9097`; the adapter hash was `aa60ee983c26be7ea624b69c45fa2a5bc7cd268dc8ec6948af205e59b248bf3d`. This validates the local export/train/write path only. No held-out performance was measured and no runtime configuration or model was changed.
