# Disclosures playing

The fixed opening of every call: company, sales purpose, that the caller is an AI, the recording notice, how to opt out, the anti-phishing line, and the automated-decision notice where the law asks for it.

![The Disclosures playing machine](DisclosuresPlayingSm.png)

The picture is stale: it is from before round 2 and round 3 (holds, fetching the homeowner, and the new exits) and could not be redrawn offline. The simulator is current.

A part counts only if it plays to the end. If the caller talks over a part, that same part plays again once they stop. If they never stop, the runtime sends `TALK_TIMEOUT` after 30 s of talk (not measured) and the machine plays the part again, as if they had stopped, so an endless talker still runs out the interruption budget. On a relay call (`relayMode`, from Pickup) the machine waits through two more timeouts first, as Pickup gives a relay call two extra waits. After the fifth interruption the machine gives up in `CouldNotFinish` (it was the third until red-team round 2, where friendly questions and "okay, got it" over the notice ended calls with willing callers; short backchannels like "uh huh" no longer count as interruptions at all).

If the caller says "hold on" (`HOLD_ASKED`), the part stops and the machine waits in `OnHold`. The wait runs on the clock, not on silence: the runtime sends `SILENCE_TICK` every 15 s whether or not there is talk in the background, because talk in the room is not the caller coming back. When they are back (`CALLER_BACK`) the same part plays again from its start. After eight ticks (2 minutes) with nobody back, the machine ends in `CallerAway` and the call ends with a callback.

If whoever answered goes to get the homeowner (`LEAD_FETCHING`), the machine waits in `WaitingForLead` the same way. When the homeowner comes on (`LEAD_CONFIRMED` or `CALLER_BACK`) the whole notice starts again from part 0, because the person who will be pitched has to hear all of it. The AI and recording notice may play to whoever answered first: what must not happen is the pitch, which comes only after `Complete`.

These leave at any point in the opening, as global exits:

| Event | Ends in | Closing then |
|---|---|---|
| `STOP` | `StopRequested` | acknowledges the stop |
| `HANGUP` | `HungUp` | no Closing: the line is closed |
| `HUMAN_ASKED` | `HumanAsked` | transfers, or offers a specialist callback |
| `NOT_INTERESTED` | `NotInterested` | a polite close, no callback |
| `LINE_DROPPED` | `LineDropped` | no Closing: the line is gone. The dialer calls back |
| `OTHER_TIME` | `CallLater` | asks when to call back |
| `WRONG_NUMBER` | `WrongPerson` | a polite close. The dialer never calls this number back for this lead |
| `LEAD_UNAVAILABLE` | `LeadAway` | hangs up. The dialer calls back |
| `DISTRESS` | `Upset` | a gentle polite close, no pitch, no callback |

The hand-offs are in `checks/CallLinks.cs`. `relayMode` is carried on to the next stage.

| File | What it is |
|---|---|
| [`DisclosuresPlayingSm.puml`](DisclosuresPlayingSm.puml) | the diagram. Edit this one |
| [`DisclosuresPlayingSm.sim.html`](DisclosuresPlayingSm.sim.html) | the simulator. Download it, open it in a browser, click the events |
| [`DisclosuresPlayingSm.png`](DisclosuresPlayingSm.png) | the picture above, taken from the simulator's diagram |
| [`DisclosuresPlayingSm.cs`](DisclosuresPlayingSm.cs) | the generated machine, a C# struct made by `ess r` |
| [`DisclosuresPlayingSm.md`](DisclosuresPlayingSm.md) | StateSmith's description of every state and transition |

## Events

| Event | Sent when |
|---|---|
| `SEGMENT_DONE` | the part finished playing with no interruption |
| `BARGE_IN` | the caller started talking over the part |
| `CALLER_DONE` | the caller stopped talking |
| `TALK_TIMEOUT` | the caller has talked over a part for 30 s without stopping |
| `STOP` | the caller asked to stop or not be called |
| `HUMAN_ASKED` | "can I talk to a real person?" |
| `NOT_INTERESTED` | "I'm not interested" |
| `HANGUP` | the caller hung up |
| `LINE_DROPPED` | the line dropped (not the caller's choice) |
| `HOLD_ASKED` | "hold on", "one second", a child or someone else took the phone |
| `CALLER_BACK` | "okay, I'm back", or any speech while on hold or waiting for the homeowner |
| `SILENCE_TICK` | 15 s more on hold or waiting (sent on the clock) |
| `LEAD_FETCHING` | "let me get him" |
| `LEAD_CONFIRMED` | "speaking", the homeowner is on |
| `LEAD_UNAVAILABLE` | "he's not home" |
| `OTHER_TIME` | "call me later", "I'm driving" |
| `WRONG_NUMBER` | "wrong number", "he passed away", a business answered |
| `DISTRESS` | someone upset or grieving |

## Variables

| Variable | Meaning |
|---|---|
| `admtRequired` | set before start: the opening has 7 parts instead of 6 |
| `segmentCount` | how many parts this opening has |
| `segmentIndex` | the part playing now; the host plays the fragment for it |
| `bargeInCount` | how many times the caller has talked over a part |
| `maxBargeIns` | how many interruptions are allowed (4) |
| `playing` | true while a part is playing |
| `preambleComplete` | true once every part played through |
| `stopRequested` | true if the caller said stop |
| `humanAsked` | true if the caller asked for a person |
| `notInterested` | true if the caller said "not interested" |
| `relayMode` | set before start, from Pickup: a relay operator or captioned phone is on the call |
| `relayWaits`, `maxRelayWaits` | talk-over timeouts waited through on a relay call, and the most (2) |
| `waitMs` | 15000 while on hold or waiting for the homeowner, else 0. The runtime ticks on it |
| `holdWaitMs`, `holdTicks`, `maxHoldTicks` | one tick (15 s), ticks so far, and the most (8) |
| `holds`, `leadRestarts` | how many holds, and how many times the notice started again for the homeowner |
| `callBack`, `callbackAsked`, `wrongPerson`, `upset` | how the opening ended, read by the hand-off and the dialer |

## Try it in the simulator

1. Start: the machine is in `PlayingSegment`, part 0.
2. `SEGMENT_DONE` six times: it ends in `Complete`.
3. Start again, then `BARGE_IN`, `CALLER_DONE`: it is back in `PlayingSegment` on the same part.
4. Three `BARGE_IN` and `CALLER_DONE` pairs: it ends in `CouldNotFinish`.
5. `SEGMENT_DONE`, `HUMAN_ASKED`: it ends in `HumanAsked` on part 1.
6. `BARGE_IN`, `TALK_TIMEOUT`: part 0 plays again.
7. With `relayMode` true: `BARGE_IN`, `TALK_TIMEOUT` twice: still listening. A third `TALK_TIMEOUT` plays part 0 again.
8. `SEGMENT_DONE`, `HOLD_ASKED`: `OnHold`. `CALLER_BACK`: part 1 plays again.
9. `HOLD_ASKED`, then `SILENCE_TICK` eight times: `CallerAway`.
10. `SEGMENT_DONE` three times, `LEAD_FETCHING`, `LEAD_CONFIRMED`: back to part 0.

Checks: `K2a` to `K2i` and `K4e`, `K4g` in `checks/MachineRound2Checks.cs`, and `K7a` to `K7t` in `checks/OddCallChecks.cs`. See [rounds.md](rounds.md).
