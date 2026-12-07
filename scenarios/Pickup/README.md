# Pickup

The first seconds of a call. The line has opened, and the agent works out what answered before it says anything about the sale.

This machine went through nine rounds of attempts to break it. 28 real problems were found and fixed: see [rounds.md](rounds.md). The picture is stale: it is from before round 6 and the round 2 exits for "not interested" and a person asked for, and could not be redrawn offline. The simulator is current.

![The Pickup machine](PickupSm.png)

The picture is wide, so open it on its own and zoom in, or use the [simulator](PickupSm.sim.html), which pans and zooms.

## How to read the picture

The big box is **Pickup**. Inside it:

| Group | What is in it |
|---|---|
| `Identifying` | still working out who or what answered. Holds `Listening` and `APersonIsThere`. A voicemail greeting, a beep, a screener, a relay, a bot, a business greeting or "hello? hello?" from anywhere in here goes to the right place |
| `Listening` | the line just opened. The agent listens, says "Hello?" if nobody speaks, greets an inbound caller, or lets someone finish talking |
| `APersonIsThere` | a person is on the line but something needs handling first: relay, they can't hear, or a business answered and the agent is asking for the lead |
| `NoPersonYet` | a machine answered: voicemail or a screening assistant |
| `NotOurCall` | a bot, or a business with nobody by the lead's name. The agent says goodbye |
| `LeadAway` | the lead is out. The agent says it will try another time |

`ReadyForOpening` is the good ending: a person who can hear the agent. The next machine is the opening disclosures. `CallEnded` holds every other ending.

Some events work from anywhere in Pickup: `STOP`, `HANGUP`, `PICKUP_TIMEOUT`, `NOT_IN_SERVICE`, `UNREACHABLE`, the four lead answers (`LEAD_CONFIRMED`, `LEAD_FETCHING`, `LEAD_UNAVAILABLE`, `WRONG_NUMBER`), and two global exits: "not interested" (`NOT_INTERESTED`) and "can I talk to a real person?" (`HUMAN_ASKED`). The two exits are ignored only while the agent says its goodbye to a bot or a wrong business (`NotOurCall`), and a person asked for is ignored during the goodbye when the lead is out (`LeadAway`), because the call is ending anyway.

## The states

| State | What it means | What the agent does |
|---|---|---|
| `SilentPickup` | the line opened, nobody speaks | waits about two seconds |
| `AgentSaysHello` | still quiet | says "Hello?", up to twice, then calls back later |
| `InboundCall` | the person called in | greets them first. If they stay quiet, says "Hello?" |
| `AlreadyTalking` | someone is talking as the line opens | lets them finish. If it never stops (a pocket, a TV), says "Hello?" after a while |
| `RelayOrCaptions` | a relay operator or captioned phone | switches to relay mode and waits longer |
| `OneWayAudio` | they keep saying hello and can't hear the agent | asks "Can you hear me?" up to twice, then calls back later |
| `AskingForLead` | a business greeting answered | asks for the lead by name, answers "who's calling?" up to twice, then closes politely |
| `HoldingForLead` | "hold on, let me get him" | holds quietly for about a minute, ignoring hold recordings and beeps. Whoever comes back is asked "Is this Mike?" |
| `WaitingForBeep` | a voicemail greeting is playing and a message is allowed | waits for the beep, or about four seconds of quiet. Waits through a long greeting |
| `LeavingMessage` | the beep has gone | leaves the message. A late beep restarts it once |
| `ScreeningAssistant` | the phone's screening assistant or a "say your name after the tone" screener | says who is calling and why, answers again if asked, waits for the owner |
| `BotAnswers`, `BusinessAnswers` | another AI, or nobody by the lead's name | says goodbye, never calls back |
| `LeadAway` | the lead is out | says it will try later, calls back later |

If someone picks up during the voicemail, the agent stops the message and starts the opening.

## Where it ends

| End | Means |
|---|---|
| `ReadyForOpening` | a real person is on the line and can hear the agent |
| `LeftMessage` | a voicemail message was left |
| `CallBackLater` | nobody could be reached properly. Try again later |
| `DoNotCallBack` | a bot, a wrong number or a dead number. Don't call again for this campaign |
| `StopCalling` | the person, or their call blocker, asked not to be called |
| `NotInterested` | someone said "not interested". Closing closes politely, no callback |
| `HumanAsked` | someone asked for a real person. Closing transfers, or offers a specialist callback |
| `CallerHungUp` | the line closed. Try again later |

## Click through it in the simulator

When the simulator reaches a condition such as `inbound` or `voicemailAllowed`, it may ask you whether it is true. Answer false unless a step says otherwise.

1. A normal call: `PERSON_SPEAKS`. Ends in `ReadyForOpening`.
2. A quiet line: `SILENCE_TICK` three times. The agent says hello twice, then `CallBackLater`.
3. Voicemail with a message allowed (answer true for `voicemailAllowed`): `MACHINE_GREETING`, `BEEP`, `MESSAGE_DONE`. Ends in `LeftMessage`.
4. Someone picks up during the message: `MACHINE_GREETING`, `BEEP`, `PERSON_SPEAKS`. Ends in `ReadyForOpening`.
5. They can't hear: `HELLO_REPEATED`, `HELLO_REPEATED`, `AGENT_HEARD`. Ends in `ReadyForOpening`.
6. A sole trader's cell: `BUSINESS_GREETING`, `LEAD_CONFIRMED`. Ends in `ReadyForOpening`.
7. The lead is fetched: `BUSINESS_GREETING`, `LEAD_FETCHING`, `PICKUP_TIMEOUT`, `PICKUP_TIMEOUT`, `LEAD_CONFIRMED`. Ends in `ReadyForOpening`.
8. A wrong number: `BUSINESS_GREETING`, `WRONG_NUMBER`, `GOODBYE_DONE`. Ends in `DoNotCallBack`.
9. A screener, then the owner: `SCREENER_PROMPT`, `PICKUP_TIMEOUT`, `PERSON_SPEAKS`. Ends in `ReadyForOpening`.
10. A dead number: `NOT_IN_SERVICE`. Ends in `DoNotCallBack`.
11. "Not interested" as they answer: `NOT_INTERESTED`. Ends in `NotInterested`.
12. A person asked for while the lead is fetched: `BUSINESS_GREETING`, `LEAD_FETCHING`, `HUMAN_ASKED`. Ends in `HumanAsked`.

The 172 earlier Pickup checks, these click-throughs included, are in [checks/](../../checks/), and the round 2 checks `K3a` to `K3i` and `K4i` in `checks/MachineRound2Checks.cs`: `cd checks && dotnet run -c Release`.

## Events

| Event | Sent when |
|---|---|
| `PERSON_SPEAKS` | a person is talking to the agent |
| `SPEECH_AT_PICKUP` | speech started the moment the line opened |
| `CALLER_DONE` | the person stopped talking |
| `SILENCE_TICK` | a short silence (about two seconds) |
| `PICKUP_TIMEOUT` | nothing has settled for a while (about fifteen seconds) |
| `MACHINE_GREETING` | a voicemail greeting is playing |
| `BEEP` | a voicemail or screener tone |
| `MESSAGE_DONE` | the agent's voicemail message finished |
| `SCREENER_PROMPT` | a screening assistant asked who is calling |
| `SCREENER_DECLINED` | the screening assistant or owner turned the call away |
| `BOT_DETECTED` | the other side is a bot |
| `BUSINESS_GREETING` | a business name answered ("Smith Plumbing") |
| `RELAY_OPERATOR` | a relay operator or captioning service is on the line |
| `HELLO_REPEATED` | the person keeps saying hello, as if they hear nothing |
| `AGENT_HEARD` | the person answered the agent, so they can hear it |
| `LEAD_CONFIRMED` | "yes, this is Mike" |
| `LEAD_FETCHING` | "hold on, I'll get him" |
| `LEAD_UNAVAILABLE` | "he's out, try later" |
| `WRONG_NUMBER` | nobody by that name here, or they no longer live or work here |
| `NOT_IN_SERVICE` | the carrier's "not in service" tones or recording. Comes from the telephony layer |
| `UNREACHABLE` | "all circuits are busy" or "the customer is not available" |
| `GOODBYE_DONE` | the agent finished its short goodbye |
| `STOP` | the person, or a recorded call blocker, asked to stop or not be called |
| `NOT_INTERESTED` | "I'm not interested" |
| `HUMAN_ASKED` | "can I talk to a real person?" |
| `HANGUP` | the line closed |

## Variables

| Variable | Meaning |
|---|---|
| `inbound` | set before start: the person called in |
| `voicemailAllowed` | set before start: leaving a message is allowed for this lead |
| `helloCount`, `maxHellos` | "Hello?"s said on a quiet line, and the most (2) |
| `hearAsks`, `maxHearAsks` | "Can you hear me?"s asked, and the most (2) |
| `relayWaits`, `maxRelayWaits` | extra waits on a relay call (2) |
| `screenerWaits`, `maxScreenerWaits` | extra waits for the owner after a screener (1) |
| `screenerAnswers`, `screenerBeeps` | times the agent answered a screener, and screener tones heard |
| `vmQuietTicks`, `beepWaits`, `maxBeepWaits` | quiet after a voicemail greeting, and extra waits for a long greeting (2) |
| `messageRestarts` | times the message restarted because of a late beep |
| `leadAsks`, `maxLeadAsks` | gatekeeper questions answered (2) |
| `leadWaits`, `maxLeadWaits` | extra waits while the lead is fetched (3) |
| `agentGreeted` | the agent greeted an inbound caller |
| `askedForLead` | the agent asked for the lead by name |
| `pickedUpDuringMessage` | someone picked up during the voicemail |
| `relayMode` | relay or captions are in use, so the rest of the call goes slower. Carried to the disclosures and Closing |
| `goodbyeSaid` | the agent said goodbye to a bot or wrong number |
| `leadAway` | the lead was out |
| `personOnLine` | true at `ReadyForOpening` |
| `messageLeft` | true at `LeftMessage` |
| `callBack` | true if this number should be tried again later |
| `stopRequested` | true if they asked not to be called |
| `numberDead` | true if the number is not in service |
| `notInterested` | true at `NotInterested` |
| `humanAsked` | true at `HumanAsked` |

## Files

| File | What it is |
|---|---|
| [`PickupSm.puml`](PickupSm.puml) | the diagram. Edit this one |
| [`PickupSm.sim.html`](PickupSm.sim.html) | the simulator |
| [`PickupSm.png`](PickupSm.png) | the picture above, taken from the simulator's diagram |
| [`PickupSm.cs`](PickupSm.cs) | the generated machine, a C# struct made by `ess r` |
| [`PickupSm.md`](PickupSm.md) | StateSmith's description of every state and transition |
| [`rounds.md`](rounds.md) | the eight rounds of attacks, verdicts and fixes |
