# Needle sales agent: StateSmith demo

The call flow of the Needle sales agent as StateSmith state machines. Each scenario has its own folder with the diagram, the generated code, a simulator you can click through, and a README. Pickup hands over to Closing in `checks/Stages.cs`; the other stages don't link up yet.

New to the project? Start with [docs/handoff/](docs/handoff/README.md): the research, every break round, the tooling and what is left, written so anyone can pick the work up.

## Scenarios

| Scenario | Diagram | Simulator | Code | What it does |
|---|---|---|---|---|
| [Pickup](scenarios/Pickup/) | [puml](scenarios/Pickup/PickupSm.puml) | [sim.html](scenarios/Pickup/PickupSm.sim.html) | [cs](scenarios/Pickup/PickupSm.cs) | the first seconds: works out whether a person, voicemail, a screener, a relay, a bot, a business or a dead number answered. Tested in [five rounds](scenarios/Pickup/rounds.md) |
| [Disclosures playing](scenarios/DisclosuresPlaying/) | [puml](scenarios/DisclosuresPlaying/DisclosuresPlayingSm.puml) | [sim.html](scenarios/DisclosuresPlaying/DisclosuresPlayingSm.sim.html) | [cs](scenarios/DisclosuresPlaying/DisclosuresPlayingSm.cs) | plays the fixed opening; talking over a part replays it; the third interruption gives up |
| [Closing](scenarios/Closing/) | [puml](scenarios/Closing/ClosingSm.puml) | [sim.html](scenarios/Closing/ClosingSm.sim.html) | [cs](scenarios/Closing/ClosingSm.cs) | every way a call ends: confirming the appointment or callback, the goodbye and their bye, a stop, a transfer, silence, a hang-up or a dropped line, and the answer it leaves the dialer. Waits taken from real calls. Tested in [five rounds](scenarios/Closing/rounds.md) |

## Offline voice pipeline

`scenario/` is a replay CLI for the whole call: pick a starting state, feed events, text or WAVs, and read one trace of what Whistle heard, what Needle proposed and what StateSmith decided. Start with [qa/PLAN-ARCHITECTURE.md](qa/PLAN-ARCHITECTURE.md) and [scenario/README.md](scenario/README.md). `data/` holds the synthetic speech and training sets. Not ready for live calls: speech recognition of dates and compound inquiries still fails often.

## Open a simulator

The simulators are on this repo's GitHub Pages site: Settings, Pages, Visit site. The site lists every scenario; click one, then click its events.

The site is built from the `gh-pages` branch, which holds only the `.sim.html` files and a list page. Anyone with its link can open it. After you change a scenario, copy its new `.sim.html` to the same path on `gh-pages` and push.

Or open one locally: download the `.sim.html` and open it in a browser.

## Make the code again

After you change a diagram, in its folder:

```
ess r
```

`ess` runs StateSmith 0.22.2 and writes the `.cs`, `.md` and `.sim.html` next to the diagram. Then `cd checks && dotnet run` replays every check against the new code.

## Layout

```
scenarios/
  <Scenario>/
    <Scenario>Sm.puml       the diagram, with its settings and variables
    <Scenario>Sm.sim.html   the simulator
    <Scenario>Sm.png        a picture of the diagram
    <Scenario>Sm.cs         the generated machine
    <Scenario>Sm.md         StateSmith's description of the machine
    README.md               what it does, its events and variables
checks/                     traces every scenario's generated code: cd checks && dotnet run
  Stages.cs                 the hand-off from one stage to the next
docs/handoff/               everything about the project for someone picking it up
```

The research behind these is in `needle-sales-learning`.

## Offline voice fuzz and gated replay

See [the offline runbook](qa/OFFLINE.md) to build the Whistle → Needle adapter, run audio and multi-turn cases, export training candidates, and replay labels through the StateSmith host. This is an offline evaluation build. It cannot call, transfer, book, charge, send messages, or make a production sales commitment.

The [scenario CLI](scenario/README.md) adds named starting contexts and an end-to-end JSON trace for fixture events, text, and WAVs. Its offline package and speech-quality gates are reported separately.

For versioned availability, question-bound replies and multi-topic solar inquiry replays, see [Plan architecture and commands](qa/PLAN-ARCHITECTURE.md). The plan layer is diagnostic only and never authorizes calendar or telephony effects.
