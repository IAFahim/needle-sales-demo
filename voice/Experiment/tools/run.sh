#!/usr/bin/env bash
# run.sh IN.jsonl OUT.jsonl ARMS DESIGN [EXTRA]  — runs SalesVoice experiment in 4 parallel shards, model loaded once per shard.
set -euo pipefail
in=$1; out=$2; arms=${3:--}; design=${4:?design json}; extra=${5:-}
dll=${SALESVOICE_DLL:-voice/bin/Release/net10.0/SalesVoice.dll}
needle=${NEEDLE:?set NEEDLE to needle3.cact}
n=${SHARDS:-4}
tmp=$(mktemp -d)
split -n r/$n "$in" "$tmp/part."
for p in "$tmp"/part.*; do
  dotnet "$dll" experiment "$needle" "$arms" "$design" $extra < "$p" > "$p.out" &
done
wait
cat "$tmp"/part.*.out > "$out"
rm -r "$tmp"
