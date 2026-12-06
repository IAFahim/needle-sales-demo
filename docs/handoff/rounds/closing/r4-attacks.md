# Round 4 attacks (breaker-4)

**Setup**
- The machine I tested is the repo `ClosingSm.puml`. It is the judge-3 `fixed/` version plus the optional hardening `Closing --> TransferOk : HUMAN_ASKED / notInterested = false;`.
- The harness is `work-breaker-4/`, a copy of the repo checks compiled against the repo `ClosingSm.cs`. All 291 checks pass.
- My traces are the `BRK4` lines at the end of `work-breaker-4/Program.cs`. Each one prints the state, `waitMs` and `lastAsked` after every event. The full output is in `work-breaker-4/out.txt`.
- I ran every end state below.

I found three real holes. Attacks 1 and 3 come from the round-3 `lastAsked` and `callBack = appointmentTentative` change. Attack 2 is my ruling on the round-3 judge's open question.

1. **A callback they already agreed to is dropped when they then decline the hold or the specialist offer, leaving `callBack` and `callbackConfirmed` contradicting each other**
   - **Situation:** "Sure, call me Thursday at 10. Actually, is anyone there now?" They hear "One moment..." and then say "Eh, never mind, Thursday's fine." Or nobody is free, the agent asks "Can a specialist call you?", and they answer "No thanks."
   - **Events:** `callbackAsked,transferAvailable`: `SPEECH_DONE, CALLEE_YES, HUMAN_ASKED, CALLEE_NO, SPEECH_DONE, BYE, CALL_ENDED`. Also `callbackAsked`: `SPEECH_DONE, CALLEE_YES, HUMAN_ASKED, SPEECH_DONE, CALLEE_NO, ...`.
   - **Machine does (verified, BRK4 1a, 1b):** It ends `AGENTHUNGUP cb=False cbk=True`.
     - Both "no" exits set `callBack = appointmentTentative` and never look at `callbackConfirmed`.
     - "Not interested" on hold or at the offer gives the same contradiction (1c, 4a).
     - "Bye" to the offer and then "no" in the goodbye wipes the Thursday callback too (1d). The specialist call and their own callback share one slot.
     - Without the detour, the same call ends `cb=True cbk=True` (1e).
   - **Should do:** A "no" to the extra offer turns off only that offer and keeps the Thursday call they agreed to. "Not interested" clears both flags together.
   - **Severity:** high. The dialer gets a contradictory pair, and if it trusts `callBack`, a lead with an agreed callback time is never called.

2. **"Not interested" on hold or at the specialist offer keeps a confirmed visit but releases an unconfirmed one (the round-3 open judgement: I rule it real)**
   - **Situation:** The visit is booked, and they ask for a person. On hold they say "You know what, I'm not interested."
   - **Events:** `appointmentBooked,transferAvailable`: `CALLEE_YES, SPEECH_DONE, HUMAN_ASKED, NOT_INTERESTED, SPEECH_DONE, BYE, CALL_ENDED`. Run it again without the first `CALLEE_YES, SPEECH_DONE`, which leaves the visit unconfirmed.
   - **Machine does (verified, BRK4 2a to 2f, 4b):**
     - The confirmed visit ends `appt=True cb=False`, a visit with no confirm call (2a). The same holds at the specialist offer (2c).
     - The unconfirmed visit ends `tent=False cb=False`, released (2b).
     - A "no" in the same spot keeps the unconfirmed slot (2d). "Not interested" in the goodbye cancels the confirmed one (2e).
     - Saying it twice cancels the confirmed visit (2f).
     - After the first "not interested", "maybe call me next month" ends `appt=True cbk=True` (4b).
   - **Why it is wrong:** Whichever reading is right, one branch is wrong. If "not interested" here means the wait, the unconfirmed slot should stay. If it means everything, the confirmed visit should go. Today the weaker commitment is dropped and the stronger one is kept.
   - **Should do:** Treat both alike. Keep any booked slot, unconfirmed, and call to confirm it, or ask "Should I keep your Tuesday visit?".
   - **Severity:** medium

3. **After they decline the hold, "that day doesn't work" offers a callback and keeps the visit confirmed on the day they rejected**
   - **Situation:** The visit is confirmed for Thursday. They ask for a person, then say "No, forget it." The agent says "OK, see you Thursday then." They answer "Actually, Thursday doesn't work, can we change it?"
   - **Events:** `appointmentBooked,transferAvailable`: `CALLEE_YES, SPEECH_DONE, HUMAN_ASKED, CALLEE_NO, SPEECH_DONE, OTHER_TIME, SPEECH_DONE, CALLEE_YES, SPEECH_DONE, BYE, CALL_ENDED`. Also, with nobody free, `appointmentBooked`: `CALLEE_YES, SPEECH_DONE, HUMAN_ASKED, SPEECH_DONE, CALLEE_NO, SPEECH_DONE, OTHER_TIME, ...`.
   - **Machine does (verified, BRK4 3a, 3c):** It ends `AGENTHUNGUP appt=True cb=True cbk=True`.
     - The "no" reset `lastAsked` to 0, so the visit branch `[lastAsked == 1 && ...]` no longer matches.
     - The "another time" falls through to `ConfirmingCallback`, and the dialer still holds a confirmed visit on a day they said doesn't work (a ghost appointment).
     - Without the detour, the same words go `BACKTOBOOKING` (3d).
     - With an unconfirmed slot, it ends `tent=True cbk=True`: the rejected slot is kept (3b).
   - **Should do:** Once the callback is declined, the visit is the only thing still open, so "another time" moves the visit.
   - **Severity:** medium

**Checked and found sound**
- `lastAsked` after a stop. `AcknowledgingStop` clears every flag that the goodbye's yes and no guards need, and `OTHER_TIME` and `HUMAN_ASKED` are swallowed.
- `lastAsked` after a failed transfer, after a question overflow from the read-back, and through the `OtherTime` else branch.
- The `notInterested = false` hardening. A late connect after a declined hold is still refused.
- The Pickup hand-off: a stop, then `HangingUp` with a stop or not-interested.
