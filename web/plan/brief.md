# Brief: a voice web app for the Needle sales demo

Written 2026-12-11 for the planning round. Every model that plans gets this same brief.

## What the owner asked for

"Build a web app where people talk to the system by voice: they speak in the browser, the audio streams to Google's new Gemini Transcribe Live 1 for live transcription, and the rest of the conversation is handled from there (Needle deciding what the caller means, the sales-demo flow, spoken replies). Aim for a production-quality product, not a toy."

The plan must cover: architecture, the streaming audio path, latency, the 10-minute Live session limit and reconnect, error handling, security and deployment. Real call audio must go through the paid Gemini tier only, because on the free tier Google may use the content to improve its products. Keys are never printed, committed or logged; they come from the environment or a git-ignored file.

## The product today (repo `IAFahim/needle-sales-demo`, .NET 10, C#)

An outbound AI sales call agent for US residential solar. In the web app a person plays the homeowner who was called. The repo is offline today: no network, no real customer data, and the list of external effects is always empty.

The call is split into seams. Each seam passes one versioned JSON record to the next (`qa/SEAMS.md`):

| Seam | Today | Role in the web app |
|---|---|---|
| Ear (`ear.v1`) | Whistle, a local ASR whose lowest word probability is the quality gate (0.50) | Gemini Transcribe Live 1 |
| Mind (`mind.v1`) | Needle 3 (121M parameters, CPU, C# runtime `needle-cs`) plus deterministic rules in `voice/Boundary.cs` (direct stop, injection, hazards) and extractors (dates, times, counts) | unchanged, in process |
| Brain | StateSmith 0.22.2 machines: Pickup, DisclosuresPlaying, Closing. The middle of the call is a named stub (`checks/CallLinks.cs` `UnbuiltMiddleStub`) | unchanged |
| Mouth (`mouth.v1`) | prompt id to playback receipt; there is no prompt text catalog and no TTS yet | spoken replies |
| Clock (`clock.v1`) | `checks/CallRuntime.cs`, a virtual clock that sends `SILENCE_TICK`, `SPEECH_DONE` (playback receipts carry tokens; stale tokens are ignored), `TALK_TIMEOUT`, transfer legs and hang-ups | real time |

Rules that hold everywhere: models only propose a typed event, the StateSmith machines decide every reply and effect, a partial turn never commits anything (it returns `Pending`), an unclear final turn latches a review hold, and a direct stop always wins.

Open pull requests that matter:
- #10 reads answers against the question asked and adds Opening and Qualify (11 questions: name, homeowner, utility, solar, panel ownership, bill, roof type, roof condition, shade, bills current, credit).
- #11 is the best Mind so far: question-aware word rules, a safety word scan, then Needle with the question's own label set (`C1+r`). On 4,412 held-out lines: 76.1% correct, 18.2% re-ask, 3.0% wrong, 90.6% safety recall. 18 ms mean and 92 ms p95 per line on CPU.
- #12 is faster turns (4 threads per Needle call).

Example lines from the machines (`scenarios/*/README.md`): "One moment, I'll connect you.", "Thanks for your time. Have a good day.", "I'll call you back Tuesday afternoon. Does that work?". The disclosures are a fixed opening: company, sales purpose, that the caller is an AI, the recording notice, how to opt out, an anti-phishing line. Talking over a part replays it, and the third interruption gives up.

Owner preferences: zero warnings, no code comments, plain names, tests for everything, small reviewed steps, never `--force`.

## Gemini facts checked on 2026-12-11

Checked against the AI Studio docs and a live `models.list` call with the project's key:

- **Live model:** `gemini-transcribe-live-1` (stable, `bidiGenerateContent` only). Its predecessor is `gemini-3.5-transcribe-live`.
  - Endpoint: `wss://generativelanguage.googleapis.com/ws/google.ai.generativelanguage.v1beta.GenerativeService.BidiGenerateContent`.
  - Setup: `model: "models/gemini-transcribe-live-1"`, `generationConfig.responseModalities: ["TEXT"]`, `inputAudioTranscription: {languageCodes: [...], customVocabulary: [...up to 1,000 strings], mode: "VERBATIM" | "SMART"}`.
  - Audio: `{"realtimeInput": {"audio": {"data": <base64>, "mimeType": "audio/pcm;rate=16000"}}}`. It takes raw 16-bit little-endian mono PCM at 16 kHz or 8 kHz (`audio/pcm;rate=8000`). Advice: 100 ms chunks.
  - End of stream: `{"realtimeInput": {"audioStreamEnd": true}}`.
  - Output: `serverContent.interimInputTranscription.text` (interim) and `serverContent.inputTranscription.text` (final, with `languageCode`). In SMART mode the final text is cumulative.
  - VAD is server side by default. "Hybrid VAD": keep server VAD and send `audioStreamEnd` when a local VAD hears silence, so the server finalizes at once. Manual mode turns automatic activity detection off and uses `activityStart` / `activityEnd`.
  - Not supported in live: word timestamps, diarization (400).
- **Limits:**
  - At most 10 minutes per continuous transcription session.
  - The server sends `goAway` (with `timeLeft`) before a planned disconnect.
  - With no input for 120 s after setup it closes with 1008 and sends no `goAway`.
  - Session resumption (`sessionResumption.handle`, `sessionResumptionUpdate.newHandle`, valid 2 h) is documented for the Live models. The docs do not say whether it works for the transcription model.
- **Ephemeral tokens:** `POST v1beta/auth_tokens` creates a token that can be locked to a model and config with `liveConnectConfig` constraints. Defaults: `uses` 1, `expireTime` 30 min, `newSessionExpireTime` 1 min. A browser then connects to `...BidiGenerateContentConstrained?access_token=...`.
- **Batch model:** `gemini-transcribe-1` (stable; `models.list` shows `generateContent`; the docs show `client.interactions.create` with `transcription_config`).
  - Up to 8 hours of audio per request.
  - Diarization up to 15 minutes and 8 speakers.
  - Word timestamps.
  - SMART mode.
- **Prices:**
  - Live: about $0.0064 per audio minute.
  - Batch: about $0.0032 per minute.
  - Both models have a free tier. On it, content is used to improve Google's products. On the paid tier it is not.
- **TTS models reachable with the key:** `gemini-3.8-flash-tts`, `gemini-3.8-flash-lite-tts` (both `generateContent`), and `gemini-3.1-flash-tts-preview`. Docs mention streaming output.
- **Other Live models (speech to speech):** `gemini-4-live`, `gemini-3.8-live`. These are not wanted for the Mind or the Brain: the machines must stay in charge of every reply.

## What exists to deploy on

- The Linux dev PC.
- the office server, a NixOS laptop on the office LAN. It serves another web app with TLS from Let's Encrypt (DNS-01 through Cloudflare) under the owner's domain, has an Aspire dashboard, and is LAN-only by the owner's choice.
- A Cloudflare account (DNS for the owner's domain, a TURN key).
- An NVIDIA RTX 3060 box that runs local TTS services on demand.

The only Gemini key on hand is on the free tier. Enabling billing is the owner's decision.

## What your plan must answer

1. Components and where each runs (browser, server, Google). Languages and frameworks. How the web app reuses the C# seams without forking the machines.
2. The audio path, step by step:
   - capture (AudioWorklet, sample rate, echo cancellation, noise suppression, gain control);
   - framing;
   - browser-to-server transport (WebSocket or WebRTC, and why);
   - the server's relay to Gemini Live;
   - backpressure;
   - a phone-quality 8 kHz mode.
   - Whether the browser should ever talk to Gemini directly with an ephemeral token, and why or why not.
3. Turn-taking:
   - endpointing (server VAD, local VAD, hybrid);
   - interim versus final text;
   - when the Mind runs;
   - barge-in during prompts (the disclosure talk-over rules);
   - echo;
   - what replaces Whistle's word probability as the quality signal.
4. A latency budget from the end of the caller's speech to the first reply audio, with target numbers (median and p95), where each millisecond goes, and how it is measured in production.
5. The 10-minute limit: how to rotate sessions with no lost or duplicated words; what to do on `goAway`, on 1008, on a dropped socket, on 429 or 5xx; whether to rely on resumption; and the fallback when Gemini is down.
6. Spoken replies:
   - a prompt catalog (text per prompt id, with slots);
   - which TTS and why;
   - pre-rendering versus runtime synthesis;
   - streaming;
   - playback receipts that become `SPEECH_DONE` with the right token;
   - stopping playback on barge-in.
7. Error handling: every failure (mic denied, network loss, Gemini errors, TTS failure, Needle failure, server restart, slow client) and what the caller hears. The safe default of the call.
8. Security and privacy:
   - keys;
   - user authentication;
   - abuse and cost caps;
   - origin checks for WebSockets, CSP and TLS;
   - consent and AI and recording notices;
   - retention;
   - logs without transcripts;
   - enforcing "paid tier only for real call audio";
   - speech that tries to inject instructions.
9. Deployment: the target, containers, configuration, observability (OpenTelemetry), scaling, cost per call minute, and a rollout order.
10. Testing:
    - unit tests;
    - a fake Gemini Live server for deterministic tests;
    - recorded sessions;
    - browser end-to-end with a fake microphone;
    - load tests;
    - an ASR comparison of Gemini Live, Gemini Transcribe 1, Whisper and Whistle on 16 kHz and 8 kHz audio.
11. Milestones in build order, each with an acceptance check. Then the risks, and the open questions only the owner can answer.

Be concrete. Mark anything you are not sure the APIs support. Markdown, at most about 2,500 words.
