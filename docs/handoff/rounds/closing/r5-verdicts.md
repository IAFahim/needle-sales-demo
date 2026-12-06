# Round 5 verdicts (judge-5)

All work is in `closing-rounds/judge-5/`. Nothing under `/home/claude/needle-sales-demo` was edited.

## Setup

**Copies**
- `judge-5/Closing/` is a copy of the repo `scenarios/Closing`, which is the round-4 machine.
- `judge-5/checks/` is a copy of the repo checks. It uses round 3's `ClosingCs` switch in `Checks.csproj`; Pickup and DisclosuresPlaying still compile from the repo.
- `judge-5/trace/` holds breaker-5's harness (`Brk5.cs`, the `BRK5T` traces) plus my `JDG5` edge traces, with the same switch.

**Generator**
- I used `judge-2/sstool` (StateSmith.Cli 0.22.2) with `DOTNET_ROLL_FORWARD=Major`, under `script -qec "... run --here -b --no-ask" /dev/null`, and then `judge-4/structify.py`.
- Regenerating the unchanged repo `.puml` this way gives a file byte-identical to the repo `.cs` (`judge-5/gen0`). The fixed `.cs` was made the same way.

**Traces I ran**
- Every `BRK5T` trace on the base machine. The output is byte-identical to the breaker's `traces.txt` (`base-traces.txt`), so every end state the attacks quote is confirmed.
- The same traces on the fixed machine (`fixed-traces.txt`), and 9 `JDG5` edge traces on both (`base-jdg5.txt`, `fixed-jdg5.txt`).
- Breaker's full search on the fixed machine (512 starts, all 16 events):
  - depth 11: 4.50 M nodes; depth 13: 6.85 M nodes (`fixed-bfs11.txt`, `fixed-bfs13.txt`).
  - The only hits are the two `justHangUp,notInterested,callBack` lines. That hand-off cannot happen, because Pickup never sets `notInterested`.
  - The J1 hit (`BACKTOBOOKING` with `cbk=True`) is gone. Nothing is stuck.
- **A correction to the setup in the attack list.** Depth 11 is not the end of the state space. The base machine grows from 2.74 M nodes at depth 11 to 3.31 M at 12 and 3.86 M at 13, because each repeated `HUMAN_ASKED` raises `callbackAsks` without limit. This changes no finding.

## Verdicts

1. **"No, I can't hold... can someone call me later?" moves or cancels the confirmed visit**
   - **Verdict:** REAL (medium)
   - **Why:**
     - I ran a1 to a6. With `reschedules=0`, a1 and a3 end in `BACKTOBOOKING appt=False`. With `reschedules=1`, a2 and a4 end `AGENTHUNGUP appt=False tent=False cbk=True human=False`: the visit is released without a word, and the specialist call becomes an agent call. Said in one breath on hold, the same request keeps the visit and gets a specialist (a6).
     - Right after a declined hold or specialist offer, "another time" most often means a call from a person later. "No... could they call Wednesday instead?" plainly does. A careful caller would not start rebooking a visit nobody questioned.
   - **The catch:** the classifier gives the same `OTHER_TIME` for round 4's "Thursday doesn't work" (round 4 #3, `C.V3*`). Neither reading can be told apart from the event.
     - Round 4's answer is best for the visit reading but harmful for this one: a booking detour with `reschedules=0`, and a silent release with `reschedules=1`.
     - Simply going back to `lastAsked == 1` would reopen round 4's ghost visit.
   - **Fix:** after a declined person, "another time" asks for a specialist callback, and a visit stays booked but unconfirmed. This is the rule round 4 already uses for the ambiguous "not interested" on hold: when the words might be about the visit, keep it unconfirmed and call.
     ```
     OfferDeclined --> PoliteClose : else / ...; lastAsked = 3;                 (was lastAsked = 0)
     Goodbye --> ConfirmingCallback : OTHER_TIME [lastAsked == 3 && !stopRequested && callbackAsks < maxCallbackAsks] / humanCallback = true; callbackConfirmed = false; appointmentTentative = appointmentTentative || appointmentConfirmed; appointmentConfirmed = false;
     Goodbye --> OtherTime : OTHER_TIME [lastAsked < 2 && (appointmentConfirmed || appointmentTentative)]      (was lastAsked != 2)
     ```
     - `lastAsked = 3` means "a person they declined". The `Goodbye` yes and no guards test only 1 and 2, so a stray yes or no still changes nothing. `C.T1c`, `C.T3c` and `C.V1d` pass, and so does j6.
     - `lastAsked == 0` with a visit is now reached only by a "no" to a callback in the goodbye. There, "another time" still moves the visit, as in round 4 (`C.Z1h`).
     - `!stopRequested` keeps a stop final (`C.Z1g`). The `callbackAsks` limit prevents a no / another-time loop (j7).
   - **Verified:**
     - a1 and a3 now end in `CONFIRMINGCALLBACK tent=True human=True`.
     - a2 and a4 end `AGENTHUNGUP cb=True tent=True cbk=True human=True`: the visit is held, unconfirmed, and the agreed specialist call confirms it.
     - With no visit (a5), the callback now comes from a specialist, matching a6.
     - For the visit reading, the result is never a visit confirmed on a rejected day (round 4's ghost) and never a released one. The cost is that the booking stage does not take the call back at once. That is why the `C.V3*` values changed (below).
   - **Checks:** `C.Z1a` to `C.Z1i`.

2. **A callback they asked for is dropped when they decline the specialist or the hold before answering the time**
   - **Verdict:** REAL (medium)
   - **Why:**
     - I ran c1 and c2: both end `AGENTHUNGUP cb=False`. The same callback survives an unclear answer (c3), "bye" (c4) and an earlier "yes" (c5).
     - So declining an extra offer loses more than never answering. Asking for a person before answering the callback time is an ordinary path, and the lost lead had asked to be called.
   - **Why not the hint's `callbackAsked`:** the input stays on all call, so it would call people who had already said "no" to their own callback before asking for a person (`C.Z2e`). It would also keep the callback after a "no" in the `callbackAsked,humanAsked` hand-off, where that "no" answers their own callback (`C.Z2i`).
   - **Fix:** record an open callback question at the moment they ask for a person.
     ```
     Closing --> TransferOk : HUMAN_ASKED / notInterested = false; humanAsked = true; callbackOpen = lastAsked == 2 && callBack && !callbackConfirmed && !humanCallback;
     OfferDeclined --> PoliteClose : [callbackOpen && humanCallback] / notInterested = true; humanCallback = false; callBack = true; lastAsked = 2;
     OfferDeclined --> PoliteClose : else / (as before, with lastAsked = 3)
     ```
     - This needs one new variable, `bool callbackOpen`: their own callback time was asked and not yet answered when they asked for a person.
     - `humanCallback` in the guard means "the thing declined was a person offer". A later "no" to their own callback still cancels it (`C.Z2f`).
     - The kept question stays open (`lastAsked = 2`), as the hint suggested. A later "yes" confirms the callback (`C.Z2c`), "no" cancels it (`C.Z2d`), and a second ask for a person and decline keeps it (`C.Z2g`).
     - It is not used when the callback was already agreed. Round 4's `callbackConfirmed` rule covers that, so `C.V1d` is unchanged.
     - It also covers "bye" before answering (`C.Z2h`) and the callback offered after a second visit move (j3), which was lost the same way.
   - **Verified:** c1 and c2 end `cb=True cbk=False human=False` (an agent callback at their time).
     - "Not interested" to the specialist keeps it too (j1), following round 4's reading of "not interested" at an offer. Saying it again in the goodbye clears it (j2).
   - **Checks:** `C.Z2a` to `C.Z2i`.

3. **"Not interested" keeps an unconfirmed visit and calls back, but only if they asked a third question first**
   - **Verdict:** REAL (medium)
   - **Why:** I ran b1 and b2. Three questions then "not interested" ends `cb=True tent=True`; one question then the same words ends with everything off.
     - Round 4's reading, "not interested in waiting for a person", cannot apply when they never asked for a person: the offer was the agent's own fallback.
     - So a person who said "not interested" gets a confirm call and holds a rep's slot. Several side questions before "not interested" is a common pattern.
   - **Fix:** route "not interested" at a specialist offer to `OfferDeclined` only after a person was asked for.
     ```
     ConfirmingCallback --> OfferDeclined : NOT_INTERESTED [humanAsked] / ...      (was unguarded)
     ```
     - `HUMAN_ASKED` now sets `humanAsked = true` (the line in #2). Only `WhyClosing` read that flag before.
     - Otherwise the event bubbles to the existing `WaitingForAnswer` not-interested line. On that path `appointmentConfirmed` and `callbackConfirmed` are always off in `ConfirmingCallback`.
   - **Verified:** b1 ends `AGENTHUNGUP cb=False tent=False` (`C.Z3a`).
     - A plain "no" to the overflow offer still keeps the unanswered slot with its confirm call (`C.Z3b`, unchanged).
     - When the stage before reported a person request, round 4's path still applies (`C.Z3c`). `C.V2a` to `C.V2e` are unchanged.
   - **Checks:** `C.Z3a` to `C.Z3c`.

## The fixed machine

`judge-5/fixed/ClosingSm.puml` (diff in `judge-5/puml.diff`), and `ClosingSm.cs` (struct form), `.md` and `.sim.html`. The changes:
- the `[humanAsked]` guard on the `ConfirmingCallback` "not interested" line,
- the `HUMAN_ASKED` action (`humanAsked`, `callbackOpen`),
- `OfferDeclined` split into two branches (`lastAsked` 2 or 3),
- one new `Goodbye` `OTHER_TIME` line and `!= 2` changed to `< 2`,
- the `callbackOpen` variable, and comments for `lastAsked` 3.

**Size of the change** (counted the same way as round 4)

| Measure | Base (repo, round 4) | Fixed |
|---|---|---|
| `.cs` real decision points (`if`, plus `&&` and `\|\|` inside `if` conditions, code only) | 56 + 7 + 5 = **68** | 59 + 10 + 5 = **74** |
| raw count (every `if (`, `&&`, `\|\|` in the file, comments included) | 56 + 14 + 19 = **89** | 59 + 29 + 22 = **110** |
| `.puml` guards / `&&` / `\|\|` | 24 / 7 / 5 | 27 / 10 / 5 |
| variables | 30 | 31 (`callbackOpen`) |

- There are three new `if`s, one per attack: `[humanAsked]`, `[callbackOpen && humanCallback]`, and the new `Goodbye` line (2 `&&`).
- Most of the rise in the raw count is the `callbackOpen = a && b && c && d` assignment, which is printed three times (UML comment, step comment, code). That assignment is not a branch.

## Checks

**Results**

| Machine | 306 existing | new `C.Z*` (21) | `C.X1` | total |
|---|---|---|---|---|
| base (repo) | 301 (`C.V3a` to `C.V3e` fail with their new values) | 7 pass, 14 fail | FAIL (J1 counter-example) | 308 of 328 (`base-checks-new.txt`) |
| **fixed** | 306 | 21 | ok | **328 of 328** (`fixed-checks.txt`) |

- On base, `C.Z1g`, `C.Z1h`, `C.Z2e`, `C.Z2f`, `C.Z2i`, `C.Z3b` and `C.Z3c` pass on purpose. They pin behaviour that must not change.

**Expected values I changed (round 4's `C.V3a` to `C.V3e`, all in one direction, a consequence of #1)**

| Check | Was | Now |
|---|---|---|
| `C.V3a` hold declined, then "Thursday doesn't work" | `BACKTOBOOKING appt=False` | `CONFIRMINGCALLBACK cb=True appt=False cbk=False stop=False xfer=False human=True tent=True cancelXfer=True` |
| `C.V3b` specialist declined, then the same | `BACKTOBOOKING appt=False` | the same, without `cancelXfer` |
| `C.V3c` the same with an unconfirmed visit | `BACKTOBOOKING cb=True ... human=False cancelXfer=True` | as `C.V3a` |
| `C.V3d` the same after one move | `CONFIRMINGCALLBACK ... human=False cancelXfer=True` (visit released) | as `C.V3a` (visit kept unconfirmed) |
| `C.V3e` "not interested" on hold, then another time | `BACKTOBOOKING` | `CONFIRMINGCALLBACK` |

- **Why:** the same `OTHER_TIME` after a declined person is attack 1's "call me later" as often as round 4's "that day doesn't work".
  - The new result is safe under both readings: the visit is neither left confirmed on a day they rejected nor moved or released, and a specialist call settles it.
  - What is given up: for the visit reading, the booking stage does not take the call back at once.
- I renamed the five checks to say this and added a comment line above them. No other expected value changed.

**`C.X1`: the breaker's search as a repo check** (in `judge-5/checks/Program.cs`, Closing section, just before `C.P1`)
- **Starts:** 36 hand-offs. These are the reasons Pickup or the stage before can give (none, `stopAsked`, `justHangUp`, a booking with `reschedules` 0 or 1, `callbackAsked`, `humanAsked`, `callbackAsked,humanAsked`, `notInterested`), each with and without `transferAvailable` and an incoming `callBack`.
- **Search:** breadth-first to depth 8 over all 16 events, with the breaker's realism rules (`SILENCE_TICK` only while `waitMs > 0`, `SPEECH_DONE` only while it is 0, transfer events only after a hold). Repeated states are dropped, keyed on the struct's raw bytes plus a hold-started bit.
- **Invariants:** the breaker's I1 to I16, and "ends within 15 quiet steps".
- **Output:** one line, `ok C.X1 every event order to depth 8 from 36 hand-offs -> no invariant broken in 313470 sequences`.
  - On a failure it stops and prints the first, shortest counter-example: the broken rule, the hand-off, the events and the full outputs.
  - On the base machine it fails with J1: `[appointmentBooked] HUMAN_ASKED CALLEE_YES HUMAN_ASKED CALLEE_NO OTHER_TIME => BACKTOBOOKING ... cbk=True`.
- **Runtime:** the search itself takes about 0.7 s (0.64 to 0.79 s over 5 runs). The whole `dotnet run` takes about 1.8 s when already built, and 11 s when it has to rebuild.
  - For reference: depth 6 takes 0.39 s, depth 9 takes 1.0 s, and depth 10 takes 1.6 s (633 k sequences).
  - Set `X1TIME=1` to print the time.
- **One addition at the top of `Program.cs`:** `using System.Collections.Generic;`.

**Files**
- `judge-5/fixed/`: `ClosingSm.puml`, `.cs`, `.md`, `.sim.html`
- `judge-5/checks/Program.cs`: `C.Z1a` to `C.Z3c`, `C.X1`, the changed `C.V3*`
- `judge-5/trace/Program.cs`: `BRK5T` and `JDG5` traces
- `judge-5/edit.py`, `judge-5/count.py`, `judge-5/x1depth/` (the depth timing copy)
- Results: `base-checks-new.txt`, `fixed-checks.txt`, `base-traces.txt`, `fixed-traces.txt`, `base-jdg5.txt`, `fixed-jdg5.txt`, `fixed-bfs11.txt`, `fixed-bfs13.txt`

## Notes

**README changes to go with this fix**
- `lastAsked` row: add the value 3 (a person they declined). A yes or no then changes nothing. "Another time" asks for a specialist callback, and a booked visit stays but goes back to unconfirmed. 0 now follows only a "no" to a callback in the goodbye.
- `ConfirmingCallback` row: a callback they asked for and had not answered yet stays when they decline a person, and its question stays open. "Not interested" at a specialist offer they never asked for (after too many questions) clears everything, like "not interested" at the read-back.
- Variables: add `callbackOpen`. Note that `humanAsked` is also set when they ask for a person during Closing.

**Left as is**
- J1: an agreed specialist callback, a second ask for a person, then a decline. The callback is kept but made by the agent, not a specialist. It is no longer sent back to booking (`C.Z1i`).
- "Not interested" to a specialist offer they asked for keeps their own unanswered callback (j1). This follows round 4's reading of "not interested" at an offer. Saying it again clears it.

REAL: 3 of 3
