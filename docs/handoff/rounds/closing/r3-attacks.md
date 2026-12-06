# Round 3 attacks (breaker-3)

The repo `ClosingSm.puml` is byte-identical to `ClosingSm.r2.puml`, and the generated `ClosingSm.cs` has the round-2 changes. I ran every end state below through the trace harness. My copy is `work-breaker-3/Program.cs`, and its lines start with `BRK3`. Each trace prints the state and `waitMs` after every event, plus `tent`, `ni` and `cancelX`. Attacks 1, 2 and 3 are new holes that the round-2 `appointmentTentative` change opened.

1. **"No thanks" to the specialist callback, or "no, forget it" on hold, cancels the appointment they just booked**
   - **Situation:** At the read-back the person asks "Can I talk to a real person first?". Nobody is free: "Can a specialist call you Tuesday afternoon?" "No, that's OK." (Or on hold: "No, forget it.") They never turned down the visit.
   - **Events:** `appointmentBooked`: `HUMAN_ASKED, SPEECH_DONE, CALLEE_NO, SPEECH_DONE, BYE, CALL_ENDED`. Also `appointmentBooked,transferAvailable`: `HUMAN_ASKED, CALLEE_NO, ...` (on hold) or `HUMAN_ASKED, TRANSFER_FAILED, SPEECH_DONE, CALLEE_NO, ...`. Also `appointmentBooked`: `QUESTION` x3 (the third gets "the specialist can call you about that"), then `CALLEE_NO`.
   - **Machine does (verified, BRK3 1a, 1b, 1c, 1f):** It ends `AGENTHUNGUP cb=False appt=False tent=False ni=True`. Round 2 added `appointmentTentative = false` to the `ConfirmingCallback` and `Transferring` `CALLEE_NO` paths, so declining the call releases the booked slot (by the dialer rule, neither flag means no visit). There is no confirm call either. In the contrast case (1d), the same "no" on hold after a confirmed appointment keeps `appt=True`.
   - **Should do:** Treat a "no" to the specialist call or to waiting as a "no" to that alone: keep the booked slot unconfirmed and still call to confirm it.
   - **Severity:** high

2. **"No, don't bother" in the goodbye is ignored when nothing was confirmed, so they get called back**
   - **Situation:** On hold the person says "Never mind, bye." Agent: "No problem, a specialist will call you back." Person: "Nah, don't bother." Or, after two "other time" answers, the agent says "I'll call you later this week then", and the person says "No thanks."
   - **Events:** `humanAsked,transferAvailable`: `BYE, SPEECH_DONE, CALLEE_NO, BYE, CALL_ENDED` (also with `CALLEE_NO` before `SPEECH_DONE`). Also `callbackAsked`: `SPEECH_DONE, OTHER_TIME, SPEECH_DONE, OTHER_TIME, CALLEE_NO, ...`, and `callbackAsked`: `SPEECH_DONE, BYE, CALLEE_NO, ...`.
   - **Machine does (verified, BRK3 3a to 3e):** It ends `AGENTHUNGUP cb=True human=True` (or `cb=True`). The `Goodbye` `CALLEE_NO` path is guarded on something being confirmed or tentative, and `Closing` has no `CALLEE_NO` catch-all, so the "no" is dropped. "Not interested" in the same spot clears everything (3f). Round 1 #2 was fixed for `NOT_INTERESTED` only.
   - **Should do:** A "no" to "we'll call you back" turns that callback off, exactly as "not interested" does.
   - **Severity:** high

3. **A late "yes" to the callback time is read as a yes to the appointment, so the visit is confirmed and the specialist callback is lost**
   - **Situation:** At the read-back the person asks for a person, and nobody is free. Agent: "Can a specialist call you Thursday?" "Hmm, Friday?" "How about Friday morning?" "Maybe afternoon..." The agent closes: "OK, a specialist will call you Friday afternoon then." Person: "Yes, that works." (Or on hold: "Never mind, bye." "A specialist will call you." "Yeah, OK.")
   - **Events:** `appointmentBooked`: `HUMAN_ASKED, SPEECH_DONE, OTHER_TIME, SPEECH_DONE, OTHER_TIME, SPEECH_DONE, CALLEE_YES, BYE, CALL_ENDED`. Also `appointmentBooked,transferAvailable`: `HUMAN_ASKED, BYE, SPEECH_DONE, CALLEE_YES, ...`, or `HUMAN_ASKED, OTHER_TIME, ... , CALLEE_YES`.
   - **Machine does (verified, BRK3 4a, 4b, 4d; also 4c):** It ends `AGENTHUNGUP appt=True cb=False human=True cbk=False`. `appointmentTentative` is now true from the read-back on, so `Goodbye : CALLEE_YES [appointmentTentative && !callbackConfirmed]` takes any yes in the goodbye. The person never said yes to the visit, and `callBack=False` means the specialist call they agreed to is never made.
   - **Should do:** Take a yes in the goodbye as a yes to whatever was asked last (here, the callback time), and confirm the visit only on a yes to the read-back.
   - **Severity:** high

4. **Moving the specialist callback sends them back to booking, or cancels the booked visit**
   - **Situation:** At the read-back the person asks three questions, or asks for a person and nobody is free. They agree that a specialist will call Tuesday, then say "Actually, can they call Wednesday instead?"
   - **Events:** `appointmentBooked`: `HUMAN_ASKED, SPEECH_DONE, CALLEE_YES, SPEECH_DONE, OTHER_TIME` (or `QUESTION`/`SPEECH_DONE` x3 in place of `HUMAN_ASKED`). Also the same with `reschedules=1`, then `SPEECH_DONE, CALLEE_YES, SPEECH_DONE, BYE, CALL_ENDED`.
   - **Machine does (verified, BRK3 2a to 2d):** With `reschedules=0`, it ends in `BACKTOBOOKING cbk=True human=True`: `OtherTime` sees `appointmentTentative` and hands the call back to booking to move a visit they didn't ask to move. With `reschedules=1`, it ends `AGENTHUNGUP appt=False tent=False cbk=True`: the `else` branch clears `appointmentTentative`, and the booked visit is released because a phone call moved.
   - **Should do:** When the last thing agreed was a callback, treat "another time" as moving that callback and leave the visit as it was.
   - **Severity:** medium

5. **A transfer from a confirmed callback leaves `callbackConfirmed` on beside `transferred`**
   - **Situation:** "Sure, call me Thursday at 10. Actually, is there anyone I can talk to now?" The rep picks up on the first ring.
   - **Events:** `callbackAsked,transferAvailable`: `SPEECH_DONE, CALLEE_YES, HUMAN_ASKED, TRANSFER_CONNECTED`
   - **Machine does (verified, BRK3 6a):** It ends `TRANSFERRED xfer=True cb=False cbk=True`. `Transferring --> Transferred` does not clear `callbackConfirmed`, but the `Closing --> Transferred` late-connect path does (6b ends `cbk=False`). If the dialer schedules on `callbackConfirmed`, the bot calls Thursday at 10 about something a rep already handled.
   - **Should do:** Once a human takes the call, clear every callback flag the same way on both connect paths.
   - **Severity:** medium

6. **A "no" earlier in the call makes the machine refuse the rep it later asked for**
   - **Situation:** Person: "No, I don't want the appointment... actually, can I talk to someone about it?" The transfer rings 20 s. The agent offers a callback, and the rep picks up just then (the round 1 #4 race).
   - **Events:** `appointmentBooked,transferAvailable`: `CALLEE_NO, HUMAN_ASKED, SILENCE_TICK, TRANSFER_CONNECTED, SPEECH_DONE, SILENCE_TICK x4`. Also `transferAvailable`: `NOT_INTERESTED, HUMAN_ASKED, SILENCE_TICK, TRANSFER_CONNECTED`.
   - **Machine does (verified, BRK3 5a, 5b):** It stays `CONFIRMINGCALLBACK` and ignores the connect, because the round-2 guard `[!stopRequested && !notInterested]` reads the stale `notInterested` from before they changed their mind. In 5a the agent then asks "still there?" twice over the rep and ends `AGENTHUNGUP cb=True human=True`. Without the earlier "no", the same race transfers (5c).
   - **Should do:** Clear `notInterested` once they ask for a person, so a rep who answers is accepted as for anyone else.
   - **Severity:** low

Also seen, not ranked (low): moving a *confirmed* callback has no cap. `Goodbye --> OtherTime [callbackConfirmed]` goes to `ConfirmingCallback` with no `callbackAsks` guard, so yes/"actually later" can repeat without end (BRK3 8a: three rounds, still `CONFIRMINGCALLBACK`). Each round needs the person to ask again. I found no new hole in the `OnHold`/`StillConnecting` split, the `SPEECH_DONE` wait, a stop on hold, or a stop handed over from Pickup (9a to 9c hold).
