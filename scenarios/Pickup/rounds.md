# Pickup: eight rounds of trying to break it

Each round, one AI played a breaker and looked for real phone-call situations in the first seconds of a call where this machine does the wrong thing. It ran each one against the generated code. A second AI played the judge: it re-ran every trace, kept only the ones a careful human sales caller would really handle differently, and proposed the smallest fix. The fixes went into [PickupSm.puml](PickupSm.puml), the code was made again with `ess r`, and every check in [checks/](../../checks/) was rerun.

| Round | Attacks | Real | Fixed | Checks passing after |
|---|---|---|---|---|
| 1 | 8 | 6 | 6 | 47 |
| 2 | 8 | 7 | 7 | 61 |
| 3 | 8 | 7 | 7 | 101 |
| 4 | 8 | 5 | 5 | 134 |
| 5 | 5 | 2 | 2 | 156 |
| 6 | 9 | 1 | 1 | 172 |
| 7 | 2 | 0 | 0 | 172 |
| 8 | 1 | 0 | 0 | 172 |
| 9 (round 2 of the project) | 2 | 0 | 0 | 172, plus 10 `K` checks |

28 real holes found, 28 fixed. Rounds 1 to 5: 27. Round 5 still found two (dead "not in service" numbers, and a family member being treated as a wrong number), so the machine isn't proven perfect, but the breaker said the bigger round 4 change held up from every state it tried.

Run the checks yourself: `cd checks && dotnet run` (172 Pickup checks now, with the README click-throughs and round 6; the "checks passing after" column counts Pickup and the one Disclosures check, as before).

Rounds 6 to 8 were played by one session as breaker and then judge, not by two separate agents: no subagent tool was available and the `claude` command on the machine was not signed in. The 15 s pickup timeout and the 2 s silence tick are still assumptions and were not changed; the rounds attacked the logic only.

## Round 1

### What the breaker tried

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

### What the judge kept, and the fix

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

### What the breaker tried

1. **Pause inside a voicemail greeting starts the message before the beep (from fix 5).** Events: [vm allowed] MACHINE_GREETING, SILENCE_TICK, BEEP, MESSAGE_DONE. Machine: LeftMessage, message started over the greeting, BEEP dropped in LeavingMessage. Should: start only after the greeting really ends; restart if a beep comes after starting. High.
2. **Person picks up mid-message saying "Hello? Hello?" is talked over (fix 2 incomplete).** Events: [vm allowed] MACHINE_GREETING, BEEP, HELLO_REPEATED, MESSAGE_DONE -> LeftMessage. Screener: SCREENER_PROMPT, HELLO_REPEATED, HELLO_REPEATED, PICKUP_TIMEOUT, PICKUP_TIMEOUT -> CallBackLater. Should: stop at the first hello, "Oh hi, you're there!", go to opening. High.
3. **Sole trader answers own cell with a business greeting, or a person speaks after a bot detection: number banned for good.** Events: BUSINESS_GREETING, PERSON_SPEAKS, GOODBYE_DONE -> DoNotCallBack (same with BOT_DETECTED). Should: ask for the lead by name; only goodbye if wrong person. High.
4. **Speech at pickup: opening starts before the person finishes (from fix 1).** Events: SPEECH_AT_PICKUP, PERSON_SPEAKS -> ReadyForOpening mid-sentence via Listening's PERSON_SPEAKS. Should: let them finish. Medium-high.
5. **Long voicemail greeting outlasts the 15 s timeout.** Events: [vm allowed] MACHINE_GREETING, PICKUP_TIMEOUT -> CallBackLater just before the beep. Should: wait through the whole greeting once it knows a message is allowed. Medium-high.
6. **Talk at pickup that never stops keeps the call stuck (from fix 1).** Events: SPEECH_AT_PICKUP, PICKUP_TIMEOUT x3, SILENCE_TICK, PICKUP_TIMEOUT -> stays AlreadyTalking forever. Should: after 10-15 s of talk not aimed at the agent, "Hi, is this a bad time?", then call back later. Medium.
7. **"Say your name after the tone" screening; beep after screener ignored.** Events: SCREENER_PROMPT, BEEP -> ToldScreener (spoke before the tone). [vm allowed] SCREENER_PROMPT, BEEP, PICKUP_TIMEOUT x2 -> CallBackLater with dead air. Should: wait for the tone, then name and reason; beep after a screener starts voicemail. Medium.
8. **Mailbox full / not set up then line closes.** Events: [vm allowed] MACHINE_GREETING, SILENCE_TICK, HANGUP -> CallerHungUp, callBack=false. Should: call back later. Medium-low.

### What the judge kept, and the fix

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

### What the breaker tried

(Breaker's note: most new problems come from round 2's AskingForLead, which sits inside APersonIsThere, not Listening, so it handles only LEAD_CONFIRMED and NOT_THE_LEAD; everything else but STOP/HANGUP/PICKUP_TIMEOUT is dropped.)
1. **Sole trader's own voicemail behind a business greeting.** Events: [vm allowed] BUSINESS_GREETING, MACHINE_GREETING, BEEP, PICKUP_TIMEOUT -> CallBackLater, no message, "looking for Mike" + dead air recorded. Also BUSINESS_GREETING, BOT_DETECTED (auto-attendant), PICKUP_TIMEOUT -> CallBackLater. Should: switch to voicemail at the recording, leave the message. High.
2. **Gatekeeper asks "Who's calling?".** Events: BUSINESS_GREETING, PERSON_SPEAKS, SILENCE_TICK, PICKUP_TIMEOUT -> CallBackLater, agent silent. Should: answer who and why, ask for the lead again. High.
3. **"Hold on, let me grab him."** Events: BUSINESS_GREETING, PERSON_SPEAKS, PICKUP_TIMEOUT, LEAD_CONFIRMED -> CallBackLater at the first timeout. Should: hold 45-60 s once someone is fetching the lead. High.
4. **"Mike's out, try after 5" / "he just walked in".** Events: BUSINESS_GREETING, NOT_THE_LEAD, GOODBYE_DONE -> DoNotCallBack. BUSINESS_GREETING, NOT_THE_LEAD, PERSON_SPEAKS, LEAD_CONFIRMED, GOODBYE_DONE -> DoNotCallBack. Should: lead out = call back later; ban only a true wrong number; lead coming on during goodbye -> opening. Medium-high.
5. **Hang-up after one-way audio, after picking up during voicemail or screener, or during the silent wait.** Events: HELLO_REPEATED, HANGUP; [vm allowed] MACHINE_GREETING, BEEP, HELLO_REPEATED, HANGUP; SCREENER_PROMPT, HELLO_REPEATED, HANGUP; SILENCE_TICK, HANGUP -> all CallerHungUp, callBack=false. Should: call back later. Medium-high.
6. **Sole trader can't hear: "Mike's Plumbing... hello? hello?".** Events: BUSINESS_GREETING, HELLO_REPEATED, HELLO_REPEATED, HANGUP -> stays AskingForLead, then CallerHungUp. SCREENER_PROMPT also dropped there. Should: "Can you hear me okay?" as elsewhere. Medium.
7. **Prank "Hello?... Hello?... got you, leave a message" greeting, or a real hello just before rollover.** Events: [vm allowed] HELLO_REPEATED, MACHINE_GREETING, BEEP, PICKUP_TIMEOUT -> CallBackLater, OneWayAudio drops the greeting and beep. Should: switch to voicemail. Medium.
8. **Relay plays the user's voicemail.** Events: [vm allowed] RELAY_OPERATOR, MACHINE_GREETING, BEEP, PICKUP_TIMEOUT x3 -> CallBackLater, no message. Should: leave the message through the relay. Low.

### What the judge kept, and the fix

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

### What the breaker tried

1. **"Can you hear me?" swallows the lead's answer.** BUSINESS_GREETING, HELLO_REPEATED, then LEAD_CONFIRMED or LEAD_UNAVAILABLE -> stays OneWayAudio; LEAD_FETCHING, PICKUP_TIMEOUT -> CallBackLater; NOT_THE_LEAD, PICKUP_TIMEOUT -> CallBackLater with callBack=true (wrong number called again). Also SCREENER_PROMPT, LEAD_CONFIRMED, timeouts x2 -> CallBackLater; [vm] MACHINE_GREETING, BEEP, LEAD_CONFIRMED, MESSAGE_DONE -> LeftMessage over Mike. Lead events only work in AskingForLead/HoldingForLead/BusinessAnswers/LeadAway. Should: handle "this is Mike / he's out / wrong number / hold on" wherever said. High.
2. **Automated hold message while fetching.** BUSINESS_GREETING, LEAD_FETCHING, BOT_DETECTED, LEAD_CONFIRMED, GOODBYE_DONE -> DoNotCallBack. BUSINESS_GREETING, LEAD_FETCHING, PICKUP_TIMEOUT, BUSINESS_GREETING, PICKUP_TIMEOUT -> CallBackLater (re-asks into the recording, loses hold waits). Identifying routes fire inside HoldingForLead. Should: while holding, ignore hold recordings and keep waiting. High.
3. **Beep while a person is on the line treated as voicemail.** [vm] BUSINESS_GREETING, LEAD_FETCHING, BEEP -> LeavingMessage (+LEAD_CONFIRMED, MESSAGE_DONE -> LeftMessage). [no vm] BUSINESS_GREETING, BEEP -> CallBackLater; HELLO_REPEATED, BEEP -> CallBackLater. Should: after a person has spoken, a beep with no greeting is line noise. Medium-high.
4. **Receptionist checking in during the hold starts the pitch.** BUSINESS_GREETING, LEAD_FETCHING, PERSON_SPEAKS -> ReadyForOpening. Should: "Sure, I'll hold"; start only on LEAD_CONFIRMED. Medium.
5. **Gatekeeper's third question gets dead air.** BUSINESS_GREETING, PERSON_SPEAKS x3, SILENCE_TICK x2, PICKUP_TIMEOUT -> CallBackLater, mute after two answers. Should: answer, or close politely. Medium.
6. **"Can you hear me?" during a hold forgets the hold.** BUSINESS_GREETING, LEAD_FETCHING, HELLO_REPEATED, AGENT_HEARD, PICKUP_TIMEOUT -> CallBackLater (returns to AskingForLead, waits lost). Should: back to the hold. Medium.
7. **hearAsks never resets between dropouts.** BUSINESS_GREETING, HELLO_REPEATED, AGENT_HEARD, HELLO_REPEATED, HELLO_REPEATED -> CallBackLater. Should: reset once heard. Low-medium.
8. **Screener and relay waits not refreshed on a new question.** SCREENER_PROMPT, PICKUP_TIMEOUT, SCREENER_PROMPT, PICKUP_TIMEOUT -> CallBackLater; RELAY_OPERATOR, PICKUP_TIMEOUT, RELAY_OPERATOR, PICKUP_TIMEOUT, PICKUP_TIMEOUT -> CallBackLater. Should: fresh wait after each new answer. Low.

### What the judge kept, and the fix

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

### What the breaker tried

(Breaker's note: the round 4 change, lead routes on Pickup, held up from every state tried.)
1. **Home pickups never ask for the lead.** A spouse, child or new owner of a reassigned number says "Hello?"; the agent goes straight to the disclosures and pitch. PERSON_SPEAKS -> ReadyForOpening; SPEECH_AT_PICKUP, CALLER_DONE -> ReadyForOpening (askedForLead=False). Should: "Hi, is this Mike?" on every outbound pickup; open only once confirmed. High. (Judge: note the project plan at /home/claude/needle-sales-learning/plan/final-plan.md orders OPENING, then PREAMBLE disclosures, then IDENTITY; weigh whether this belongs to Pickup.)
2. **"Not in service" recordings have no route.** No event then HANGUP -> CallerHungUp callBack=True; as MACHINE_GREETING, SILENCE_TICK x2, HANGUP [vm] -> message into the recording, CallBackLater; as SPEECH_AT_PICKUP, CALLER_DONE -> ReadyForOpening; as BOT_DETECTED, HANGUP -> DoNotCallBack (bans temporary cases too). Should: SIT tones = disconnected = never call; retry only temporary messages. New telephony event (SIT tones are standard). High.
3. **Landline blocker "telemarketers, add us to your do-not-call list" ignored.** As SCREENER_PROMPT, PICKUP_TIMEOUT x2 -> CallBackLater, stopRequested=False; as SPEECH_AT_PICKUP, CALLER_DONE -> ReadyForOpening. Should: hang up and add to internal DNC (StopCalling). Needs a speech event. Medium-high.
4. **NOT_THE_LEAD bans the number when a family member or assistant answers.** BUSINESS_GREETING, NOT_THE_LEAD, GOODBYE_DONE -> DoNotCallBack; SPEECH_AT_PICKUP, LEAD_FETCHING, PERSON_SPEAKS, NOT_THE_LEAD, GOODBYE_DONE -> DoNotCallBack. "No, this is his wife" fits NOT_THE_LEAD's name. Should: someone who knows Mike is not a wrong number; ask when to reach him, call back. Medium.
5. **Silent hold or hold music after asking for the lead gets 15 s, not 60.** BUSINESS_GREETING, PICKUP_TIMEOUT -> CallBackLater, with no "Hello?". Should: one "Hello?" after a few seconds of silence; wait through hold music about as long as a spoken hold. Medium-low.

### What the judge kept, and the fix

1. NOT REAL. Asking "Is this Mike?" before the company name breaks the rule that an artificial voice names the business at the start; the plan checks identity right after the disclosures, before any pitch.
2. REAL. A "not in service" recording had no route: the number was redialled, or got a voicemail or the pitch. Fix: new event NOT_IN_SERVICE (never call again, numberDead) and UNREACHABLE ("all circuits busy", call back later), from the telephony layer's standard tones or the carrier recording.
3. NOT REAL. A call blocker's "add us to your do-not-call list" is already STOP, which ends in StopCalling from every state; which label the recording gets is classifier accuracy.
4. REAL. "No, this is his wife" fitted NOT_THE_LEAD and banned the household for good. Fix: renamed to WRONG_NUMBER ("nobody by that name here"); a family member or assistant is ordinary speech, so the agent asks for the lead again and calls back if they're out.
5. NOT REAL. A silent transfer after asking for the lead ends in a safe call back; the wait is tuning.
REAL: 2 of 5

## Round 6 (checks `R6.…`)

The breaker searched every Pickup event order 7 deep from the four starts (inbound or not, voicemail allowed or not; 162,636 states, 477,158 at depth 8) and checked, at every end: a dead or "do not call" end with `callBack` on, a "call back later" end without it, a stop with `callBack` on, the opening after the agent's goodbye, a message left though someone picked up, a mismatch of `callBack` across the hand-off in `checks/Stages.cs`, and getting stuck with only timers. Then it reasoned about the rest.

| # | Attack (exact events) | Ruling | Fix |
|---|---|---|---|
| 1 | [voicemail allowed] `MACHINE_GREETING BEEP HELLO_REPEATED BEEP MESSAGE_DONE` ends `LeftMessage`: someone picked up during the message and said "hello? hello?", the answering machine beeped as it let go, and the agent started the voicemail again over a live person and never called back. Also `BEEP HELLO_REPEATED BEEP` | real: a careful caller keeps talking to the person | new variable `messageStarted`, set when the message starts. In `OneWayAudio`, a beep after that is ignored. A "hello? hello?" greeting before any beep (R3.7) and a sole trader's voicemail beep (R4.3) still get a message |
| 2 | `BOT_DETECTED LEAD_CONFIRMED` goes to the opening after the bot goodbye | not real: the lead routes work everywhere on purpose (round 4); a person took over | |
| 3 | [voicemail allowed] `MACHINE_GREETING HANGUP` ends `CallBackLater`, and `Stages.ClosingAfterPickup` then starts Closing on a closed line (`hangUpSent`, `AgentHungUp`). The same for a hang-up during the bot or wrong-number goodbye | not real: `checks/CallFlow.cs` handles a hang-up before it asks `Stages`, and `callBack` is right either way | |
| 4 | `numberDead` is not carried into Closing | not real: Pickup's own outputs stay readable; Closing only adds | |
| 5 | A screener that keeps asking is answered every time | not real: the total wait is capped (round 4 attack 8) | |
| 6 | `LeftMessage` hands Closing `callBack` off | not real: campaign policy | |
| 7 | Relay mode is not carried into Closing's waits after a stop | not real: the stop is recorded before any wait; relay timing is an open item | |
| 8 | "Hold on" during the voicemail message loses `pickedUpDuringMessage` | not real: the hold handles a person, and the flag only matters for `LeftMessage` | |
| 9 | The search itself: no stuck state, no `callBack` contradiction, no hand-off mismatch beyond attack 1 and the intended R3.4c and R3.7 cases | not real | |

## Round 7

| # | Attack | Ruling |
|---|---|---|
| 1 | After a pickup during the message, a replayed voicemail greeting starts the voicemail again | not real: a machine does not replay its greeting after someone picks up |
| 2 | The same search 7 deep on the round 6 machine | not real: only the intended cases |

## Round 8

| # | Attack | Ruling |
|---|---|---|
| 1 | The same search 8 deep (477,158 states) | not real: only the intended cases |

Zero real holes in rounds 7 and 8.

## Round 9: the global exits (round 2 of the project, Dec 7)

The runtime used to map "not interested" and "can I talk to a real person?" to `PERSON_SPEAKS` here, so the call went on to the opening and then to the pitch, and the decline or the request was lost. The judge pass ruled from the plan: its global exits ("request_human: warm transfer or booked consult", stop, and the others) fire from any state, and the hand-off notes put them on each stage's outer composite. A "not interested" heard while the agent is still working out what answered still comes from a person, but answering it with the opening would ignore it. So Pickup now ends in `NotInterested` or `HumanAsked`, and Closing takes over (`checks/Stages.cs`). The two exits are ignored during the goodbye to a bot or a wrong business, and a person asked for is ignored during the goodbye when the lead is out. Checks `K3a` to `K3i` failed on `main` and pass now.

One session played breaker and judge, one after the other (no subagent tool).

| # | Attack | Ruling |
|---|---|---|
| 1 | "Not interested" or a person asked for at pickup closes before any identification or AI designation | not real for the machine: a stop at pickup already does the same. The words of the closing line are the Mouth's (open item) |
| 2 | A relay operator first heard after Pickup is never treated as relay | not real now: relay operators announce at the start (open item) |

No real hole. In the default runtime search, 1,434 calls ended Pickup in `NotInterested` and 1,288 in `HumanAsked`.
