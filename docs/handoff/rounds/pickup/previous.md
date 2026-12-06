# Previous rounds (already judged; don't repeat unless the fix failed)
## Round 1
1. REAL. Speech at pickup hid voicemail, screener, business, relay and can't-hear. Fix: AlreadyTalking moved into Listening so those events still route; a pause while talking is ignored.
2. REAL. A person who picks up during the voicemail was talked over or hung up on. Fix: Voicemail --> ReadyForOpening on PERSON_SPEAKS, sets pickedUpDuringMessage.
3. REAL. The screener's hold ran past the 15 second timeout, and a second screener question got no answer. Fix: one extra wait (ToldScreener), and the agent answers each SCREENER_PROMPT.
4. REAL. Inbound callers who talk first, can't hear or use relay were mishandled. Fix: InboundCall moved into Listening, so it gets the same routes; silence after the greeting leads to "Hello?".
5. REAL. Voicemail with no beep left dead air; a bare beep got "Hello? Hello?". Fix: silence after the greeting starts the message; BEEP from Listening goes to BareBeep (message if allowed, else call back).
6. NOT REAL. Mailbox cutting off the agent's short message is rare and is follow-up bookkeeping.
7. REAL. One overlapping "hello" after "Can you hear me?" hung up. Fix: asks up to twice; any other speech counts as heard.
8. NOT REAL. Giving up at about 6 seconds versus 8 is tuning (maxHellos).
REAL: 6 of 8

## Round 2
1. REAL. A pause inside a voicemail greeting started the message early and the real beep was dropped. Fix: two quiet ticks (about 4 s) before starting with no beep, the count resets when the greeting speaks again, and a late beep restarts the message once.
2. REAL. Someone who picked up saying "Hello? Hello?" during the message or after a screener was talked over or ignored. Fix: HELLO_REPEATED in Voicemail or ScreeningAssistant goes to OneWayAudio ("Can you hear me?").
3. REAL (business half). A sole trader answering their own cell with a business name got goodbye and a permanent ban. Fix: new AskingForLead ("Hi, I'm looking for ...") with new events LEAD_CONFIRMED and NOT_THE_LEAD; only NOT_THE_LEAD says goodbye. Bot half is classifier accuracy.
4. NOT REAL. PERSON_SPEAKS going to the opening is the next stage's turn-taking.
5. REAL. A long greeting ran past the 15 s timeout before the beep. Fix: two extra waits while waiting for the beep.
6. REAL. Talk at pickup that never ends (pocket, TV) kept the call open forever. Fix: after a timeout the agent says "Hello?" and the usual hello rules take over.
7. REAL. "Say your name after the tone" screeners: the agent spoke before the tone and the beep was dropped. Fix: the first beep after a screener makes the agent answer again; a second beep is voicemail.
8. REAL. "Mailbox full" then the line closes: the lead was never retried. Fix: a hang-up from voicemail means call back later.
REAL: 7 of 8

## Round 3
Shared fix S: a new parent Identifying holds Listening and APersonIsThere, and the seven "what answered" routes (relay, can't hear, voicemail greeting, beep, screener, bot, business) moved from Listening up to it, so every state still working out who answered gets them. Silence, speech and speech-at-pickup stay on Listening.
1. REAL. A sole trader's own voicemail behind a business greeting got "looking for Mike" and dead air. Fix: S; it now leaves the message.
2. REAL. A gatekeeper's "Who's calling?" got silence and a hang-up. Fix: the agent answers and asks for the lead again, up to twice.
3. REAL. "Hold on, let me grab him" was cut off at 15 s. Fix: new event LEAD_FETCHING and state HoldingForLead with up to three extra waits (about 60 s).
4. REAL. "He's out, try after 5" banned the number for good. Fix: new event LEAD_UNAVAILABLE and state LeadAway, which ends in call back later; the lead coming on during a goodbye goes to the opening.
5. REAL. A hang-up during pickup (after one-way audio, a silent wait, or picking up during voicemail) was never retried. Fix: CallerHungUp sets callBack; a bot or wrong-number business that hangs up stays banned.
6. REAL. A sole trader who can't hear got no "Can you hear me?". Fix: S, and once heard the agent asks for the lead again rather than starting the pitch.
7. REAL. A prank "Hello? Hello? Got you" voicemail greeting left no message. Fix: S.
8. NOT REAL. A relay reaching voicemail is rare; S covers it anyway.
REAL: 7 of 8

## Round 4
1. REAL. "This is Mike", "he's out", "wrong number" or "hold on" said after "Can you hear me?", a screener or during voicemail was dropped; a wrong number was even called again. Fix: the four lead routes moved up to Pickup (one arrow each instead of nine scattered copies), so they work wherever they're said.
2. REAL. A hold recording while the lead was being fetched banned the number as a bot, or made the agent re-ask into the recording. Fix: while holding, business greetings, bot sounds and beeps are ignored.
3. REAL (hold part only). A hold-reminder beep started a voicemail into hold music. Fix: same as 2. Beep after a business greeting or after "hello? hello?" stays as it is (round 3 sole-trader voicemail; safe call back).
4. REAL. The receptionist checking in during the hold got the disclosures and pitch. Fix: a voice coming back from hold is asked "Is this Mike?" again; only "this is Mike" starts the opening.
5. REAL. A gatekeeper's third question got 15 s of silence and a hang-up. Fix: after two answers the agent closes politely ("I'll try him another time") and calls back later.
6. NOT REAL. Asking for Mike again after a dropout during a hold is right; "hold on" now returns to the hold.
7. NOT REAL. Two separate dropouts in the first seconds are rare; calling back is what a human would do.
8. NOT REAL. Screener and relay total waits are deliberate caps (tuning).
REAL: 5 of 8

## Round 5
1. NOT REAL. Asking "Is this Mike?" before the company name breaks the rule that an artificial voice names the business at the start; the plan checks identity right after the disclosures, before any pitch.
2. REAL. A "not in service" recording had no route: the number was redialled, or got a voicemail or the pitch. Fix: new event NOT_IN_SERVICE (never call again, numberDead) and UNREACHABLE ("all circuits busy", call back later), from the telephony layer's standard tones or the carrier recording.
3. NOT REAL. A call blocker's "add us to your do-not-call list" is already STOP, which ends in StopCalling from every state; which label the recording gets is classifier accuracy.
4. REAL. "No, this is his wife" fitted NOT_THE_LEAD and banned the household for good. Fix: renamed to WRONG_NUMBER ("nobody by that name here"); a family member or assistant is ordinary speech, so the agent asks for the lead again and calls back if they're out.
5. NOT REAL. A silent transfer after asking for the lead ends in a safe call back; the wait is tuning.
REAL: 2 of 5
