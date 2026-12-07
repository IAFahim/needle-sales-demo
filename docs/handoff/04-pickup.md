# Pickup

The first seconds of a call: the line has opened, and the agent works out what answered before it says anything about the sale. Folder: `scenarios/Pickup/`. The scenario README there has every state, event and variable; this page gives the reasoning and the history.

## What it decides

| End | Means | For the dialer |
|---|---|---|
| `ReadyForOpening` | a real person is on the line and can hear the agent | the opening disclosures come next |
| `LeftMessage` | a voicemail message was left | |
| `CallBackLater` | nobody could be reached properly | `callBack` on |
| `DoNotCallBack` | a bot, a wrong number or a dead number | never for this campaign |
| `StopCalling` | the person, or their call blocker, asked not to be called | `stopRequested` on |
| `CallerHungUp` | the line closed | `callBack` on |

## Shape

- One composite, `Pickup`. `STOP`, `HANGUP`, `PICKUP_TIMEOUT`, `NOT_IN_SERVICE`, `UNREACHABLE` and the four lead answers (`LEAD_CONFIRMED`, `LEAD_FETCHING`, `LEAD_UNAVAILABLE`, `WRONG_NUMBER`) are handled once, on `Pickup`, and work from every state inside.
- `Identifying` holds `Listening` and `APersonIsThere`. Everything that says *what* answered (a voicemail greeting, a beep, a screener, a relay operator, a bot, a business greeting, "hello? hello?") is routed once, on `Identifying`, so it works whether the agent is still listening or already talking to someone.
- `NoPersonYet` holds the voicemail and screener states. `NotOurCall` holds the bot and wrong-business goodbyes. `LeadAway` is the lead being out.
- The ends sit in `CallEnded`.

## Behaviour decided from real calls

- On a quiet line the agent says "Hello?", up to twice, then gives up (`CallBackLater`). Real callees answered in about 0.2 to 2.3 s, so silence means something is wrong.
- An inbound caller is greeted first.
- Someone already talking as the line opens is let finish. If it never stops (a pocket, a TV), the agent says "Hello?" after a while.
- A voicemail: if a message isn't allowed, hang up at once. If it is, wait for the beep or about 4 s of quiet, waiting through a long greeting. A late beep restarts the message once. If a person picks up during the message, stop and go to the opening.
- A screener ("say your name after the tone", Google Call Screen): say who is calling and why, answer again if asked, wait for the owner; it can pass the call to voicemail.
- One-way audio ("hello? hello?"): ask "Can you hear me?" up to twice.
- A relay operator or captioned phone: relay mode, two extra waits.
- A business answers: ask for the lead by name, answer "who's calling?" up to twice, hold up to about a minute while they fetch the lead.
- The timeout never cuts off a talking person, a message or the goodbye.

## Five break rounds

Method in [08-break-rounds-method.md](08-break-rounds-method.md). Full detail in `scenarios/Pickup/rounds.md` and the raw files in [rounds/pickup/](rounds/pickup/).

| Round | Attacks | Real | Checks after | Biggest fix |
|---|---|---|---|---|
| 1 | 8 | 6 | 47 | speech at pickup hid voicemail, screener, business and relay; `AlreadyTalking` moved inside `Listening` so those still route |
| 2 | 8 | 7 | 61 | a pause inside a voicemail greeting started the message early; a sole trader answering with a business name got a permanent ban, so `AskingForLead` was added |
| 3 | 8 | 7 | 101 | |
| 4 | 8 | 5 | 134 | the "what answered" routes moved onto one shared parent, `Identifying` |
| 5 | 5 | 2 | 156 (166 with the README click-throughs) | dead numbers (`NOT_IN_SERVICE`, `UNREACHABLE`) added; `NOT_THE_LEAD` renamed `WRONG_NUMBER` so a family member isn't treated as a wrong number |

27 real holes found, 27 fixed. Round 5 still found two, so the machine isn't proven perfect, but the bigger round 4 change held up from every state the breaker tried.

Rounds 6 to 8 (played by one session as breaker and judge, not separate agents) searched every event order up to 8 deep and found one more real hole: someone who picks up during the voicemail message and says "hello? hello?" got the message again when the machine beeped. Fixed with `messageStarted` and checks `R6.1…`; 171 Pickup checks now (run on `5c99cc4`). Rounds 7 and 8 found none. Details in `scenarios/Pickup/rounds.md`.

## Should Pickup be split into smaller machines? No.

Fahim asked whether one big machine was really best for the long run: easy to maintain, easy to understand, low cyclomatic complexity.

What StateSmith 0.22.2 allows: no `!include`, no reusable submachines; entry and exit points don't give reuse. So a split means separate machines plus hand-written glue.

The split was built on branch `claude/pickup-split`, folder `prototypes/pickup-split`: `AnswerSm`, `VoicemailSm`, `ScreenerSm`, `GatekeeperSm`, `CallFlowSm`, and `PickupCall.cs` glue (88 lines). All 165 checks passed through the glue. (The first run failed 2: `VoicemailSm` ended the moment it started, so the glue had to loop on hand-offs.)

| Measure | One machine | Split |
|---|---|---|
| Arrows | 58 | 90 |
| Event routes | 56 | 117 |
| States | 28 | 62 (27 of them stubs) |
| Generated code complexity (lizard) | 612 | 1102 + 24 for the glue |
| `DispatchEvent` complexity | 338 | 225 |
| Widest simulator picture | 8122 px | 5179 px |

The split wins only on picture width and the largest single function. It is worse on everything a maintainer reads, because every shared route ("hang-up from anywhere", "stop from anywhere") has to be repeated in each small machine.

**Decision: one machine per call stage, split between stages** (Pickup, Disclosures, Opening, ..., Closing), with a small hand-off function between them, like `checks/Stages.cs`. The branch is kept for reference and not merged.
