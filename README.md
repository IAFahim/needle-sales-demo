# Needle sales agent: StateSmith demo

The call flow of the Needle sales agent as StateSmith state machines, and an offline pipeline around them. Each scenario has its own folder with the diagram, the generated code, a simulator you can click through, and a README. The offline runtime links Pickup, Disclosures, a stub for the unbuilt middle and Closing into one call ([docs/handoff/11-runtime.md](docs/handoff/11-runtime.md)).

The [Soler web simulator](web/README.md) runs the linked call in a browser and includes a local text and WAV replay runner.

New to the project? Start with [docs/handoff/](docs/handoff/README.md): the research, every break round, the tooling and what is left, written so anyone can pick the work up.

## Run every gate

You need .NET 10, Python 3.10 or newer, and FFmpeg with the `flite` filter.

```sh
git clone https://github.com/IAFahim/needle-cs
git clone https://github.com/IAFahim/needle-sales-demo
cd needle-cs
tools/fetch.sh
awk '$1=="file" && $4!="cactus" && $5!~/whl$/ {print $2"  ref/"$6}' tools/ref.lock | sha256sum -c
cd ../needle-sales-demo
qa/gates.sh ../needle-cs /tmp/gates
```

- `tools/fetch.sh` gets the models from Hugging Face. If Hugging Face is blocked, use the mirror instead: [needle-cs pre-release `models-2026-12-07`](https://github.com/IAFahim/needle-cs/releases/tag/models-2026-12-07). Its release notes give the install commands.
- The `sha256sum -c` line must print four `OK` lines. Never use other weights. On macOS, use `shasum -a 256 -c` in its place.
- `qa/gates.sh` ends with `overall: PASS` or `overall: FAIL`. Without the models it skips the four model gates and says so.
- What each gate runs and the last results: [docs/handoff/07-checks.md](docs/handoff/07-checks.md).

## Scenarios

| Scenario | Diagram | Simulator | Code | What it does |
|---|---|---|---|---|
| [Pickup](scenarios/Pickup/) | [puml](scenarios/Pickup/PickupSm.puml) | [sim.html](scenarios/Pickup/PickupSm.sim.html) | [cs](scenarios/Pickup/PickupSm.cs) | the first seconds: works out whether a person, voicemail, a screener, a relay, a bot, a business or a dead number answered. Tested in [five rounds](scenarios/Pickup/rounds.md) |
| [Disclosures playing](scenarios/DisclosuresPlaying/) | [puml](scenarios/DisclosuresPlaying/DisclosuresPlayingSm.puml) | [sim.html](scenarios/DisclosuresPlaying/DisclosuresPlayingSm.sim.html) | [cs](scenarios/DisclosuresPlaying/DisclosuresPlayingSm.cs) | plays the fixed opening; talking over a part replays it; the third interruption gives up |
| [Closing](scenarios/Closing/) | [puml](scenarios/Closing/ClosingSm.puml) | [sim.html](scenarios/Closing/ClosingSm.sim.html) | [cs](scenarios/Closing/ClosingSm.cs) | every way a call ends: confirming the appointment or callback, the goodbye and their bye, a stop, a transfer, silence, a hang-up or a dropped line, and the answer it leaves the dialer. Waits taken from real calls. Tested in [five rounds](scenarios/Closing/rounds.md) |

## Offline pipeline

Offline only: no calls, no network, no real customer data. The list of external effects is always empty. Not ready for live calls: speech recognition of dates and compound inquiries still fails often.

| Part | Folder | Read |
|---|---|---|
| Replay a call from events, text or WAVs | `scenario/` | [scenario/README.md](scenario/README.md) |
| Whistle and Needle classifier | `voice/` | [voice/README.md](voice/README.md) |
| Runbook, models, gates | `qa/` | [qa/OFFLINE.md](qa/OFFLINE.md) |
| Plan, question binding, inquiries | `scenario/` | [qa/PLAN-ARCHITECTURE.md](qa/PLAN-ARCHITECTURE.md) |
| Swappable seams | `scenario/` | [qa/SEAMS.md](qa/SEAMS.md) |
| Extractor rounds | `scenario/` | [qa/EXTRACTOR-ROUNDS.md](qa/EXTRACTOR-ROUNDS.md) |
| Candidate Mind | `qa/candidate/`, `data/candidate/` | [qa/CANDIDATE-MIND.md](qa/CANDIDATE-MIND.md) |
| Linked call runtime | `checks/` | [docs/handoff/11-runtime.md](docs/handoff/11-runtime.md) |
| Synthetic data | `data/` | [data/historical/README.md](data/historical/README.md) |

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
  CallRuntime.cs            the linked call on a virtual clock
scenario/                   the scenario CLI
voice/                      the Whistle and Needle classifier
qa/                         gates.sh, Python checks, fuzzers, test cases, write-ups
data/                       synthetic data only
docs/handoff/               everything about the project for someone picking it up
```

The research behind these is in `needle-sales-learning`. The engine is `needle-cs`.
