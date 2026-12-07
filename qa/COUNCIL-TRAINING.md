# Needle contrast-training follow-up

This follow-up focuses on differentiating a direct do-not-contact request, withdrawing an existing agreement, asking about policy, and quoting, negating or hypothesizing about a safety action. These distinctions must remain separate even when two utterances share the same keyword. The training files contain only newly authored synthetic examples, not recordings, customer data or the original holdout.

- Training: 70 single-pass tool rows, including 8 stop, 8 cancellation and 9 explicit empty-answer refusals. Ambiguous turns do not supply a local target. Development comparison: 35 independently drafted rows, frozen before training, with 8 stop/cancellation positives and 6 ambiguous refusals. Neither set estimates a real call error rate.
- Local toolchain: Cactus Compute 4.3.1 and JAX CPU, publicly pinned 20-layer checkpoint at revision `d6c7d6a2e9655505e0f8e23339356dd1705900eb`, checkpoint SHA-256 `c234c70dccc7a9115e7c41ac2e41d3655fea3b85c245dd898b46179fb90c6c0c`. Reuse the locally cached checkpoint and native engine with `CACTUS_TELEMETRY=0 DO_NOT_TRACK=1 HF_HUB_OFFLINE=1`. Do not use hosted training, text generation, or upload.
- Train-only arguments: one epoch, batch 5, rank 4/alpha 8, seed 5, no in-training validation, 768-token cap (accepted data padded to 512), at most six minutes. Training data SHA-256 `1dc810d97c8b870d78e1ade34a109c3fe60b5deefba45d86359858b739b19a49`; separate development data SHA-256 `2570b0ced2434a639cff65e5cc44a786f2c775deab4de7946cafb76f847d764d`.

The proposed development comparison uses matched W4A8 export settings before and after applying the adapter. It calls the vendor's native inference only, never the tool-executing agent loop. Count exact tool choices, direct stop/cancel recall, and explicit no-call output on ambiguity separately. A good score is not StateSmith verification or an audio result.

The [vendor fine-tuning guide](https://www.cactuscompute.com/blog/finetuning-needle) notes that local LoRA does not train the confidence head. This comparison removes the head in both builds to isolate the adapter. Do not use its scores as release confidence or bypass the pinned demo runtime. No effect, live call, real customer record, or deployment is in scope.

## Observed result

The strictly offline attempt completed all 14 CPU steps in 3 min 16 s. The adapter was 1,977,720 bytes, its ten matrices were finite, and all five learned update matrices were nonzero. Adapter SHA-256: `c36b33d6d2dbb7419beb8d2a4f5573b8b795f8ffc7b586f09c7b34ac808c17e3`. The matched exports differed in 96,837 of 63,437,076 bytes. The native engine returned identical labels and response types for every development row:

| Metric | Untuned W4A8 | Tuned W4A8 |
| --- | ---: | ---: |
| Exact label | 13/35 | 13/35 |
| Direct stop correct | 0/4 | 0/4 |
| Existing agreement cancellation correct | 3/4 | 3/4 |
| Ambiguous turn returns no call | 1/6 | 1/6 |

This candidate did not fix the failure and was not promoted. A larger, independently labeled set of matched direct, quoted, negated and conditional prompts plus a separate calibration set are needed before longer training can justify another release candidate. No tuning outcome here measures Whistle or the production StateSmith call path.
