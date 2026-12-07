# Offline plan and inquiry QA rounds 09–12

These four rounds ran in a .NET 10 Release harness against the final checkout sources. The round-specific matrices are separate from the component checks. None loaded a live service, scheduled an appointment, advised on equipment, or ran ASR.

## 09. Strict catalog input

45 component cases and 321 additional inputs passed: 65 accepted and 256 rejected. Generated 64 Dhaka catalogs with 1–8 slots across the three purposes, then independently mutated each into a duplicate slot, mismatched zone offset, duplicate revision property, and unexpected `sendBooking` property. A valid 256-slot UTC catalog reached the accepted capacity boundary. The first offset mutation was a harness error: JSON had escaped the plus sign, so the string was unchanged. Mutating the numeric offset fixed the harness; the corrected round rejected all 256 invalid inputs.

## 10. Local dates, gaps, overlaps and order

2,629 calendar component cases passed. A separate Python `zoneinfo` round-trip oracle graded 984 candidate wall-time/offset pairs across 10 windows in seven time zones: 324 valid instants and 660 invalid. The matrix stepped through local times every 15 minutes, trying both folds and nearby wrong offsets. It covered spring gaps, fall overlaps, 30-minute DST changes, a 45-minute base offset, and zones without DST. Accepted instants matched both the independent UTC instant and local calendar date. Two further assertions checked stable catalog input order after purpose/date filtering and isolation of the Monday callback slot.

## 11. Fire inquiry vs active report

35 focused cases and 80 independent variants passed. The matrix transformed eight literal current-hazard reports into 32 direct utterances and 48 conditional, reported, quoted, or observation-of-video variants. Direct reports prioritized the active-hazard topic. Nonurgent variants produced only the fire-safety inquiry path. “Will my house burn down?” was correctly nonurgent. An unquoted current report after a separate quoted sentence still took the urgent path. This validates classification, not emergency detection on arbitrary speech.

## 12. Grounded multi-topic counts

56 focused cases and 128 generated variants passed: 32 each for multi-topic questions, unattached numbers, conflicting counts, and explicit corrections. In the exact compound example, “I have five, I have two EVs” assigned two EVs only; a separate “five rooms” stayed attached to rooms; “second garage” was a topic, not an inferred inventory count. Disagreements left the count unresolved; exact corrections replaced only the matching topic's count. Evidence was checked against verbatim input substrings. Unknown wording, unsupported number forms, and missing ownership remained unassigned. No result acted on a count or claimed an engineering conclusion.

To regenerate the independent date matrix and rerun the four round drivers in a patched checkout:

```sh
python3 qa/plan-oracle/round-10-data.py > /tmp/plan-zoneinfo-dates.jsonl
dotnet run --project qa/plan-oracle/PlanOracle.csproj -c Release -- 09
dotnet run --project qa/plan-oracle/PlanOracle.csproj -c Release -- 10 /tmp/plan-zoneinfo-dates.jsonl
dotnet run --project qa/plan-oracle/PlanOracle.csproj -c Release -- 11
dotnet run --project qa/plan-oracle/PlanOracle.csproj -c Release -- 12
```
