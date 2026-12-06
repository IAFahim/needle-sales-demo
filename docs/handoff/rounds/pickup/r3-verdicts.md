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
