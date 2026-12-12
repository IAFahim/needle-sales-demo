#!/usr/bin/env bash
set -u
export NEEDLE_TELEMETRY=0 DO_NOT_TRACK=1 PYTHONUNBUFFERED=1
export XLA_PYTHON_CLIENT_MEM_FRACTION=${MEM_FRACTION:-0.9}
name=$1
mode=$2
run=/content/run
out="$run/needle-sales-${name#needle-}-lora.safetensors"
bits=()
[ "$mode" = 2bit ] && bits=(--shipped-bits)
mkdir -p "$run/ckpt-$name"
cd "$run/needle"
echo "$name start $(date -Is)" >> "$run/chain.log"
/content/venv/bin/python needle-training/tools/finetune_resumable.py "$run/needle-train.jsonl" "${bits[@]}" \
  --checkpoint checkpoints/needle3-from-cact.safetensors --epochs 1 --batch-size 8 --lr 2e-4 --lora-rank 16 \
  --lora-alpha 32 --max-len 1024 --val-split 0.02 --seed 0 --checkpoint-dir "$run/ckpt-$name" \
  --save-every "${SAVE_EVERY:-400}" --resume --out "$out" >> "$run/$name-train.log" 2>&1
echo "$name end rc=$? $(date -Is)" >> "$run/chain.log"
