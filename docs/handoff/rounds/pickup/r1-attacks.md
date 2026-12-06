1. **Talk at pickup hides voicemail, screener, business, relay and "hello? hello?"**
- Situation: voicemail greetings, Google Call Screen and business greetings start speaking the moment the line opens, so SPEECH_AT_PICKUP arrives before the machine is identified. AlreadyTalking handles only CALLER_DONE and consumes PICKUP_TIMEOUT; every other event goes up to Pickup, which drops it.
- Events: SPEECH_AT_PICKUP, MACHINE_GREETING, CALLER_DONE (also with SCREENER_PROMPT, BUSINESS_GREETING, RELAY_OPERATOR or HELLO_REPEATED in the middle).
- Machine does: ReadyForOpening every time, even with voicemailAllowed=false. Verified.
- Should do: keep listening to what the opening speech turns out to be and handle it as from Listening.
- Severity: high

2. **Person picks up during the voicemail (iPhone Live Voicemail, home answering machine)**
- Events: MACHINE_GREETING, BEEP, PERSON_SPEAKS, MESSAGE_DONE gives LeftMessage. MACHINE_GREETING, PERSON_SPEAKS, SILENCE_TICK, PICKUP_TIMEOUT gives CallBackLater.
- Machine does: reads the message over a live person, or sits silent and hangs up. Verified.
- Should do: stop the message, "Oh hi, you're there," go to the opening.
- Severity: high

3. **Screening assistant: the owner takes longer than about 15 seconds**
- Events: SCREENER_PROMPT, SILENCE_TICK, SILENCE_TICK, PICKUP_TIMEOUT, PERSON_SPEAKS ends CallBackLater. A second SCREENER_PROMPT is ignored.
- Machine does: hangs up just before the owner picks up; silent on the screener's second question. Verified.
- Should do: stay for the screener's full hold and answer each screener question briefly.
- Severity: high

4. **Inbound caller talks first, can't hear, or uses relay**
- Events: [inbound] SPEECH_AT_PICKUP, CALLER_DONE, SILENCE_TICK, PICKUP_TIMEOUT ends CallBackLater. [inbound] HELLO_REPEATED, HELLO_REPEATED, PICKUP_TIMEOUT ends CallBackLater with no "Can you hear me?". [inbound] RELAY_OPERATOR, PERSON_SPEAKS ends ReadyForOpening with relayMode=false.
- Machine does: greets over the caller, then hangs up on an inbound lead. Verified.
- Should do: let an inbound caller finish; give inbound the same can't-hear and relay handling.
- Severity: high

5. **Voicemail with no beep, or a beep with no greeting**
- Events: [vm allowed] MACHINE_GREETING, SILENCE_TICK, PICKUP_TIMEOUT ends CallBackLater after dead air. BEEP, SILENCE_TICK x3 ends CallBackLater with helloCount=2 (BEEP ignored in Listening).
- Machine does: blank voicemail, or one that says only "Hello?... Hello?". Verified.
- Should do: start the message about a second after the greeting ends even with no beep; treat a bare beep as voicemail.
- Severity: medium

6. **Voicemail cuts off mid-message**
- Events: [vm allowed] MACHINE_GREETING, BEEP, HANGUP
- Machine does: CallerHungUp with messageLeft=false and callBack=false. Verified.
- Should do: record that a partial message was left and schedule the normal voicemail follow-up.
- Severity: medium

7. **"Can you hear me?" hangs up on the next hello**
- Events: HELLO_REPEATED, HELLO_REPEATED ends CallBackLater at once. HELLO_REPEATED, PERSON_SPEAKS, SILENCE_TICK stays in OneWayAudio (PERSON_SPEAKS not handled).
- Machine does: hangs up on the first overlap, or waits silently after the person showed they can hear. Verified.
- Should do: ask a second time after a pause before hanging up; treat any reply that isn't just "hello" as heard.
- Severity: medium

8. **Silent line hung up at about 6 seconds**
- Events: SILENCE_TICK x3, PERSON_SPEAKS
- Machine does: CallBackLater just as the person says "Hello?". Verified.
- Should do: wait about 8 to 10 seconds in all before giving up.
- Severity: low
