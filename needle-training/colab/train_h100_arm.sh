set -euo pipefail

if [ "$#" -ne 8 ]; then
    printf '%s\n' 'Usage: train_h100_arm.sh SESSION GPU MODE STEPS LR RANK DATA BASE' >&2
    exit 2
fi
session=$1
gpu=$2
mode=$3
steps=$4
lr=$5
rank=$6
data=$7
base=$8
if [[ ! "$session" =~ ^[a-zA-Z0-9][a-zA-Z0-9_-]*$ || ! "$rank" =~ ^[1-9][0-9]*$ || ! "$steps" =~ ^[1-9][0-9]*$ ]]; then
    printf '%s\n' 'Supply a valid session name, rank, and step count' >&2
    exit 2
fi
colab=${COLAB_CLI:-$HOME/.local/bin/colab}
key=${COLAB_KEY:-$HOME/.ssh/id_ed25519_colab}
dest=${CKPT_ROOT:-$HOME/train/colab/ckpt}/$session
here=$(cd "$(dirname "$0")" && pwd)
tools="$here/../tools"

mkdir -p "$dest"
stage=$(mktemp -d /tmp/needle-colab.XXXXXX)
socket="$stage/ssh"
remote_root=/content/run
complete=0
allocated=0
training=0

finish() {
    rc=$?
    ssh -S "$socket" -O exit root@colab-runtime >/dev/null 2>&1 || true
    if [ "$allocated" -eq 1 ] && { [ "$complete" -eq 1 ] || [ "$training" -eq 0 ]; }; then
        "$colab" usage </dev/null || true
        if "$colab" stop -s "$session" </dev/null; then
            "$colab" usage </dev/null || true
        else
            rc=1
        fi
    fi
    rm -f "$stage/input.tar" "$stage/train.jsonl.gz" "$stage/train_needle.py" \
        "$stage/finetune_shipped_bits.py" "$stage/requirements.txt"
    rmdir "$stage" 2>/dev/null || true
    exit "$rc"
}
trap finish EXIT

cp "$tools/train_needle.py" "$tools/finetune_shipped_bits.py" "$here/requirements.txt" "$stage/"
gzip -c "$data" > "$stage/train.jsonl.gz"
tar -cf "$stage/input.tar" -C "$stage" train.jsonl.gz train_needle.py finetune_shipped_bits.py requirements.txt
base_sha=$(sha256sum < "$base" | cut -d ' ' -f 1)
data_sha=$(sha256sum < "$data" | cut -d ' ' -f 1)

if "$colab" status -s "$session" >/dev/null 2>&1; then
    printf '%s\n' "Session $session already exists" >&2
    exit 1
fi
"$colab" usage </dev/null
"$colab" new -s "$session" --gpu "$gpu" </dev/null
allocated=1
"$colab" usage </dev/null
connect() {
    ssh -i "$key" -o IdentitiesOnly=yes -o "ProxyCommand=$colab ssh --proxy-mode -s $session -i $key" \
        -o StrictHostKeyChecking=accept-new -o UserKnownHostsFile="$dest/known_hosts" \
        -o ServerAliveInterval=20 -o ServerAliveCountMax=6 -o ConnectTimeout=45 \
        -M -S "$socket" -fnNT root@colab-runtime
}
q() { ssh -S "$socket" -o ProxyCommand=false root@colab-runtime "$@"; }
keep() {
    "$colab" exec -s "$session" --timeout 0 --env "KEEP_NAME=$session" -f "$here/keep.py" >> "$dest/keeper.log" 2>&1 </dev/null &
}
connect

q "mkdir -p $remote_root; nvidia-smi --query-gpu=name,memory.total,driver_version --format=csv,noheader" </dev/null
q "cd $remote_root && tar -xf - && gzip -d train.jsonl.gz && echo '$data_sha  train.jsonl' | sha256sum -c -" < "$stage/input.tar"
q "cd $remote_root; setsid nohup bash -c 'uv venv -q -p 3.11 /content/venv && uv pip install -q -p /content/venv/bin/python -r requirements.txt && touch deps-ready' > deps.log 2>&1 < /dev/null &" </dev/null
keep
q "cd $remote_root && cat > base.safetensors.partial && echo '$base_sha  base.safetensors.partial' | sha256sum -c - && mv base.safetensors.partial base.safetensors" < "$base"
q "cd $remote_root; for i in {1..60}; do [ ! -f deps-ready ] || exit 0; sleep 5; done; cat deps.log; exit 1" </dev/null

printf -v train '%q ' env JAX_PLATFORMS=cuda NEEDLE_TELEMETRY=0 DO_NOT_TRACK=1 /content/venv/bin/python \
    train_needle.py --base base.safetensors --train-jsonl train.jsonl --run-id "$session" --run-dir fit \
    --mode "$mode" --max-steps "$steps" --lr "$lr" --lora-rank "$rank" --lora-alpha "$((rank * 2))" \
    --batch-size 8 --max-len 1024 --save-every 400 --save-seconds 720 --no-early-stop
printf -v launch '%q ' bash -c "$train; rc=\$?; echo '$session end rc='\$rc >> chain.log; exit \$rc"
q "cd $remote_root && mkdir fit && touch '$session-train.log' && (setsid nohup $launch >> '$session-train.log' 2>&1 < /dev/null &)" </dev/null
training=1

sync_files() {
    local paths file digest receipt target
    paths=$(q "cd $remote_root && find fit -type f -name '*.sha256' | sort" </dev/null) || return
    while IFS= read -r receipt; do
        [ -n "$receipt" ] || continue
        file=${receipt%.sha256}
        target="$dest/${file#fit/}"
        [ ! -f "$target.sha256" ] || continue
        digest=$(q "cut -d ' ' -f1 $remote_root/$receipt" </dev/null) || return
        [[ "$digest" =~ ^[0-9a-f]{64}$ ]] || return 1
        mkdir -p "$(dirname "$target")" || return
        q "cat $remote_root/$file" </dev/null > "$target.partial" || return
        printf '%s  %s\n' "$digest" "$target.partial" | sha256sum -c --status - || return
        mv "$target.partial" "$target" || return
        printf '%s  %s\n' "$digest" "$(basename "$target")" > "$target.sha256" || return
        printf 'Copied %s\n' "$file"
    done <<< "$paths"
}

reconnect() {
    printf 'Reconnecting to %s\n' "$session"
    ssh -S "$socket" -O exit root@colab-runtime >/dev/null 2>&1 || true
    "$colab" status -s "$session" </dev/null || return
    "$colab" restart-kernel -s "$session" </dev/null || return
    connect || return
    keep
}

misses=0
while true; do
    if ! sync_files || ! q "cat $remote_root/$session-train.log" </dev/null > "$dest/train.log.partial"; then
        misses=$((misses + 1))
        [ "$misses" -lt 5 ]
        reconnect || true
        sleep 10
        continue
    fi
    misses=0
    mv "$dest/train.log.partial" "$dest/train.log"
    result=$(q "grep '^$session end rc=' $remote_root/chain.log 2>/dev/null || true" </dev/null)
    if [ -n "$result" ]; then
        if ! sync_files || ! q "touch $remote_root/$session.fetched" </dev/null; then
            reconnect || true
            sleep 10
            continue
        fi
        complete=1
        printf '%s\n' "$result"
        [ "$result" = "$session end rc=0" ]
        exit
    fi
    sleep 12
done
