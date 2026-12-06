1. REAL. A pause inside a voicemail greeting started the message early and the real beep was dropped. Fix: two quiet ticks (about 4 s) before starting with no beep, the count resets when the greeting speaks again, and a late beep restarts the message once.
2. REAL. Someone who picked up saying "Hello? Hello?" during the message or after a screener was talked over or ignored. Fix: HELLO_REPEATED in Voicemail or ScreeningAssistant goes to OneWayAudio ("Can you hear me?").
3. REAL (business half). A sole trader answering their own cell with a business name got goodbye and a permanent ban. Fix: new AskingForLead ("Hi, I'm looking for ...") with new events LEAD_CONFIRMED and NOT_THE_LEAD; only NOT_THE_LEAD says goodbye. Bot half is classifier accuracy.
4. NOT REAL. PERSON_SPEAKS going to the opening is the next stage's turn-taking.
5. REAL. A long greeting ran past the 15 s timeout before the beep. Fix: two extra waits while waiting for the beep.
6. REAL. Talk at pickup that never ends (pocket, TV) kept the call open forever. Fix: after a timeout the agent says "Hello?" and the usual hello rules take over.
7. REAL. "Say your name after the tone" screeners: the agent spoke before the tone and the beep was dropped. Fix: the first beep after a screener makes the agent answer again; a second beep is voicemail.
8. REAL. "Mailbox full" then the line closes: the lead was never retried. Fix: a hang-up from voicemail means call back later.
REAL: 7 of 8
