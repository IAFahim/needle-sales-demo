# Closing

The last seconds of a call: every way it ends. The stage before decides why the call is ending, sets a few flags, and starts this machine while the line is still open. This machine says the right last words, waits for the person's "bye", hangs up, and leaves the dialer a clear answer: call back or not, appointment confirmed or not, stop requested or not.

![The Closing machine](ClosingSm.png)

Or use the [simulator](ClosingSm.sim.html), which pans and zooms. The picture is stale: it is from before the gap fixes, rounds 6 to 8 and round 9, and could not be redrawn offline. The simulator is current.

## How to read the picture

| Group | What is in it |
|---|---|
| `Closing` | everything while the line is open. A hang-up from the person (`HANGUP`), a dropped line (`LINE_DROPPED`) or the phone system ending the call (`CALL_ENDED`) from anywhere in here ends the call. "Stop calling me" (`STOP`), "can I talk to a real person?" (`HUMAN_ASKED`) and "not interested" (`NOT_INTERESTED`) work from anywhere in here too, except while hanging up, where only the stop and the not-interested are recorded |
| `WaitingForAnswer` | the agent asks a yes-or-no question and waits. "Are you still there?" up to twice, two side questions answered |
| `Transferring` | the person asked for a human and the agent is connecting them: `OnHold` while it rings, `StillConnecting` when they say "hello?" and the agent answers "still connecting you, thanks for holding" |
| `Goodbye` | the agent is saying goodbye (`AgentSpeaking`) or waiting for their "bye" (`WaitingForBye`). After a stop only two lines can play here: `AcknowledgingStop` and `AnsweringAfterStop` |
| `HangingUp` | the agent has ended the call and waits for the line to close |

The ends sit outside `Closing`:

| End | What happened |
|---|---|
| `AgentHungUp` | the agent hung up after the goodbye. The usual ending |
| `CallerHungUp` | the person hung up before the agent did |
| `LineDropped` | the line failed (network, carrier), not the person |
| `Transferred` | a human took the call |
| `BackToBooking` | the person wants another appointment time. The booking stage takes the call back |

## Why we are closing

The `WhyClosing` choice picks the first row that is true:

| Flag | Set when | First thing the agent does |
|---|---|---|
| `stopAsked` | the person said "stop calling" or "take me off your list" | `AcknowledgingStop`: "Sorry to bother you, I've taken your number off our list. Goodbye." Nothing else, no pitch |
| `justHangUp` | the stage before already said goodbye, left a voicemail, or nobody is there | `HangingUp` |
| `appointmentBooked` and `humanAsked` | a visit was booked and they also asked for a person | the person comes first: transfers or offers a specialist callback, and keeps the visit unconfirmed (`appointmentTentative`) so it gets a confirm call. Turning the person down keeps the visit. If the transfer connects, the call ends `Transferred` with `appointmentTentative` still on: the rep owns the visit from there |
| `appointmentBooked` | an appointment was just booked | `ConfirmingAppointment`: reads back the day and time and asks if it works |
| `callbackAsked` | "call me later" | `ConfirmingCallback`: reads back when and asks if it works |
| `humanAsked` | "can I talk to a real person?" | transfers if `transferAvailable`, or offers a callback from a specialist |
| `notInterested` | "not interested" | `PoliteClose`, no callback |
| none | the conversation ran its course | `PoliteClose` |

The stage before also sets `callBack` to what it already decided. This machine changes it only when something happens here.

## The states

| State | What the agent does | Waits |
|---|---|---|
| `ConfirmingAppointment` | reads back the appointment and asks "Does that work?". If the answer is unclear, asks once more, then keeps the appointment as unconfirmed (`appointmentTentative`) and calls back to confirm. A yes during the goodbye still confirms it | 4.5 s after the agent stops talking |
| `ConfirmingCallback` | "I'll call you back Tuesday afternoon. Does that work?" Takes one other time, then closes and calls back anyway. A "no" turns off this callback only: a booked appointment stays, unconfirmed, with its confirm call, and a callback they agreed to, or asked for and hadn't answered yet, before a specialist offer is still made. "Not interested" at a specialist offer they never asked for (after too many questions) clears everything, like "not interested" at the read-back. "Not interested" at a specialist offer they asked for also drops a callback of their own they never agreed. Saying "bye" first changes nothing: a no or "not interested" in the goodbye answers the open offer the same way. An agreed specialist callback stays a specialist's when they turn down a later hold | 4.5 s after the agent stops talking |
| `Transferring` | "One moment, I'll connect you." If nobody picks up in 20 seconds, the transfer fails, or they say "another time", offers a specialist callback. "No" or "not interested" on hold turns off the transfer only: a booked slot gets its confirm call and a callback they already agreed to is still made. After "not interested" a confirmed visit goes back to unconfirmed, so it gets a confirm call too. "Bye" on hold closes with a specialist callback. Leaving this state sets `cancelTransfer`, so the runtime pulls the transfer back. If a human picks up anyway, the call still goes to them, unless the person said stop or "not interested". Hanging up on hold still gets a specialist callback | 20 s of ringing (the runtime caps the transfer leg at 20 s) |
| `ThankingForBooking` | "Great, see you Tuesday at 5. Have a wonderful day." | while speaking |
| `PoliteClose` | "Thanks for your time. Have a good day." | while speaking |
| `AcknowledgingStop` | confirms the number is off the list and says goodbye. It always plays to the end: a question, a "bye" or another stop said over it does not cut it. A question said over it is answered by `AnsweringAfterStop` once it ends | while speaking |
| `AnsweringAfterStop` | a question after a stop: "This was the solar team at (company). Your number is off our list. Goodbye." Then hangs up. It names who called and repeats the opt-out. It never mentions a visit, a callback or the sale. It plays once and to the end | while speaking |
| `AnsweringLastQuestion` | "Oh, one more thing: what's your website?" answers one last question, then waits for the bye again | while speaking |
| `FinalGoodbye` | a second last question: "I'll have to leave it there. Thanks for your time. Goodbye." Then hangs up. Only when a visit stands may the line add that the specialist will cover it then. Never reached after a stop | while speaking |
| `WaitingForBye` | waits for their "bye". "Bye", "ok thanks" or 2 seconds of quiet ends it. On a relay call, 2 seconds of quiet three times in a row | 2 s (6 s on a relay call) |
| `HangingUp` | sends the hang-up and waits for the line to close | 1 s |

`waitMs` holds the current state's wait. The runtime sends `SILENCE_TICK` after that many milliseconds of quiet, and restarts the timer whenever `waitMs` changes. While the agent is speaking it is 0: no tick, so the agent never asks "are you still there?" over itself or hangs up on its own words. `SPEECH_DONE` starts the 4.5 s answer wait.

### Where the waits come from

Three real calls in the `v0.0.1` release (timed from the two audio channels, no words):

- People answered the agent after 0.9 to 1.6 seconds (median), 3 seconds at the 90th percentile, and 4.45 seconds at most. So the agent waits 4.5 seconds for an answer before asking "Are you still there?".
- All three calls ended the same way: the agent's goodbye, the person's short "bye" (0.6 to 0.8 s) about a second later, and the line closed about 1 second after that. So the agent waits 2 seconds for the bye, then hangs up and waits 1 second for the line.
- The 20-second transfer wait is a guess, not from the calls.

### Relay calls

`relayMode` comes from Pickup (a relay operator or captioned phone) and is carried through the disclosures and the middle stage. On a relay call each wait gets two extra quiet ticks before the agent acts, as Pickup gives a relay call two extra waits: 13.5 s before "Are you still there?" and 6 s before the hang-up after the goodbye. These are not measured. The transfer wait is unchanged.

## Events

| Event | Means |
|---|---|
| `CALLEE_YES` | yes to the question asked |
| `CALLEE_NO` | no: they don't want it after all |
| `OTHER_TIME` | that time doesn't work, another one would |
| `PERSON_SPEAKS` | anything else, or unclear |
| `QUESTION` | they ask something |
| `BYE` | "bye", "goodbye" |
| `NOT_INTERESTED` | "I'm not interested" |
| `STOP` | "stop calling", "take me off your list" |
| `HUMAN_ASKED` | "can I talk to a real person?" |
| `SPEECH_DONE` | the agent finished its line |
| `SILENCE_TICK` | `waitMs` of quiet |
| `HANGUP` | the person hung up |
| `LINE_DROPPED` | the line failed |
| `CALL_ENDED` | the phone system confirms the call is over |
| `TRANSFER_CONNECTED` | a human took the transfer |
| `TRANSFER_FAILED` | the transfer didn't go through |

## Variables

| Variable | Set by | Means |
|---|---|---|
| `stopAsked`, `justHangUp`, `appointmentBooked`, `callbackAsked`, `humanAsked`, `notInterested` | the stage before | why we are closing. `humanAsked` is also set when they ask for a person during Closing |
| `transferAvailable` | the stage before | a human can take a transfer now |
| `reschedules` | the booking stage | times the person already moved the appointment. One move goes back to booking; a second turns into a callback |
| `callBack` | both | call this number again. Off after a stop, a confirmed appointment, a "no", "not interested" or a transfer |
| `appointmentConfirmed` | this machine | they said yes to the read-back. A "no" or "not interested" later in the goodbye cancels it. "Not interested" on hold or at a specialist offer turns it back to unconfirmed |
| `appointmentTentative` | this machine | the appointment stands but isn't confirmed: set at the read-back, cleared by a yes, a new time or a no. If the call ends with it on, keep the visit and call to confirm. If the call ends with neither this nor `appointmentConfirmed`, release the slot |
| `callbackConfirmed` | this machine | they said yes to the callback time. A "no" or "not interested" later cancels it |
| `humanCallback` | this machine | a specialist, not the agent, should make that callback. Set when they ask for a person and the transfer doesn't connect, however the call ends. Cleared by a stop, a no or "not interested" |
| `stopRequested` | this machine | never call again. Cancels any appointment or callback |
| `transferred` | this machine | a human took the call |
| `hangUpSent` | this machine | the agent ended the call |
| `cancelTransfer` | this machine | the agent left the hold, so the runtime must pull back the transfer |
| `lastAsked` | this machine | what the agent asked last: 1 the read-back, 2 a callback time or a person, 3 a person they turned down, 0 nothing open. A yes, a no or "another time" during the goodbye answers that question, so a "yes" to the callback time never confirms the appointment. After they turn down a person it is 3: a stray yes or no changes nothing, and "another time" asks when a specialist should call, keeping any visit unconfirmed, since the words may be about either. After a "no" to a callback in the goodbye it is 0, and "another time" moves the visit |
| `callbackOpen` | this machine | their own callback time was asked and not yet answered when they asked for a person. If they turn the person down, that callback question stays open |
| `callbackForSpecialist` | this machine | the agreed callback is with a specialist. Set each time they agree a callback. Turning down a later hold or offer keeps it a specialist's, and "another time" after turning a person down moves an agreed callback without changing who makes it |
| `relayMode` | the stage before | a relay operator or captioned phone is on the call: two extra quiet ticks per wait |
| `relayWaits`, `maxRelayWaits` | this machine | extra quiet ticks used in the current wait, and the most (2) |
| `stopQuestion` | this machine | a question was asked over the stop acknowledgement; it is answered by `AnsweringAfterStop` once the acknowledgement ends |
| `offerPending` | this machine | an offer of a person they asked for (the hold or a specialist callback) is open. A no or "not interested" said in the goodbye while it is open answers that offer, as it would at the offer itself: what was agreed before it stays |
| `waitMs` | this machine | how long the runtime waits before `SILENCE_TICK` |

## Click-throughs

1. Booked and confirmed: start with `appointmentBooked`, then `CALLEE_YES`, `SPEECH_DONE`, `BYE`, `CALL_ENDED`. Ends in `AgentHungUp`, `appointmentConfirmed`, no callback.
2. They hang up during the read-back: `appointmentBooked`, `HANGUP`. Ends in `CallerHungUp`, `callBack` on, to confirm the time.
3. Stop during the goodbye: `appointmentBooked`, `CALLEE_YES`, `SPEECH_DONE`, `STOP`. The appointment is cancelled and the agent confirms the number is off the list.
4. One last question: `appointmentBooked`, `CALLEE_YES`, `SPEECH_DONE`, `QUESTION`, `SPEECH_DONE`, `QUESTION`, `SPEECH_DONE`. One answer, then a final goodbye, then `HangingUp`.
5. Wants a person, nobody free: `humanAsked, transferAvailable`, `TRANSFER_FAILED`. Offers a specialist callback.
6. Silence: `appointmentBooked`, `SILENCE_TICK` three times. Two "Are you still there?", then hangs up with `callBack` on.
7. Changes their mind: `appointmentBooked`, `CALLEE_YES`, then `CALLEE_NO` during the thank-you. The appointment is cancelled, no callback.
8. "Call me next week" during a plain goodbye: start with nothing set, then `OTHER_TIME`. The agent offers a callback and asks if that works.
9. On hold: `humanAsked, transferAvailable`, then `PERSON_SPEAKS` ("hello?"). The agent says it is still connecting, and `SPEECH_DONE` puts it back on hold.
10. A question after a stop: `stopAsked`, `QUESTION` (over the acknowledgement), `SPEECH_DONE`. The acknowledgement played to the end, then `AnsweringAfterStop`; `SPEECH_DONE` hangs up.
11. Booked, and a person asked for: `appointmentBooked, humanAsked`. A specialist callback is offered and the visit is unconfirmed (`appointmentTentative`). `SPEECH_DONE`, `CALLEE_NO` keeps the visit with its confirm call.
12. A relay call: `appointmentBooked, relayMode`, `SPEECH_DONE`, `SILENCE_TICK` twice: still waiting. A third `SILENCE_TICK` asks "Are you still there?".

## Trying to break it

Nine rounds: a breaker looked for real calls where this machine does the wrong thing, a judge ruled on each, and 31 real holes were fixed and given a check (23 in rounds 1 to 5, the 3 known gaps, 4 in rounds 6 to 8 and 1 in round 9). Round 9 followed the round 2 fixes: the stop line, relay waits and a booked visit with a person asked for. A second search, `C.X2`, carries a record of what was agreed and fails if an agreement is lost or something they turned down is created. The last check, `C.X1`, plays every order of events up to 8 deep from each of 50 hand-offs (10 reasons, each plain, with a transfer line, with `callBack`, with both, or on a relay call: 640,031 sequences, 2.2 to 2.9 s) and fails if any dialer rule breaks: a stop with anything still on, any line but `AcknowledgingStop` or `AnsweringAfterStop` after a stop, either of those two cut off before it ends, a transfer with a callback, a visit both confirmed and unconfirmed, a callback agreed but `callBack` off, the timer running while the agent talks, or a hold left ringing. Run both deeper with `dotnet run -c Release -- --depth 10` in `checks/`. [rounds.md](rounds.md) has every attack and ruling.

## "Hold on" at a question (round 3)

At the read-back or the callback question, "hold on" (`HOLD_ASKED`) moves to `CallerHolding`: the agent waits on the clock, 15 s ticks, up to eight (2 minutes). "I'm back" or any other speech asks the question again (the ask is not counted twice). A yes, a no, "not interested" or "bye" on hold answer the question, as they would at the question itself. Nobody back in 2 minutes: the agent hangs up and what was agreed stays (a booked visit stays unconfirmed, with its confirm call). Checks `K8a` to `K8f` in `checks/OddCallChecks.cs`.

## From Pickup into Closing

One machine per stage. `checks/Stages.cs` is all the glue: it reads where Pickup ended and starts Closing.

| Pickup ends in | Closing starts with |
|---|---|
| `ReadyForOpening` | no Closing: the opening comes next |
| `CallerHungUp` | no Closing: the line is already closed |
| `StopCalling` | `stopAsked`: the agent now says the number is off the list before hanging up |
| `NotInterested` | `notInterested`: a polite close, no callback |
| `HumanAsked` | `humanAsked`, with `transferAvailable` from the call setup: a transfer, or a specialist callback offer |
| `LeftMessage`, `CallBackLater`, `DoNotCallBack` | `justHangUp`: Pickup already said what it needed |

From the disclosures (round 3): `CallLater` gives `callbackAsked`, `WrongPerson` and `Upset` give `notInterested`, `LeadAway` and `CallerAway` give `justHangUp` with `callBack` on, and `LineDropped` ends the call with no Closing.

Pickup's `callBack` and `relayMode` carry over. The disclosures hand over the same way: a stop gives `stopAsked`, "not interested" gives `notInterested`, a person asked for gives `humanAsked`, and an opening that could not finish gives `justHangUp` (`checks/CallLinks.cs`).

## Files

| File | What it is |
|---|---|
| `ClosingSm.puml` | the diagram, with its settings and variables |
| `ClosingSm.sim.html` | the simulator |
| `ClosingSm.png` | a picture of the diagram |
| `ClosingSm.cs` | the generated machine |
| `ClosingSm.md` | StateSmith's description of the machine |
