set -euo pipefail

action=train
case "$#" in
    2)
        case "$1" in
            --fetch-only) action=fetch ;;
            --watch-and-release) action=watch ;;
        esac
        session=$2
        ;;
    8) session=$1 ;;
    *) session="" ;;
esac
if [[ ! "$session" =~ ^[a-zA-Z0-9][a-zA-Z0-9_-]*$ || ( "$action" = train && "$#" -ne 8 ) ]]; then
    printf '%s\n' 'Usage: train_h100_arm.sh SESSION GPU MODE STEPS LR RANK DATA BASE' \
        '       train_h100_arm.sh --fetch-only SESSION' \
        '       train_h100_arm.sh --watch-and-release SESSION' >&2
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
allocated=0
keeper_pid=""

disconnect() {
    if [ -n "$keeper_pid" ]; then
        kill "$keeper_pid" 2>/dev/null || true
        wait "$keeper_pid" 2>/dev/null || true
        keeper_pid=""
    fi
    ssh -S "$socket" -O exit root@colab-runtime >/dev/null 2>&1 || true
}

finish() {
    local rc=$? released=0 attempt
    disconnect
    if [ "$allocated" -eq 1 ]; then
        "$colab" usage </dev/null || true
        for attempt in 1 2 3; do
            if "$colab" stop -s "$session" </dev/null; then
                released=1
                "$colab" usage </dev/null || true
                break
            fi
            if [ "$attempt" -lt 3 ]; then sleep 3; fi
        done
        if [ "$released" -ne 1 ]; then
            printf 'Runtime %s could not be released after three attempts\n' "$session" >&2
            rc=1
        fi
    fi
    rm -f "$stage/input.tar" "$stage/train.jsonl.gz" "$stage/train_needle.py" \
        "$stage/finetune_shipped_bits.py" "$stage/requirements.txt" "$stage/check_resume.py"
    rmdir "$stage" 2>/dev/null || true
    exit "$rc"
}
trap finish EXIT
trap 'exit 130' INT
trap 'exit 143' TERM

connect() {
    ssh -i "$key" -o IdentitiesOnly=yes -o "ProxyCommand=$colab ssh --proxy-mode -s $session -i $key" \
        -o StrictHostKeyChecking=accept-new -o UserKnownHostsFile="$dest/known_hosts" \
        -o ServerAliveInterval=20 -o ServerAliveCountMax=6 -o ConnectTimeout=45 \
        -M -S "$socket" -fnNT root@colab-runtime
}
q() { ssh -S "$socket" -o ProxyCommand=false root@colab-runtime "$@"; }
keep() {
    "$colab" exec -s "$session" --timeout 0 --env "KEEP_NAME=$session" -f "$here/keep.py" >> "$dest/keeper.log" 2>&1 </dev/null &
    keeper_pid=$!
}

declare -A verified=()
sync_files() {
    local paths file digest receipt target
    paths=$(q "cd $remote_root && find fit -type f -name '*.sha256'" </dev/null) || return
    while IFS= read -r receipt; do
        [ -n "$receipt" ] || continue
        [[ "$receipt" =~ ^fit/[a-zA-Z0-9_./-]+\.sha256$ && "$receipt" != *../* ]] || return 1
        file=${receipt%.sha256}
        target="$dest/${file#fit/}"
        [ -z "${verified[$receipt]:-}" ] || continue
        digest=$(q "cut -d ' ' -f1 '$remote_root/$receipt'" </dev/null) || return
        [[ "$digest" =~ ^[0-9a-f]{64}$ ]] || return 1
        if [ -f "$target.sha256" ]; then
            printf '%s  %s\n' "$digest" "$target" | sha256sum -c --status - || return
            verified[$receipt]=1
            continue
        fi
        mkdir -p "$(dirname "$target")" || return
        q "cat '$remote_root/$file'" </dev/null > "$target.partial" || return
        printf '%s  %s\n' "$digest" "$target.partial" | sha256sum -c --status - || return
        mv "$target.partial" "$target" || return
        printf '%s  %s\n' "$digest" "$(basename "$target")" > "$target.sha256.partial" || return
        mv "$target.sha256.partial" "$target.sha256" || return
        verified[$receipt]=1
        printf 'Copied %s\n' "$file"
    done <<< "$(printf '%s\n' "$paths" | sort)"
}

reconnect() {
    printf 'Reconnecting to %s\n' "$session"
    disconnect
    "$colab" status -s "$session" </dev/null || return
    "$colab" restart-kernel -s "$session" </dev/null || return
    connect || return
    keep
}

if [ "$action" = fetch ] || [ "$action" = watch ]; then
    "$colab" status -s "$session" </dev/null
    if [ "$action" = fetch ]; then
        connect
        sync_files </dev/null
        exit
    fi
    allocated=1
    if connect; then keep; fi
else
    gpu=$2
    mode=$3
    steps=$4
    lr=$5
    rank=$6
    data=$7
    base=$8
    if [[ ! "$rank" =~ ^[1-9][0-9]*$ || ! "$steps" =~ ^[1-9][0-9]*$ ]]; then
        printf '%s\n' 'Supply a valid rank and step count' >&2
        exit 2
    fi
    cp "$tools/train_needle.py" "$tools/finetune_shipped_bits.py" "$here/requirements.txt" "$stage/"
    gzip -c "$data" > "$stage/train.jsonl.gz"
    inputs=(train.jsonl.gz train_needle.py finetune_shipped_bits.py requirements.txt)
    if [ "${NEEDLE_RESUME_SMOKE:-0}" = 1 ]; then
        cp "$here/check_resume.py" "$stage/"
        inputs+=(check_resume.py)
    fi
    tar -cf "$stage/input.tar" -C "$stage" "${inputs[@]}"
    base_sha=$(sha256sum < "$base" | cut -d ' ' -f 1)
    data_sha=$(sha256sum < "$data" | cut -d ' ' -f 1)
    if "$colab" status -s "$session" >/dev/null 2>&1; then
        printf '%s\n' "Session $session already exists. Use --fetch-only or --watch-and-release to attach." >&2
        exit 1
    fi
    "$colab" usage </dev/null
    "$colab" new -s "$session" --gpu "$gpu" </dev/null
    allocated=1
    "$colab" usage </dev/null
    connect
    q "mkdir -p $remote_root; nvidia-smi --query-gpu=name,memory.total,driver_version --format=csv,noheader" </dev/null
    q "cd $remote_root && tar -xf - && gzip -d train.jsonl.gz && echo '$data_sha  train.jsonl' | sha256sum -c -" < "$stage/input.tar"
    q "cd $remote_root; setsid nohup bash -c 'uv venv -q -p 3.11 /content/venv && uv pip install -q -p /content/venv/bin/python -r requirements.txt && touch deps-ready' > deps.log 2>&1 < /dev/null &" </dev/null
    keep
    q "cd $remote_root && cat > base.safetensors.partial && echo '$base_sha  base.safetensors.partial' | sha256sum -c - && mv base.safetensors.partial base.safetensors" < "$base"
    q "cd $remote_root; for i in {1..60}; do [ ! -f deps-ready ] || exit 0; sleep 5; done; cat deps.log; exit 1" </dev/null
    printf -v train '%q ' env JAX_PLATFORMS=cuda XLA_FLAGS=--xla_gpu_deterministic_ops=true NEEDLE_TELEMETRY=0 DO_NOT_TRACK=1 /content/venv/bin/python \
        train_needle.py --base base.safetensors --train-jsonl train.jsonl --run-id "$session" --run-dir fit \
        --mode "$mode" --max-steps "$steps" --lr "$lr" --lora-rank "$rank" --lora-alpha "$((rank * 2))" \
        --batch-size 8 --max-len 1024 --save-every 400 --save-seconds 720 --no-early-stop
    work=$train
    if [ "${NEEDLE_RESUME_SMOKE:-0}" = 1 ]; then
        printf -v smoke '%q ' env NEEDLE_TELEMETRY=0 DO_NOT_TRACK=1 /content/venv/bin/python \
            check_resume.py --trainer train_needle.py --data train.jsonl --base base.safetensors --out fit/resume-smoke
        work="$smoke && printf 'verified\\n' > fit/resume-verified.txt && sha256sum fit/resume-verified.txt > fit/resume-verified.txt.partial && mv fit/resume-verified.txt.partial fit/resume-verified.txt.sha256 && $train"
    fi
    printf -v launch '%q ' bash -c "$work; rc=\$?; echo '$session end rc='\$rc >> chain.log; exit \$rc"
    q "cd $remote_root && mkdir fit && touch '$session-train.log' && (setsid nohup $launch >> '$session-train.log' 2>&1 < /dev/null &)" </dev/null
fi

poll() {
    sync_files || return
    q "cat $remote_root/$session-train.log" > "$dest/train.log.partial" || return
    mv "$dest/train.log.partial" "$dest/train.log" || return
    result=$(q "cd $remote_root && { [ ! -f chain.log ] || cat chain.log; }") || return
    if [ -n "$result" ]; then
        [[ "$result" =~ ^"$session end rc="[0-9]+$ ]] || return 1
        sync_files || return
        if [ "$result" = "$session end rc=0" ]; then
            [ -f "$dest/final-lora.safetensors.sha256" ] || return 1
        fi
        q "touch $remote_root/$session.fetched" || return
    fi
}

misses=0
while true; do
    if ! poll </dev/null; then
        misses=$((misses + 1))
        if [ "$misses" -ge 5 ]; then
            printf 'Five consecutive sync failures for %s; mirrored files remain in %s\n' "$session" "$dest" >&2
            exit 1
        fi
        reconnect || true
        sleep 10
        continue
    fi
    misses=0
    if [ -n "$result" ]; then
        printf '%s\n' "$result"
        [ "$result" = "$session end rc=0" ]
        exit
    fi
    sleep 12
done
