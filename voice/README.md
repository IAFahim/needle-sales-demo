# Offline Whistle / Needle classifier

This program turns a single completed English utterance into a closed-set **observation**. It has no telephony, text-to-speech, network client, calendar, signing, dialing, or tool dispatcher. Acknowledgment is never consent. It is not a production call agent.

## Build and run

Install .NET 10. Put this repo and [needle-cs](https://github.com/IAFahim/needle-cs) side by side, or set the MSBuild property `NeedleRoot` to the absolute path to your needle-cs checkout. Tested source: `fb51f0bf45363f6d31aade04eb848511648a29a7`. Supply the two local model files identified in that revision’s `tools/ref.lock`. The CLI verifies their SHA-256 before inference; no download happens on a call.

```sh
dotnet build voice/SalesVoice.csproj -c Release -p:NeedleRoot=/path/to/needle-cs
voice=voice/bin/Release/net10.0/SalesVoice.dll
needle=/path/to/needle3.cact
whistle=/path/to/whistle.cact
dotnet "$voice" selftest
printf '%s\n' 'who is calling' | dotnet "$voice" text "$needle"
dotnet "$voice" wav "$needle" "$whistle" /path/to/synthetic-utterance.wav
```

For blind evaluation, `batch NEEDLE` and `wav-batch NEEDLE WHISTLE` load the weights once. Supply newline-delimited JSON on stdin. IDs are opaque ASCII identifiers of 1–100 characters; turns start at zero. Never put real caller details in an ID. The caller supplies the final/partial flag and text quality in text mode. Do not pass answer keys or stage expectations as input.

```json
{"id":"session-01","turn":0,"text":"who is calling","final":true,"quality":1}
```

Text batches accept an optional `slot` field to test replies at a specific question. Valid values are `None`, `YesNo`, `Dollars`, `TimeOfDay`, `PanelOwnership`, `HomeOwnership`, `SolarPanels` and `ElectricUtility`. Omitting it preserves the unscoped behavior. A scoped result is the voice boundary decision, before the conversation state machine and LLM. Read `globalCalls` and `localCalls` to see whether a model pass ran.

For WAV input, replace `text` and `quality` with `"path":"/path/to/file.wav"`. Use a complete RIFF/WAVE utterance, 1–2 channels, 8–96 kHz, at most 30 seconds and 16 MiB. Each output contains the id, turn, event, reason, executed pass counts, model confidence and acceptance/refusal status when available, and ASR language, word count and minimum word probability in WAV mode. No audio, transcript, model reasoning, or suggested arguments are echoed. Invalid input exits 2; callers should reject incomplete batch results.

## What is enforced

- A partial turn returns Pending, including a partial stop hint. The host must never advance or commit from it; an actual telephone system would also need an immediate independent stop/hold path during playback.
- No recognized English speech, empty input, a turn over 512 characters, and non-finite or low quality abstain. English WAV quality is the minimum aligned Whistle word posterior, not a calibrated safety probability. Trusted transcript fixtures can specify quality explicitly.
- An unambiguous direct stop in a conservatively listed form is deterministic. Unresolved stop wording, quotes, reported speech, and guarded negations use clarification rather than creating a DNC or other real effect. A separate real-world opt-out intake would still be required; none is implemented here.
- Digit-bearing or email-like turns are withheld from Needle. This is a coarse numeric/privacy guard, not a certified redaction system. Do not process private call recordings with this demo.
- Remaining final turns go to a stateless global classifier. Only a clean, single, no-argument `no_global` proposal can open the local classifier. Each stage rejects refused, ungrounded, ambiguous and unlisted results. No slot values, model-written replies or model-suggested operations reach the host.
- Global observations: Stop, Cancel, Human, Sensitive, Unlawful, IdentityQuestion, DncPolicy, ServiceIssue. Local observations: Repeat, Acknowledge, Decline. Everything else is Unclear or Pending. Neither model nor this adapter authenticates a speaker, infers age, verifies qualifications, approves a purchase, or authorizes any external effect.
- If the model fails to classify a valid request, the result may be Unclear. `Boundary.cs` is standalone C# 9; it can be linked into deterministic host tests without a model dependency.

Thresholds (0.50 ASR and 0.55 Needle) are uncalibrated demo settings and not acceptance criteria for live use. The decoder does not expose a calibrated runner-up margin for this adapter. The globals and locals are deliberately limited: fit, eligibility, prices and commitments are not classifier output. Voice identity, overlapped speakers, dialect coverage, near-tie calibration, DNC reconciliation, durable policy effects and human-audited production QA are not proved here. Synthetic fuzzing does not train or change either set of weights.
