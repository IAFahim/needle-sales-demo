# Round 1 attacks (breaker-1)

All end states below were run through the trace harness (work-breaker-1/Program.cs, lines prefixed `BRK`).

1. **"No, actually cancel it" after the appointment is confirmed leaves a ghost appointment**
   - **Situation:** Agent: "Great, see you Tuesday at 5." Person: "No, wait, actually I don't want it." (or the same "no" after agreeing to a callback time)
   - **Events:** `appointmentBooked`: `CALLEE_YES, SPEECH_DONE, CALLEE_NO, SILENCE_TICK, CALL_ENDED` (also `CALLEE_YES, CALLEE_NO, SPEECH_DONE, ...` while the agent is still speaking). Callback: `callbackAsked`: `CALLEE_YES, SPEECH_DONE, CALLEE_NO, SILENCE_TICK, CALL_ENDED`
   - **Machine does (verified):** `CALLEE_NO` is handled nowhere in `Goodbye` or `Closing`, so it is ignored. Ends `AGENTHUNGUP appt=True cb=False` (ghost appointment) and, for the callback, `AGENTHUNGUP cb=True cbk=True` (calls back someone who said no).
   - **Should do:** Treat a "no" after the confirmation like "not interested": cancel the appointment or callback, say a short goodbye, and set no callback.
   - **Severity:** high

2. **"I'm not interested" during the goodbye is ignored when nothing was confirmed, so they get called back**
   - **Situation:** The read-back was unclear twice (tentative appointment), or the callback time was moved twice, or the earlier stage left `callBack` on. During "Thanks for your time" the person says "Actually, don't bother, I'm not interested."
   - **Events:** `appointmentBooked`: `PERSON_SPEAKS, PERSON_SPEAKS, SPEECH_DONE, NOT_INTERESTED, SILENCE_TICK, CALL_ENDED`. Same with `callbackAsked`: `OTHER_TIME, OTHER_TIME, SPEECH_DONE, NOT_INTERESTED, ...`, and with `callBack` set: `NOT_INTERESTED, SPEECH_DONE, BYE, CALL_ENDED`
   - **Machine does (verified):** The `Goodbye` NOT_INTERESTED handler is guarded on `appointmentConfirmed || callbackConfirmed`, so the event falls through to `Closing : NOT_INTERESTED`, which swallows it. All three end `AGENTHUNGUP cb=True`.
   - **Should do:** Any "not interested" before the line closes turns the callback off, whatever was or wasn't confirmed.
   - **Severity:** high

3. **On hold for a transfer, "never mind", "no", "bye" or "just call me tomorrow" are all ignored**
   - **Situation:** "One moment, I'll connect you." 10 seconds of ringing. The person says "Forget it, I'm not interested" or "Never mind, bye", then hangs up.
   - **Events:** `humanAsked,transferAvailable`: `NOT_INTERESTED, HANGUP` / `CALLEE_NO` / `BYE` / `BYE, TRANSFER_CONNECTED` / `OTHER_TIME`
   - **Machine does (verified):** `Transferring` handles none of these and `Closing` swallows NOT_INTERESTED and OTHER_TIME, so the machine stays `TRANSFERRING cb=True`. Hang-up ends `CALLERHUNGUP cb=True` (called back after "not interested"). After a bye the transfer still completes: `TRANSFERRED xfer=True`, so a rep is put on a line the person meant to leave.
   - **Should do:** Cancel the transfer and close: no callback on "not interested" or "no", a quick goodbye on "bye", and a confirmed callback time on "call me tomorrow".
   - **Severity:** high

4. **The rep picks up just after the 20-second timeout and the machine ignores it**
   - **Situation:** The transfer rings for 22 seconds. At 20 s the agent says "Nobody's free, can a specialist call you back?" At 22 s the rep answers.
   - **Events:** `humanAsked,transferAvailable`: `SILENCE_TICK, TRANSFER_CONNECTED` (then quiet: `SILENCE_TICK` x4)
   - **Machine does (verified):** Nothing cancels the pending transfer, and `ConfirmingCallback` ignores `TRANSFER_CONNECTED`. The state stays `CONFIRMINGCALLBACK xfer=False cb=True human=True`, the agent keeps talking over the rep and the person, and it ends `AGENTHUNGUP cb=True human=True xfer=False`: it hangs up on a live rep and books a specialist callback for a lead who already talked to one.
   - **Should do:** Either cancel the transfer leg before offering the callback, or accept a late `TRANSFER_CONNECTED` from the callback offer: stop talking and record it as transferred.
   - **Severity:** high

5. **Moving a confirmed appointment skips the reschedule limit, so the call can loop back to booking forever**
   - **Situation:** The person already moved the time once (`reschedules=1`), confirms the new time, and during the goodbye says "Hmm, actually Thursday would be better."
   - **Events:** `appointmentBooked,reschedules=1`: `CALLEE_YES, SPEECH_DONE, OTHER_TIME`
   - **Machine does (verified):** `OtherTime --> BackToBooking [appointmentConfirmed]` has no `reschedules < maxReschedules` guard. Ends `BACKTOBOOKING reschedules=2`, and every confirm-then-move goes back to booking again with no cap. The README says the second move becomes a callback.
   - **Should do:** After the allowed number of moves, offer a callback ("I'll have someone call you to find a time") instead of booking again.
   - **Severity:** medium

6. **"Bye" during the read-back or the callback question is ignored, so the agent asks "Are you still there?" twice**
   - **Situation:** Agent: "So that's Tuesday at 5, does that work?" Person: "I gotta run, bye." They stay on the line a few seconds while walking off.
   - **Events:** `appointmentBooked`: `BYE, SILENCE_TICK, SILENCE_TICK, SILENCE_TICK` (also `callbackAsked`: `BYE, SILENCE_TICK`)
   - **Machine does (verified):** `BYE` is handled only inside `Goodbye`. It is ignored in `WaitingForAnswer`, so the machine stays `CONFIRMINGAPPOINTMENT`, says "Are you still there?" twice over about 13 seconds, and ends `HANGINGUP cb=True`.
   - **Should do:** Say a one-line goodbye at once ("No problem, we'll confirm by phone, bye") and hang up, keeping the confirm callback.
   - **Severity:** medium

7. **A late "yes" or "that time doesn't work" after a tentative read-back is ignored**
   - **Situation:** The person mumbled twice, so the agent wraps up: "Great, see you Tuesday at 5." The person then says clearly "Yes, perfect", or "Wait, Tuesday doesn't work."
   - **Events:** `appointmentBooked`: `PERSON_SPEAKS, PERSON_SPEAKS, CALLEE_YES, SPEECH_DONE, BYE, CALL_ENDED`, and `PERSON_SPEAKS, PERSON_SPEAKS, SPEECH_DONE, OTHER_TIME`
   - **Machine does (verified):** In `Goodbye`, CALLEE_YES is unhandled and OTHER_TIME needs a confirmation that never happened. The yes is lost: `AGENTHUNGUP appt=False cb=True`, so a confirmed lead gets a "please confirm" call. The "doesn't work" is ignored: `WAITINGFORBYE`, and the agent hangs up after it has just told them Tuesday at 5.
   - **Should do:** Accept the late yes as the confirmation, and treat the late "doesn't work" as a reschedule.
   - **Severity:** medium

8. **Anything the person says after the goodbye hangs up on them, even "Oh wait, one more thing..."**
   - **Situation:** Agent: "Have a wonderful day." Person: "Oh wait, my wife also wants to..." (not a question, not a bye).
   - **Events:** `appointmentBooked`: `CALLEE_YES, SPEECH_DONE, PERSON_SPEAKS`
   - **Machine does (verified):** `WaitingForBye --> HangingUp : PERSON_SPEAKS` treats any speech as a bye. Ends `HANGINGUP`: the agent hangs up while the person is starting a sentence.
   - **Should do:** Hang up on a real bye or "ok thanks", but on other speech let them finish and answer once, as with a last question.
   - **Severity:** medium

Also seen, not ranked (low): a second "can I talk to a person?" after a failed transfer retries the same failed transfer with no limit (`TRANSFER_FAILED, HUMAN_ASKED` repeated stays `TRANSFERRING`). `CALL_ENDED` while the agent is speaking or on hold is ignored, and `AgentSpeaking` has `waitMs=0`, so only `SPEECH_DONE` gets it out.
