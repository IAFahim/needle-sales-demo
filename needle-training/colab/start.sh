#!/usr/bin/env bash
set -euo pipefail
session=$1
name=$2
mode=$3
data=$4
gpu=${GPU:-A100}
key=${COLAB_KEY:-$HOME/.ssh/id_ed25519_colab}
here=$(cd "$(dirname "$0")" && pwd)
repo=$(cd "$here/../.." && pwd)
put() {
  ssh -i "$key" -o IdentitiesOnly=yes -o "ProxyCommand=colab ssh --proxy-mode -s $session -i $key" \
    -o StrictHostKeyChecking=no -o UserKnownHostsFile=/dev/null -o LogLevel=ERROR -o ServerAliveInterval=20 \
    root@colab-runtime "$@"
}
run() {
  local rc=0
  for _ in 1 2 3; do
    put "$@" < /dev/null && return 0 || rc=$?
    [ "$rc" -eq 255 ] || return "$rc"
    sleep 10
  done
  return "$rc"
}
colab status -s "$session" > /dev/null 2>&1 || colab new -s "$session" --gpu "$gpu"
run nvidia-smi --query-gpu=name,memory.total,driver_version --format=csv,noheader
stage=$(mktemp -d)
trap 'rm -r "$stage"' EXIT
mkdir -p "$stage/needle/checkpoints" "$stage/needle/needle-training/tools"
ln -s "$repo/checkpoints/needle3-from-cact.safetensors" "$stage/needle/checkpoints/"
cp "$repo/needle-training/tools/finetune_shipped_bits.py" "$repo/needle-training/tools/finetune_resumable.py" \
  "$stage/needle/needle-training/tools/"
cp "$here/setup.sh" "$here/train.sh" "$here/launch.sh" "$here/requirements.txt" "$stage/"
latest=$(ls "${CKPT_ROOT:-$HOME/train/colab/ckpt}/$name"/step-*.npz 2> /dev/null | sort | tail -1 || true)
if [ -n "$latest" ]; then
  mkdir -p "$stage/ckpt-$name"
  ln -s "$latest" "$stage/ckpt-$name/"
  echo "resuming from $latest"
fi
gzip -c "$data" > "$stage/needle-train.jsonl.gz"
{
  sha256sum "$data" | sed 's|  .*|  needle-train.jsonl|'
  (cd "$stage" && sha256sum needle/checkpoints/needle3-from-cact.safetensors \
    needle/needle-training/tools/finetune_shipped_bits.py needle/needle-training/tools/finetune_resumable.py)
  [ -z "$latest" ] || (cd "$stage" && sha256sum "ckpt-$name/$(basename "$latest")")
} > "$stage/inputs.sha256"
tar -C "$stage" -chf - . | put "mkdir -p /content/run && tar -C /content/run -xf -"
run "bash /content/run/setup.sh"
run "bash /content/run/launch.sh $name $mode"
keep_log=${KEEP_LOG:-${TMPDIR:-/tmp}/colab-keep-$session.log}
setsid nohup colab exec -s "$session" --timeout 0 --env "KEEP_NAME=$name" -f "$here/keep.py" >> "$keep_log" 2>&1 < /dev/null &
sync_log=${SYNC_LOG:-${TMPDIR:-/tmp}/colab-sync-$session.log}
pgrep -f "sync.sh $session $name" > /dev/null ||
  setsid nohup "$here/sync.sh" "$session" "$name" >> "$sync_log" 2>&1 < /dev/null &
echo "started $name ($mode) on $session; keeper log $keep_log; checkpoint sync log $sync_log"
