# Round 1 verdicts (judge-1)

I ran every attack's events through the trace harness. My copy is in `closing-rounds/judge-1/`, and the lines start with `JDG`. Each line prints the state after every event, plus `notInterested`, `reschedules` and `waitMs`. The repo `ClosingSm.puml` is byte-identical to `ClosingSm.r0.puml`. Every end state the breaker reported matched my traces. The fixes below are proposals only. StateSmith is not installed here, so I could not regenerate the machine and trace the fixed version. I checked each fix by hand against the existing `C.*` checks that it touches (B6b, B7, B7b, B8, B9, B19, B20, K4, K5, H1 to H9, U5). All of them still hold.

Two of the fixes share new variables:
- `cancelTransfer` (new output to the runtime): when it becomes true, the runtime drops the transfer leg that is still ringing. Real telephony can do this: a SIP CANCEL on the outbound INVITE, or ending the child call on Twilio or Vonage. No new event is needed.
- `appointmentTentative` (internal): true after the "unclear twice" path that keeps the appointment unconfirmed.

---

1. **"No, actually cancel it" after the confirmation leaves a ghost appointment**
   - **Verdict:** REAL
   - **Why:** I ran the trace (JDG 1a, 1b, 1c). `CALLEE_NO` is unhandled in `Goodbye`, so it ends `AGENTHUNGUP appt=True`, or `cb=True cbk=True` for a callback. Changing your mind right after "see you Tuesday" is common in residential solar. The README defines `CALLEE_NO` as "they don't want it after all", so the machine should act on it.
   - **Fix:** Widen the existing guarded `Goodbye` transition to take `CALLEE_NO`. The guard also covers the tentative case from #2 and #7:
     ```
     Goodbye --> PoliteClose : (NOT_INTERESTED, CALLEE_NO) [appointmentConfirmed || callbackConfirmed || appointmentTentative] / appointmentConfirmed = false; callbackConfirmed = false; appointmentTentative = false; notInterested = true; callBack = false;
     ```
     A bare "no" when nothing is booked still does nothing, so an ordinary close is unchanged.

2. **"Not interested" during the goodbye is ignored when nothing was confirmed**
   - **Verdict:** REAL
   - **Why:** I ran the trace (JDG 2a, 2b, 2c, and 2d with `justHangUp,callBack` in `HangingUp`). Every run ends with `cb=True` because `Closing : NOT_INTERESTED` swallows the event. Calling back someone who just said "not interested" is the main dialer error this machine exists to prevent.
   - **Fix:** Give the `Closing` catch-all an action instead of swallowing the event silently. It runs only when no child handled the event, so the agent's words do not change:
     ```
     Closing : NOT_INTERESTED / notInterested = true; callBack = false; appointmentConfirmed = false; callbackConfirmed = false; appointmentTentative = false;
     ```
     (The `#1` line already catches the tentative appointment and adds the short acknowledgement.)

3. **On hold for a transfer, "never mind", "no", "bye" or "call me tomorrow" are ignored**
   - **Verdict:** REAL
   - **Why:** I ran the trace (JDG 3a to 3f). The machine stays in `TRANSFERRING`. A hang-up after "not interested" ends `CALLERHUNGUP cb=True`, and `BYE, TRANSFER_CONNECTED` ends `TRANSFERRED`. People often give up during a 20 s ring, and a human would drop the transfer and close.
   - **Fix:** In `Transferring`:
     ```
     Transferring : enter / waitMs = 20000; callBack = true; cancelTransfer = false;
     Transferring : exit / cancelTransfer = true;
     Transferring : (QUESTION, HUMAN_ASKED)
     Transferring --> Transferred : TRANSFER_CONNECTED / transferred = true; callBack = false; cancelTransfer = false;
     Transferring --> ConfirmingCallback : (TRANSFER_FAILED, SILENCE_TICK, OTHER_TIME) / humanCallback = true;
     Transferring --> PoliteClose : (NOT_INTERESTED, CALLEE_NO) / notInterested = true; callBack = false;
     Transferring --> PoliteClose : BYE / humanCallback = true;
     ```
     - The exit runs before the transition action, so only a real connect leaves `cancelTransfer` false.
     - Every other exit cancels the ringing leg: hang-up, drop, stop, bye, no, timeout and failure.
     - `HUMAN_ASKED` on hold is now consumed. Without that, it would leave and re-enter `Transferring` and restart the leg.

4. **The rep picks up just after the 20 s timeout**
   - **Verdict:** REAL
   - **Why:** I ran the trace (JDG 4a, 4b). The run ends `AGENTHUNGUP cb=True human=True xfer=False`, so the agent hangs up on a live rep and books a specialist callback. Nothing in the machine stops the leg ringing. Reps answering a few seconds late is ordinary.
   - **Fix:**
     - The main fix is the `cancelTransfer` exit from #3. The `SILENCE_TICK` exit cancels the leg, so in practice no late connect arrives.
     - A cancel can still cross the answer on the wire. For that, add one safety-net transition so the flags stay truthful if a connect still arrives:
       ```
       Closing --> Transferred : TRANSFER_CONNECTED [!stopRequested] / transferred = true; callBack = false; humanCallback = false; callbackConfirmed = false;
       ```

5. **Moving a confirmed appointment skips the reschedule limit**
   - **Verdict:** REAL
   - **Why:** I ran the trace (JDG 5a). It ends `BACKTOBOOKING reschedules=2`, while `ConfirmingAppointment` (JDG 5b) and the README cap it at one move. Dithering over the day is common, and a human would hand it to a callback rather than rebook again.
   - **Fix:** Put the same cap on the `OtherTime` choice, and clear the appointment on the callback branch:
     ```
     OtherTime --> BackToBooking : [(appointmentConfirmed || appointmentTentative) && reschedules < maxReschedules] / appointmentConfirmed = false; appointmentTentative = false; reschedules += 1;
     OtherTime --> ConfirmingCallback : else / appointmentConfirmed = false; appointmentTentative = false; callbackConfirmed = false;
     ```

6. **"Bye" during the read-back or the callback question**
   - **Verdict:** NOT REAL
   - **Why:** The trace agrees: in JDG 6a and 6b, `BYE` is ignored in `WaitingForAnswer`. But the README's own calls show the line closing about 1 s after a bye, well inside the 4.5 s wait. That gives `CALLERHUNGUP cb=True` (JDG 6c), which is the correct dialer outcome. The "Are you still there?" path needs the person to stay silently on the line for more than 4.5 s after saying bye, which is too rare to matter.
   - If it is ever wanted, the change is one line: `WaitingForAnswer --> PoliteClose : BYE`.

7. **A late "yes" or "that time doesn't work" after a tentative read-back**
   - **Verdict:** REAL
   - **Why:** I ran the trace (JDG 7a, 7b, 7c).
     - The late yes is lost: `AGENTHUNGUP appt=False cb=True`.
     - "Tuesday doesn't work" is ignored, and the agent hangs up 2 s later on the time it just read out.
     - A clear answer that overlaps the agent's "Great, see you Tuesday" is a normal barge-in after a mumble, and a human would take it.
   - **Fix:**
     - Mark the tentative path: `ConfirmingAppointment --> ThankingForBooking : PERSON_SPEAKS / appointmentTentative = true;`
     - Accept a late yes: `Goodbye : CALLEE_YES [appointmentTentative] / appointmentTentative = false; appointmentConfirmed = true; callBack = false;`
     - Let a late move reach the capped choice from #5: `Goodbye --> OtherTime : OTHER_TIME [appointmentConfirmed || callbackConfirmed || appointmentTentative]`
     - A stop must clear the flag, or a "yes" during the stop acknowledgement would confirm the appointment. Add `appointmentTentative = false;` to `AcknowledgingStop : enter` and to `HangingUp : STOP`.

8. **Anything said after the goodbye hangs up on them**
   - **Verdict:** NOT REAL
   - **Why:** The trace agrees (JDG 8a). But `PERSON_SPEAKS` in `WaitingForBye` is how the machine catches the usual "ok thanks", "you too" and "alright", which the README names as endings. Telling those apart from "oh wait, one more thing" is a matter of event vocabulary or classification. The machine cannot do it with the events it gets, and real "wait" requests usually arrive as `QUESTION`, which is already answered.
   - If the speech layer can emit a distinct "hold on" event later, route it to `AnsweringLastQuestion`.

9. **(unranked) A repeated "talk to a person" retries a failed transfer with no limit**
   - **Verdict:** NOT REAL
   - **Why:** The trace agrees (JDG 9a, 9b): the machine goes back to `TRANSFERRING` each time. But each retry needs the person to ask again, so the loop is bounded by them. A human caller would also try once more, and the flags stay right (`cb=True human=True`).
   - With the #3 fix, at least the old leg is cancelled before each new try.

10. **(unranked) `CALL_ENDED` while the agent is speaking or on hold is ignored**
   - **Verdict:** NOT REAL
   - **Why:** The trace agrees (JDG 10a, 10b, 10c). But on a live call the person's or the network's end arrives as `HANGUP` or `LINE_DROPPED`, which `Closing` already handles. A bare `CALL_ENDED` outside `HangingUp` does not fit the event definitions. Even then, the ticks or `SPEECH_DONE` carry the call to `AgentHungUp`, and the dialer flags are unchanged.
   - Optional hardening: `Closing --> LineDropped : CALL_ENDED`.

REAL: 6 of 10
