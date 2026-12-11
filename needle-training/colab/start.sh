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
cp "$repo/needle-training/tools/finetune_shipped_bits.py" "$stage/needle/needle-training/tools/"
cp "$here/setup.sh" "$here/train.sh" "$here/requirements.txt" "$stage/"
gzip -c "$data" > "$stage/needle-train.jsonl.gz"
{
  sha256sum "$data" | sed 's|  .*|  needle-train.jsonl|'
  (cd "$stage" && sha256sum needle/checkpoints/needle3-from-cact.safetensors \
    needle/needle-training/tools/finetune_shipped_bits.py)
} > "$stage/inputs.sha256"
tar -C "$stage" -chf - . | put "mkdir -p /content/run && tar -C /content/run -xf -"
run "bash /content/run/setup.sh"
run "cd /content/run && { grep -qs '^$name start' chain.log || { setsid nohup bash train.sh $name $mode > /dev/null 2>&1 < /dev/null & }; }"
echo "started $name ($mode) on $session"
