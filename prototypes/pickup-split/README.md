# Prototype: Pickup split into small machines

Not the live scenario. This is a test of one idea: split the one Pickup machine
(`scenarios/Pickup/PickupSm.puml`) into small machines and see if it gets simpler.

## What is here

| File | What it does |
|---|---|
| `AnswerSm.puml` | Works out what answered: silence, hello, relay, can't hear, bot, business. |
| `VoicemailSm.puml` | Leaves a message, if allowed. |
| `ScreenerSm.puml` | Talks to a call-screening assistant. |
| `GatekeeperSm.puml` | Someone else answered: asks for the lead, holds, or hears they are away. |
| `CallFlowSm.puml` | Which small machine runs next, and where the call ends. |
| `PickupCall.cs` | Hand-written glue that runs one machine at a time and passes the call on. |
| `checks/` | The same 165 Pickup checks as `checks/`, run through the glue. All pass. |

Each small machine ends in a stub state (`ToVoicemail`, `ToOneWayAudio`, `PassUp` and so on).
The glue sees the stub, sends the matching event to `CallFlowSm`, and starts the next
machine at the place `CallFlowSm` chose (`startAt`). `PassUp` means "not mine": the
glue sends the same event to `CallFlowSm`, which holds the anywhere events
(STOP, HANGUP, NOT_IN_SERVICE and the rest).

## Numbers

| | One machine (today) | Split (5 machines + glue) |
|---|---|---|
| Diagrams to read for one call | 1 | 5, plus the C# glue |
| States | 28 | 62, of which 27 are hand-off stubs |
| Arrows | 58 | 90 |
| Event routes (a trigger list counts each event) | 56 | 117 |
| Most routes out of one state | 9 | 20 (`CallFlowSm` Pickup) |
| Diagram cyclomatic complexity (arrows − nodes + 2) | 28 | 9, 6, 2, 2, 8 (27 in all) |
| Generated C# cyclomatic complexity, all functions | 612 | 1102, plus 24 in the glue |
| Biggest generated function (`DispatchEvent`) | 338 | 225 |
| Biggest hand-read handler | 3 | 6 (`AnswerSm` start choice) |
| Hand-written glue | 0 lines | 88 lines of C# |
| `.puml` lines | 196 | 335 |
| Widest simulator picture | 8122 × 1473 px | 5179 × 919 px (`AnswerSm`) |
| One simulator can click through a whole call | yes | no |

The split's first run failed 2 checks: when the gatekeeper hears a voicemail greeting and
voicemail isn't allowed, `VoicemailSm` ends the moment it starts, and the glue missed it.
That bug lived in the glue, where no simulator or diagram shows it.

## Why it doesn't get simpler

Pickup's parts are tightly wired. The gatekeeper can hand the call to 6 other places, the
screener to 4, voicemail back to "can't hear". In one machine each of those is one arrow you
can see. Split, each becomes a stub state, a `CallFlowSm` route, a `startAt` number and a
line of glue, and the arrow you want to follow is no longer in any one picture.

Splitting pays where a part has few ways out. Call stages are like that: Pickup ends in
`ReadyForOpening` or one of five `CallEnded` states. So: one machine per call stage,
not inside a stage.
