# Turn latency bench

`Bench.cs` times one caller turn at a time on the 1,500 development lines in `lines.jsonl`. The fixture keeps the original
question distribution and replaces 298 entries that were outside the development split with eligible examples for the
same question and slot (seed 7). The round 4 review replaced another 24 rows that matched a held-out utterance. The December 10 results below used the historical fixture. Modes:

- `plain`: one Needle call per turn, no rules (what Needle alone costs)
- `rules`: the word rules only, Needle stubbed out
- `build`: the whole turn reader, Needle included

Build it against a checkout's `voice/*.cs` (minus `Program.cs`) and `needle-cs/src/Needle`; define `NEWAPI` for builds
that pass the question asked (PR 10 and later). Run: `dotnet B.dll needle3.cact lines.jsonl build`.

Dec 10, 4-core cloud box, Needle-CS 30eea85, needle3 c9d915ec, 1 thread per Needle session:

| Build | Median ms/turn | p95 | Mean | Needle calls/turn | First turn | Start-up |
|---|---:|---:|---:|---:|---:|---:|
| Needle alone, one call | 66.0 | 101.3 | 70.0 | 1.00 | 118 | 845 |
| main before PR 10 (554d489) | 62.8 | 97.0 | 63.4 | 0.94 | 283 | 751 |
| PR 10, first push (cb132b7) | 1.1 | 68.2 | 9.0 | 0.10 | 1,145 | 824 |
| PR 10, a056543 | 1.5 | 68.2 | 9.4 | 0.10 | 1,240 | 852 |
| PR 10, with warm-up at load | 1.5 | 70.7 | 9.5 | 0.10 | 13 | 2,180 |

The word rules alone cost 2.4 ms median, 4.6 ms p95 (main: 0.02 ms). Nine turns in ten never reach Needle, so the
median turn is about 40 times faster than Needle alone; the p95 is a turn that does call Needle. The one slow spot was
the first turn after start-up, about a second spent building the rules' patterns; `Boundary.Warm()` now does that while
the models load.
