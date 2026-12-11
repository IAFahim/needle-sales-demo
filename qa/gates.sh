#!/usr/bin/env bash
set -u
needle_cs="$(cd "${1:?usage: qa/gates.sh <needle-cs dir> [out dir]}" && pwd)"
repo="$(cd "$(dirname "$0")/.." && pwd)"
out="$(mkdir -p "${2:-$repo/gates-out}" && cd "${2:-$repo/gates-out}" && pwd)"
cd "$repo"
fail=0
step() {
  local name="$1"; shift
  local t0=$SECONDS
  "$@" > "$out/$name.txt" 2>&1
  local rc=$?
  printf '%-18s rc=%s %4ss  %s\n' "$name" "$rc" "$((SECONDS-t0))" "$(tail -1 "$out/$name.txt" | cut -c1-100)"
  [ $rc -ne 0 ] && fail=1
  return 0
}
step build-scenario dotnet build scenario/ScenarioCli.csproj -c Release -p:NeedleRoot="$needle_cs" -warnaserror
step build-voice dotnet build voice/SalesVoice.csproj -c Release -p:NeedleRoot="$needle_cs" -warnaserror
step build-candidate dotnet build qa/candidate/CandidateRunner.csproj -c Release -warnaserror
cli=scenario/bin/Release/net10.0/ScenarioCli.dll
step checks bash -c 'cd checks && dotnet run -c Release'
for g in host-checks calendar-checks plan-checks inquiry-checks seam-checks; do step "$g" dotnet "$cli" "$g"; done
step candidate-checks dotnet qa/candidate/bin/Release/net10.0/CandidateRunner.dll checks .
step selftest dotnet voice/bin/Release/net10.0/SalesVoice.dll selftest
step unittest python3 -m unittest discover -s qa -p 'test_*.py'
needle="$needle_cs/ref/hf/needle3.cact"
whistle="$needle_cs/ref/hf/whistle/whistle.cact"
if [ -f "$needle" ] && [ -f "$whistle" ]; then
  step scenario-check python3 qa/scenario_check.py "$cli" --needle "$needle" --whistle "$whistle"
  step plan-integration python3 qa/plan_integration_check.py "$cli" --needle "$needle" --whistle "$whistle"
  step calendar-fuzz python3 qa/scenario_calendar_fuzz.py --cli "$cli" --needle "$needle"
  step build-oddcalls dotnet build oddcalls/OddCalls.csproj -c Release -p:NeedleRoot="$needle_cs" -warnaserror
  step oddcalls dotnet oddcalls/bin/Release/net10.0/OddCalls.dll run --n 3000 --mode turn --needle "$needle" --whistle "$whistle" --out "$out/oddcalls" --audio "${ODDCALLS_AUDIO:-$out/oddcalls-audio}" --threads 4 --strict 1 --allow hold-in-middle
  python3 qa/scenario_language.py "$cli" --needle "$needle" --whistle "$whistle" --audio > "$out/scenario-language.txt" 2>&1
  printf '%-18s %s\n' scenario-language "$(python3 -c 'import json,sys;d=json.load(open(sys.argv[1]));print(d["counts"])' "$out/scenario-language.txt" 2>&1 | cut -c1-100)"
else
  echo "model gates: not run, run needle-cs tools/fetch.sh first"
fi
echo "overall: $([ $fail -eq 0 ] && echo PASS || echo FAIL)"
exit $fail
