# Hand-off: everything about this project in one place

This folder is written so that someone new to the project, a person or another AI with none of the earlier conversations, can pick up the work. Read this page first, then the files in the order below.

Written 2026-12-06 at `fd8aba0`. Brought up to date on 2026-12-07 at `main` `5c99cc4`: 795 `ok` lines in `checks/`, every gate in `qa/gates.sh` passing. On 2026-12-11, branch `claude/odd-calls` added the odd-call simulator ([12-odd-calls.md](12-odd-calls.md)): 865 `ok` lines in `checks/`, every gate passing.

## What the project is

An outbound AI sales call agent for US residential solar. The owner is Fahim (GitHub `IAFahim`).

The design splits the work in two:

- **Needle**, a small tool-calling model (single-shot, no multi-turn memory), only labels what the person said. The pinned model is Needle 3; its `config.json` says 121,021,910 parameters. Each utterance becomes one typed event, like `CALLEE_YES` or `STOP`.
- **StateSmith state machines** do everything else: what the agent says, prices, commitments, compliance, timing and the answer left for the dialer. A machine is drawn in PlantUML, turned into C# by StateSmith, and tested by replaying event sequences.

The reasoning behind that split is a 400-round adversarial debate, in the `needle-sales-learning` repo.

## Read in this order

| # | File | What it covers |
|---|---|---|
| 1 | [01-repos-and-history.md](01-repos-and-history.md) | the four repos, what is where, and what was asked and done, in order |
| 2 | [02-research.md](02-research.md) | the research: the 400-round debate, the final plan, the 96 call states |
| 3 | [03-tooling.md](03-tooling.md) | StateSmith 0.22.2, the `ess` tool, how to make the code again, StateSmith rules that bite, pictures, GitHub Pages, the models, limits of the cloud sandbox |
| 4 | [04-pickup.md](04-pickup.md) | the Pickup stage: design, five break rounds, and the test of splitting it into smaller machines |
| 5 | [05-closing.md](05-closing.md) | the Closing stage: design, decisions, five break rounds |
| 6 | [06-recordings.md](06-recordings.md) | the three real call recordings: timing results and how they set the waits; what was not done |
| 7 | [07-checks.md](07-checks.md) | the 795 checks and the gate script: how they are built, the exhaustive search checks, how to add one |
| 8 | [08-break-rounds-method.md](08-break-rounds-method.md) | the breaker and judge method used for every round, with the prompts |
| 9 | [09-open-items.md](09-open-items.md) | what is left, open questions, and the next stages to build |
| 10 | [10-working-with-fahim.md](10-working-with-fahim.md) | how Fahim likes the work done |
| 11 | [11-runtime.md](11-runtime.md) | the offline call runtime: virtual clock, the linked call, the middle stub, outcomes, the seeded search |
| 12 | [12-odd-calls.md](12-odd-calls.md) | 50,000 odd and awkward callers through flite, Whistle, Needle and the machines: how to run it, the rounds, what is left |

## Raw material in this folder

| Folder | What is in it |
|---|---|
| [`rounds/pickup/`](rounds/pickup/) | every Pickup round as it was written: attacks, verdicts, and the brief, breaker and judge prompts |
| [`rounds/closing/`](rounds/closing/) | the same for Closing, rounds 1 to 5 |
| [`tools/`](tools/) | the scripts used: timing the recordings, the PlantUML clash scanner, the picture renderers |

The round files mention paths like `/tmp/claude-0/.../scratchpad/...`. Those were the old session's scratch folders and no longer exist. The traces they mention can be rebuilt from `checks/` (see [07-checks.md](07-checks.md)).

## Offline pipeline

Merged on 2026-12-07. Everything runs on one machine: no calls, no network, no real customer data. The list of external effects is always empty.

The call has four parts: Ear (Whistle, speech to text) -> Mind (Needle 3 plus small fixed extractors) -> Brain (the StateSmith machines) -> Mouth (prompts and playback receipts). A Clock drives them. Models only propose a typed event. StateSmith decides.

| File | What it covers |
|---|---|
| [../../scenario/README.md](../../scenario/README.md) | the scenario CLI: replay part or all of a call from events, text or WAVs |
| [../../voice/README.md](../../voice/README.md) | the Whistle and Needle classifier |
| [../../qa/OFFLINE.md](../../qa/OFFLINE.md) | the offline runbook: build, models, gates |
| [../../qa/PLAN-ARCHITECTURE.md](../../qa/PLAN-ARCHITECTURE.md) | plan data, question binding, inquiry lanes |
| [../../qa/SEAMS.md](../../qa/SEAMS.md) | the swappable seams: swap Ear, Mind, Mouth or Clock, keep the rest |
| [../../qa/EXTRACTOR-ROUNDS.md](../../qa/EXTRACTOR-ROUNDS.md) | the extractor rounds: spoken dates, times and counts |
| [../../qa/CANDIDATE-MIND.md](../../qa/CANDIDATE-MIND.md) | the candidate Mind: a small trained classifier and its verdict |
| [11-runtime.md](11-runtime.md) | the linked call runtime on a virtual clock |
| [../../qa/gates.sh](../../qa/gates.sh) | the gate script: runs every gate, see [07-checks.md](07-checks.md) |
| [../../data/historical/README.md](../../data/historical/README.md) | the synthetic data sets |

## The short version of where things stand

- Three stages are built in `needle-sales-demo`: **Disclosures playing** (the fixed opening), **Pickup** (the first seconds: who answered) and **Closing** (every way a call ends). They run as one call in the runtime ([11-runtime.md](11-runtime.md)). The middle of the call is a stub.
- Pickup went through five break rounds (27 real holes fixed). Closing went through five (23 fixed), and ends with a check that plays every order of events 8 deep from every hand-off.
- Dec 7: Closing's three known gaps were fixed, and rounds 6 to 8 found 5 more real holes (4 Closing, 1 Pickup), all fixed. These rounds were played by one session, not separate agents. A second search, `C.X2`, tracks what was agreed. The PNG pictures are from before this work.
- Dec 7: five workstreams ran in parallel and were merged into `main` at `5c99cc4`: Closing gaps, seams, runtime, extractors and the candidate Mind.
- The models: Needle 3 and Whistle are mirrored on the needle-cs pre-release `models-2026-12-07`, because Hugging Face can be blocked. Check them against needle-cs `tools/ref.lock` before use ([03-tooling.md](03-tooling.md)).
- The waits in Closing come from three real calls Fahim attached to release `v0.0.1`.
- Not built yet: the opening conversation, qualifying, the pitch, quoting, booking. The 96-state list in the learning repo is the map for those.
- Not ready for live calls. On the last gate run, the language benchmark matched 6 of 13 text cases and 5 of 13 clean audio cases.
- One question is open with Fahim: transcribing the recordings ([09-open-items.md](09-open-items.md)).

Gate numbers on `5c99cc4` (one run of `qa/gates.sh`, 2026-12-07):

| Gate | Result |
|---|---|
| `checks/` | 795 ok, 0 FAIL |
| host-checks | 2409 |
| calendar-checks | 2801 |
| plan-checks | 45 catalog, 266,270 binding |
| inquiry-checks | 319 |
| seam-checks | 21 cases, 1024 conformance, 751 hostile, unsafe 0, effects 0 |
| candidate-checks | 5868 |
| voice selftest | 61 |
| Python unit tests | 29 OK |
| scenario_check (models) | 126 of 126 |
| plan_integration (models) | 75 of 75 |
| calendar_fuzz (models) | 146 of 203 correct projections |
| scenario_language (models) | text 6 of 13, clean audio 5 of 13 |
