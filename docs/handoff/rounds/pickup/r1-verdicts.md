1. REAL. Speech at pickup hid voicemail, screener, business, relay and can't-hear. Fix: AlreadyTalking moved into Listening so those events still route; a pause while talking is ignored.
2. REAL. A person who picks up during the voicemail was talked over or hung up on. Fix: Voicemail --> ReadyForOpening on PERSON_SPEAKS, sets pickedUpDuringMessage.
3. REAL. The screener's hold ran past the 15 second timeout, and a second screener question got no answer. Fix: one extra wait (ToldScreener), and the agent answers each SCREENER_PROMPT.
4. REAL. Inbound callers who talk first, can't hear or use relay were mishandled. Fix: InboundCall moved into Listening, so it gets the same routes; silence after the greeting leads to "Hello?".
5. REAL. Voicemail with no beep left dead air; a bare beep got "Hello? Hello?". Fix: silence after the greeting starts the message; BEEP from Listening goes to BareBeep (message if allowed, else call back).
6. NOT REAL. Mailbox cutting off the agent's short message is rare and is follow-up bookkeeping.
7. REAL. One overlapping "hello" after "Can you hear me?" hung up. Fix: asks up to twice; any other speech counts as heard.
8. NOT REAL. Giving up at about 6 seconds versus 8 is tuning (maxHellos).
REAL: 6 of 8
