# Round 2 attacks (breaker-2)

The repo `ClosingSm.puml` is byte-identical to `ClosingSm.r1.puml`. I ran every end state below through the trace harness. My copy is `work-breaker-2/Program.cs`, and its lines start with `BRK2`. Each trace prints the state and `waitMs` after every event, plus `tent`, `ni` (notInterested) and `cancelX` (cancelTransfer).

1. **A stop, a "no" or "not interested" leaves `humanCallback` on, so a specialist calls someone who said stop**
   - **Situation:** Agent: "Nobody's free right now. Can a specialist call you back Tuesday afternoon?" Person: "No, just take me off your list." (or "No thanks", or "Actually I'm not interested")
   - **Events:** `humanAsked`: `STOP, SPEECH_DONE, BYE, CALL_ENDED`. Also `humanAsked`: `CALLEE_NO, ...`, and `humanAsked,transferAvailable`: `TRANSFER_FAILED, NOT_INTERESTED, ...`. The same happens after three side questions (`appointmentBooked`: `QUESTION x3, STOP`) and after an agreed specialist callback (`humanAsked`: `CALLEE_YES, SPEECH_DONE, STOP`).
   - **Machine does (verified, BRK2 1a to 1f):** It ends `AGENTHUNGUP stop=True human=True`, or `cb=False ni=True human=True`. `AcknowledgingStop : enter`, `HangingUp : STOP`, `Closing : NOT_INTERESTED`, the `WaitingForAnswer` NOT_INTERESTED and CALLEE_NO paths and the `Goodbye` cancel path all clear `callbackConfirmed`, but none of them clears `humanCallback`. The dialer reads `humanCallback`, so a specialist queue still gets a lead that said stop or no.
   - **Should do:** A stop, a "no" or "not interested" cancels every callback, the specialist's too.
   - **Severity:** high

2. **Hanging up or dropping on hold forgets that they asked for a person, so the bot calls them back**
   - **Situation:** "Can I talk to a real person?" "One moment, I'll connect you." After 15 s of ringing the person gives up and hangs up, or the transfer drops the call (common with bridged transfers).
   - **Events:** `humanAsked,transferAvailable`: `HANGUP` (also `LINE_DROPPED`). The same happens after a confirmed appointment: `appointmentBooked,transferAvailable`: `CALLEE_YES, SPEECH_DONE, HUMAN_ASKED, HANGUP`.
   - **Machine does (verified, BRK2 2a, 2b, 2d):** It ends `CALLERHUNGUP cb=True human=False` (or `LINEDROPPED`). Saying "bye" on hold first gives `human=True` (2c). A silent hang-up loses it, so the AI agent they asked to get away from makes the callback.
   - **Should do:** Once someone asks for a person and the transfer doesn't connect, however the call ends, a specialist calls back.
   - **Severity:** high

3. **"That time doesn't work" and then a hang-up leaves the same dialer outcome as a kept-but-unconfirmed appointment (ghost appointment)**
   - **Situation:** The person already moved once (`reschedules=1`). At the read-back they say "No, Tuesday doesn't work either." The agent offers a callback, and they hang up or mumble twice.
   - **Events:** `appointmentBooked,reschedules=1`: `OTHER_TIME, HANGUP`. Also `OTHER_TIME, PERSON_SPEAKS, PERSON_SPEAKS, SPEECH_DONE, BYE, CALL_ENDED`, and the same after a confirm: `CALLEE_YES, SPEECH_DONE, OTHER_TIME, HANGUP`.
   - **Machine does (verified, BRK2 4a, 4c, 4e):** It ends `cb=True appt=False cbk=False human=False`. That is exactly the result of "hung up during the read-back" (4b), where the README keeps the booked slot and calls to confirm. The dialer reads none of `appointmentTentative`, `notInterested` or `reschedules`. So it cannot tell a slot the person rejected from one they never got to confirm. The consultant keeps a Tuesday 5 pm visit the homeowner said doesn't work.
   - **Should do:** When the person rejects the time, release the booked slot (record it for the dialer, for example `appointmentCancelled`) and call back only to find a new time.
   - **Severity:** high

4. **Round 1 #3 is only half fixed: after "bye" or "not interested" on hold, a late connect still bridges the rep and wipes the callback**
   - **Situation:** On hold the person says "Never mind, bye" or "Forget it, I'm not interested." The cancel crosses the rep's answer on the wire, and the rep picks up as the agent says goodbye. The person is already hanging up.
   - **Events:** `humanAsked,transferAvailable`: `BYE, TRANSFER_CONNECTED, HANGUP`. Also `NOT_INTERESTED, TRANSFER_CONNECTED`, and `BYE, SPEECH_DONE, TRANSFER_CONNECTED` (from `WaitingForBye`).
   - **Machine does (verified, BRK2 5a to 5c):** The `Closing --> Transferred` safety net fires from `PoliteClose` or `WaitingForBye`. It sets `cancelTransfer=false`, so the runtime bridges the rep to someone who said bye. It ends `TRANSFERRED xfer=True human=False cb=False`, and the terminal state ignores the `HANGUP` that follows. The specialist callback that the bye path set is erased. The rep gets dead air, and the lead is never called.
   - **Should do:** After the person has said bye or no on hold, refuse a crossing connect (keep `cancelTransfer`) and keep the specialist callback. Accept a late connect only where the agent offered a callback because nobody answered.
   - **Severity:** medium

5. **In `WaitingForAnswer`, the silence timer runs while the agent itself is talking, so it can hang up in the middle of answering their question**
   - **Situation:** At the read-back the person asks "How much is this going to cost me?" The agent's answer takes about 10 s. Or the agent reads back a long "Tuesday, December 8th at 5 pm at 12 Maple Street, does that work?", or reads the failed-transfer callback offer.
   - **Events:** `appointmentBooked`: `QUESTION, SILENCE_TICK, SILENCE_TICK, SILENCE_TICK`. Also `humanAsked,transferAvailable`: `TRANSFER_FAILED, SILENCE_TICK x3`.
   - **Machine does (verified, BRK2 3a to 3c):** `waitMs` stays 4500 through the answer, and `SPEECH_DONE` is ignored in `WaitingForAnswer`. `AgentSpeaking` sets `waitMs=0` precisely because the agent's own speech counts as quiet, so ticks arrive during the answer. The agent says "Are you still there?" over itself twice, and the third tick ends in `HANGINGUP cb=True` while it is still answering. Only the person's 4.5 s should count, from when the agent stops.
   - **Should do:** Start the answer wait only after the agent finishes its question or its answer.
   - **Severity:** medium

6. **On hold, "Hello? Anyone there?" gets no answer and restarts the 20 s timeout every time**
   - **Situation:** On hold, the person hears ringback and says "Hello?... Hello? How long is this going to take?" every 10 to 15 s, which is very common.
   - **Events:** `humanAsked,transferAvailable`: `PERSON_SPEAKS, PERSON_SPEAKS, QUESTION, PERSON_SPEAKS`
   - **Machine does (verified, BRK2 6a):** It stays `TRANSFERRING` with `waitMs=20000`. `PERSON_SPEAKS` and `QUESTION` are swallowed, so the agent never says a word. Each utterance breaks the "20 s of quiet", so the SILENCE_TICK timeout never fires while they keep asking. They sit on dead ringing until the carrier gives up (`TRANSFER_FAILED`) or they hang up, which hits #2.
   - **Should do:** Answer "Still connecting you, thanks for holding", and cap the transfer at a fixed 20 s from the start, not 20 s of quiet.
   - **Severity:** medium

7. **"Call me back next week" during a plain or not-interested close is swallowed, so a lead who asked for a callback is dropped**
   - **Situation:** Agent: "No problem, thanks for your time." Person: "Not right now. Try me again in the spring." (or, on a plain close, "I'm busy, call me next week")
   - **Events:** `notInterested`: `OTHER_TIME, SPEECH_DONE, BYE, CALL_ENDED`. Also with no flags: `OTHER_TIME, ...`, or `SPEECH_DONE, OTHER_TIME, BYE` in `WaitingForBye`.
   - **Machine does (verified, BRK2 8a to 8c):** `Goodbye --> OtherTime` requires a confirmed or tentative booking, so `Closing : OTHER_TIME` eats the event. It ends `AGENTHUNGUP cb=False`, and the lead is never called back.
   - **Should do:** Take the later time as a callback request: go to `ConfirmingCallback` ("Sure, I'll call you in March. Does that work?").
   - **Severity:** medium

8. **Hand-off: "Have a real person call me back tomorrow" gets an AI callback**
   - **Situation:** The earlier stage hears a callback request together with a request for a person, and sets both `callbackAsked` and `humanAsked`.
   - **Events:** `callbackAsked,humanAsked,transferAvailable`: `CALLEE_YES, SPEECH_DONE, BYE, CALL_ENDED`
   - **Machine does (verified, BRK2 7a):** `WhyClosing` takes `callbackAsked` first and never sets `humanCallback`. It ends `AGENTHUNGUP cb=True cbk=True human=False`, so the bot makes the callback.
   - **Should do:** When both are set, confirm the callback time and mark it for a specialist (`humanCallback = true`).
   - **Severity:** low

Also seen, not ranked (low): `stillThereAsks` and `questions` are shared across `ConfirmingAppointment` and `ConfirmingCallback` and never reset. After two "Are you still there?" during the read-back, a single 4.5 s pause during the callback offer hangs up with no warning (BRK2 9a: `SILENCE_TICK x2, OTHER_TIME, SILENCE_TICK` → `HANGINGUP`).
