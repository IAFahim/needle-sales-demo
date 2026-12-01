# Pickup

The first seconds of a call: the line has opened, and the agent works out what answered before it says anything about the sale.

Every call starts here. It ends in one of six places. Only one of them, **ReadyForOpening**, goes on to the opening disclosures.

## The 9 pickup states

| State | What it means | What the agent does |
|---|---|---|
| `SilentPickup` | the line opened but nobody speaks yet | waits, says hello up to 3 times, then gives up and calls back later |
| `AlreadyTalking` | the person is talking as they lift the handset | lets them finish, then starts |
| `Voicemail` | an answering machine picked up | at the beep, leaves a message if allowed, otherwise calls back later |
| `ScreeningAssistant` | the phone's own screening assistant answered | says who is calling and why, then waits for the owner to pick up |
| `BotAnswers` | another AI is on the other end | says goodbye and never calls back |
| `RelayOrCaptions` | a relay operator or captioned phone is in between | switches to relay mode (slower, no talking over), then starts |
| `OneWayAudio` | the person keeps saying hello and can't hear the agent | asks "can you hear me" twice, then calls back later |
| `BusinessAnswers` | the number reaches a business, not a home | says goodbye and never calls back |
| `InboundCall` | the person called in | waits for them to speak, then starts |

## Where it ends

| End | Means |
|---|---|
| `ReadyForOpening` | a real person is on the line and can hear the agent. Next: the opening disclosures |
| `LeftMessage` | a voicemail message was left |
| `CallBackLater` | nobody could be reached properly; try again later |
| `DoNotCallBack` | a bot or a business answered; don't call this number again for this campaign |
| `StopCalling` | the person said stop |
| `CallerHungUp` | the line closed |

`STOP` and `HANGUP` work from any pickup state.

## Click through it in the simulator

When the simulator reaches a condition such as `inbound` or `voicemailAllowed`, it may ask you whether it is true. Answer false unless a step says otherwise.

1. Ordinary call: `PERSON_SPEAKS`. It goes straight to `ReadyForOpening`.
2. Voicemail: `MACHINE_GREETING`, then `BEEP`. It goes to `CallBackLater`, because leaving messages is off (`voicemailAllowed` is false).
3. Dead line for them: `HELLO_REPEATED`, then `SILENCE_TICK` twice. It goes to `CallBackLater`.
4. Same, but they hear the agent the second time: `HELLO_REPEATED`, `SILENCE_TICK`, `AGENT_HEARD`. It goes to `ReadyForOpening`.
5. A business: `BUSINESS_GREETING`, then `GOODBYE_DONE`. It goes to `DoNotCallBack`.

## Events

| Event | Sent when |
|---|---|
| `PERSON_SPEAKS` | a person is talking to the agent |
| `SPEECH_AT_PICKUP` | speech started the moment the line opened |
| `CALLER_DONE` | the person stopped talking |
| `MACHINE_GREETING` | a voicemail greeting is playing |
| `BEEP` | the voicemail beep |
| `SCREENER_PROMPT` | a screening assistant asked who is calling |
| `SCREENER_DECLINED` | the screening assistant or owner turned the call away |
| `BOT_DETECTED` | the other side is a bot |
| `BUSINESS_GREETING` | a business answered ("Thanks for calling ...") |
| `RELAY_OPERATOR` | a relay operator or captioning service is on the line |
| `HELLO_REPEATED` | the person keeps saying hello, as if they hear nothing |
| `AGENT_HEARD` | the person answered the agent, so they can hear it |
| `SILENCE_TICK` | a few seconds passed with no answer |
| `GOODBYE_DONE` | the agent finished its short goodbye |
| `STOP` | the person asked to stop or not be called |
| `HANGUP` | the line closed |

## Variables

| Variable | Meaning |
|---|---|
| `inbound` | set before start: the person called in |
| `voicemailAllowed` | set before start: leaving a message is allowed for this lead |
| `silenceTicks`, `maxSilenceTicks` | how many silent waits so far, and how many are allowed (3) |
| `audioTries`, `maxAudioTries` | how many "can you hear me" tries so far, and how many are allowed (2) |
| `screenerAnswered` | the agent told a screening assistant who is calling and why |
| `relayMode` | a relay or captions is in use, so the rest of the call goes slower |
| `personOnLine` | true at `ReadyForOpening` |
| `messageLeft` | true at `LeftMessage` |
| `callBack` | true if this number should be tried again later |
| `stopRequested` | true if the person said stop |

## Files

| File | What it is |
|---|---|
| [`PickupSm.puml`](PickupSm.puml) | the diagram. Edit this one |
| [`PickupSm.sim.html`](PickupSm.sim.html) | the simulator |
| [`PickupSm.cs`](PickupSm.cs) | the generated machine, a C# struct made by `ess r` |
| [`PickupSm.md`](PickupSm.md) | StateSmith's description of every state and transition |
