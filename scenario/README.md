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

## Repeat the checks

```sh
dotnet "$cli" host-checks
dotnet "$cli" calendar-checks
python3 qa/scenario_check.py "$cli" --needle /path/to/needle3.cact --whistle /path/to/whistle.cact
python3 qa/scenario_language.py "$cli" --needle /path/to/needle3.cact --whistle /path/to/whistle.cact --audio
python3 qa/scenario_calendar_fuzz.py --cli "$cli" --needle /path/to/needle3.cact
```

For the independent text safety gates and holdout rules, see [scenario_safety.md](../qa/scenario_safety.md). For the dependency graph and local package gate, see [SCENARIO-DOTNET.md](../qa/SCENARIO-DOTNET.md). Natural-language challenge tests return failure when recognition is wrong, even if the runner and review guard behaved correctly.

To create local synthetic WAV fixtures without adding audio to Git, run `python3 qa/audio_fuzz.py /tmp/needle-scenario-wavs` with FFmpeg/flite. Put a `{"type":"wav","path":"/tmp/needle-scenario-wavs/dnc-slt-clean.wav"}` step in a case starting at `Disclosures`, then run it with both pinned model paths. Compare with the literal `Stop` event and a final `text` step carrying the same intended opt-out.
