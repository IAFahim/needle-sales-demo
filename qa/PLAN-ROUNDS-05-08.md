# Integrated plan review, rounds 05–08

The gate drives the real executable from clean subprocesses; it does not import the C# binder or mock a model verdict. It checks fixture plan data, timestamps, and exact observable state/receipts. Every successful case must return one JSON trace, maintain continuity between adjacent snapshots, and emit no external effects. Every plan snapshot must keep `authorized` false.

| Round | Review question | Direct coverage |
|---|---|---|
| 05 | Does one phrase mean what the current question asks? | The same “Friday” separately filters battery inspection, full assessment and callback slots. The undated callback asks for a preferred day; it does not invent one. Same-day ambiguity and a missing caller date ask instead of guessing. No substitute is offered on a day with no eligible slots; two distinct instants during the DST fall-back survive. |
| 06 | Can old data or a malformed input rebind the state? | Same-revision file overwrite attempts and recycled question IDs; stale scope samples; a 96-character plan revision; 24 reproducible orderings of stale and partial replies; 30+ black-box malformed schema, catalog, timezone, and redacted error cases. |
| 07 | Do multimodal turns remain proposals? | Provisional WAV, one finalized local Flite “Friday” audited to have Whistle evidence, equivalent typed “Friday,” stale audio, silence, low-quality text, and several confirmation-like utterances. A generic fixture yes is not appointment authorization. |
| 08 | Do state transitions and plan reloads preserve authority? | Rewind a stale playback receipt, complete actual disclosures, and open only in the eligible lane. Move from five Sunday slots to two Monday slots, reject a late Sunday “Yes,” ask whether Monday means today or next week, and require a new explicitly resolved preference. Opt-out wins even from stale scope; revision updates cannot revive a terminal or review-held offer. |

The first compiled candidate passed 64 of 66 initial checks. Both failures came from the independent test expecting bare “Monday” on Monday to mean next Monday. The corrected tests now require clarification first, then a separate “Next Monday” response.

The grouped rerun on the first frozen plan executable passed **71/71** checks. The integrated executable (`ScenarioCli.dll` SHA-256 `46b8055e07c6e7146c8db93fec8325fad05eb0b816f1319c63144b2102bcdad1`) repeated all 71 successfully (80 processes and 386 trace steps). A separate extended round 08 exercised exact time selection and invalidation. The table uses the extended result instead of counting round 08 twice; seed 44081 throughout.

| Round | Passed | Processes | Trace steps |
|---|---:|---:|---:|
| 05 | 5/5 | 9 | 35 |
| 06 | 58/58 | 58 | 265 |
| 07 | 3/3 | 8 | 40 |
| 08, extended | 7/7 | 8 | 73 |
| Unique gate total | 73/73 | 83 | 413 |

A separate smoke run of [the time-selection fixture](plan-scenarios/time-selection.json) selected the offered battery slot at 3 PM, then rejected the same answer as stale after the question changed. At an ambiguous 01:30 or an unmatched time the result is `Clarify`, without a chosen slot or generated follow-up wording. An exact slot selection is still not authorization.

Reproduce from the demo root with the built executable, .NET 10, the pinned Needle/Whistle archives, Python and FFmpeg built with Flite:

```sh
python3 qa/plan_integration_check.py /path/to/ScenarioCli.dll \
  --needle /path/to/needle3.cact --whistle /path/to/whistle.cact
```

Use `--review-round 05` (or `06`, `07`, `08`) to rerun one round independently. Cases in [plan-scenarios](plan-scenarios) are offline. Audio is a reproducible synthetic wiring witness, not a conversational or real-call accuracy claim. No real calendar, provider availability, authorization, or appointment booking was tested.
