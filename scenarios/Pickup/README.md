# Pickup

The first seconds of a call. The line has opened, and the agent works out what answered before it says anything about the sale.

![The Pickup machine](PickupSm.png)

## How to read the picture

The big box is **Pickup**. Inside it, four groups:

| Group | What is in it |
|---|---|
| `Listening` | an outbound call just connected and the agent is listening. If nobody speaks, the agent says "Hello?" itself, up to twice |
| `APersonIsThere` | a real person is on the line, but something needs handling first |
| `NoPersonYet` | a machine answered: voicemail or the phone's screening assistant |
| `NotOurCall` | a bot or a business answered. The agent says goodbye |

On the left, `ReadyForOpening` is the good ending: a person who can hear the agent. The next machine is the opening disclosures.

At the bottom, `CallEnded` holds every other ending. `STOP` and `HANGUP` lead there from anywhere in Pickup. So does `PICKUP_TIMEOUT`, when nothing has settled for too long.

## The 9 pickup states

| State | What it means | What the agent does |
|---|---|---|
| `SilentPickup` | the line opened but nobody speaks yet | waits a moment, then says "Hello?" (`AgentSaysHello`), up to twice. Still nothing: hangs up and calls back later |
| `AlreadyTalking` | the person is talking as they lift the handset | lets them finish, then starts |
| `Voicemail` | an answering machine picked up | if leaving messages is allowed for this lead: waits for the beep, leaves the message. If not: hangs up at once and calls back later |
| `ScreeningAssistant` | the phone's own screening assistant answered | says who is calling and why, then waits. The owner picks up, the call goes to voicemail, or it is turned away |
| `BotAnswers` | another AI is on the other end | says goodbye, never calls back |
| `RelayOrCaptions` | a relay operator or captioned phone is in between | switches to relay mode and gives them extra time (two more waits) |
| `OneWayAudio` | the person keeps saying hello and can't hear the agent | asks "Can you hear me?" once. If they still can't, hangs up and calls back later |
| `BusinessAnswers` | the number reaches a business, not a home | says sorry and goodbye, never calls back |
| `InboundCall` | the person called in | the agent greets them first, then waits for them to speak |

## Where it ends

| End | Means |
|---|---|
| `ReadyForOpening` | a real person is on the line and can hear the agent |
| `LeftMessage` | a voicemail message was left |
| `CallBackLater` | nobody could be reached properly. Try again later |
| `DoNotCallBack` | a bot or a business answered. Don't call this number again for this campaign |
| `StopCalling` | the person said stop |
| `CallerHungUp` | the line closed |

## Click through it in the simulator

When the simulator reaches a condition such as `inbound` or `voicemailAllowed`, it may ask you whether it is true. Answer false unless a step says otherwise.

1. A normal call: `PERSON_SPEAKS`. Ends in `ReadyForOpening`.
2. A quiet line: `SILENCE_TICK` three times. The agent says hello twice, then the call ends in `CallBackLater`.
3. Quiet, then they answer the agent's hello: `SILENCE_TICK`, `PERSON_SPEAKS`. Ends in `ReadyForOpening`.
4. Voicemail, messages not allowed: `MACHINE_GREETING`. Ends in `CallBackLater` straight away.
5. Voicemail, messages allowed (answer true for `voicemailAllowed`): `MACHINE_GREETING`, `BEEP`, `MESSAGE_DONE`. Ends in `LeftMessage`.
6. They can't hear the agent: `HELLO_REPEATED`, then `AGENT_HEARD`. Ends in `ReadyForOpening`. With `HELLO_REPEATED` twice, it ends in `CallBackLater`.
7. A business: `BUSINESS_GREETING`, `GOODBYE_DONE`. Ends in `DoNotCallBack`.
8. A screening assistant, then the owner: `SCREENER_PROMPT`, `PERSON_SPEAKS`. Ends in `ReadyForOpening`.

## Events

| Event | Sent when |
|---|---|
| `PERSON_SPEAKS` | a person is talking to the agent |
| `SPEECH_AT_PICKUP` | speech started the moment the line opened |
| `CALLER_DONE` | the person stopped talking |
| `SILENCE_TICK` | a short silence (about two seconds) |
| `PICKUP_TIMEOUT` | nothing has settled for a long while (about fifteen seconds) |
| `MACHINE_GREETING` | a voicemail greeting is playing |
| `BEEP` | the voicemail beep |
| `MESSAGE_DONE` | the agent's voicemail message finished |
| `SCREENER_PROMPT` | a screening assistant asked who is calling |
| `SCREENER_DECLINED` | the screening assistant or owner turned the call away |
| `BOT_DETECTED` | the other side is a bot |
| `BUSINESS_GREETING` | a business answered ("Thanks for calling ...") |
| `RELAY_OPERATOR` | a relay operator or captioning service is on the line |
| `HELLO_REPEATED` | the person keeps saying hello, as if they hear nothing |
| `AGENT_HEARD` | the person answered the agent, so they can hear it |
| `GOODBYE_DONE` | the agent finished its short goodbye |
| `STOP` | the person asked to stop or not be called |
| `HANGUP` | the line closed |

## Variables

| Variable | Meaning |
|---|---|
| `inbound` | set before start: the person called in |
| `voicemailAllowed` | set before start: leaving a message is allowed for this lead |
| `helloCount`, `maxHellos` | how many times the agent has said "Hello?", and the most it will (2) |
| `relayWaits`, `maxRelayWaits` | extra waits used on a relay call, and how many it gets (2) |
| `agentGreeted` | the agent greeted an inbound caller |
| `canYouHearMeAsked` | the agent asked "Can you hear me?" |
| `screenerAnswered` | the agent told a screening assistant who is calling and why |
| `relayMode` | a relay or captions is in use, so the rest of the call goes slower |
| `goodbyeSaid` | the agent said goodbye to a bot or a business |
| `personOnLine` | true at `ReadyForOpening` |
| `messageLeft` | true at `LeftMessage` |
| `callBack` | true if this number should be tried again later |
| `stopRequested` | true if the person said stop |

## Files

| File | What it is |
|---|---|
| [`PickupSm.puml`](PickupSm.puml) | the diagram. Edit this one |
| [`PickupSm.sim.html`](PickupSm.sim.html) | the simulator |
| [`PickupSm.png`](PickupSm.png) | the picture above, taken from the simulator's diagram |
| [`PickupSm.cs`](PickupSm.cs) | the generated machine, a C# struct made by `ess r` |
| [`PickupSm.md`](PickupSm.md) | StateSmith's description of every state and transition |
