# Trying to break Closing

Each round, a breaker looked for real calls where the machine ends the call wrong: a wrong answer for the dialer, hanging up on someone, talking over them, getting stuck, or ignoring a stop. It ran each attack through the generated C# to get the exact end state. A judge then reran every attack, ruled it real or not, and proposed the smallest fix. Every real hole was fixed and got a check in `checks/Program.cs` (rounds 1 to 5) or `checks/ClosingGapChecks.cs` (the three known gaps and rounds 6 to 8).

| Round | Attacks | Real | Checks after |
|---|---|---|---|
| 1 | 10 | 6 | 259 |
| 2 | 8 | 6 | 277 |
| 3 | 6 | 5 | 291 |
| 4 | 3 | 3 | 306 |
| 5 | 3 | 3 | 328 |
| the three known gaps | 3 | 3 | 346 |
| 6 | 10 | 3 | 362 |
| 7 | 3 | 1 | 365 |
| 8 | 3 | 0 | 365 |
| 9 (with Pickup and Disclosures) | 8 | 1 | 839 `ok` lines in all of `checks` |

"Checks after" counts the Pickup, Disclosures and Closing checks together, as in the earlier rounds. With the call-flow, offline-path and voice checks, `checks` printed 653 `ok` lines before this work and 690 after.

Rounds 6 to 8 were not run by separate agents. This session had no tool to start a subagent, and the `claude` command on the machine was not signed in. The breaker and the judge were played by the same session, one after the other, with the work written down below. The breaker leaned on code, not memory: the exhaustive searches `C.X1` and `C.X2` at depth 10, and a "differential" search that compares answering an offer at once with saying "bye" (or a side question, "hello?", or nothing) first. Treat these rounds as weaker evidence than rounds 1 to 5.

## Round 1 (checks `C.R…`)

| # | Attack | Ruling | Fix |
|---|---|---|---|
| 1 | "No, actually cancel it" after the confirmation leaves a ghost appointment | real | a no in the goodbye cancels what was confirmed |
| 2 | "Not interested" during the goodbye is ignored, so they get called back | real | "not interested" anywhere in `Closing` clears the callback and every booking |
| 3 | On hold, "never mind", "no", "bye" or "call me tomorrow" are ignored | real | `Transferring` handles each; leaving it sets `cancelTransfer` |
| 4 | The rep picks up just after the 20 s timeout | real | a late connect still goes to the rep, unless they said stop |
| 5 | Moving a confirmed appointment skips the reschedule limit | real | the limit applies after confirming too |
| 6 | "Bye" during the read-back is ignored | not real (fixed anyway, cheap) | bye while confirming closes politely |
| 7 | A late "yes" or "that time doesn't work" after an unclear read-back is ignored | real | new `appointmentTentative`; a late yes confirms, another time rebooks |
| 8 | Anything said after the goodbye hangs up on them | not real | one last question is already answered |
| 9 | Repeated "talk to a person" retries a failed transfer | not real | |
| 10 | `CALL_ENDED` while speaking or on hold is ignored | not real (fixed anyway) | `CALL_ENDED` ends the call like a dropped line |

## Round 2 (checks `C.S…`)

| # | Attack | Ruling | Fix |
|---|---|---|---|
| 1 | A stop, "no" or "not interested" leaves the specialist callback on | real | each clears `humanCallback` |
| 2 | Hanging up on hold forgets they asked for a person | real | `humanCallback` is set when the hold starts, cleared only when a rep takes the call |
| 3 | A rejected time and an unconfirmed booking look the same to the dialer | real | `appointmentTentative` is an output: slot stands, call to confirm. Neither flag means release the slot |
| 4 | A late connect after "bye" on hold | not real (guard added) | a late connect is refused after "not interested" |
| 5 | The answer timer runs while the agent is talking, so it can hang up mid-answer | real | `waitMs` is 0 while speaking; `SPEECH_DONE` starts the 4.5 s wait |
| 6 | "Hello?" on hold gets no answer and restarts the 20 s wait | real | `OnHold` and `StillConnecting`; the runtime caps the transfer leg at 20 s |
| 7 | "Call me next week" during a plain goodbye is swallowed | real | it becomes a callback offer |
| 8 | Both a callback and a person asked at hand-off gets an agent callback | not real (hardened) | the callback is marked for a specialist |

## Round 3 (checks `C.T…`)

Rounds 2's fixes opened most of these. The judge built two versions and kept the smaller: one variable, `lastAsked`, so a yes, no or "another time" in the goodbye answers the question asked last.

| # | Attack | Ruling | Fix |
|---|---|---|---|
| 1 | "No thanks" to the specialist callback cancels the visit they just booked | real | a no to a callback or the hold turns off that alone |
| 2 | "No, don't bother" in the goodbye is ignored when nothing was confirmed | real | a no answers what was asked last |
| 3 | A late "yes" to the callback time confirms the visit and drops the callback | real | a yes answers what was asked last |
| 4 | Moving the specialist callback goes back to booking | real | "another time" moves what was asked last |
| 5 | A normal transfer leaves `callbackConfirmed` on | real (low) | the transfer clears it |
| 6 | An earlier "no" makes the machine refuse a rep who answers late | not real (hardened) | asking for a person clears `notInterested` |

## Round 4 (checks `C.V…`)

| # | Attack | Ruling | Fix |
|---|---|---|---|
| 1 | Declining the hold or the specialist offer drops a callback they already agreed to | real (high) | one `OfferDeclined` step: turn off the offer only, keep what was agreed before it |
| 2 | "Not interested" on hold keeps a confirmed visit but releases an unconfirmed one | real | either way the visit stays, unconfirmed, with a confirm call |
| 3 | After declining the hold, "that day doesn't work" keeps the visit on the rejected day | real | "another time" moves the visit unless a callback was asked last |

Known and left: "bye" to the specialist offer, then "nah, don't bother", also drops their own earlier callback.

## Round 5 (checks `C.Z…`, `C.X1`)

The breaker searched every event order 11 deep from all 512 hand-offs (2.7 million paths) against the dialer rules, and found no rule broken. Its three attacks came from round 4's fix.

| # | Attack | Ruling | Fix |
|---|---|---|---|
| 1 | Decline the hold, then "can someone call me later?" moves or releases the visit | real | after turning down a person, "another time" asks when a specialist should call; the visit stays, unconfirmed |
| 2 | A callback they asked for but hadn't answered is dropped when they decline the person | real | `callbackOpen`: that callback question stays open |
| 3 | "Not interested" after three questions keeps the visit and calls back | real | only a specialist offer they asked for goes to `OfferDeclined` |

Round 4's `C.V3a` to `C.V3e` changed expected values: after a declined person, "that day doesn't work" no longer goes straight back to booking. The words may mean the visit or a call later, so the visit stays, unconfirmed, and a specialist calls at the new time.

The search is kept as check `C.X1`: every event order 8 deep from the 36 hand-offs Pickup or the stage before can make, 313,470 sequences, under a second.

Known and left after round 5: an agreed specialist callback becomes an agent callback after they decline a second hold; "not interested" to a person they asked for keeps their own unanswered callback. All three known gaps are fixed below.

## The three known gaps (checks `C.G…`, `C.X2`)

The rule used to rule on each: what the caller agreed to is kept, nothing they did not agree to is created, and a no or "not interested" clears what it answers and only that. Each check replays the exact sequence; all failed on `main` and pass now.

| # | Gap | Ruling | Fix |
|---|---|---|---|
| 1 | An agreed specialist callback becomes an agent callback after they decline a second hold or offer | real: they agreed that a specialist calls; turning down a second hold changes nothing about that | new variable `callbackForSpecialist`, set each time a callback is agreed. `OfferDeclined` keeps `humanCallback` when the agreed callback is a specialist's |
| 2 | "Bye" to the specialist offer, then "nah, don't bother", drops their own earlier callback, agreed or not yet answered | real: the "nah" answers the offer, the same as a "no" at the offer | a no in the goodbye to an open offer of a person, when they have a callback of their own, goes to `OfferDeclined` |
| 3 | "Not interested" to a person they asked for keeps their own unanswered callback | real: they never agreed it, and "not interested" is an opt-out. An agreed callback and a booked visit stay, as round 4 decided | "not interested" at the offer clears `callbackOpen` |

`C.Z1i` changed its expected value on purpose: after the gap 1 fix, the moved callback stays with the specialist they agreed to (`human=True`).

New search `C.X2`: every event order 8 deep from the same 36 hand-offs, with a small record of what was agreed carried along each path. It fails if an agreed specialist callback becomes the agent's, if a no to an offer of a person drops a callback agreed before it, if "not interested" to that offer drops a visit or callback agreed before it, if a no to the only callback still calls back, if a callback agreed with the agent goes to a specialist they turned down, or if the call ends with a callback after "not interested" and nothing agreed or booked. On `main`, each of the three gaps trips it on its own (checked by turning the other rules off).

## Round 6 (checks `C.N…`)

| # | Attack (exact events) | Ruling | Fix |
|---|---|---|---|
| 1 | `humanAsked`: `SPEECH_DONE CALLEE_YES SPEECH_DONE HUMAN_ASKED SPEECH_DONE BYE SPEECH_DONE CALLEE_NO`: an agreed specialist callback, a second offer, "bye", "nah": no callback at all (`cb=False`) | real: the agreed callback was dropped by a no to a different offer | new variable `offerPending`: an offer of a person they asked for is open. The gap 2 route uses it, so an agreed specialist callback is protected too |
| 2 | `appointmentBooked`: `CALLEE_YES SPEECH_DONE HUMAN_ASKED SPEECH_DONE BYE SPEECH_DONE NOT_INTERESTED`: "not interested" after "bye" to the offer released the confirmed visit; at the offer it keeps the visit unconfirmed. The same for an agreed callback and for a "call me later" after a declined person | real: the same words answer the same offer | "not interested" in the goodbye while `offerPending` goes to `OfferDeclined`. `offerPending` is set when `ConfirmingCallback` or `Transferring` starts for a person they asked for |
| 3 | `callbackAsked`: `SPEECH_DONE HUMAN_ASKED SPEECH_DONE CALLEE_YES SPEECH_DONE OTHER_TIME SPEECH_DONE CALLEE_NO`: their callback joined the agreed specialist callback, moved, then "no" to the new time: still called back | real: a no to the only callback | agreeing a callback clears `callbackOpen` |
| 4 | An agreed callback, then "another time" straight to a new specialist offer keeps `callbackConfirmed`; after "bye" it is cleared while the new time is asked | not real: `callBack` and who calls agree; the direct path closes at the ask limit with the time they last agreed | |
| 5 | "Yes" on hold is ignored; "bye" on hold then "yes" agrees the specialist callback | not real: on hold, "yes" means "still here" | |
| 6 | In the 1 s after the hang-up, "not interested" clears a visit even after an offer, while "no" is ignored | not real: the hang-up is already sent; rounds 1 and 2 keep only stop and "not interested" there, the cautious side | |
| 7 | "Not interested" to the person drops their unanswered callback but keeps a booked visit unconfirmed | not real: the gap 3 ruling; a booked visit was agreed | |
| 8 | Hand-off `appointmentBooked,humanAsked,transferAvailable`: the read-back runs and the person is never offered | not real for Closing: first match wins by design, and `HUMAN_ASKED` works during Closing. Open item for the commit stage | |
| 9 | Hand-off `callbackAsked,humanAsked,transferAvailable`: no transfer, a specialist callback is offered | not real: round 2 attack 8 decided this | |
| 10 | Three questions at the read-back, then "no": a different visit result from a no at the read-back | not real: round 5 attack 3 design | |

## Round 7 (checks `C.M…`)

| # | Attack (exact events) | Ruling | Fix |
|---|---|---|---|
| 1 | `callbackAsked,transferAvailable`: `SPEECH_DONE CALLEE_YES SPEECH_DONE HUMAN_ASKED CALLEE_NO SPEECH_DONE OTHER_TIME`: their callback agreed with the agent becomes a specialist callback after they turned the specialist down | real: it creates what they turned down; without the hold the same words keep it the agent's | after a declined person, "another time" keeps the owner of an agreed callback; with none, a specialist calls, as round 5 decided |
| 2 | "Not interested" to the person, then "another time": a specialist callback | not real: round 5 rule; they asked for the call | |
| 3 | "Bye" on hold, "nah", then "another time" moves the visit back to booking; straight away it makes a specialist callback | not real: `C.Z1h` decided this; the visit is kept either way | |

## Round 8

| # | Attack | Ruling |
|---|---|---|
| 1 | `C.X1` and `C.X2` at depth 10 from the 36 hand-offs (881,754 and 1,294,208 sequences): nothing broken | not real |
| 2 | `C.X2` at depth 9 from 42 hand-offs, adding `appointmentBooked,humanAsked`, `appointmentBooked,callbackAsked`, `humanAsked,notInterested`, `callbackAsked,notInterested`, `appointmentBooked,reschedules=1,humanAsked` and `appointmentBooked,notInterested` (1,867,986 sequences): nothing broken once the search treats `humanAsked` at hand-off as a request | not real |
| 3 | The differential search 7 deep: only the cases already ruled not real in rounds 6 and 7 | not real |

Zero real holes, so the rounds stop here.

Known and left: the hand-off with both `appointmentBooked` and `humanAsked` (round 6 attack 8).

## Round 9: after the round 2 fixes (checks `K…` in `checks/MachineRound2Checks.cs`)

Before this round, five changes were made from the open items, each with checks that failed on `main` (`5c99cc4`) and pass now:

| Change | Why | Checks |
|---|---|---|
| `AcknowledgingStop` takes a question, a "bye" or another stop without being cut off. A question after it goes to the new `AnsweringAfterStop`, which names who called, repeats the opt-out and hangs up. `AnsweringLastQuestion` and `FinalGoodbye` cannot play after a stop | `stopAsked`, `QUESTION`, `QUESTION` cut the opt-out line and then played "the specialist will cover that on Tuesday" after a stop | `K1a` to `K1j`, and `C.U7` changed on purpose |
| On a relay call (`relayMode`), each answer wait and the bye wait get two extra quiet ticks | relay calls got the normal 4.5 s and 2 s waits | `K4a` to `K4d`, `K4f` to `K4i` |
| A hand-off with `appointmentBooked` and `humanAsked` offers the person first and keeps the visit unconfirmed | the read-back ran and the person was never offered (round 6 attack 8, left as an open item) | `K5a` to `K5d` |
| `C.X1` searches 50 hand-offs (adding `appointmentBooked,humanAsked` and a relay call for every reason) and fails on any line but the two stop lines after a stop, and on a stop line cut off. `C.X2` searches the same 50 | the search allowed any prompt after a stop | the searches |

`C.U7` used to expect `stopAsked`, `BYE`, `CALL_ENDED` to end `AGENTHUNGUP`, which meant the "bye" hung up in the middle of the opt-out line. It now plays the line to its end first: `stopAsked`, `BYE`, `SPEECH_DONE`, `SILENCE_TICK`, `CALL_ENDED` ends `AGENTHUNGUP`.

Then one session played breaker and judge again, one after the other, as in rounds 6 to 8 (no subagent tool). The breaker ran `C.X1` and `C.X2` at depth 9 and 10, the runtime search `RT.X1` at 400,000 seeds of 80 steps and 100,000 of 200, and replayed the attacks below with `--rt-replay`. Nothing in the searches broke. Attacks A3 and A4 are about Pickup and the disclosures; they are listed here so the round is in one place.

| # | Attack (exact events) | Ruling | Fix |
|---|---|---|---|
| A1 | `--rt-replay - "s:PersonSpeaks r s:HumanAsked"`: a person asked for during the second disclosure part, nobody free: `ConfirmingCallback` offers a specialist callback before the AI designation has played | not real for the machines: the plan makes a request for a person a global exit from any state. What the offer line says is the Mouth's, which is not built. Open item: a line spoken before the opening finished must name the company and say it is an automated assistant | |
| A2 | `--rt-replay "middle=Declined" "s:PersonSpeaks r r r r r r n r s:Question r s:Question r drain"`: after "not interested", a second question plays `FinalGoodbye`, whose README line named the specialist "on Tuesday" | not real in the machine: the state is right (a short goodbye). The README wording was wrong when no visit stands | README line made neutral; it may name the specialist only when a visit stands |
| A3 | `--rt-replay - "s:PersonSpeaks s:RelayOperator r r r r r r n s:Yes"`: a relay operator first heard during the disclosures is dropped, so relay mode never starts | not real now: Pickup is the stage that decides what answered, and relay operators announce at the start. Open item | |
| A4 | `--rt-replay - "s:RelayOperator s:PersonSpeaks s:StartsTalking s:StopsTalking s:StartsTalking s:StopsTalking s:StartsTalking s:StopsTalking drain"`: a relay caller's three interjections run out the interruption budget and the call closes | not real now: the same budget applies to every caller and the plan lists relay turn-taking as needing live tests. Open item | |
| A5 | `--rt-replay - "s:RelayOperator s:NotInterested r a:2000 a:4000 a:2000"` | works: a polite close, the 6 s relay bye wait, then the hang-up | |
| A6 | `appointmentBooked,humanAsked,transferAvailable`, `TRANSFER_CONNECTED`: ends `Transferred` with `appointmentTentative` on and `callBack` off | not real: the same as asking for a person during the read-back since round 2; the rep owns the call. Now written in the README | |
| A7 | `stopAsked`, `QUESTION` (over the acknowledgement), `SPEECH_DONE`: the question ("who is this?") was dropped and the agent waited for the bye | real: the plan makes identity questions a global exit with a fixed answer | new variable `stopQuestion`: a question over the acknowledgement is answered by `AnsweringAfterStop` once it ends. Checks `K6a` to `K6c`; `K1h` changed to match |
| A8 | `--rt-replay - "s:Stop s:Bye a:500 r a:1999 a:1 a:1000"`: a "bye" over the acknowledgement is ignored, so the agent waits 2 s more before hanging up | not real: the line must play to its end, and 2 s of quiet is the normal bye wait | |

Mutations, each made in the `.puml` or the glue and reverted: letting "bye" cut the acknowledgement, and sending a question after a stop to `AnsweringLastQuestion`, are each caught by `C.X1` and `RT.X1`; dropping `relayMode` in either hand-off is caught by `RT.X1`.

The picture `ClosingSm.png` is stale. The simulator is current.

## Round 10 (Dec 11): "hold on" at the question

The odd-call simulator found that "hold on" at the read-back was dropped, so the agent asked "are you still there?" twice and hung up on someone who was coming back. `CallerHolding` was added. `C.X2` then found four real holes in the first versions, each fixed before the next run:

| # | Sequence `C.X2` found | Hole | Fix |
|---|---|---|---|
| H1 | `HUMAN_ASKED CALLEE_YES HUMAN_ASKED HOLD_ASKED NOT_INTERESTED` | "not interested" on hold fell to the Closing-wide handler and stayed on hold with everything cleared | `CallerHolding` answers "not interested" as the question would |
| H2 | `OTHER_TIME HOLD_ASKED CALLEE_NO` | a no on hold asked again, so a no to the only callback still called back | a no on hold answers the question |
| H3 | `OTHER_TIME CALLEE_YES HUMAN_ASKED HOLD_ASKED CALLEE_YES CALLEE_NO` | a yes on hold only asked again, and the check counted it as agreeing to the specialist | a yes on hold answers the question |
| H4 | `HUMAN_ASKED CALLEE_NO OTHER_TIME HOLD_ASKED QUESTION BYE TRANSFER_CONNECTED CALLEE_NO` | a question on hold left through the Closing-wide question rule and turned the callback into a specialist one | a question on hold is answered and the question asked again, as at the question |

`C.X2` now treats `CallerHolding` at a callback question as answering it. 1,319,717 sequences passed before H4 was found; all pass now.
