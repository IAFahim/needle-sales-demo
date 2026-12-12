#!/usr/bin/env bash
# Starts the live red-team call server. Usage: redteam/serve.sh <needle-cs> <log dir> [port]
set -euo pipefail
here="$(cd "$(dirname "$0")/.." && pwd)"
needle="$1"; dir="$2"; port="${3:-7300}"
(cd "$here/oddcalls" && dotnet build -c Release -p:NeedleRoot="$needle" -v q -nologo >/dev/null)
exec dotnet "$here/oddcalls/bin/Release/net10.0/OddCalls.dll" serve --needle "$needle/ref/hf/needle3.cact" \
  --whistle "$needle/ref/hf/whistle/whistle.cact" --dir "$dir" --port "$port" --pool "${POOL:-4}"
