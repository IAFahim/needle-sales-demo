# Closing

The last seconds of a call: every way it ends. The stage before decides why the call is ending, sets a few flags, and starts Closing while the line is still open. Closing says the right last words, waits for the person's "bye", hangs up, and leaves the dialer a clear answer. Folder: `scenarios/Closing/`. Its README lists every state, event and variable and has nine click-throughs; this page gives the reasoning and the history.

Asked by Fahim on Dec 3: "go for closing part like the hangup and complete it rigorously". Built on branch `claude/closing`, merged to `main` on his "Merge and publish" (Dec 4).

## Shape

- `WhyClosing` is a choice point that picks the first true flag: `stopAsked`, `justHangUp`, `appointmentBooked`, `callbackAsked`, `humanAsked`, `notInterested`, else a plain polite close. The order matters: a stop beats everything, and "nothing more to say" beats any read-back.
- Groups inside `Closing`: `WaitingForAnswer` (yes-or-no questions: the appointment read-back and the callback time), `Transferring` (`OnHold`, `StillConnecting`), `Goodbye` (`AgentSpeaking`, `WaitingForBye`) and `HangingUp`.
- `HANGUP`, `LINE_DROPPED`, `CALL_ENDED`, `STOP`, `HUMAN_ASKED` and `NOT_INTERESTED` are handled once, on `Closing`, so they work from every state. While hanging up, only the stop and the not-interested are recorded.
- The ends sit outside `Closing`: `AgentHungUp` (the usual ending), `CallerHungUp`, `LineDropped`, `Transferred`, `BackToBooking` (they want another time; the booking stage takes the call back).
- Ends are pure. `callBack` and the other outputs are decided in the transitions and `enter` actions, never in the end states.

## What the dialer reads afterwards

| Output | Meaning |
|---|---|
| `callBack` | call this number again |
| `appointmentConfirmed` | they said yes to the read-back |
| `appointmentTentative` | the visit stands but isn't confirmed: keep the slot and call to confirm. If the call ends with neither this nor `appointmentConfirmed`, release the slot |
| `callbackConfirmed` | they agreed to the callback time |
| `humanCallback` | a specialist, not the agent, makes the callback |
| `stopRequested` | never call again; cancels everything else |
| `transferred` | a human took the call |
| `hangUpSent` | the agent ended the call |
| `cancelTransfer` | the agent left the hold, so the runtime must pull the transfer leg back |

## Timing

`waitMs` holds the current state's wait. The runtime sends `SILENCE_TICK` after that many milliseconds of quiet, and restarts the timer whenever `waitMs` changes. While the agent speaks it is 0, so the agent never asks "are you still there?" over itself or hangs up on its own words. `SPEECH_DONE` starts the answer wait.

| Wait | ms | From |
|---|---|---|
| an answer to a question | 4500 | the recordings: replies came after 0.9 to 1.6 s median, 3 s at the 90th percentile, 4.45 s at most |
| the person's "bye" | 2000 | the recordings: the bye came about 1 s after the agent's goodbye |
| the line closing after the hang-up | 1000 | the recordings: the line closed about 1 s after the bye |
| a transfer ringing | 20000 | a guess, not from the calls |

See [06-recordings.md](06-recordings.md).

## Decisions and why

- **`appointmentTentative`** (round 1, made an output in round 2). An unclear read-back used to leave the visit in limbo, and a rejected time looked the same to the dialer as an unconfirmed one. Now: tentative means keep the slot and call to confirm; neither flag means release it.
- **`waitMs` is 0 while the agent speaks** (round 2). Before that, the answer timer could run out mid-answer and hang up on the agent's own words.
- **`OnHold` and `StillConnecting`** (round 2). A "hello?" on hold got no answer and restarted the 20 s wait. Now the agent says "still connecting you", and the runtime caps the whole transfer leg at 20 s.
- **`lastAsked`** (round 3). A yes, a no or "another time" in the goodbye answers the question asked last: 1 the read-back, 2 a callback time or a person, 3 a person they turned down, 0 nothing open. Before this, a late "yes" to the callback time confirmed the visit instead. The judge built two versions and kept the smaller.
- **`OfferDeclined`** (round 4). One choice point for "no" to the hold or to a specialist offer: it turns off that offer only and keeps what was agreed before it (a booked slot gets its confirm call, an agreed callback is still made).
- **`cancelTransfer`** (round 1). Leaving the hold for any reason sets it, so the runtime pulls the transfer back. A rep who picks up late still gets the call, unless the person said stop or "not interested".
- **`callbackOpen`** (round 5). If their own callback time was asked and not yet answered when they asked for a person, turning the person down leaves that question open.
- **After turning a person down, "another time" asks when a specialist should call** (round 5), and the visit stays, unconfirmed. The words may be about either, so the safe reading keeps both.
- **`callbackForSpecialist`** (gap 1). Set each time a callback is agreed: whether a specialist makes it. Declining a later hold or offer keeps that.
- **`offerPending`** (round 6). An offer of a person they asked for (the hold, or a specialist callback) is open. A no or "not interested" in the goodbye while it is open goes to `OfferDeclined`, the same as at the offer. A no there only does so when they have a callback of their own to keep, so `C.Z1h` still moves the visit.
- **Reschedules**: one move goes back to booking; a second becomes a callback. The limit applies after confirming too (round 1).

## Five break rounds

Method in [08-break-rounds-method.md](08-break-rounds-method.md). Every attack and ruling in `scenarios/Closing/rounds.md`; the raw files in [rounds/closing/](rounds/closing/).

| Round | Attacks | Real | Checks after | Check names | Biggest fix |
|---|---|---|---|---|---|
| 1 | 10 | 6 | 259 | `C.R…` | "no" or "not interested" in the goodbye now cancels; the hold handles never mind, no, bye, another time |
| 2 | 8 | 6 | 277 | `C.S…` | `humanCallback` survives a hang-up on hold; timer off while speaking; `OnHold`/`StillConnecting` |
| 3 | 6 | 5 | 291 | `C.T…` | `lastAsked` (most of these were opened by round 2's fixes) |
| 4 | 3 | 3 | 306 | `C.V…` | `OfferDeclined` keeps what was agreed before the offer |
| 5 | 3 | 3 | 328 | `C.Z…`, `C.X1` | `callbackOpen`; only a specialist offer they asked for goes to `OfferDeclined` |
| gaps | 3 | 3 | 346 | `C.G…`, `C.X2` | `callbackForSpecialist`; a no or "not interested" at the offer keeps or clears only what it should |
| 6 | 10 | 3 | 362 | `C.N…` | `offerPending`: "bye" before the answer no longer changes what the answer does |
| 7 | 3 | 1 | 365 | `C.M…` | after a declined person, "another time" keeps the owner of an agreed callback |
| 8 | 3 | 0 | 365 | | none |

23 real holes fixed in rounds 1 to 5, then the 3 known gaps and 4 more in rounds 6 to 8. Not-real attacks that were cheap were sometimes hardened anyway; `rounds.md` says which.

In round 5 the breaker searched every event order 11 deep from all 512 hand-offs (2.7 million paths) against the dialer rules and found no rule broken; its three attacks came from round 4's fix. That search was kept, smaller, as check `C.X1` (see [07-checks.md](07-checks.md)).

The machine grew from 22 to 25 states, 41 to 56 arrows and 27 to 31 variables over rounds 1 to 5. The gap fixes and rounds 6 to 8 added two arrows (a no and a "not interested" in the goodbye going to `OfferDeclined`) and two variables (`callbackForSpecialist`, `offerPending`): 25 states, 58 arrows, 33 variables. The generated `.cs` has about 74 decision points.

## The three known gaps, and rounds 6 to 8

After round 5, three rare gaps were left on purpose. They are now fixed, each with a check that failed on `main` first:

1. An agreed specialist callback became an agent callback after they declined a second hold. Now the specialist still calls (`callbackForSpecialist`, checks `C.G1…`).
2. "Bye" to the specialist offer, then "nah, don't bother", also dropped their own earlier callback. Now the "nah" turns off the offer only (checks `C.G2…`).
3. "Not interested" to a person they asked for kept their own unanswered callback. Now it is dropped; an agreed callback and a booked visit stay (checks `C.G3…`).

The search `C.X2` carries a record of what was agreed along every event order 8 deep, and fails if an agreement is lost or something they turned down is created.

Rounds 6 to 8 then found 4 more real holes (round 6: 3, round 7: 1, round 8: 0). The main change is `offerPending`: an offer of a person they asked for is open, so a no or "not interested" said after "bye" acts as it would at the offer. These rounds were played by one session as breaker and judge, not by separate agents. Details in `scenarios/Closing/rounds.md`. What is left is in [09-open-items.md](09-open-items.md).

## What the runtime must do (assumptions, also in the scenario README)

- Send `SILENCE_TICK` after `waitMs` of quiet, and restart that timer whenever `waitMs` changes. Never tick while `waitMs` is 0.
- Send `SPEECH_DONE` when the agent's line finishes playing.
- Cap the transfer leg at 20 s and report `TRANSFER_FAILED`.
- When `cancelTransfer` turns on, pull the transfer leg back.

The offline runtime does all four on a virtual clock: [11-runtime.md](11-runtime.md).

## Hand-off from Pickup

`checks/Stages.cs` is all the glue. Pickup's `callBack` carries over.

| Pickup ends in | Closing starts with |
|---|---|
| `ReadyForOpening` | no Closing: the opening comes next |
| `CallerHungUp` | no Closing: the line is closed |
| `StopCalling` | `stopAsked` |
| `LeftMessage`, `CallBackLater`, `DoNotCallBack` | `justHangUp` |

## The picture

The natural mermaid render is about 19,000 px wide. `tools/render5.mjs` cuts it into three stacked strips (6628 x 5385) for `ClosingSm.png`. The simulator pans and zooms, so use it for detail.
