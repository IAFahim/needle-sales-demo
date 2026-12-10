#!/usr/bin/env bash
set -euo pipefail

app_dir="$(cd -- "$(dirname -- "$0")" && pwd)"
source_dir="${SOLER_SOURCE:-$(dirname -- "$app_dir")}"
if [[ ! -f "$source_dir/checks/ConversationFlow.cs" && -z "${SOLER_SOURCE:-}" ]]; then
  source_dir="$(dirname -- "$source_dir")/needle-sales-pr10"
fi
needle_dir="${NEEDLE_SOURCE:-$(cd -- "$app_dir/../.." && pwd)/needle-cs}"
dotnet_bin="${DOTNET_BIN:-dotnet}"
if [[ -z "${DOTNET_BIN:-}" && -x "$HOME/.dotnet/dotnet" ]]; then
  dotnet_bin="$HOME/.dotnet/dotnet"
fi

export SOLER_PASSWORD_FILE="${SOLER_PASSWORD_FILE:-${XDG_STATE_HOME:-$HOME/.local/state}/soler/password}"
export SOLER_NEEDLE="${SOLER_NEEDLE:-$needle_dir/ref/hf/needle3.cact}"
if [[ -z "${SOLER_WHISTLE+x}" && -f "$needle_dir/ref/hf/whistle/whistle.cact" ]]; then
  export SOLER_WHISTLE="$needle_dir/ref/hf/whistle/whistle.cact"
fi

cd -- "$app_dir"
"$dotnet_bin" build SolarWeb.csproj -c Release -m:1 -nr:false -p:UseSharedCompilation=false \
  -p:WarningsNotAsErrors=NU1900 -p:SalesRoot="$source_dir" -p:NeedleRoot="$needle_dir"
exec "$dotnet_bin" bin/Release/net10.0/SolarWeb.dll
