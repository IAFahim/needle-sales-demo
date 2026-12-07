# Repos and history

## The four repos

All four are public, under `IAFahim` on GitHub.

| Repo | What it holds | Branches that matter |
|---|---|---|
| `needle-sales-demo` | the StateSmith machines, one folder per call stage, the checks, this hand-off folder | `main` (the work), `gh-pages` (the simulator site), `claude/pickup-split` (the split experiment, not merged), `claude/closing` (merged into `main`), `claude/handoff` (this folder) |
| `needle-sales-learning` | the research: the 400-round debate, the final plan, the 96 call states | `main` |
| `ess` | Fahim's tool that runs StateSmith and turns its C# output into structs. The first scenario was drafted here before the two repos above existed | `main`; `claude/project-thread-ygka5r` holds an early copy of the disclosures scenario, now out of date |
| `needle-cs` | the engine: C# inference for Needle 3 and Whistle. It knows nothing about sales. `needle-sales-demo` depends on it, never the other way. `tools/ref.lock` pins the model files by SHA-256 | `main`; pre-release `models-2026-12-07` mirrors the Needle 3 and Whistle files, because Hugging Face can be blocked |

### needle-sales-demo layout

```
scenarios/
  DisclosuresPlaying/   the fixed opening: company, AI voice, recording, opt-out
  Pickup/               the first seconds: who or what answered
  Closing/              every way the call ends
    <Name>Sm.puml       the diagram, with its settings and variables (the source of truth)
    <Name>Sm.cs         generated: the machine as a C# partial struct
    <Name>Sm.md         generated: StateSmith's description
    <Name>Sm.sim.html   generated: a simulator you click through
    <Name>Sm.png        a picture of the diagram
    README.md           what it does, states, events, variables
    rounds.md           the break rounds (Pickup and Closing)
checks/
  Program.cs            the checks for every scenario (dotnet run)
  Stages.cs             the hand-off from one stage to the next
  CallRuntime.cs        the linked call on a virtual clock (see 11-runtime.md)
  Checks.csproj         compiles every scenarios/*/*.cs
scenario/               the scenario CLI: replay a call from events, text or WAVs; seams; extractors
voice/                  the Whistle and Needle classifier (SalesVoice)
qa/                     gate script (gates.sh), Python checks, fuzzers, test cases, the QA write-ups
  candidate/            the candidate Mind runner
data/                   synthetic data only
  candidate/            the candidate Mind's model, splits and reports
  historical/           earlier synthetic speech and training sets
  plan-audio/           synthetic WAVs for the plan and inquiry checks
  plan-oracle/          time-zone dates the plan checks compare against
docs/handoff/           this folder
```

`scenario/` and `voice/` build against a `needle-cs` checkout (MSBuild property `NeedleRoot`, default `../needle-cs`).

The `gh-pages` branch holds only `index.html`, `.nojekyll` and each scenario's `.sim.html` at the same path as on `main`.

## What was asked and done, in order

Dates are 2026.

### Nov 24 to 25: the research (needle-sales-learning)

1. Fahim asked for an adversarial debate on his design: a breaker attacks, a designer defends, a judge decides. 100 rounds were run. The designer lost 3 (rounds 2, 24 and 71) and each was fixed.
2. A second run of 300 rounds (numbered 104 to 403) covered openings, audio, the sale path, money, jurisdictions, privacy, certification and Needle's training. The attackers won 111 and every lost round produced a fix. The judges' 16 strongest suggestions were added too.
3. The final plan was written up as a Claude Doc ("Needle-only sales call agent: final plan"), and Fahim then froze it: no plan changes unless he asks.
4. Fahim narrowed the ask to "list every state a call can be in": 96 states in 9 groups, as a Claude Doc ("Every state a sales call can be in") and an interactive page ("Call State Atlas"). The same content is in the learning repo under `states/`.
5. An export of everything was made: `needle-sales-agent-everything.zip` in the project files.

### Nov 26: the first machine and the two repos

1. The first scenario, the opening disclosures, was drafted in the `ess` repo on branch `claude/project-thread-ygka5r`.
2. Fahim asked for two separate repos instead. He created them, and the research went to `needle-sales-learning` and the machine to `needle-sales-demo`.
3. He asked for the generated code and simulator to be kept beside each diagram, and for clear folders. Done.
4. The simulator site was set up on GitHub Pages from an orphan `gh-pages` branch.

### Dec 1: Pickup

1. .NET 10 was installed (Ubuntu's `dotnet-sdk-10.0`; the dot.net installer host was blocked) and `ess` was built from its `main`. Every `.cs` is now made by `ess r`, so they are structs.
2. Fahim asked for the Pickup stage, complete and published. It was built, then regrouped and fixed for real-call behaviour (says "Hello?" on a quiet line, greets inbound callers, never times out on a talking person).
3. Five break rounds on Pickup: 27 real holes fixed, 166 checks. See [04-pickup.md](04-pickup.md).
4. Fahim asked whether splitting Pickup into smaller machines would be better in the long run. A split was built on `claude/pickup-split` and measured. It was worse on every count, so the recommendation is one machine per call stage. See [04-pickup.md](04-pickup.md).
5. Fahim attached three real call recordings and the call script to release `v0.0.1`. Only timing could be measured (no speech model was available). See [06-recordings.md](06-recordings.md).

### Dec 3 to 4: Closing

1. Fahim asked for the closing part, "like the hangup", done rigorously. The Closing stage was built with the hand-off from Pickup, using the timings from the recordings.
2. Five break rounds: 23 real holes fixed, 328 checks, including an exhaustive check of every event order 8 deep. See [05-closing.md](05-closing.md).
3. Fahim said "Merge and publish". `claude/closing` was merged into `main` (fast-forward to `fd8aba0`) and the Closing simulator was added to the Pages site. The Pages build succeeded.

### Dec 6: this hand-off

Fahim asked for all the research and rounds to be written down, in case the conversation is dropped and the work moves to a different AI.

### Dec 7: the offline pipeline, then five workstreams

1. The offline voice pipeline was merged (`c37497e` to `b959cae`): the scenario CLI, the Whistle and Needle classifier, the plan and inquiry layers, the QA scripts and the synthetic data. The README at `b959cae` says the repo is public. `checks/` printed 653 `ok` lines at `b959cae`.
2. Five workstreams then ran in parallel, each on its own `claude/w…` branch, and were merged at `5c99cc4`:

| Branch | What it did | Write-up |
|---|---|---|
| `claude/w1-closing` | fixed Closing's three known gaps; rounds 6 to 8 | [05-closing.md](05-closing.md) |
| `claude/w2-seams` | swappable Ear, Mind, Mouth and Clock seams, with `seam-checks` | [qa/SEAMS.md](../../qa/SEAMS.md) |
| `claude/w3-runtime` | the linked call on a virtual clock | [11-runtime.md](11-runtime.md) |
| `claude/w4-mind-text` | the extractor rounds: spoken dates, times and counts | [qa/EXTRACTOR-ROUNDS.md](../../qa/EXTRACTOR-ROUNDS.md) |
| `claude/w5-candidate` | the candidate Mind, a small classifier trained on synthetic data | [qa/CANDIDATE-MIND.md](../../qa/CANDIDATE-MIND.md) |

3. The integration commit `5c99cc4` added the gate script `qa/gates.sh`. `checks/` now prints 795 `ok` lines. Gate numbers are in [07-checks.md](07-checks.md).
4. The round 1 receipt is on issue #1 of `needle-sales-demo` (reported by the lead; not checked from this machine, which has no GitHub access).
5. Fahim mirrored the Needle 3 and Whistle files on the needle-cs pre-release `models-2026-12-07`, because Hugging Face can be blocked. They must print OK against needle-cs `tools/ref.lock` ([03-tooling.md](03-tooling.md)).

## Where else things were kept

These were outside the repos, in the project's shared files, and may not be reachable by a new session:

- `recordings/raw/`: the three mp3s and the script PDF, downloaded from the release. Kept out of the repos and Pages on purpose.
- `recordings/timings.md` and `turns.py`: the per-channel timing output.
- `needle-debate/`: the working folder of the debate (same content as the learning repo).
- `exports/needle-sales-agent-everything.zip`: the export of the research, including the full final plan.
- `.task-notes/.../working-notes.md`: running notes of the work. Everything in them is folded into this folder.
