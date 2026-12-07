# The call runtime: one linked call on a virtual clock

Written 2026-12-07 on branch `claude/w3-runtime`. Everything here is offline and deterministic: no wall clock, no threads, no network, no models.

The runtime is the Clock and transport part of the design. It drives the built stage machines (Disclosures playing, Pickup, Closing) as one call, sends them the timing events they expect, and leaves the dialer one answer at the end. It decides nothing about the sale. Every decision is still made by a StateSmith machine.

| File | What it holds |
|---|---|
| `checks/CallRuntime.cs` | the runtime: virtual clock, timers, prompts and playback receipts, the transfer leg, hang-ups, the call outcome |
| `checks/CallLinks.cs` | the hand-offs `Stages.cs` did not have, and `UnbuiltMiddleStub` |
| `checks/CallRuntimeChecks.cs` | scripted whole calls, hang-up in every stage, the seeded search `RT.X1`, and the `--rt-replay` tool |
| `checks/Program.cs` | `CallRuntimeChecks.Run(Check, ...)`, the `--rt-replay` switch and the search flags |
| `checks/MachineRound2Checks.cs` | round 2: the `K` checks for the machine changes below |

The first version changed no `.puml`. Round 2 (branch `claude/r2-machines`) changed Pickup, Disclosures playing and Closing to close the stage-machine items this runtime pointed to; see "Round 2" below.

## The call, stage by stage

```
Pickup --ReadyForOpening--> Disclosures --Complete--> UnbuiltMiddle --outcome--> Closing --BackToBooking--> UnbuiltMiddle
   |                           |                         |                         |
   +--other ends--> Closing    +--stop / gave up--> Closing                         +--> ended
```

| From | Ends in | Goes to | Function |
|---|---|---|---|
| Pickup | `ReadyForOpening` | Disclosures, with `admtRequired` from the call setup | `CallLinks.DisclosuresAfterPickup` |
| Pickup | `StopCalling`, `LeftMessage`, `CallBackLater`, `DoNotCallBack` | Closing (`stopAsked` or `justHangUp`) | `Stages.ClosingAfterPickup` |
| Pickup | `NotInterested`, `HumanAsked` | Closing (`notInterested`, or `humanAsked` with `transferAvailable` from the setup) | `Stages.ClosingAfterPickup` |
| Pickup | `CallerHungUp` | the call ends | |
| Disclosures | `Complete` | the middle stub | `CallLinks.MiddleAfterDisclosures` |
| Disclosures | `StopRequested` | Closing with `stopAsked` | `CallLinks.ClosingAfterDisclosures` |
| Disclosures | `CouldNotFinish` | Closing with `justHangUp` (as `CallFlow` already did) | `CallLinks.ClosingAfterDisclosures` |
| Disclosures | `NotInterested`, `HumanAsked` | Closing with `notInterested`, or `humanAsked` and `transferAvailable` | `CallLinks.ClosingAfterDisclosures` |
| Disclosures | `HungUp` | the call ends | |
| Middle stub | an outcome or a global exit | Closing, flags below | `CallLinks.ClosingAfterMiddle` |
| Middle stub | caller hung up | the call ends | |
| Closing | `BackToBooking` | the middle stub again, with `reschedules` and `callBack` carried | `CallLinks.MiddleAfterClosing` |
| Closing | `AgentHungUp`, `CallerHungUp`, `LineDropped`, `Transferred` | the call ends | |

`callBack` and `relayMode` carry through every hand-off, as `Stages.cs` does with `callBack`. When a stage hands over to Closing on a line that is already closed (a hang-up during a voicemail greeting ends Pickup in `CallBackLater`), the runtime gives the new Closing `HANGUP` at once, so no prompt plays and no hang-up is sent to a dead line.

### The middle stub

The opening conversation, identity, qualifying, the pitch, the quote and booking are not built. `UnbuiltMiddleStub` stands in for all of them. It is plain C#, clearly named, and does only two things:

1. It takes the global exits: stop, a person asked for, not interested, and a hang-up.
2. After a scripted time (`CallSetup.MiddleMs`, 60 s by default) it reports a scripted outcome from `CallSetup.Middle`, one per visit.

| Stub ends in | Closing starts with |
|---|---|
| `StopAsked` | `stopAsked` |
| `ReachedBooking` | `appointmentBooked`, `reschedules` from the last Closing |
| `CallbackAsked` | `callbackAsked` |
| `HumanAsked` (global exit or scripted) | `humanAsked`, `transferAvailable` from the setup |
| `Declined`, `NotInterested` | `notInterested` |
| `RanCourse` | nothing: a plain polite close |

The stub never books, sends or writes anything. A booking it scripted is reported to the dialer as `ScriptedAppointmentConfirmed` or `ScriptedAppointmentTentative`, never as a real `AppointmentConfirmed` (break round 1).

## What the runtime sends, and when

Names are read from the generated machines. Nothing new was invented on the machine side.

| Machine event | Sent when | Rule |
|---|---|---|
| Closing `SILENCE_TICK` | `waitMs` of quiet has passed | armed only while `waitMs > 0`, nobody is talking and no prompt plays. Re-armed when `waitMs` changes, when a caller signal or a receipt arrives, after each tick and on each new stage. A tick whose armed wait no longer matches `waitMs` is dropped |
| Closing `SPEECH_DONE` | the current prompt's playback receipt arrives | a receipt with an old or unknown token is ignored |
| Closing `TRANSFER_FAILED` | the transfer leg has rung 20 s, or the transport reports a failure for the current leg | the leg is pulled back first |
| Closing `TRANSFER_CONNECTED` | the transport reports a connect for the current leg | a connect for a leg already pulled back is stale and ignored |
| Pickup `SILENCE_TICK` | 2 s of quiet | same quiet rules. 2 s is the README's figure, not measured |
| Pickup `PICKUP_TIMEOUT` | 15 s after Pickup last changed state, then every 15 s | 15 s is the README's figure, not measured |
| Pickup `GOODBYE_DONE`, `MESSAGE_DONE` | the receipt of the goodbye or the voicemail message | a late beep restarts the message with a new token, so the old receipt is ignored |
| Disclosures `SEGMENT_DONE` | the receipt of the part playing now | |
| Disclosures `BARGE_IN` | the caller starts talking while a part plays, or a part would start while the caller is already talking | the part's playback stops, so its receipt can never count |
| Disclosures, Pickup `CALLER_DONE` | the caller stops talking | |
| Disclosures `TALK_TIMEOUT` | the caller has talked over a part for `MaxTurnMs` (30 s) | if the machine keeps listening (a relay call), the timer starts again; once it plays the part again, the runtime ends the turn as a cut |
| Disclosures `HUMAN_ASKED`, `NOT_INTERESTED`, `STOP` | the caller label of the same name | |
| Pickup `HUMAN_ASKED`, `NOT_INTERESTED` | the caller label of the same name | before round 2 both were mapped to `PERSON_SPEAKS` |
| `HANGUP`, `LINE_DROPPED`, `CALL_ENDED` | the line closes | Pickup and Disclosures only have `HANGUP`, so every close maps to it there |

### Prompts

The runtime plays a prompt whenever a stage is in a speaking state, and gives it a fresh token. A prompt is named by the stage instance, the state and the counters that change per line (`helloCount`, `hearAsks`, `leadAsks`, `screenerAnswers`, `messageRestarts`, `segmentIndex` and `bargeInCount`, and in Closing `confirmAsks`, `callbackAsks`, `stillThereAsks`, `questions`, `lastQuestions`). Closing speaks exactly when `waitMs` is 0 outside `HangingUp` and the ends. When the name changes, the old playback is stopped and its receipt becomes stale. The runtime never plays to a closed line or after its own hang-up. If a machine asked it to, it would record `Refused` and the search would fail. That has not happened.

### Hang-ups

- From the caller or the line, at any moment: the line is marked closed and the stage gets its close event. The call ends in the same step, and nothing more plays.
- From the agent: when Closing sets `hangUpSent`, the runtime stops any playback and sends one hang-up to the transport. Labels that arrive afterwards still reach Closing, which records only a stop or "not interested" there.
- A `Stop` label that arrives after the call ended (a late label from the Ear and Mind) still sets `StopRequested` and clears every callback, as `CallFlow` did.

### Endless talk and noise (break rounds 1 and 2)

A caller turn longer than `MaxTurnMs` (30 s, not measured) is cut by the runtime, as an Ear endpointer would cut it. After a cut, voice with no words (no label from the Mind) no longer holds the Pickup and Closing quiet timers, until the next label. During the disclosures the machine decides (round 2): the runtime sends `TALK_TIMEOUT` instead of cutting, and the machine plays the part again, or on a relay call waits through two more timeouts first. Every voice still interrupts the part, so an endless noise runs out the machine's interruption budget and the call closes. A cut never tells Pickup that the caller finished, because Pickup has its own endless-talk timeout.

## The call outcome

`CallRuntime.Outcome()` reads the final machine variables, never per-turn accuracy.

| Field | From |
|---|---|
| `End` | the last stage and its end state, for example `Closing.AGENTHUNGUP` |
| `ClosedBy` | `caller`, `line`, `agent` or `transfer` |
| `CallBack`, `StopRequested`, `AppointmentConfirmed`, `AppointmentTentative`, `CallbackConfirmed`, `HumanCallback`, `Transferred` | Closing if the call ended there, otherwise the stub's or Pickup's `callBack` |
| `MessageLeft`, `NumberDead` | Pickup |
| `ScriptedBooking` | the stub scripted a booking at least once |
| `Effects` | the external effects. Offline it is always empty: the runtime has no code path that adds to it, and every check asserts it |
| `Answer` | one of `StopCalling`, `DoNotCallBack`, `Transferred`, `AppointmentConfirmed`, `AppointmentTentative`, `ScriptedAppointmentConfirmed`, `ScriptedAppointmentTentative`, `CallBack`, `NoCallBack`, first match wins in that order |

Commands to the simulated line (play, stop playback, start or pull back a transfer leg, bridge, hang up) go to `Transport`, a separate log. They are not external effects here because the line is simulated.

## Checks

105 check lines named `RT.…`, and in round 2 44 `K…` lines. Run with `cd checks && dotnet run -c Release`. Flags (after `--`): `--time` prints how long `C.X1` and `RT.X1` took, `--rt-seeds N` and `--rt-steps N` set the size of `RT.X1`, and `--depth N` sets the depth of `C.X1` and `C.X2`. With no flags the full sizes run: 50,000 seeds of 80 steps, depth 8. The environment variables `RTSEEDS`, `RTSTEPS`, `RTTIME` and `X1TIME` are gone.

| Name | Count | What |
|---|---|---|
| `RT.S1` to `RT.S16` | 40 | scripted whole calls, below |
| `RT.H` | 55 | a caller hang-up and a dropped line in each of 27 places across all four stages, plus the list of where each ends |
| `RT.B…`, `RT.C…` | 8 | the break-round holes |
| `RT.O` | 1 | the answer counts of the 16 scripted calls |
| `RT.X1` | 1 | the seeded search |

### Scripted calls and their outcomes

| Check | Call | Answer |
|---|---|---|
| `RT.S1` | a person answers, the middle runs its course, polite close (63 s of virtual time) | `NoCallBack` |
| `RT.S2` | scripted booking, "yes" to the read-back | `ScriptedAppointmentConfirmed` |
| `RT.S3` | voicemail allowed, message left | `NoCallBack` (`msg=True`) |
| `RT.S4` | voicemail, no message allowed | `CallBack` |
| `RT.S5` | silence, "Hello?" at 2 s, then they hang up | `CallBack` |
| `RT.S6` | silence all the way: two hellos, then give up | `CallBack` |
| `RT.S7` | stop during the third disclosure part: only the acknowledgement plays after it | `StopCalling` |
| `RT.S8` | transfer, then "no" at 5 s: the leg is pulled back at 5 s | `NoCallBack` |
| `RT.S9` | transfer, "hello?" at 15 s restarts the hold wait, the leg is still cut at exactly 20 s, a later connect is stale | `CallBack` (specialist) |
| `RT.S10` | transfer connects at 8 s | `Transferred` |
| `RT.S11` | booking, another time, booking again, another time: becomes a callback | `CallBack` |
| `RT.S12` | barge-in during a part: the old receipt is stale, the part replays | `NoCallBack` |
| `RT.S13` | the 4.5 s wait is held while they talk and restarts when they stop | `ScriptedAppointmentTentative` |
| `RT.S14` | a stop label after the call ended | `StopCalling` |
| `RT.S15` | inbound, business answers, the lead is out | `CallBack` |
| `RT.S16` | number not in service | `DoNotCallBack` |

Counts (`RT.O`): CallBack 6, NoCallBack 4, StopCalling 2, DoNotCallBack 1, ScriptedAppointmentConfirmed 1, ScriptedAppointmentTentative 1, Transferred 1. Effects: 0 on every call.

### `RT.X1`: the seeded search

50,000 calls, seeds 1 to 50,000, each up to 80 random steps, then a drain. Our own SplitMix generator, so the same seeds give the same calls on any machine.

- **Setups:** inbound or not, voicemail allowed or not, 6 or 7 disclosure parts, a transfer line or not, 1 to 3 scripted middle outcomes, a middle time of 0.5 to 30.5 s.
- **Four kinds of seed** (seed mod 4): mixed; hold-heavy (a person asked for, a transfer line, "hello?" and questions on hold); booking-heavy; Pickup-heavy and talkative.
- **Steps:** caller labels for the current stage and any stage, voice start and stop, fire the next timer, advance the clock 0 to 25 s, the current playback receipt, a stale receipt, a hang-up or dropped line or carrier signal, transfer news for the current leg, transfer news for a stale leg. A few steps more after the call ends (late labels).
- **Drain:** odd seeds go quiet (the caller stops, receipts arrive, timers fire). Even seeds keep an endless background noise going.

Invariants, checked after every step and at the end:

| Invariant | |
|---|---|
| no external effect, ever | |
| a stop always ends the call, and after it only `AcknowledgingStop` or `AnsweringAfterStop` may play | round 2: `AnsweringLastQuestion` and `FinalGoodbye` are no longer allowed |
| a stop line is never cut off while the line is open | round 2 |
| relay mode found by Pickup reaches the disclosures and Closing | round 2 |
| the dialer is told about every stop heard, and nothing else stays on with it | |
| no prompt after the line closed or the agent hung up, and no stage ever asks for one | |
| no stage still running on a closed line | |
| each transfer leg rings 20 s at most, rings only while Closing is on hold, and is either pulled back or bridged | |
| every tick comes from a timer armed after the last quiet-breaking event, after exactly its wait, for the current `waitMs` (Closing) or 2 s (Pickup), never while someone talks or a prompt plays | |
| `SPEECH_DONE` only while Closing's `waitMs` is 0 | |
| a disclosure part never counts while the caller talks | |
| the booking stage is entered at most twice (Closing allows one move) | |
| every call ends, under quiet and under endless noise, inside 30 minutes of virtual time, with nothing left running | |
| no stop with a callback or visit on, no transfer with a callback, no visit both confirmed and unconfirmed, `Transferred` only with a bridged leg | |

Result: no invariant broken. After round 2 one run took 1.8 to 2.1 s (three runs, Release build, `--time`; 1.3 to 1.6 s before round 2). Coverage of that run (round 2 also picks "not interested" and a person asked for in Pickup and the disclosures more often, so the counts moved): 34,565 calls reached the disclosures, 10,360 middle-stub visits, 44,886 Closing starts, 12,843 transfer legs (6,987 cut at 20 s, 1,331 bridged), 86,424 ticks, 271,194 prompts, 195,556 stale receipts and 161,426 stale transfer reports ignored. New paths: Pickup ended in `NotInterested` 1,434 times and `HumanAsked` 1,288 times; the disclosures ended in `NotInterested` 5,170 times and `HumanAsked` 5,083 times; 15,523 calls had a talk-over timeout; 1,004 relay calls reached Closing.

Bigger runs (not part of the checks): `--rt-seeds 400000` (80 steps) in 7.7 s and `--rt-seeds 100000 --rt-steps 200` in 2.8 s, both clean after round 2.

### Does the search catch real bugs?

Each runtime rule was broken on purpose, one at a time, and the checks run:

| Broken on purpose | Caught by `RT.X1` | Also caught by |
|---|---|---|
| quiet timer not restarted after a caller signal | yes | |
| transfer cap at 25 s | yes | `RT.S9` |
| leg not pulled back when leaving the hold | yes | `RT.S8b` |
| any receipt accepted, stale or not | yes | |
| late stop ignored | yes | `RT.S14` |
| Closing on a closed line not told at once | yes | `RT.H` |
| ticks while the caller talks | yes | `RT.S13` |
| timer not re-armed when `waitMs` changes | yes | `RT.S4`, `RT.S16` |
| stale transfer news accepted | yes | `RT.S9d` |
| no turn cut | yes | `RT.B1a`, `RT.B1b` |
| no noise mode | yes | |
| a part plays over a talking caller | yes | `RT.B2a` |
| refusal to play on a closed line removed | no: no machine ever asks, so it cannot fire | |

Link changes too: forgetting `reschedules` on a second booking visit, mapping a disclosure stop or a stub stop to a polite close: all caught by `RT.X1`.

## Replay a sequence

```
cd checks && dotnet run -c Release -- --rt-replay "<setup>" "<ops>" [trace]
```

Setup: comma list of `inbound`, `vm`, `admt`, `xfer`, `middle=<MiddleOutcome>` (repeatable), `middleMs=<n>`, or `-`. Ops: `s:<CallerSignal>`, `l:<LineSignal>`, `r` (current receipt), `r:<token>`, `rs` (stale receipt), `a:<ms>`, `n` (next timer), `tc`/`tf` (transfer news for the current leg, or `tc:<leg>`), `drain`, `noisy`. Example:

```
dotnet run -c Release -- --rt-replay "middle=HumanAsked,xfer" "s:PersonSpeaks r r r r r r n a:15000 s:PersonSpeaks a:1500 r a:3500"
```

## Break rounds

No Agent tool was available in this session and the local `claude` CLI was not signed in, so separate breaker and judge subagents could not be run. The lead of this stream played both roles in turn, with every attack replayed through `--rt-replay` or a check. Treat these rounds as weaker than the Pickup and Closing rounds.

Attacks below are the ones replayed. Others were reasoned through and dropped before a replay; they are not counted.

| Round | Attacks replayed | Real | Fixed by | Checks |
|---|---|---|---|---|
| 1 | 9 | 3 | turn cut and noise mode; barge-in when a part would start over a talking caller; scripted answers | `RT.B1a`, `RT.B1b`, `RT.B2a`, `RT.B2b`, `RT.B3` |
| 2 | 2 | 1 real, 1 not real but hardened | noise mode not used in the disclosures; a cut never sends `CALLER_DONE` to Pickup; playback stops before the hang-up | `RT.C1`, `RT.C1b`, `RT.C2` |
| 3 | 4, plus searches of 400,000 and 100,000 seeds | 0 | | |
| 4 (round 2, with the machine changes) | 8, plus `C.X1` and `C.X2` at depth 10 and searches of 400,000 and 100,000 seeds | 1 | a question over the stop acknowledgement is answered after it | `K6a` to `K6c` |

Round 1, real:

1. Endless noise while waiting for the bye kept the call open forever (`s:PersonSpeaks r r r r r r n r s:StartsTalking noisy` stayed in `Closing.WAITINGFORBYE`). The same in the disclosures stayed in `CallerTalking`.
2. A caller already talking when the disclosures began got part 0 played over them, and it counted (`s:StartsTalking s:PersonSpeaks r`).
3. A booking the stub scripted came out as `AppointmentConfirmed`, the same answer a real booking would give.

Round 1, not real for the runtime (each faithful to a machine; see open items): "a real person" or "not interested" during the disclosures is dropped; a question after a stop is answered, cutting off the stop acknowledgement; a lost playback receipt leaves Closing waiting forever (the transport must report a receipt or a line failure); a connect for a pulled-back leg is ignored (offline there is no race); a hang-up in the middle stub leaves `callBack` off (as `CallFlow` already did). Round 2 of the stage machines fixed the first two: the disclosures now hand "a real person" and "not interested" to Closing, and a question over the stop acknowledgement waits for it to end (K3, K6).

Round 2, real: after a cut-off noisy turn, the noise mode also hid a real barge-in during the disclosures, so part 1 counted while the caller talked (`s:PersonSpeaks s:StartsTalking a:30000 r s:StartsTalking r`). Hardened: a cut sent `CALLER_DONE` to Pickup (the only case the search found changed nothing); playback now stops before the hang-up in the transport log.

Round 3, none real: a relay call reaches Closing with the normal 4.5 s wait (round 2 of the stage machines now carries relay mode into Closing, which waits 13.5 s; K4); a stop while the caller still talks is acknowledged over them; labels after our hang-up; alternating relay and "hello?" keep Pickup busy (caller-driven, ends once they go quiet).

Checks that changed on purpose: `RT.S2` and `RT.S13` now expect the scripted answers (round 1, fix 3).

## Assumptions and limits

- Waits not measured: Pickup's 2 s and 15 s (from its README), the 20 s transfer cap (a guess, from Closing's README), the 30 s turn cut, the 60 s default middle time.
- Every playback receipt arrives, or the line fails. A lost receipt would leave the call waiting.
- Pulling a transfer leg back is instant. A production transport must report a connect that raced the pull-back in order, or bridge nothing after it.
- The middle stub is a stand-in: it plays no prompts and its outcomes are scripted.
- No model output was used. Caller labels are typed directly, as the Mind would propose them.

## Round 2: the stage-machine items

Round 1 of the runtime listed five stage-machine items. Round 2 closed them, each with `K` checks that failed on `main` (`5c99cc4`) and pass now (`checks/MachineRound2Checks.cs`):

| Item | Now | Checks |
|---|---|---|
| A question after a stop cut the acknowledgement, and a second one played "the specialist will cover that on Tuesday" | the acknowledgement always plays to the end; a question after it gets `AnsweringAfterStop`, which names who called, repeats the opt-out and hangs up. `RT.X1` allows only these two lines after a stop and fails if one is cut off | `K1…`, `K6…` |
| "A real person" or "not interested" during the disclosures was dropped | both leave the opening and Closing takes over | `K2a` to `K2c`, `K2f` to `K2h` |
| An endless talker in the disclosures was ended by the runtime | `TALK_TIMEOUT`: the machine decides | `K2d`, `K2e`, `K2i` |
| Pickup mapped "not interested" and "a real person" to `PERSON_SPEAKS` | Pickup ends in `NotInterested` or `HumanAsked` (global exits) | `K3…` |
| Relay mode stopped at Pickup | carried through every hand-off; the disclosures wait through two more talk-over timeouts and Closing gives each wait two extra quiet ticks | `K4…` |
| A hand-off with a booked visit and a person asked for never offered the person | the person comes first and the visit stays unconfirmed | `K5…` |

The break round (one session as breaker, then judge; no subagent tool) is in `scenarios/Closing/rounds.md`, round 9.
