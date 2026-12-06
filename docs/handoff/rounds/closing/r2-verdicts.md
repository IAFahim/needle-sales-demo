# Round 2 verdicts (judge-2)

I ran every attack through the trace harness. My copy is `closing-rounds/judge-2/` and my lines start with `JDG2`; they print the state and `waitMs` after every event. The repo `ClosingSm.puml` is byte-identical to `ClosingSm.r1.puml`, and every end state the breaker reported matched my traces.

This round the fixes are verified, not only proposed:
- I installed StateSmith.Cli 0.22.2 (the same version that generated the repo file) into `judge-2/sstool`. It needs `DOTNET_ROLL_FORWARD=Major` on this machine.
- Regenerating the repo `.puml` unchanged (`judge-2/gen0`) gives identical output on all 305 check and trace lines (`judge-2/run0`).
- The fixed machine is `judge-2/fixed/ClosingSm.puml`. Its generated C# runs in `judge-2/run1`. Results are in `judge-2/fixed.txt`.
- All 239 existing checks pass on the fixed machine. Four of them needed new expected values, and each change is intended:
  - `C.E5` and `C.H6`: the hold state is now `ONHOLD`, a child of `Transferring`.
  - `C.H9`: a question on hold now gets an answer (`STILLCONNECTING`).
  - `C.W1`: the answer wait is 0 on entry and becomes 4500 at `SPEECH_DONE`.
- Nothing under `/home/claude/needle-sales-demo` was edited.

---

1. **A stop, a "no" or "not interested" leaves `humanCallback` on**
   - **Verdict:** REAL
   - **Why:** The trace agrees. JDG2 1a to 1f all end with `human=True`, after a stop and after a no or not-interested. The dialer reads `humanCallback` as its own output, and the machine already clears the matching `callbackConfirmed` on these paths. So a specialist queue gets a lead who said "take me off your list". That reply to a callback offer is common.
   - **Fix:** Add `humanCallback = false;` to the actions that already clear the other callback flags:
     ```
     HangingUp : STOP / ...; appointmentTentative = false; humanCallback = false;
     AcknowledgingStop : enter / ...; appointmentTentative = false; humanCallback = false;
     Closing : NOT_INTERESTED / ...; appointmentTentative = false; humanCallback = false;
     ConfirmingCallback --> PoliteClose : CALLEE_NO / notInterested = true; callBack = false; humanCallback = false; appointmentTentative = false;
     WaitingForAnswer --> PoliteClose : NOT_INTERESTED / notInterested = true; callBack = false; humanCallback = false; appointmentTentative = false;
     Transferring --> PoliteClose : (NOT_INTERESTED, CALLEE_NO) / notInterested = true; callBack = false; humanCallback = false; appointmentTentative = false;
     Goodbye --> PoliteClose : (NOT_INTERESTED, CALLEE_NO) [...] / ...; callBack = false; humanCallback = false;
     ```
     (The `appointmentTentative = false` parts belong to #3.) Verified: 1a to 1h now end `human=False`.

2. **Hanging up or dropping on hold forgets that they asked for a person**
   - **Verdict:** REAL
   - **Why:** The trace agrees. JDG2 2a and 2b end `CALLERHUNGUP` or `LINEDROPPED` with `cb=True human=False`, while a bye on hold (2c) gives `human=True`. People often hang up during a 20 s ring, and a careful caller would send the person they asked for, not the bot.
   - **Fix:** Mark the person-callback as soon as the hold starts, and clear it only when a human actually takes the call:
     ```
     Transferring : enter / callBack = true; humanCallback = true; cancelTransfer = false;
     Transferring --> Transferred : TRANSFER_CONNECTED / transferred = true; callBack = false; humanCallback = false; cancelTransfer = false;
     ```
     - A stop, no or not-interested on hold clears it again through #1.
     - The existing `/ humanCallback = true` actions on the hold exits become redundant but harmless.
     - Verified: 2a, 2b and 2d now end `human=True`, and C.H1 (connect) still ends `human=False`.

3. **A rejected time and an unconfirmed booking leave the same dialer outcome**
   - **Verdict:** REAL
   - **Why:** The trace agrees. "Tuesday doesn't work either" then a hang-up (JDG2 3a, 3d) ends `cb=True appt=False cbk=False`. That is exactly the result of hanging up during the read-back (3b), where the README keeps the slot and calls to confirm.
     - The dialer cannot be right for both. Either it keeps a visit the homeowner rejected (a ghost appointment), or it drops one they never got to confirm.
     - Rejecting the read-back time after one move happens often enough with indecisive homeowners.
   - **Fix:** Expose `appointmentTentative` to the dialer as "the booked slot stands, unconfirmed: keep it and call to confirm". Set it when the read-back starts, and clear it wherever the person confirms or rejects:
     ```
     ConfirmingAppointment : enter / waitMs = 0; callBack = true; confirmAsks += 1; appointmentTentative = true;
     ConfirmingAppointment --> ThankingForBooking : CALLEE_YES / appointmentConfirmed = true; appointmentTentative = false; callBack = false;
     ConfirmingAppointment --> BackToBooking : OTHER_TIME [reschedules < maxReschedules] / reschedules += 1; appointmentTentative = false;
     ConfirmingAppointment --> ConfirmingCallback : OTHER_TIME / appointmentTentative = false;
     ConfirmingAppointment --> PoliteClose : CALLEE_NO / notInterested = true; callBack = false; appointmentTentative = false;
     Goodbye : CALLEE_YES [appointmentTentative && !callbackConfirmed] / appointmentTentative = false; appointmentConfirmed = true; callBack = false;
     ```
     - The rest is in #1's lines (`ConfirmingCallback` no, `WaitingForAnswer` and `Transferring` not-interested). The stop paths and the `OtherTime` choice already clear the flag.
     - The `!callbackConfirmed` guard is needed. Without it, a slot kept through three side questions plus an agreed specialist callback would be confirmed by a "yes" to the goodbye, and `callBack` would switch off (trace X4).
     - Dialer rule: `appointmentConfirmed` means the visit is confirmed. `appointmentTentative` means keep the visit and call to confirm. Neither means no visit, so release any booked slot. The `callBack` and `humanCallback` meanings are unchanged.
     - Verified: 3b, silence x3 (5a), bye during the read-back (X15) and unclear x2 (X5) now end `tent=True`. The rejections 3a, 3c and 3d end `tent=False cb=True`. A confirm ends `tent=False appt=True` (X7).
     - Small side effect: a transfer during the read-back that connects ends `xfer=True tent=True cb=False` (X16), so the rep owns confirming that slot.

4. **A late connect after "bye" or "not interested" on hold**
   - **Verdict:** NOT REAL
   - **Why:** The trace agrees (JDG2 4a to 4c end `TRANSFERRED human=False`). But leaving the hold already sets `cancelTransfer`, so a connect can only arrive if it crosses that cancel on the wire, a window of a fraction of a second after the bye. 4c, a connect after the whole goodbye was spoken, cannot really happen once the runtime honours the cancel. When the race does happen, a human holds the live call and owns the follow-up, and after "not interested" `cb=False` is already right.
   - Optional hardening if wanted: `Closing --> Transferred : TRANSFER_CONNECTED [!stopRequested && !notInterested]`.

5. **The answer timer runs while the agent itself is talking**
   - **Verdict:** REAL
   - **Why:** The trace agrees. JDG2 5a and 5b keep `waitMs=4500` through the answer, `SPEECH_DONE` is ignored in `WaitingForAnswer` (5c), and the third tick ends `HANGINGUP`.
     - The README's own convention is that the agent's speech is not "quiet". So a read-back of about 4 s, a 10 s price answer, or the agent's own "Are you still there?" all let ticks fire over the agent.
     - A human never asks "still there?" mid-sentence or hangs up while answering. Price questions at the read-back are common.
   - **Fix:** This uses the existing `SPEECH_DONE` event and the `waitMs = 0` convention, with no new state or event:
     ```
     ConfirmingAppointment : enter / waitMs = 0; ...        (was 4500)
     ConfirmingCallback : enter / waitMs = 0; ...           (was 4500)
     WaitingForAnswer : SPEECH_DONE / waitMs = 4500;
     WaitingForAnswer : SILENCE_TICK [stillThereAsks < maxStillThere] / stillThereAsks += 1; waitMs = 0;
     WaitingForAnswer : QUESTION [questions < maxQuestions] / questions += 1; waitMs = 0;
     ```
     - Every agent line in `WaitingForAnswer` (the question, "still there?", the answer to a side question) sets `waitMs` to 0, and the end of that line sets it back to 4500.
     - The self-transitions on an unclear answer or another time re-enter, so they go back to 0 by themselves.
     - Runtime contract this relies on (say it in the README): after each dispatched event, the runtime re-reads `waitMs` and restarts the quiet timer from that moment if it changed. Today that only has to work across a state change (`AgentSpeaking` to `WaitingForBye`); here it also has to work on an internal `SPEECH_DONE`.
     - If a stale `SPEECH_DONE` from an interrupted goodbye arrives just after entering, the wait simply starts early. That is today's behaviour, no worse.
     - Verified: trails show w0 until `SPEECH_DONE`, then w4500 (5c, X1 to X3).

6. **On hold, "Hello?" gets no answer and restarts the 20 s timeout**
   - **Verdict:** REAL
   - **Why:** The trace agrees (JDG2 6a stays `TRANSFERRING w20000` with nothing said). Each "hello?" breaks the 20 s of quiet, so the machine's timeout never fires while they keep asking. Only the carrier's own no-answer, or their hang-up, ends the hold.
     - "Hello? Anyone there?" on hold is very common.
     - A person doing a warm transfer answers it, rather than leaving dead air that ends in a hang-up.
   - **Fix:** There are two parts.
     - **The cap.** This is a runtime setting, not a new event. The runtime starts the transfer leg with a 20 s no-answer timeout and reports the existing `TRANSFER_FAILED` when it expires. Real telephony does this: Twilio `<Dial timeout="20">`, or a SIP CANCEL of the INVITE after 20 s. `Transferring --> ConfirmingCallback : TRANSFER_FAILED` already handles it. `waitMs = 20000` stays only as a backstop.
     - **The answer.** A self-transition on `Transferring` would run its exit and cancel the leg, so the answer needs a speaking child state:
       ```
       state Transferring {
           [*] --> OnHold
           state OnHold
           OnHold : enter / waitMs = 20000;
           state StillConnecting
           StillConnecting : enter / waitMs = 0;          ' "Still connecting you, thanks for holding."
           StillConnecting : (PERSON_SPEAKS, QUESTION)
       }
       OnHold --> StillConnecting : (PERSON_SPEAKS, QUESTION)
       StillConnecting --> OnHold : SPEECH_DONE
       Transferring : enter / callBack = true; humanCallback = true; cancelTransfer = false;   ' waitMs moved to OnHold
       Transferring : HUMAN_ASKED                                                         ' QUESTION now handled by the children
       ```
       All of `Transferring`'s own transitions (connect, fail, timeout, bye, no, stop, hang-up) still apply from both children.
     - Verified:
       - A question on hold is answered, then the hold resumes (X11).
       - A connect during the reassurance still transfers (X10).
       - A stop on hold still ends `stop=True human=False cancelX=True` (X13).
       - A repeated "real person" on hold is still consumed (X12).

7. **"Call me back next week" during a plain or not-interested close is swallowed**
   - **Verdict:** REAL
   - **Why:** The trace agrees. JDG2 7a to 7c end `AGENTHUNGUP cb=False` because `Closing : OTHER_TIME` eats the event when nothing is booked. "Not right now, try me in the spring" is one of the most common solar brush-offs, and a careful caller writes down the callback.
   - **Fix:** Add one line, placed after the existing `Goodbye --> OtherTime` line so that booked cases still go there first:
     ```
     Goodbye --> ConfirmingCallback : OTHER_TIME [!stopRequested && callbackAsks < maxCallbackAsks]
     ```
     - `!stopRequested` keeps a stop final (7d and X14 are unchanged).
     - The `callbackAsks` cap stops a loop after the person has already turned down two callback times (X8 is swallowed as before).
     - Verified: a plain close followed by "next week" and a yes ends `cb=True cbk=True` (X9). After "not interested" it ends the same way (X17).

8. **Hand-off with both `callbackAsked` and `humanAsked`**
   - **Verdict:** NOT REAL
   - **Why:** The trace agrees (JDG2 8a ends `human=False`). But the only coded hand-off (`Stages.ClosingAfterPickup`) never sets either flag. Setting both at once is a contract of a stage that doesn't exist yet, and the README documents first-match-wins.
   - If a later stage can set both, the one-line hardening is `WhyClosing --> ConfirmingCallback : [callbackAsked] / humanCallback = humanAsked;`.

Also seen (unranked): shared `stillThereAsks` and `questions` counters (BRK2 9a, JDG2 9a). **NOT REAL.** It needs two unanswered "still there?" prompts, a rejection and then another silence. A person that unresponsive three times is reasonably hung up on, and `cb=True` keeps the callback.

REAL: 6 of 8
