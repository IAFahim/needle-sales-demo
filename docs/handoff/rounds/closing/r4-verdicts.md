# Round 4 verdicts (judge-4)

All work is in `closing-rounds/judge-4/`. Nothing under `/home/claude/needle-sales-demo` was edited.

## Setup

**Copies**
- `judge-4/Closing/` is a copy of the repo `scenarios/Closing`.
- `judge-4/checks/` is a copy of the repo checks. Its `Checks.csproj` has round 3's `ClosingCs` switch. Pickup and DisclosuresPlaying still compile from the repo.
- `judge-4/trace/` is breaker-4's harness (`BRK4` lines) plus my `JDG4` lines, with the same switch.

**Generator**
- I used `judge-2/sstool` (StateSmith.Cli 0.22.2) with `DOTNET_ROLL_FORWARD=Major`, run under `script -qec "... run --here -b --no-ask" /dev/null`.
- `judge-4/structify.py` applies round 3's three post-edits:
  - it adds the header comment,
  - it changes `class` to `struct`,
  - it replaces `vars = new Vars()` and the constructor with `public Vars vars;`.
- Regenerating the unchanged repo `.puml` and running that script gives a file byte-identical to the repo `.cs` (`judge-4/gen0`). I applied the same script to the fixed `.cs`.

**Results**

| Machine | Existing 291 checks | New `C.V*` checks (15) |
|---|---|---|
| base (repo) | 291 pass (`base-checks.txt`) | 13 fail (`base-checks-new.txt`) |
| **fixed** (`judge-4/fixed`) | 291 pass | **15 pass: 306 of 306** (`fixed-checks.txt`) |
| the hint's `lastAsked` restore (`judge-4/alt-hint`) | 289 pass: `C.T1c` and `C.T3c` fail | 14 pass: `C.V1d` fails |

- On the base machine, `C.V1e` and `C.V2d` pass on purpose. They pin behaviour that must not change.
- No existing expected value had to change.
- I fixed one of my own new checks while writing it, before recording any result. `C.V3c` first expected the wrong field list, and now compares the full output.

**Traces**
- I ran every BRK4 trace on the base machine. Every end state matched the breaker's `out.txt` (`base-traces.txt`).
- On the fixed machine I ran the BRK4 traces and 14 JDG4 edge traces (`fixed-traces.txt`).

## The design

**One rule for the extra offer**
- A "no" to the hold or to the specialist offer turns off that offer only. What was agreed before it stays.
- I put this in one shared choice point, so the action is written once:

```
state OfferDeclined <<choice>>      (inside Closing)

ConfirmingCallback --> OfferDeclined : CALLEE_NO
ConfirmingCallback --> OfferDeclined : NOT_INTERESTED / appointmentTentative = appointmentTentative || appointmentConfirmed; appointmentConfirmed = false;
Transferring --> OfferDeclined : CALLEE_NO
Transferring --> OfferDeclined : NOT_INTERESTED / appointmentTentative = appointmentTentative || appointmentConfirmed; appointmentConfirmed = false;
OfferDeclined --> PoliteClose : / notInterested = true; humanCallback = false; callBack = appointmentTentative || callbackConfirmed; lastAsked = 0;

Goodbye --> OtherTime : OTHER_TIME [lastAsked != 2 && (appointmentConfirmed || appointmentTentative)]      (was lastAsked == 1)
```

These lines replace three: the `ConfirmingCallback` "no", the `Transferring` "no" and the `Transferring` "not interested". The goodbye comment now says what `lastAsked == 0` means.

**Why `lastAsked = 0` and a wider guard, and not the hint's restore**
- The hint sets `lastAsked = (appointmentConfirmed || appointmentTentative) ? 1 : (callbackConfirmed ? 2 : 0)`. That reopens the read-back, so a stray "yes" or "no" after the decline answers it again. I built that version (`alt-hint`) and ran the checks:
  - **`C.T3c` fails.** A "yes, bye" after declining the hold confirms a visit the person never confirmed.
  - **`C.T1c` fails.** A second "no" cancels a confirmed visit.
  - **`C.V1d` fails.** A second "no" cancels the agreed callback.
- Round 3 ruled the first two. Keeping `lastAsked = 0` (nothing open) avoids all three.
- Only "another time" needs to reach the visit after a decline. `lastAsked != 2` does that with no new decision point.
- `lastAsked == 0` with a visit still open happens only after a declined offer:
  - The value 0 is set only at the start (and no visit exists yet) and by the declines.
  - A stop or "not interested" clears the visit flags, so the guard stays false after those.

**Does the specialist offer need separate tracking from their own callback?**
- **Not for a "no" given while the offer is open.** `humanCallback` and `callbackConfirmed` already separate the two there.
  - Inside `ConfirmingCallback` or `Transferring`, `callbackConfirmed` can only predate the offer. Entry through the goodbye's "another time" clears it, and a "yes" leaves the state.
  - So `callBack = appointmentTentative || callbackConfirmed` keeps exactly what was agreed before.
  - When the question is their own callback (`callbackConfirmed` is false), the rule gives the old result, `callBack = appointmentTentative` (`C.V1e`, J2, J3).
- **It would be needed in two rarer places.** I did not add it.
  - **1d / J15.** "Bye" to the specialist offer, then "nah, don't bother" in the goodbye. This still drops their own Thursday callback.
    - The flags cannot tell this apart from "yes" to the specialist and then "don't bother".
    - "Don't bother" after "a specialist will call you" is ambiguous anyway: it can mean the specialist or any call.
  - **J1.** They agreed to a specialist callback, asked for a person again, then declined the hold.
    - The callback is kept (`cb=True cbk=True`). The base machine dropped it, with `cbk` left on.
    - But the agent makes the callback, not a specialist (`human=False`). That is a mild error: they are still called when they agreed.
  - Fixing either needs a flag meaning "a callback was agreed before this offer". It is one more variable for two rare, low-cost cases, so I left them out.

**Size of the change**

| Measure | Base (repo) | Fixed |
|---|---|---|
| `.cs` real decision points (`if` plus `&&` and `\|\|` inside `if` conditions, code only) | 55 + 7 + 5 = **67** | 56 + 7 + 5 = **68** |
| Round 3's raw count (every `if (`, `&&`, `\|\|` in the file, comments included) | 55 + 14 + 10 = **79** | 56 + 14 + 19 = **89** |
| `.puml` guards / `&&` / `\|\|` | 24 / 7 / 5 | 24 / 7 / 5 (one guard edited, none added) |

- The one new `if` is the bubble-up check of the new `ConfirmingCallback` "not interested" handler.
- The raw count rises by 9 `||`. These come from the three `a || b` assignments in actions, each printed three times: the uml comment, the step comment and the code. None of them is a branch.
- The hint version counts 56 / 14 / 22 raw, plus two `?:` in code, and fails 3 checks.

## Verdicts

1. **Declining the hold or the specialist offer drops a callback they already agreed to**
   - **Verdict:** REAL (high)
   - **Why:** I ran BRK4 1a, 1b, 1c and 4a. Each ends `cb=False cbk=True`, so the dialer gets a contradictory pair, and a lead with an agreed callback time is never called if it trusts `callBack`.
     - The same call without the detour ends `cb=True cbk=True` (1e).
     - "Sure, Thursday... is anyone there now?... eh, never mind" is ordinary.
   - **Fix:** the `OfferDeclined` rule above, `callBack = appointmentTentative || callbackConfirmed`.
     - Verified: 1a, 1b, 1c and 4a now end `cb=True cbk=True human=False`.
     - J7: "Friday instead" after the decline still moves their callback.
     - Unchanged: J2 and J3 (a "no" or "not interested" to their own callback time cancels it), and J5 and J6 (a stop after the decline still clears everything).
     - 1d is left as it is; see above.
     - Checks: `C.V1a` to `C.V1e`.

2. **"Not interested" on hold or at the specialist offer keeps a confirmed visit but releases an unconfirmed one**
   - **Verdict:** REAL (medium)
   - **Why:** I ran BRK4 2a to 2c. The confirmed visit ends `appt=True cb=False`, and the unconfirmed one ends with everything off, released. So the weaker commitment is dropped and the stronger one kept with no check: a possible ghost visit, beside a lost lead.
     - Booking, then asking for a person, then "you know what, I'm not interested" on hold is plausible on real calls.
   - **Reading chosen:** "not interested" there turns off the offer, like "no". Nothing agreed earlier stays confirmed without a call:
     - a confirmed visit goes back to unconfirmed and gets the confirm call,
     - an unconfirmed visit keeps its confirm call,
     - an agreed callback stays, because the callback itself is that one call.
   - **Why this reading:**
     - The words are ambiguous between "not interested in waiting" and "not interested in any of it", and the agent cannot ask on the line.
     - Releasing everything loses booked leads who meant the wait.
     - Keeping a confirmed visit as it is risks a rep driving to a house where nobody will be.
     - One confirm call settles both cases cheaply, and it is how the machine already treats an unclear read-back.
     - Saying it again in the goodbye still cancels everything (2f, `C.V2d`, `C.B19`), and "not interested" at the read-back itself still clears everything (J9, `C.B9`).
     - A rep who picks up late is still refused (`C.V2e`, `C.S4`).
   - **Fix:** the `NOT_INTERESTED` lines into `OfferDeclined` above. The demotion is two assignments.
     - Verified: 2a, 2b and 2c now end `tent=True cb=True appt=False`.
     - 4b ("call me next month" after it) now moves the visit and ends `BACKTOBOOKING`, instead of keeping a confirmed visit beside a new callback.
     - Checks: `C.V2a` to `C.V2e`.

3. **After a declined hold, "that day doesn't work" keeps the visit confirmed on the day they rejected**
   - **Verdict:** REAL (medium)
   - **Why:** I ran BRK4 3a and 3c. They end `appt=True cb=True cbk=True`: a visit confirmed on a day the person said doesn't work, which is a ghost appointment. The same words without the detour go to `BACKTOBOOKING` (3d).
     - Asking for a person, declining, then fixing the day is a normal sequence.
   - **Fix:** `Goodbye --> OtherTime : OTHER_TIME [lastAsked != 2 && (appointmentConfirmed || appointmentTentative)]`.
     - After a declined offer nothing is asked (0), so "another time" moves the visit, the one thing still booked.
     - A "yes" or "no" after the decline still does nothing (`C.T1c`, `C.T3c`, J14).
     - Verified: 3a, 3b and 3c now end `BACKTOBOOKING`.
     - With `reschedules=1` the visit becomes a callback, as in `C.R5` (`C.V3d`).
     - Checks: `C.V3a` to `C.V3e`.

## Notes

**`callBack` at `BackToBooking`**
- 3b and 4b reach `BACKTOBOOKING` with `cb=True`. That is the existing behaviour on every path to `BackToBooking` that starts from an unconfirmed slot (`C.B7`, `C.R7b`): the booking stage owns the call from there. Not a new issue.

**README changes to go with this fix**
- `Transferring` row: "Not interested" or "no" on hold turns off the transfer only. A booked slot stays and gets its confirm call, and a callback they agreed to is still made. After "not interested", a confirmed visit goes back to unconfirmed.
- `ConfirmingCallback` row: a "no" or "not interested" to a specialist offer keeps a callback they already agreed to.
- `lastAsked` row: 0 also follows a declined callback or hold. A "yes" or "no" then changes nothing, but "another time" moves the visit.
- `appointmentConfirmed` row: "not interested" on hold or at the specialist offer turns it back to unconfirmed.

**Files**
- `judge-4/fixed/ClosingSm.puml`, `ClosingSm.cs` (struct form), `ClosingSm.md`, `ClosingSm.sim.html`
- `judge-4/checks/Program.cs`: `C.V1a` to `C.V3e`, placed before `C.P1`
- `judge-4/trace/Program.cs`: `BRK4` and `JDG4` lines
- `judge-4/alt-hint/`: the hint's `lastAsked` restore, kept for comparison
- `judge-4/structify.py`, `judge-4/edit.py`
- Results: `base-checks.txt`, `base-checks-new.txt`, `fixed-checks.txt`, `alt-hint-checks.txt`, `base-traces.txt`, `fixed-traces.txt`

REAL: 3 of 3
