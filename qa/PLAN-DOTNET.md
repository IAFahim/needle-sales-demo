# Build and replay the plan + inquiry CLI offline

The executable is **ScenarioCli**, a .NET 10 framework-dependent app. It is not a global tool. Build with the .NET SDK, then run with the .NET 10 runtime. Real local Needle text inference needs the pinned Needle model; local WAV inference also needs the pinned Whistle model. The schedule catalog is a trusted test fixture, not a calendar connection, and a proposal is not a booking.

## Exact dependencies

- ScenarioCli references SalesVoice, which references Needle.Inference from `needle-cs` at `fb51f0bf45363f6d31aade04eb848511648a29a7` (set `NeedleRoot` if the repos are not siblings). The StateSmith machines are checked-in C# source, not a runtime NuGet dependency.
- The new catalog, binding, date and property inquiry code uses standard .NET APIs. With a minimal SDK distribution, restoring the dual-target Needle project offline requires `System.Runtime.CompilerServices.Unsafe` 6.0.0 plus `NETStandard.Library.Ref` 2.1.0. The latter is a build reference pack, not a runtime assembly. The published app carries three DLLs: ScenarioCli, SalesVoice and Needle.Inference. The standalone Needle.Inference package's .NET 10 dependency group is empty; the .NET Standard 2.1 consumer uses Unsafe 6.0.0.
- Linux needs system time-zone data and working globalization for IANA zones such as `America/New_York`. The plan uses its declared zone, not the host's local zone. An absent or invalid mapping fails the catalog instead of guessing.
- The CLI does not need FFmpeg to read existing supported PCM WAVs. FFmpeg with the `flite` filter is only for generating test speech. Python is only for QA scripts, not model inference.
- TL, SV, Bond, Grid, Motion and Inbetween are unrelated to the sales simulator dependency graph. Earlier source-only checks do not mean those packages were published.

The two restore-only package hashes and the pinned model file hashes are in [SCENARIO-DOTNET.md](SCENARIO-DOTNET.md).

## Build and smoke

Start at the demo root with an absolute `NEEDLE_ROOT` and an absolute `FEED` containing the two verified input .nupkg files. Use a disposable source copy: `--use-lock-file` writes temporary lock files.

```sh
set -eu
tmp=$(mktemp -d)
export NUGET_PACKAGES="$tmp/packages" NUGET_CERT_REVOCATION_MODE=offline
printf '<configuration><packageSources><clear/><add key="offline" value="%s"/></packageSources><fallbackPackageFolders><clear/></fallbackPackageFolders></configuration>\n' "$FEED" > "$tmp/nuget.config"
dotnet restore scenario/ScenarioCli.csproj --configfile "$tmp/nuget.config" --use-lock-file -p:NuGetAudit=false -p:NeedleRoot="$NEEDLE_ROOT"
dotnet restore scenario/ScenarioCli.csproj --configfile "$tmp/nuget.config" --locked-mode --force --no-http-cache -p:NuGetAudit=false -p:NeedleRoot="$NEEDLE_ROOT"
dotnet build scenario/ScenarioCli.csproj --no-restore -c Release -m:1 -p:NeedleRoot="$NEEDLE_ROOT"
dotnet publish scenario/ScenarioCli.csproj --no-restore --no-build -c Release --no-self-contained -p:UseAppHost=false -m:1 -p:NeedleRoot="$NEEDLE_ROOT" -o "$tmp/cli"
cli="$tmp/cli/ScenarioCli.dll"
dotnet "$cli" states
dotnet "$cli" plan-checks
dotnet "$cli" inquiry-checks
dotnet "$cli" calendar-checks
dotnet "$cli" host-checks
dotnet "$cli" run --case qa/plan-scenarios/prompt-bound-friday.json --needle "$NEEDLE_MODEL"
```

For a WAV smoke, generate a local utterance, build a case where a trusted synthetic question has already been opened, then replay with both pinned model files:

```sh
cp qa/plan-scenarios/friday-r1.json "$tmp/catalog.json"
ffmpeg -nostdin -v error -f lavfi -i 'flite=text=Friday:voice=slt' -ar 16000 -ac 1 -c:a pcm_s16le "$tmp/friday.wav"
cat > "$tmp/wav-case.json" <<'JSON'
{"start":"Decision","context":{"callerDate":"2026-12-07"},"steps":[{"type":"plan","path":"catalog.json"},{"type":"question","id":"package-check","purpose":"battery_inspection"},{"type":"wav","path":"friday.wav","questionId":"package-check","planRevision":"r1"}]}
JSON
dotnet "$cli" run --case "$tmp/wav-case.json" --needle "$NEEDLE_MODEL" --whistle "$WHISTLE_MODEL"
```

Both catalog and WAV paths resolve relative to a case file; for `--case -`, they resolve from the working directory. The default output suppresses raw utterances, transcriptions, inquiry excerpts, and paths. Structured slot/question IDs, dates, topic labels and counts remain visible, so use synthetic IDs and share traces only with the intended audience. Treat `--show-input` output as sensitive. This build does not run a vulnerability feed or certify production voice accuracy, Windows, native ARM, Unity, or NuGet publication.
