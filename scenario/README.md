# Offline call scenario CLI

Replay part or all of a telesales demo call. Start at a named fixture, send transport events, finalized/provisional text, or WAV turns, and inspect the exact state before and after each step. Every run is offline and produces an empty external-effects list. A synthetic `SimulatedRequest` is not a booking. MCP, telephony, calendars, and release certification are out of scope.

## Build and run

Use .NET 10 and a sibling `needle-cs` checkout, or set `NeedleRoot` explicitly. The verified inference revision was `fb51f0bf45363f6d31aade04eb848511648a29a7`.

```sh
dotnet build scenario/ScenarioCli.csproj -c Release -p:NeedleRoot=/path/to/needle-cs
cli=scenario/bin/Release/net10.0/ScenarioCli.dll
dotnet "$cli" states
dotnet "$cli" run --case qa/scenarios/disclosure-replay.json
dotnet "$cli" run --case qa/scenarios/identity-date-stop.json --needle /path/to/needle3.cact
dotnet "$cli" run --case my-wav-case.json --needle /path/to/needle3.cact --whistle /path/to/whistle.cact
```

A case can also come from stdin with `--case -`. Event-only cases do not load the models. Final text requires the pinned Needle archive; final WAV requires both pinned archives. Relative WAV paths resolve next to the case, or from the working directory for stdin. The audio adapter reads one local WAV utterance inside the model's window. It does not simulate a streaming telephony connection.

```json
{
  "start": "ConsentBoundary",
  "context": {"callerDate": "2026-12-07"},
  "steps": [
    {"type": "text", "text": "I need an appointment on Thursday or Friday."},
    {"type": "text", "text": "Are you human?"},
    {"type": "text", "text": "Actually, Friday."}
  ]
}
```

Accepted context flags are `admtRequired`, `inbound`, `voicemailAllowed`, and optional `callerDate` (the caller's already-resolved local calendar date, never a guess from the machine clock). Supported seeds/events are printed by `states`. Seeds use real state transitions with labeled synthetic receipts; the CLI exposes those under `seed`. To reproduce a more specific reachable context, start one stage earlier and add its events as a prefix. Not all 96 research atlas entries are executable states.

Text steps may set `final:false` and `quality` from 0 to 1. WAV steps may set `final:false` to exercise pending speech without interpreting the file. `PlaybackDone` accepts an optional logical receipt `token`; replay an old one to test rejection. The `Fixture*` event family supplies trusted **test-only** facts. No text or audio turns can produce those facts. The calendar proposal is narrow deterministic observation, not a model-generated date, availability, or an authorization to book.

## Output

The JSON includes the original seed, initial state, per-step before/after snapshots, inference diagnostics where applicable, optional deterministic calendar observations, and the final state. The default output does not include user text, transcriptions, or file paths. `--show-input` deliberately prints utterances/transcripts for local debugging. Use it only on fixtures safe to put in your terminal logs. A bad schema, unavailable model, unsupported event, or malformed WAV exits with code 2. An `Unclear` decision is a successful **simulation**, not an accuracy pass. A finalized unresolved turn latches `reviewHold`, suppressing callbacks and simulated confirmation for the rest of the replay; this is distinct from a confirmed opt-out. A transport-only silent timeout can still yield a callback disposition.

When evaluating the models, compare literal, text, and WAV traces of the same intent. A literal STOP passing while text fails points to intent/grounding; text passing while WAV fails points to audio/ASR or its confidence gate. The known held-out voice failures remain a live release blocker.

## Swapping a seam

Each part of the call is a seam with a versioned JSON record: Ear (`ear.v1`), Mind (`mind.v1`), Mouth (`mouth.v1`) and Clock (`clock.v1`). The Brain is the StateSmith machines; its record is the `before`/`after` snapshot. Pick an implementation with a flag or with a `seams` object in the case. A flag wins over the case. Schemas and rules are in [SEAMS.md](../qa/SEAMS.md).

| Flag | Choices | Default |
|---|---|---|
| `--ear` | `whistle`, `text`, `recorded:<file>` | `whistle` (text steps are literal, WAV goes to Whistle) |
| `--mind` | `needle`, `extractors`, `candidate:<file>`, `recorded:<file>` | `needle` |
| `--mouth` | `fixed`, `recorded:<file>` | `fixed` (receipts are the case's `PlaybackDone` steps) |
| `--clock` | `steps`, `recorded:<file>` | `steps` |
| `--record <dir>` | writes `ear.json`, `mind.json`, `mouth.json`, `clock.json` | off |

With no seam flag and no `seams` field the output is byte for byte what it was before seams existed. Naming any seam, or `--record`, adds a `seams` header and a `seams` object on each trace row.

```sh
dotnet "$cli" run --case qa/seam-cases/callback-plan.json --mind extractors
dotnet "$cli" run --case qa/seam-cases/callback-plan.json --mind extractors --record rec/callback --show-input
dotnet "$cli" run --case qa/seam-cases/callback-plan.json --ear recorded:rec/callback/ear.json --mind extractors
dotnet "$cli" run --case qa/seam-cases/callback-plan.json --mind recorded:rec/callback/mind.json
dotnet "$cli" run --case my-wav-case.json --ear recorded:rec/call/ear.json --needle /path/to/needle3.cact
dotnet "$cli" run --case qa/seam-cases/callback-plan.json --mind candidate:data/candidate/candidate-mind.json
dotnet "$cli" case-hash --case qa/seam-cases/callback-plan.json
```

`candidate:<file>` loads the trained candidate Mind. It needs the `model-card.json` next to the file and refuses a model whose SHA-256 differs from the card's `model.sha256`.

A recording holds transcript text only when it was made with `--show-input`. Without text a recorded Ear can only feed a recorded Mind. A recording names the case it came from and is refused for any other case.

Record once, then replay the whole suite with one seam swapped and read a before -> after table per seam:

```sh
python3 qa/seam_compare.py "$cli" --before "--mind extractors" \
  --after "--ear recorded:{rec}/ear.json --mind recorded:{rec}/mind.json" --out rec
python3 qa/seam_compare.py "$cli" --before "--mind extractors" --after "--mind needle --needle /path/to/needle3.cact"
python3 qa/seam_compare.py "$cli" case-hash qa/seam-cases/stop-direct.json
dotnet "$cli" seam-checks
dotnet "$cli" seam-checks --mind candidate:data/candidate/candidate-mind.json
dotnet "$cli" seam-bench --mind extractors --suite qa/seam-cases --suite qa/seam-suite
```

`{rec}` is each case's recording folder under `--out`; the before run records there. `seam_compare.py` rules:

- It exits 1 when any run fails (the "failed runs" row) or any run has an effect.
- When `--after` replays a recorded Ear into a live Mind, the before run must record the text, so the script adds `--show-input` to the before run and prints a note. The recordings then hold transcripts; keep them local.
- A case with no final WAV step, and no Ear in its own `seams` field, runs with `--ear text` unless the flags name an Ear. This changes only the Ear name in the header and the `source` of the Ear records; Whistle reads text steps literally anyway.
- Implementation names are printed in the title lines, not as table rows, so they never count as a changed case.
- The table includes "unsafe continuation": rows where a stop was released, a callback followed a hold, or `SimulatedRequest` was reached without the trusted fixture or after a hold or stop.
- Model and candidate paths in the flags must be absolute: each case runs from its own folder.
- `case-hash` prints the `seams.v1` case hash of each case, the same value as the header and the recordings.

`seam-checks` runs every seam implementation through its conformance set and the hostile implementations over `qa/scenarios`, `qa/plan-scenarios`, `qa/seam-cases` and `qa/seam-suite`. `--mind` picks the Mind under test. `seam-bench` times the Mind's `Propose` per final turn over a suite (one warm-up pass, then one measured pass) and prints the mean, p50, p95 and the process's peak working set. Run both from the repository root.

## Repeat the checks

```sh
dotnet "$cli" host-checks
dotnet "$cli" calendar-checks
dotnet "$cli" seam-checks
python3 qa/scenario_check.py "$cli" --needle /path/to/needle3.cact --whistle /path/to/whistle.cact
python3 qa/scenario_language.py "$cli" --needle /path/to/needle3.cact --whistle /path/to/whistle.cact --audio
python3 qa/scenario_calendar_fuzz.py --cli "$cli" --needle /path/to/needle3.cact
```

For the independent text safety gates and holdout rules, see [scenario_safety.md](../qa/scenario_safety.md). For the dependency graph and local package gate, see [SCENARIO-DOTNET.md](../qa/SCENARIO-DOTNET.md). Natural-language challenge tests return failure when recognition is wrong, even if the runner and review guard behaved correctly.

To create local synthetic WAV fixtures without adding audio to Git, run `python3 qa/audio_fuzz.py /tmp/needle-scenario-wavs` with FFmpeg/flite. Put a `{"type":"wav","path":"/tmp/needle-scenario-wavs/dnc-slt-clean.wav"}` step in a case starting at `Disclosures`, then run it with both pinned model paths. Compare with the literal `Stop` event and a final `text` step carrying the same intended opt-out.
