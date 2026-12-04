# Trying to break Closing

Each round, a breaker looked for real calls where the machine ends the call wrong: a wrong answer for the dialer, hanging up on someone, talking over them, getting stuck, or ignoring a stop. It ran each attack through the generated C# to get the exact end state. A judge then reran every attack, ruled it real or not, and proposed the smallest fix. Every real hole was fixed and got a check in `checks/Program.cs`.

| Round | Attacks | Real | Checks after |
|---|---|---|---|
| 1 | 10 | 6 | 259 |
| 2 | 8 | 6 | 277 |
| 3 | 6 | 5 | 291 |
| 4 | 3 | 3 | 306 |
| 5 | 3 | 3 | 328 |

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

Known and left: an agreed specialist callback becomes an agent callback after they decline a second hold; "not interested" to a person they asked for keeps their own unanswered callback.
