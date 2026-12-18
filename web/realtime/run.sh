#!/usr/bin/env bash
set -euo pipefail

realtime=$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)
web=$(dirname -- "$realtime")
root=$(dirname -- "$web")
needle=${NEEDLE_SOURCE:-$(dirname -- "$root")/needle-cs}
export SOLER_REALTIME_HOME=${SOLER_REALTIME_HOME:-${HOME}/.local/share/fish-realtime-local}
export SOLER_REALTIME_PORT=${SOLER_REALTIME_PORT:-8784}
export SOLER_REALTIME_API_PORT=${SOLER_REALTIME_API_PORT:-8875}
python=${SOLER_REALTIME_PYTHON:-$SOLER_REALTIME_HOME/.venv/bin/python}
dotnet=${DOTNET_BIN:-dotnet}

if [[ -n "${SOLER_LLM_URL:-}" && -n "${SOLER_LLM_MODEL:-}" ]]; then
    export SOLER_BRAIN="${SOLER_BRAIN:-qwen}"
fi
export SOLER_NEEDLE=${SOLER_NEEDLE:-$needle/ref/hf/needle3.cact}
export SOLER_WHISTLE=${SOLER_WHISTLE:-$needle/ref/hf/whistle/whistle.cact}
export SOLER_PASSWORD_FILE=$SOLER_REALTIME_HOME/soler-password
export SOLER_PORT=$SOLER_REALTIME_API_PORT
export SOLER_ORIGIN=http://127.0.0.1:$SOLER_REALTIME_PORT
if [[ -z "${SOLER_ASR_URL:-}" && -r "$SOLER_REALTIME_HOME/asr-url" ]]; then
    export SOLER_ASR_URL="$(<"$SOLER_REALTIME_HOME/asr-url")"
fi
if [[ -z "${SOLER_TTS_HOST:-}" && -r "$SOLER_REALTIME_HOME/tts-host" ]]; then
    export SOLER_TTS_HOST="$(<"$SOLER_REALTIME_HOME/tts-host")"
fi
export OPENBLAS_NUM_THREADS=${SOLER_REALTIME_BLAS_THREADS:-2}
export OMP_NUM_THREADS=${SOLER_REALTIME_OMP_THREADS:-2}

if [[ ! -x $python || ( ${SOLER_BRAIN:-} != qwen && ! -r $SOLER_NEEDLE ) || ! -r $SOLER_WHISTLE ]]; then
    printf '%s\n' 'Set up the realtime Python environment and the pinned Needle and Whistle files first.' >&2
    exit 1
fi

"$python" - "$SOLER_PASSWORD_FILE" <<'PY'
import os
from pathlib import Path
import secrets
import sys

password = Path(sys.argv[1])
password.parent.mkdir(parents=True, exist_ok=True)
try:
    fd = os.open(password, os.O_WRONLY | os.O_CREAT | os.O_EXCL, 0o600)
except FileExistsError:
    pass
else:
    with os.fdopen(fd, 'w') as handle:
        handle.write(secrets.token_urlsafe(32) + '\n')
PY

cd -- "$web"
"$dotnet" build SolarWeb.csproj -c Release -m:1 --nologo -nr:false -p:UseSharedCompilation=false "-p:NeedleRoot=$needle"
"$dotnet" bin/Release/net10.0/SolarWeb.dll &
api_pid=$!
voice_pid=
cleanup() {
    kill "$api_pid" ${voice_pid:+"$voice_pid"} 2>/dev/null || true
    wait "$api_pid" ${voice_pid:+"$voice_pid"} 2>/dev/null || true
}
trap cleanup EXIT
trap 'exit 130' INT
trap 'exit 143' TERM

for attempt in {1..75}; do
    if curl --fail --silent "http://127.0.0.1:$SOLER_REALTIME_API_PORT/" >/dev/null; then
        break
    fi
    if ! kill -0 "$api_pid" 2>/dev/null; then
        wait "$api_pid"
        exit 1
    fi
    if (( attempt == 75 )); then
        printf '%s\n' 'Soler did not start on the requested loopback port.' >&2
        exit 1
    fi
    sleep 0.2
done

"$python" -u "$realtime/server.py" &
voice_pid=$!
wait -n "$api_pid" "$voice_pid"
