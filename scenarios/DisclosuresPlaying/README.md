# Disclosures playing

**Unused in the linked call since the role-play fixes (2026-12-10).** The call is now a synthetic simulation, so Pickup hands over to [Opening](../Opening/README.md). This machine and its checks are kept as they were; `checks/CallFlow.cs` and the timed runtime still play it until they move to Opening (see [the open items](../../docs/handoff/09-open-items.md)).

The fixed opening of every call: company, sales purpose, that the caller is an AI, the recording notice, how to opt out, the anti-phishing line, and the automated-decision notice where the law asks for it.

![The Disclosures playing machine](DisclosuresPlayingSm.png)

The picture is stale: it is from before round 2 (the exits for a person asked for and "not interested", and the talk-over timeout) and could not be redrawn offline. The simulator is current.

A part counts only if it plays to the end. If the caller talks over a part, that same part plays again once they stop. If they never stop, the runtime sends `TALK_TIMEOUT` after 30 s of talk (not measured) and the machine plays the part again, as if they had stopped, so an endless talker still runs out the interruption budget. On a relay call (`relayMode`, from Pickup) the machine waits through two more timeouts first, as Pickup gives a relay call two extra waits. After the third interruption the machine gives up in `CouldNotFinish`.

These leave at any point in the opening, as global exits:

| Event | Ends in | Closing then |
|---|---|---|
| `STOP` | `StopRequested` | acknowledges the stop |
| `HANGUP` | `HungUp` | no Closing: the line is closed |
| `HUMAN_ASKED` | `HumanAsked` | transfers, or offers a specialist callback |
| `NOT_INTERESTED` | `NotInterested` | a polite close, no callback |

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
| `HANGUP` | the line closed |

## Variables

| Variable | Meaning |
|---|---|
| `admtRequired` | set before start: the opening has 7 parts instead of 6 |
| `segmentCount` | how many parts this opening has |
| `segmentIndex` | the part playing now; the host plays the fragment for it |
| `bargeInCount` | how many times the caller has talked over a part |
| `maxBargeIns` | how many interruptions are allowed (2) |
| `playing` | true while a part is playing |
| `preambleComplete` | true once every part played through |
| `stopRequested` | true if the caller said stop |
| `humanAsked` | true if the caller asked for a person |
| `notInterested` | true if the caller said "not interested" |
| `relayMode` | set before start, from Pickup: a relay operator or captioned phone is on the call |
| `relayWaits`, `maxRelayWaits` | talk-over timeouts waited through on a relay call, and the most (2) |

## Try it in the simulator

1. Start: the machine is in `PlayingSegment`, part 0.
2. `SEGMENT_DONE` six times: it ends in `Complete`.
3. Start again, then `BARGE_IN`, `CALLER_DONE`: it is back in `PlayingSegment` on the same part.
4. Three `BARGE_IN` and `CALLER_DONE` pairs: it ends in `CouldNotFinish`.
5. `SEGMENT_DONE`, `HUMAN_ASKED`: it ends in `HumanAsked` on part 1.
6. `BARGE_IN`, `TALK_TIMEOUT`: part 0 plays again.
7. With `relayMode` true: `BARGE_IN`, `TALK_TIMEOUT` twice: still listening. A third `TALK_TIMEOUT` plays part 0 again.

Checks: `K2a` to `K2i` and `K4e`, `K4g` in `checks/MachineRound2Checks.cs`. See [rounds.md](rounds.md).
