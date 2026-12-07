# The research

All of it is in the `needle-sales-learning` repo. This page says what is there and what it concluded, so you know what to read for a given question.

## The core decision

Needle, a small tool-calling model, is perception only. It maps one utterance to exactly one typed event with grounded slots. Everything that speaks, prices, commits or complies is fixed code generated from a StateSmith graph, and is checked before release. A big model is used only to generate training data and red-team scenarios. It never writes spoken text and never runs in the call.

Needle facts used throughout: encoder-decoder, about 26M parameters (Hugging Face metadata says 30.4M), single-shot only with no multi-turn memory, always emits some tool call, output is a JSON list of `{name, arguments}`, fine-tuned from JSONL with `needle finetune`, MIT licence, about 120 examples per tool suggested.

Those facts are from the debate, Nov 24 to 25. The model pinned now is Needle 3 ([03-tooling.md](03-tooling.md)). Its `config.json` says 121,021,910 parameters. The needle-cs `NOTICE` says its model card declares Apache-2.0.

Because Needle has no memory, it can't resolve references across turns, like "the cheaper monthly one" after three options were quoted. The machine has to hold that context.

## The debate: 400 rounds

Run Nov 24 to 25. Each round: a breaker attacked the design, a designer defended it, and a judge, who checked facts on the web, decided.

| Run | Rounds | Designer lost | What it covered |
|---|---|---|---|
| First | 1 to 100 | 3 (rounds 2, 24, 71) | the core design. From round 10, speculative pre-answering; from round 14, the whole call (opening, nonsense, a successful sale) |
| Second | 104 to 403 (300 rounds) | 111 | openings, audio, the sale path, money, jurisdictions, privacy, certification, Needle's training |

The three first-run losses, all fixed:

- **Round 2:** certification can't rest on AI graders. Only human-audited live calls count.
- **Round 24:** a "stop" said in side talk needed two-tier stop handling.
- **Round 71:** there was no honest "not suitable" exit. A suitability layer was added, and an honest exit counts as success.

A "successful sale" means a signed contract that is installed, not rescinded, draws no complaint and passes a sampled suitability audit. An honest NOT_SUITABLE exit also counts.

### What the losses showed

Every one of the 114 losses maps to one transition of the call. The edges of the call lost most: entering it (the dial, and the opener) 22 and leaving it (a no, a callback, the deal after a sale) 25, against 21 for staying, going back and detours inside the call. The riskiest single step inside the call is moving from the pitch to the close on a claim that isn't true for this caller.

The rule that won the most rounds: **a forward move needs a checked fact, and anything uncertain becomes a stay (ask once), then an exit (written proposal, human or goodbye), never a guess.** Both machines built so far follow it.

## The final plan

The full plan (64 KB, every fix from all 400 rounds, the judges' 16 additions, and a "call as a state machine" section) was a Claude Doc that Fahim froze on Nov 25: no changes unless he asks. Its sections:

1. Runtime: Needle plus deterministic code (front end, Needle's two passes per turn, the state machine, speech from approved fragments only, facts from one policy table, stop handling)
2. StateSmith call structure, greeting to close: pre-dial gate, OPENING, PREAMBLE, IDENTITY, ICEBREAKER and DISCOVERY, QUALIFY and SUITABILITY, QUOTE, READ_BACK, COMMIT, CONTRACT_SENT, SALE_PENDING, plus the GLOBAL exits that fire from any state
3. The call as a state machine: LIVE and ENDED, the stages inside LIVE, one transition per turn (forward, stay, back, sideways, exit), and where the losses were
4. Uncertainty handling: deterministic gates that fail toward asking again or exiting
5. Speculative pre-answering
6. Big-model data generation and red team
7. Certification and release
8. Compliance gates
9. Rounds 104 to 403: every lost round and its fix
10. The judges' 16 suggestions, now built in
11. Open items (counsel questions, relay turn-taking, landline OTP, new state laws to recheck)

In the learning repo, `plan/final-plan.md` is this full plan and the shorter round-100 version is kept beside it as `plan/final-plan-round-100.md`. That change is on the learning repo's `claude/handoff` branch until Fahim merges it; on `main` before then, `plan/final-plan.md` is still the round-100 version. Where the plan says `needle-debate/`, read the learning repo's `debate/` and `design/` folders.

## The 96 call states

After the debate, Fahim narrowed the ask to "every state a call can be in", with no transitions and no model choice. Result: 96 states in 9 groups.

| Group | States |
|---|---|
| Before the call | 7 |
| Pickup | 9 |
| Opening and who's there | 8 |
| Talking about the sale | 18 |
| Closing | 7 |
| What's happening on the line | 14 |
| Ending the call | 10 |
| After the call | 13 |
| What the person really means | 10 |

Confidence given at the time: about 95% for the main stages, 80% for line conditions and hidden meaning, 70% for after the call. Files: `states/doc.md`, `states/states.json`, `states/call-state-atlas.html` (open it in a browser).

This list is the map for the machines. Pickup and Closing in `needle-sales-demo` are built from the Pickup and Closing groups, with the line conditions folded in where they happen.

## Where to look in the learning repo

| Question | File |
|---|---|
| What is the design now? | `plan/final-plan.md` |
| Why was something decided? | `debate/rounds.md`, search for the round number (R105 and so on) |
| How did the design grow? | `design/design.md` (from `design/base-design.md`) |
| What did the attackers see? | `debate/briefs/` |
| The raw rounds, 10 per batch | `debate/batches/` (attacks, defenses, verdicts, posts, logs, and `summary.tsv` with all 219 judge suggestions) |
| Every call state | `states/` |
