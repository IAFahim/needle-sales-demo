#!/usr/bin/env bash
set -u
export NEEDLE_TELEMETRY=0 DO_NOT_TRACK=1 PYTHONUNBUFFERED=1
export XLA_PYTHON_CLIENT_MEM_FRACTION=${MEM_FRACTION:-0.9}
name=$1
mode=$2
run=/content/run
out="$run/needle-sales-${name#needle-}-lora.safetensors"
if [ "$mode" = 2bit ]; then
  cmd=(/content/venv/bin/python needle-training/tools/finetune_shipped_bits.py)
else
  cmd=(/content/venv/bin/needle finetune)
fi
mkdir -p "$run/ckpt-$name"
cd "$run/needle"
echo "$name start $(date -Is)" >> "$run/chain.log"
"${cmd[@]}" "$run/needle-train.jsonl" \
  --checkpoint checkpoints/needle3-from-cact.safetensors --epochs 1 --batch-size 8 --lr 2e-4 --lora-rank 16 \
  --lora-alpha 32 --max-len 1024 --val-split 0.02 --seed 0 --checkpoint-dir "$run/ckpt-$name" \
  --out "$out" > "$run/$name-train.log" 2>&1
echo "$name end rc=$? $(date -Is)" >> "$run/chain.log"
