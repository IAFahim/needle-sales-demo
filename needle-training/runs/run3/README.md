# run3: 2-bit, all lines, 1 epoch

- `needle-sales-2bit-e1-lora.safetensors`: the LoRA adapter, sha256 `bc781905505e48c04706f93f1d20ffa76bc5a5b04a4b9a25a7b657d79806631a`.
- `train.log`: the trainer's log from a Colab A100 (40 GB).
- `export.log`: writing the adapter from the final checkpoint.

How it was made:
- All 55,576 lines, 1 epoch (6,809 steps), batch 8, lr 2e-4, LoRA r16/a32, max-len 1024, seed 0, base `checkpoints/needle3-from-cact.safetensors`.
- Trained with `tools/finetune_resumable.py --shipped-bits`: the library's own loop, the 2-bit patch from `tools/finetune_shipped_bits.py`, and a checkpoint every 400 steps.
- The log's banner says "CQ W4": that is the library's global label. The patch quantizes each weight at its shipped width (4-bit embedding and mHC, 2-bit everything else).
- The run finished all 6,809 steps and saved `step-006809.npz`. It then ran out of GPU memory compiling the validation step, before the adapter was written.
- The adapter was then written on the CPU from that checkpoint, with `--resume --skip-val` and the same flags. No step was retrained, so there is no validation loss.
- An earlier attempt on the RTX 3060, with the old trainer, failed the same way at step 6,800 of 6,809 (the last batch has one line, and its new shape needed GPU memory the 12 GB card no longer had). It had no checkpoints, so it was lost. The trainer now writes the adapter before validation.

The model file is not committed. Rebuild it with `~/train/tools/needle_post.sh needle-2bit-e1 <this adapter> 2bit`. The result was `needle-2bit-e1.cact`, sha256 `0070ba9a93481f181702cc5b1ed8eb4e1bb63221b4580351da15890c9fbbc363`: needle3.cact's widths with the adapter merged, and the shipped confidence head spliced in.

Scores: `../../results/README.md`.
