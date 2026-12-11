#!/usr/bin/env bash
set -euo pipefail
needle_cs="$(cd "${1:?usage: web/check.sh <needle-cs dir>}" && pwd)"
web="$(cd "$(dirname "$0")" && pwd)"
dotnet build "$web/tests/LiveTests.csproj" -c Release -p:NeedleRoot="$needle_cs" -warnaserror -nologo -v q
dotnet "$web/tests/bin/Release/net10.0/LiveTests.dll"
