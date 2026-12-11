# Odd calls: 50,000 awkward callers, through the real pipeline

Written 2026-12-11 on branch `claude/odd-calls`.

Fahim asked for the call to be tried against tens of thousands of odd and annoying callers (a child picks up, the line drops, "hold on", someone talks to their spouse, angry, curious, chatty and many more), and for it to be done "not in a vacuum": real speech through Whistle, Needle and the StateSmith machines on the runtime clock, run again and again with variations, fixing what breaks.

The simulator is `oddcalls/`. It is not a gate on the plain calls; those stay in `checks/` and `qa/gates.sh`.

## What one call is

1. A **script**: one of 72 situations in five groups (who answers, line and audio, pauses, mood, intents), on top of one of four plain stories (book a visit, book a callback, decline, ask for a person). `oddcalls/Calls.cs` builds 50,000 of them from seeds `0` to `49999`, so any call can be run again by its id.
2. Each caller turn is a **clip**: words from a phrase family (`oddcalls/Taxonomy.cs`), spoken by ffmpeg's flite voices, pitched up for a child or slowed for an older person, with a line sound (clean, noisy, a TV, a bad line). `oddcalls/Audio.cs`.
3. **Whistle** transcribes the clip. **Needle** and the voice boundary turn the transcript into what the turn means, through the call-turn pass in `voice/CallTurn.cs` (`--mode turn`) or the older label pass (`--mode labels`).
4. What it means becomes a caller signal for the runtime (`oddcalls/Signals.cs`), and `checks/CallRuntime.cs` runs Pickup, the disclosures, the middle stub and Closing on its virtual clock. `oddcalls/Driver.cs` plays the caller: it waits for the agent, answers questions, holds, comes back, drops the line.
5. Every call runs three ways: the **plain twin** (no odd thing, perfect ear), the **perfect ear** (the odd call, every turn understood exactly) and the **pipeline** (the odd call through Whistle and Needle). The plain twin's dialer answer, or the situation's own list of right answers, is what the other two must reach. The judge also checks things that must never happen: a disclosure part playing to someone on hold, the pitch reaching a child or before the homeowner heard the notice, the agent hanging up on someone holding, a visit booked that was refused.

The perfect-ear run tests the machines alone. The gap between it and the pipeline run is the hearing.

Clips and transcripts are cached in the `--audio` folder (`heard.jsonl`, `mind-turn-v3.jsonl`), so a second run of the same wordings takes seconds for the calls.

## How to run it

```
cd oddcalls
dotnet build -c Release -p:NeedleRoot=<needle-cs>
H=<needle-cs>/ref/hf
dotnet bin/Release/net10.0/OddCalls.dll run --n 50000 --mode turn \
  --needle $H/needle3.cact --whistle $H/whistle/whistle.cact \
  --out <results> --audio <cache> --threads 4 [--phrases heldout]
dotnet bin/Release/net10.0/OddCalls.dll replay --id 52 --mode turn ... --out <dir> --trace 1
```

`summary-turn.md` has the counts by situation and by phrase family; `results-turn.jsonl` has one line per call with its problems.

The gate step `oddcalls` in `qa/gates.sh` runs 3,000 calls with `--strict 1`: every plain twin and every perfect-ear odd call must pass, except `hold-in-middle`, which needs the middle stage (not built yet; the stub cannot hold).

## The rounds

| Round | Code | Calls | Perfect ear | Pipeline | Time |
|---|---|---|---|---|---|
| 0 | machines as on `main`, label pass | 50,000 | 34,441 (69%) | 23,666 (47%) | 1,208 s |
| 1 | new machines, call-turn pass v3 | 50,000 | 49,863 (99.7%) | 40,149 (80%) | 389 s (caches warm from round 0) |
| 2 | same code, new wordings the hearing never saw (`--phrases heldout`) | 50,000 | 49,862 (99.7%) | 32,002 (64%) | 1,124 s (22,204 new clips) |

Plain twins passed 50,000 of 50,000 in every round.

### What round 0 found in the machines

The perfect ear failed 31% of odd calls. Most of it was the opening: the disclosures listened only for a stop, a person asked for and "not interested". So "hold on" kept the parts playing to an empty room; a child going to get a parent let the parent join halfway through the notice and get the pitch; "wrong number" and "he passed away" were dropped, so the dialer would call back; a dropped line counted as a hang-up with no callback; someone grieving got the pitch. In Closing, "hold on" at the read-back was dropped and the agent hung up on a person coming back. The fixes are in `scenarios/DisclosuresPlaying/rounds.md` (round 3) and `scenarios/Closing/rounds.md` (round 10), with checks `K7a` to `K7t` and `K8a` to `K8f` in `checks/OddCallChecks.cs`. The exhaustive search `C.X2` found four more holes in the first version of the Closing hold, and `RT.X1` found that holds never ended under endless background noise; all are fixed.

### What is left after round 1

The 137 perfect-ear failures are all `hold-in-middle`: the middle stub cannot hold.

Of the pipeline failures, almost all are hearing. Whistle's own quality score is below the boundary's 0.50 floor on about 40% of the distinct flite clips (4,770 of 11,884 transcripts), and the boundary then calls the turn unclear unless it is one of a few short safe phrases ("hold on", "I'm back", "bye"). Another 1,463 have words the call-turn pass cannot ground, mostly Whistle mishearing ("are you a rogue?" for "are you a robot?"). The machines then do the safe thing for an unclear turn, which is often the wrong outcome for the situation: a missed "stop" ends as a plain no instead of do-not-call, a missed "hold on" lets a part play, a missed refusal followed by the scripted yes books the visit.

That says more about flite than about real callers: flite is a robotic voice, and Whistle was not made for it. A run with recorded human voices, or a better synthetic voice, is the honest next measure. Lowering the 0.50 floor would raise the number here and is not done: the floor protects real calls from acting on a bad transcript, and moving it is Fahim's call.

### What round 2 says

The drop from 80% to 64% on new wordings is the honest measure of the hearing: round 1's 80% leaned on word lists written while looking at round 0's phrases. On the new wordings, 51% of transcripts were under Whistle's quality floor, and for 3,165 of the rest Needle's call-turn pass was under its own confidence floor with no grounding words, so the turn was called unclear. Stops are the worst case for safety: "lose my number" or "quit calling here" heard as unclear ends as a plain no, not do-not-call. The machines held: 49,862 perfect-ear passes, the same 138 `hold-in-middle` failures plus one more of the same kind.

What would raise it, roughly in order: real human voices instead of flite; a Needle trained or tuned on call turns (stop, hold, wrong number, a child, a business); then wider word lists, measured each time on a third set of wordings nobody has looked at.

## Expectations that were loosened, and why

These are policy choices, written down so Fahim can overrule them:

- A business answering: a callback is allowed, as well as no callback or do not call.
- An AI assistant answering: do not call back is allowed (Pickup's existing policy for a bot).
- A confused caller who later says a clear yes: a confirmed visit is allowed.
- A caller who talks over the agent again and again: after three talk-overs the agent may give up with a callback or no callback.
- A hang-up or drop at the confirm question: an unconfirmed visit or a callback is allowed, because the visit was proposed but not confirmed.

## Limits

- The call-turn pass's word lists were partly written while looking at round 0's phrases. Round 2 uses a second set of wordings (`oddcalls/HeldOut.cs`) written without running them first, to measure that honestly.
- The caller follows its script after an odd beat: an angry caller whose refusal was missed still says yes at the booking question. A real angry caller would not, so those bookings show a missed refusal, not a likely real booking.
- Side talk ("honey, do we want solar?") is spoken in the same voice as the caller. Telling it apart needs a second voice or speaker separation.
- No real recordings were used, and none may go in the repo.
- The middle of the call is a stub, so odd things in the pitch itself are not tested.
