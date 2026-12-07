# Hand-off: everything about this project in one place

This folder is written so that someone new to the project, a person or another AI with none of the earlier conversations, can pick up the work. Read this page first, then the files in the order below.

Written 2026-12-06. State of `main` at that time: `fd8aba0`, Closing merged, 328 checks passing.

## What the project is

An outbound AI sales call agent for US residential solar. The owner is Fahim (GitHub `IAFahim`).

The design splits the work in two:

- **Needle**, a small tool-calling model (about 26M parameters, single-shot, no multi-turn memory), only labels what the person said. Each utterance becomes one typed event, like `CALLEE_YES` or `STOP`.
- **StateSmith state machines** do everything else: what the agent says, prices, commitments, compliance, timing and the answer left for the dialer. A machine is drawn in PlantUML, turned into C# by StateSmith, and tested by replaying event sequences.

The reasoning behind that split is a 400-round adversarial debate, in the `needle-sales-learning` repo.

## Read in this order

| # | File | What it covers |
|---|---|---|
| 1 | [01-repos-and-history.md](01-repos-and-history.md) | the three repos, what is where, and what was asked and done, in order |
| 2 | [02-research.md](02-research.md) | the research: the 400-round debate, the final plan, the 96 call states |
| 3 | [03-tooling.md](03-tooling.md) | StateSmith 0.22.2, the `ess` tool, how to make the code again, StateSmith rules that bite, pictures, GitHub Pages, limits of the cloud sandbox |
| 4 | [04-pickup.md](04-pickup.md) | the Pickup stage: design, five break rounds, and the test of splitting it into smaller machines |
| 5 | [05-closing.md](05-closing.md) | the Closing stage: design, decisions, five break rounds |
| 6 | [06-recordings.md](06-recordings.md) | the three real call recordings: timing results and how they set the waits; what was not done |
| 7 | [07-checks.md](07-checks.md) | the 365 stage checks: how they are built, the exhaustive search checks, how to add one |
| 8 | [08-break-rounds-method.md](08-break-rounds-method.md) | the breaker and judge method used for every round, with the prompts |
| 9 | [09-open-items.md](09-open-items.md) | what is left, open questions, and the next stages to build |
| 10 | [10-working-with-fahim.md](10-working-with-fahim.md) | how Fahim likes the work done |
| 11 | [11-runtime.md](11-runtime.md) | the offline call runtime: virtual clock, the linked call, the middle stub, outcomes, the seeded search |

## Raw material in this folder

| Folder | What is in it |
|---|---|
| [`rounds/pickup/`](rounds/pickup/) | every Pickup round as it was written: attacks, verdicts, and the brief, breaker and judge prompts |
| [`rounds/closing/`](rounds/closing/) | the same for Closing, rounds 1 to 5 |
| [`tools/`](tools/) | the scripts used: timing the recordings, the PlantUML clash scanner, the picture renderers |

The round files mention paths like `/tmp/claude-0/.../scratchpad/...`. Those were the old session's scratch folders and no longer exist. The traces they mention can be rebuilt from `checks/` (see [07-checks.md](07-checks.md)).

## The short version of where things stand

- Three stages are built in `needle-sales-demo`: **Disclosures playing** (the fixed opening), **Pickup** (the first seconds: who answered) and **Closing** (every way a call ends). Pickup hands over to Closing in `checks/Stages.cs`.
- Pickup went through five break rounds (27 real holes fixed). Closing went through five (23 fixed), and ends with a check that plays every order of events 8 deep from every hand-off.
- Later (Dec 7): Closing's three known gaps were fixed, and rounds 6 to 8 found 5 more real holes (4 Closing, 1 Pickup), all fixed. These rounds were played by one session, not separate agents. A second search, `C.X2`, tracks what was agreed. The PNG pictures are from before this work.
- The waits in Closing come from three real calls Fahim attached to release `v0.0.1`.
- Not built yet: the opening conversation, qualifying, the pitch, quoting, booking, and the links between all stages. The 96-state list in the learning repo is the map for those.
- One question is open with Fahim: transcribing the recordings needs a whisper model attached to the release and his yes to build `whisper.cpp`.
