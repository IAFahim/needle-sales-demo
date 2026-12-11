# run4: 4-bit (W4), all lines, 1 epoch

- `needle-sales-w4-e1-lora.safetensors`: the LoRA adapter, sha256 `7c1b023628c6efb6f3e427ebd7ecd9f3495ae020e91d2b8043628c76c7451dfb`.
- `train.log`: the trainer's log from a Colab A100 (40 GB).

How it was made:
- All 55,576 lines, 1 epoch (6,809 steps), batch 8, lr 2e-4, LoRA r16/a32, max-len 1024, seed 0, base `checkpoints/needle3-from-cact.safetensors`.
- Trained with plain `needle finetune` at W4 numerics. It ran 78 minutes, compile and validation included.
- Final loss 0.0118, validation loss 0.0186. 887 of the 1,111 held-out calls were exact on the W4 weights.
- A first A100 session was reclaimed by Colab and lost. This is the second, started on 11 December at 15:55.

The model file is not committed. Rebuild it with `~/train/tools/needle_post.sh needle-w4-e1 <this adapter> w4`. The result was `needle-w4-e1.cact`, sha256 `1e1c6895740545bf546e7037d331c86d1e53b18e4168815c73b5e9d3822769bf`. It needs needle-cs with IAFahim/needle-cs#136; earlier needle-cs reads 4-bit projections wrong.

Scores: `../../results/README.md`.
