# Which .NET packages does this simulator need?

The replay CLI, the checked-in state machines, and the runtime assemblies work without Unity, an inference server, or MCP. The CLI is a framework-dependent .NET 10 app, **not** an installable global tool. End users need the .NET 10 runtime; building it needs the SDK. Final text and WAV inputs additionally need local model files.

| Component | Dependency at build or execution |
|---|---|
| `scenario/ScenarioCli.csproj` | `net10.0`. References `voice/SalesVoice.csproj`. Compiles the checked-in scenario machines, selected call-flow files and WAV reader. |
| `voice/SalesVoice.csproj` | `net10.0`. References `src/Needle/Needle.csproj` in the sibling `needle-cs` repo (or `-p:NeedleRoot=/absolute/path`). The same Needle.Inference assembly implements both Needle and Whistle. |
| `checks/Checks.csproj` | `net10.0`. No project or NuGet dependency. Compiles the machines and voice boundary; run its executable, not just `dotnet test`. |
| StateSmith | The three checked-in C# machines say StateSmith 0.22.2, commit `0c32be37bf4d4fee5499780a5ef37a7996c192f9`. No StateSmith runtime, code-generation package or regeneration is necessary to replay. The learning repo contains design/fixture material, not a .NET project. |
| Needle.Inference | Targets `net10.0` and `netstandard2.1`. Its project requests `System.Runtime.CompilerServices.Unsafe` 6.0.0. The packed .NET 10 dependency group is empty (the framework already supplies the API); its .NET Standard group carries Unsafe. On this SDK, dual-target restore also needs the build-only targeting pack `NETStandard.Library.Ref` 2.1.0. Neither is an extra DLL in the published .NET 10 replay. |

The published executable loaded three managed application assemblies: ScenarioCli, SalesVoice, Needle.Inference. A model file is not a NuGet dependency. Neither the upstream Needle CLI, its Roslyn generator, xUnit, nor its benchmark tools are dependencies of this executable. Those belong to **Needle's separate development/test graph**. TL, SV, Bond, Grid, Motion and Inbetween do not belong to the sales CLI graph either.

## Reproduce the package gate

Use clean sibling working copies of `needle-sales-demo` (this patch on `412ceb5aed982a93d9be86605096287325b108c3`) and `needle-cs` (`fb51f0bf45363f6d31aade04eb848511648a29a7`). The matching learning revision is `3d84f5768829dbed3a1992d48ffffdd662439dd5`. The test checkout had 96 matching tracked files when compared with Git across `src/Needle`, its build properties and its model lock. Copying only the sales repo will not build the inference adapter.

For an offline build on the tested .NET SDK 10.0.403, put these existing .nupkg files in a local feed, with SHA-256:

| Restore input | SHA-256 |
|---|---|
| System.Runtime.CompilerServices.Unsafe 6.0.0 | `6c41b53e70e9eee298cff3a02ce5acdd15b04125589be0273f0566026720a762` |
| NETStandard.Library.Ref 2.1.0 | `46ea2fcbd10a817685b85af7ce0c397d12944bdc81209e272de1e05efd33c78a` |

The SDK itself must have its .NET 10 targeting and host packs. The reference-pack row matters: a deliberate fresh attempt with just Unsafe failed at restore with NU1101 for NETStandard.Library.Ref. With both packages, the clean restores and the locked replays passed. No package update or network source is needed by this build recipe. Use a disposable copy, because `--use-lock-file` writes lock files. From the demo root, with `FEED` set to the absolute local feed directory:

```sh
set -eu
work=$(mktemp -d)
export NUGET_PACKAGES="$work/packages" NUGET_CERT_REVOCATION_MODE=offline
printf '<configuration><packageSources><clear/><add key="offline" value="%s"/></packageSources><fallbackPackageFolders><clear/></fallbackPackageFolders></configuration>\n' "$FEED" > "$work/nuget.config"
for proj in scenario/ScenarioCli.csproj checks/Checks.csproj; do
  dotnet restore "$proj" --configfile "$work/nuget.config" --use-lock-file -p:NuGetAudit=false
  dotnet restore "$proj" --configfile "$work/nuget.config" --locked-mode --force --no-http-cache -p:NuGetAudit=false
  dotnet build "$proj" --no-restore -c Release -m:1
done
dotnet checks/bin/Release/net10.0/Checks.dll
dotnet pack ../needle-cs/src/Needle/Needle.csproj --no-restore -c Release -m:1 -o "$work/packed"
dotnet publish scenario/ScenarioCli.csproj --no-restore --no-build -c Release --no-self-contained -p:UseAppHost=false -m:1 -o "$work/cli"
dotnet "$work/cli/ScenarioCli.dll" states
dotnet "$work/cli/ScenarioCli.dll" run --case qa/scenarios/disclosure-replay.json
```

On Linux x64 / .NET 10.0.14, separate checks compiled a clean external consumer of the **built nupkg**, not a project reference, on both targets. The .NET 10 consumer loaded Needle.Inference; the .NET Standard artifact was compiled, not executed as a standalone runtime. The published CLI was exercised with event-only, actual model text, and actual synthetic WAV inputs. Each replay produced no external effects. Three successful examples verify packaging and wiring; they establish neither real-call accuracy nor training quality.

The working copies did **not** provide committed NuGet `packages.lock.json` files for the replay graph. The generated locks passed a second restore but do not enforce a deployed release pin by themselves. `needle-cs/tools/ref.lock` instead pins model revisions and content hashes. Needle model SHA-256: `c9d915eca282ed42d1a09b143b592adb4cc6744ffe2d294adf5cfc5548170c38`; Whistle: `b6e02f048568ac5d01a2042556c658061e699acbc0aa2a1439f52f3d461dffeb`. The adapter checks both when loading their respective files.

**Release boundaries:** no NuGet upload or version release was performed. The test pack uses the SDK's local 1.0.0 version, placeholder description, and no packaged readme; a successful pack is not release metadata approval. Before publishing, set intentional package metadata/version/license, enforce committed or release-pinned inputs, and verify a clean external consumer in CI. Restore with a trusted vulnerability-data source before public distribution: the offline exercise is not a vulnerability audit. The voice acceptance gate, OS/architecture matrix, and Unity package gates are separate.

## Prior seven-library work: local evidence, not seven released packages

The refs below identify the source candidates in the seven-library landing manifest. These numbers are from earlier **scoped** checks, not a new claim that all projects pass on every platform. Tests or builds of the sales CLI do not retest these six unrelated libraries.

| Repo / tested source ref | What was actually checked | Remaining boundary |
|---|---|---|
| TL `f58faf23650b` | 1,576 checks passed, 4 skipped; dense restore 3.29× on the measured case. | The council branch overlaps the snapshot work. A clean textual merge is not a correctness check. |
| SV `b48db19b3ad3` | 288 affected checks; the combined TL/SV gate passed 15/15. Sparse 24-frame correction 10.28×. | Not the complete diff matrix; regenerate/check adapters before Unity. |
| Bond `ec23efeda394` | 13,764 restores and 12,958 ordered edges compared; 4.75× for the 4,096-avatar, large-catalog correction. | Not a blanket frame-rate result; reconcile pins and generated adapters. |
| Grid `56805f657378` | 1,395 core checks plus fallback/portable runs; 21.5% less time for the measured Grid workload. | Actual ARM and Unity were not tested by those runs. |
| Motion `5e9ddc45621b` | Affected animation suite 250/250 on each tested build; packed dense sampling used 5.6% less CPU. | Not full animation content coverage, Unity or ragdoll certification. |
| Inbetween `50a788ed51bc` | 179 passed, 19 external-fixture skips on the source candidate; SAIB write 7.70×, read 1.53×. Separate revision `844729bb9ba9` rechecked: 174 passed, 19 skipped across four runners. | Not an ONNX inference speed result; fixture-dependent cases remain unverified. |
| Needle `a07533e1131c` | Prior equipped perf baseline 1,324/1,324; later workspace patch on `fb51f0bf`, candidate tree `b5858cf380ca`, passed 11 focused golden/CI checks and reduced setup allocation by 508,424 B/model. | The later tree's unfiltered suite and hosted checks are not certified. The simulator above uses the explicitly pinned inference source, not that later patch. |

The combined Studio .NET run passed 79/79 normally and 79/79 with hardware intrinsics disabled. A scalar x64 run is not a real ARM run. None of these receipts establishes that the seven packages were published, merged, tested in the current Unity Editor, or accepted on Windows/ARM. Independently preserve the replay/semantic gates as well as package build gates.
