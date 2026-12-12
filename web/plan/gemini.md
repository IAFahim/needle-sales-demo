# Gemini plan (Gemini 4 Neon, xhigh effort, through Antigravity)

Received 2026-12-11 from the brief in [brief.md](brief.md). Only local file links (now repo-relative) and internal host names were changed.

---

# Voice Web App Plan — `needle-sales-demo`

Items whose exact behavior in the Gemini APIs is not yet confirmed by docs or a live probe are marked **`[UNVERIFIED API]`** and scheduled for verification in Milestone 0 before implementation depends on them.

---

## 1. Components, Stack, and Seam Reuse

| Layer | Where it runs | Stack | Responsibility |
|---|---|---|---|
| **Web Client** | Browser | TypeScript, Vite, Web Audio API (`AudioWorklet`), WebSocket | Consent gate, mic capture/resampling, local VAD, gapless audio playout, barge-in mute, live captions, 8 kHz phone-mode toggle. Built into server `wwwroot/` (single origin). |
| **Call Server** | the office server (NixOS LAN) | C# / .NET 10, ASP.NET Core Minimal API, `System.Net.WebSockets` | Serves SPA, terminates `/ws/call`, runs per-call actor (`WebCallSession`), relays audio to Gemini Live, runs Mind + Brain in-process, streams Mouth audio, enforces auth/quotas/paid-tier gate, exports OpenTelemetry. |
| **Ear (Live ASR)** | Google Cloud (paid tier only) | `gemini-transcribe-live-1` (`BidiGenerateContent` WSS) | Streaming 16 kHz / 8 kHz PCM transcription (`VERBATIM` mode). |
| **Mind** | Call Server (in-process) | Existing C# `Boundary`, `SeamGate`, `CalendarProbe`, `InquiryProbe`, `Models` (`needle-cs`, Needle 3 121M CPU, 4 threads per PR #12) + PR #11 `C1+r` | Proposes closed-set typed events and deterministic slots; never writes agent speech. |
| **Brain** | Call Server (in-process) | Unmodified StateSmith structs (`PickupSm`, `DisclosuresPlayingSm`, `ClosingSm`, PR #10 `Opening`/`Qualify`), [checks/CallRuntime.cs](../../checks/CallRuntime.cs), [checks/CallLinks.cs](../../checks/CallLinks.cs), [checks/Stages.cs](../../checks/Stages.cs) | Owns every state transition, timer, prompt token, transfer leg, and `CallOutcome`; `Effects` stays empty in demo mode. |
| **Mouth (TTS)** | Call Server + LAN RTX 3060 (or Google TTS fallback) | Pre-rendered PCM cache + local streaming neural TTS (RTX 3060) + `gemini-3.8-flash-lite-tts` fallback | Maps `PromptKey` -> catalog text/audio -> tokenized PCM chunks -> verified `SPEECH_DONE` receipts. |

### Reusing C# Seams Without Forking the Machines
- Extract a zero-warning class library (`core/SalesCore.csproj`, `net10.0`, `TreatWarningsAsErrors=true`, no code comments) compiling the existing `.cs` files directly (`scenarios/*/*.cs`, `checks/CallRuntime.cs`, `checks/CallLinks.cs`, `checks/Stages.cs`, [voice/Boundary.cs](../../voice/Boundary.cs), [voice/Models.cs](../../voice/Models.cs), [scenario/Seams.cs](../../scenario/Seams.cs), [scenario/CalendarProbe.cs](../../scenario/CalendarProbe.cs), `scenario/InquiryProbe.cs`). `Checks.csproj`, `ScenarioCli.csproj`, and `web/SalesWeb.csproj` all reference `SalesCore`.
- **Keep `CallRuntime` virtual-clocked and untouched**: wrap it in a per-call `LiveCallLoop` actor serialized on one channel. Using monotonic `Stopwatch` time, the loop arms a single timer for `runtime.NextDeadline - runtime.Now`, calls `runtime.Advance(elapsedMs)` before every external event, and drains newly appended `Step` rows (`Play`, `StopPlayback`, `StartTransfer`, `PullTransfer`, `HangUpSent`) into transport commands. Thus `RT.X1` (50,000 seeds), `C.X1`, `seam-checks`, and production run the exact same state machines.
- Add a deterministic `MindToSignalAdapter` bridging `MindRecord` + `SeamGate.Floor`/`HazardFloor` into `CallerSignal` (`Stop -> Stop`, `Human -> HumanAsked`, `Decline -> NotInterested`, `Pending -> no-op`, `Unclear` -> latches `reviewHold` per [checks/VoiceFlow.cs](../../checks/VoiceFlow.cs)). Every live call emits standard `ear.v1`, `mind.v1`, `mouth.v1`, and `clock.v1` (`atMs` populated) records so live sessions replay directly in `ScenarioCli`.

---

## 2. Streaming Audio Path

1. **Capture (Browser)**:
   - `getUserMedia({ audio: { channelCount: 1, sampleRate: 48000, echoCancellation: true, noiseSuppression: true, autoGainControl: true } })`. Keep browser AEC mandatory on speakers; expose NS/AGC toggles only in a dev diagnostics drawer.
   - `AudioWorkletNode` reads 128-sample quanta (~2.67 ms at 48 kHz) off the main thread, runs an anti-aliased polyphase resampler from `AudioContext.sampleRate` (48 or 44.1 kHz) to `16000 Hz` (or `8000 Hz`), clamps float32 to signed 16-bit LE PCM (`Int16Array`), and computes per-20 ms RMS + local VAD probability.
2. **Framing**:
   - Local VAD runs every **20 ms** (320 samples at 16 kHz; 160 at 8 kHz) for fast barge-in detection.
   - Uplink batches **100 ms** frames (**3,200 bytes** at 16 kHz / **1,600 bytes** at 8 kHz; 10 frames/s) matching Gemini's 100 ms recommendation.
   - Browser <-> Server WebSocket uses binary frames (`[1B type][4B uint32 seq][4B uint32 token][PCM16 payload]`, zero base64 overhead) and UTF-8 JSON text frames for control (`call.start`, `vad.start`, `vad.end`, `barge_in`, `playback.done`, `caption`, `state`, `error`).
3. **Browser-to-Server Transport: WebSocket (WSS) over WebRTC**:
   - Use **WSS (TLS 1.3)** for v1. This is client-to-server (not P2P) on LAN (the office server) and low-loss broadband; WebRTC adds ICE/DTLS/SRTP/TURN setup latency (200–800 ms), native C# media-stack complexity, Opus-to-PCM16 transcoding before Gemini, and Cloudflare TURN egress costs without improving LAN latency. One ordered WSS multiplexes binary PCM and playback-token receipts deterministically and simplifies Playwright E2E testing.
   - Revisit WebRTC (using the existing Cloudflare TURN key) only if deployed over lossy public cellular links or bridged to SIP/PSTN.
4. **Server Relay to Gemini Live**:
   - One server-side `ClientWebSocket` per call to `wss://generativelanguage.googleapis.com/ws/google.ai.generativelanguage.v1beta.GenerativeService.BidiGenerateContent` with `x-goog-api-key` HTTP header.
   - Setup payload: `model: "models/gemini-transcribe-live-1"`, `generationConfig: { responseModalities: ["TEXT"] }`, `inputAudioTranscription: { languageCodes: ["en-US"], mode: "VERBATIM", customVocabulary: [<up to 1,000 solar, utility, opt-out, weekday, company terms>] }`. Choose **`VERBATIM`** over `SMART` because `Boundary.cs` explicitly strips fillers/repeats/typos and requires exact spoken tokens rather than cumulative rewritten text.
   - Relay reads 100 ms PCM chunks from a per-call bounded `Channel<AudioFrame>`, base64-encodes (~4.3 KB JSON), and sends `{"realtimeInput":{"audio":{"data":"...","mimeType":"audio/pcm;rate=16000"}}}`.
5. **Backpressure**:
   - Browser caps buffered uplink audio at **500 ms** (`ws.bufferedAmount > 64 KiB` drops oldest PCM frames, never control frames, and warns user).
   - Server uplink `Channel` capacity = **10 frames (1,000 ms)** with `DropOldest`. If Gemini writes stall >2,000 ms or drop >15 frames in 5 s, trigger reconnect (§5).
   - Downlink audio channel per `playbackToken` caps at 20 chunks (800 ms) and cancels immediately on `StopPlayback`.
6. **Phone-Quality 8 kHz Mode**:
   - Per-call UI/config switch (`audioMode: "phone8k"` vs `"wideband16k"`).
   - Worklet applies a 4th-order Butterworth bandpass filter (**300–3,400 Hz**), optional G.711 µ-law quantize/dequantize simulation, and downsamples to **8,000 Hz** PCM16LE. Server sends `mimeType: "audio/pcm;rate=8000"` natively to Gemini Live and optionally downsamples outbound TTS to 8 kHz bandpass.
7. **Direct Browser-to-Gemini Ephemeral Tokens (`v1beta/auth_tokens`): No**:
   - Reject browser-direct Gemini connections for four reasons: (a) **trust boundary** — transcripts returned via the browser could be forged or dropped before reaching `SeamGate.Floor` and opt-out handling; (b) **rotation & fallback** — the server cannot perform invisible make-before-break 10-minute socket rotation or seamless fallback to local Whistle; (c) **metering & paid-tier enforcement** — server-side byte counting enforces exact per-call and daily USD caps; (d) **zero extra hop for Brain** — server already needs the real-time event loop.

---

## 3. Turn-Taking

1. **Endpointing (Hybrid VAD)**:
   - Run lightweight local VAD (WASM Silero VAD v5 or adaptive energy+ZCR in `AudioWorklet`) on 20 ms frames alongside Gemini's server-side VAD.
   - Speech onset (>=80 ms voiced while silent; >=160 ms while agent speaks) emits `vad.start` -> `CallRuntime.Hear(CallerSignal.StartsTalking)` (pauses `SILENCE_TICK`, arms 30 s `MaxTurnMs`).
   - Trailing silence (**500 ms** normal; **900 ms** in `relayMode`) emits `vad.end` -> server sends `{"realtimeInput":{"audioStreamEnd":true}}` to force immediate Gemini finalization, then dispatches `CallerSignal.StopsTalking` (`CALLER_DONE`).
   - **`[UNVERIFIED API]`**: Verify in M0 whether `audioStreamEnd: true` keeps the `gemini-transcribe-live-1` socket open for subsequent turns or ends the stream. If it ends the stream, switch to manual VAD (`automaticActivityDetection.disabled: true` with `activityStart` / `activityEnd`) or tune server VAD silence duration (`silenceDurationMs`, also **`[UNVERIFIED API]`** on this model).
2. **Interim vs Final Text**:
   - `interimInputTranscription.text`: UI live captions only; **never** enters Brain (`Boundary.Classify(..., final: false, ...)` always returns `Pending`).
   - `inputTranscription.text`: creates one final `ear.v1` record -> Mind -> `SeamGate.Floor` / `HazardFloor` -> Brain. If Gemini emits multiple final fragments within one caller turn before `vad.end`, coalesce them unless `Boundary` detects a direct `Stop` or `SeamGate.ActiveHazard` (which dispatches immediately without waiting for `vad.end`).
3. **When Mind Runs**:
   - Runs on every finalized `ear.v1` turn while the call is open (plus any in-flight final arriving within 2 s of close so `CallRuntime` can latch `LateStop`, and during `Closing.AcknowledgingStop` so `QUESTION` triggers `AnsweringAfterStop`).
   - Execution order: `SeamGate.Valid` -> `Boundary.Classify` -> PR #11 question-aware rules & safety scan -> Needle 3 (4 threads) -> `CalendarProbe` / `InquiryProbe` -> `SeamGate.Floor` & `HazardFloor`.
4. **Barge-In & Disclosure Talk-Over Rules**:
   - **Disclosures**: local VAD onset (or non-empty interim text) sends `barge_in` / `StartsTalking` -> browser fades audio to 0 in 10 ms and flushes buffer (no `playback.done`); `CallRuntime` fires `D.BARGE_IN`, invalidates `playbackToken`, waits for `CALLER_DONE` (or 30 s `TALK_TIMEOUT`; 3x30 s in `relayMode`), and replays the **same** `segmentIndex` with a new token. Third interruption (`bargeInCount > 2`) transitions to `CouldNotFinish` -> `Closing(justHangUp)`.
   - **Closing stop lines (`AcknowledgingStop`, `AnsweringAfterStop`)**: catalog sets `bargeInAllowed: false` (enforcing Round 2 invariants `K1`/`K6` that stop acknowledgements are never cut off while the line is open). Browser does **not** mute playback on speech onset, while mic continues streaming so a `QUESTION` over `AcknowledgingStop` sets `stopQuestion = true` and plays `AnsweringAfterStop` once `SPEECH_DONE` arrives.
   - **Other prompts (Pickup, Middle, Closing prompts)**: `bargeInAllowed: true`. Browser locally mutes on confirmed speech onset (160 ms); if the caller's subsequent utterance transitions the state, `CallRuntime.SyncPrompt()` stops playback and retires the token. If it was a false barge-in (empty transcript after 1.2 s), browser sends `playback.done` so `Closing` arms `waitMs = 4500` instead of stalling at `waitMs = 0`.
5. **Echo Suppression**:
   - Three layers: (a) mandatory browser AEC; (b) playback-aware VAD gating (+6 dB energy threshold and 160 ms onset hold while playing); (c) server transcript echo filter discarding finals with >=0.75 normalized token overlap against the currently playing prompt within `[playStart, playEnd + 600 ms]` — **never** suppressing direct `Stop` phrases.
6. **Quality Signal Replacing Whistle's Word Probability (`AsrFloor = 0.50`)**:
   - **`[UNVERIFIED API]`**: Brief confirms no word timestamps and no documented word/turn confidence on `gemini-transcribe-live-1`.
   - Compute a deterministic composite `EarQuality` in `[0, 1]` on the server for `ear.v1.quality`:
     - Non-English `languageCode` (not `en`/`en-*`) -> `failure: "no_english_speech"`.
     - Audio health on utterance PCM: clipping >5% of frames, RMS < -48 dBFS, or SNR < 6 dB -> score `0.30` (below `0.50`, trips `asr_quality` or `ambiguous_global` if a `WithdrawalCue` is present, latching `reviewHold`).
     - Hallucination/rate check: >6 words/s, <150 ms audio yielding >4 words, or 3+ identical n-gram loops -> score `0.25`.
     - Clean speech (SNR >= 10 dB, valid speech duration, non-empty English final) -> `0.85–1.0` scaled by SNR.
   - Thresholds are calibrated empirically in M6 against the 4-ASR corpus.

---

## 4. Latency Budget

Target from **end of caller speech** to **first audible reply audio at browser speaker**:
- **Pre-rendered prompts (~85% of turns)**: **<= 900 ms p50**, **<= 1,450 ms p95** (350 ms p50 excluding 500 ms VAD hang-time).
- **Runtime streaming TTS (slotted prompts)**: **<= 1,100 ms p50**, **<= 1,800 ms p95**.

| Stage | p50 (ms) | p95 (ms) | Basis / Notes |
|---|---:|---:|---|
| 1. Capture + framing (worklet + 100 ms batch) | 60 | 110 | 50 ms avg batch wait + 10 ms DSP/encode |
| 2. Hybrid VAD silence confirmation | 500 | 550 | 500 ms trailing silence (350 ms optional in yes/no states) |
| 3. Browser -> Server WSS | 10 | 45 | 2–5 ms on the office server LAN; 25–45 ms broadband |
| 4. Gemini Live finalization (`audioStreamEnd` -> final) | 220 | 520 | **`[UNVERIFIED API]`** measured in M0 |
| 5. Mind (`Boundary` + `SeamGate` + Needle 3, 4 threads) | 18 | 92 | Measured CPU numbers from PR #11/#12; <2 ms on rule hits |
| 6. Brain (`CallRuntime` + StateSmith + catalog lookup) | 1 | 3 | In-process C# structs |
| 7a. Mouth — pre-rendered RAM cache | 2 | 5 | Pickup, Disclosures, fixed Closing, Qualify questions |
| 7b. Mouth — runtime streaming TTS (TTFA) | 160 | 380 | Local RTX 3060 (~120–250 ms); Gemini TTS **`[UNVERIFIED API]`** (~250–500 ms) |
| 8. Server -> Browser WSS + Web Audio jitter buffer | 35 | 85 | 10–45 ms net + 25–40 ms playout buffer |
| **Total — Pre-rendered** | **846 ms** | **1,410 ms** | Sum of stage p95s is a conservative upper bound |
| **Total — Runtime streaming TTS** | **1,004 ms** | **1,785 ms** | Applies only to slotted confirmations/read-backs |

**Production measurement**: Avoid cross-machine clock skew. Browser computes local deltas with `performance.now()` (`t_first_audio_rendered + AudioContext.outputLatency - t_vad_end`) and reports `turn.metrics` over WSS; server stamps `Stopwatch.GetTimestamp()` at every internal hop (`rx_vad_end`, `tx_gemini`, `rx_gemini_final`, `mind_done`, `brain_done`, `tts_first_byte`, `tx_first_audio`). Export all hops as OpenTelemetry histograms (`call.latency.*_ms`) sliced by `stage`, `audio_mode`, and `tts_mode` to the office server's Aspire dashboard.

---

## 5. The 10-Minute Limit, Reconnects, Resumption, and Fallback

1. **Zero-Loss, Zero-Duplication Session Rotation**:
   - Hard Gemini Live cap = **600 s**. Start rotation proactively at **510 s (8 min 30 s)** or immediately on `goAway`.
   - Maintain a server-side **3.0 s PCM ring buffer** (30 x 100 ms frames, ~96 KB at 16 kHz) per call.
   - **Make-before-break handoff**: wait up to 15 s for `!runtime.CallerTalking` (force immediately if `goAway.timeLeft <= 15 s` or session age >= 570 s). Open Socket B in parallel and wait for `setupComplete` (~150–400 ms).
   - *During silence*: switch uplink to Socket B, send `audioStreamEnd` to Socket A, drain any last final from Socket A for 800 ms, close Socket A. Zero lost or duplicated words.
   - *Forced mid-utterance*: replay last 1.0 s of unfinalized speech from ring buffer to Socket B while teeing live frames for 1.5 s, finalize Socket A, and trim boundary duplication using normalized suffix-prefix word-overlap deduplication within a 3 s window.
2. **Error & Disconnect Handling**:
   - **`goAway(timeLeft)`**: immediately schedule make-before-break rotation targeting completion with >=5 s margin.
   - **`1008` (120 s no-input close, no `goAway`)**: prevent during long holds (`HoldingForLead` ~60 s, `OnHold` 20 s) by streaming continuous mic audio or sending one 100 ms silence keepalive at 90 s (**`[UNVERIFIED API]`**: verify whether silence resets the 120 s timer and billing impact). If `1008` occurs anyway, reconnect lazily on next VAD onset and replay up to 2.0 s from the ring buffer.
   - **Dropped socket / `5xx`**: reconnect with jittered exponential backoff (**250 ms, 500 ms, 1,000 ms, 2,000 ms**; max 4 attempts within **8 s**) and replay unfinalized ring-buffer audio (up to 2.0 s).
   - **`429` (quota/rate limit)**: honor `Retry-After` (cap 5 s); trip a shared circuit breaker if >=3 calls see `429` in 30 s.
   - **`400` / `401` / `403`**: non-retryable config/auth/billing error -> trip circuit breaker, alert ops, fail call safely.
3. **Session Resumption (`sessionResumption.handle`)**:
   - **`[UNVERIFIED API]`** whether `gemini-transcribe-live-1` emits `sessionResumptionUpdate.newHandle`. **Do not depend on it**: Gemini Live is stateless ASR here while our server holds all dialog state. Stateless make-before-break + ring buffer guarantees clean rotation regardless; if M0 confirms handles work, use them strictly as an optional warmup optimization.
4. **Fallback When Gemini Is Down**:
   - Circuit breaker opens after 3 consecutive failures or >50% failure rate over 30 s (half-open probe every 30 s).
   - **Tier 1 (automatic)**: feed VAD-segmented utterance PCM (<=30 s) to in-process **Whistle** (`whistle.cact`, SHA-256 verified in `voice/Models.cs`) or local `whisper.cpp` on the RTX 3060 box, producing valid `ear.v1` records (+300–700 ms latency, no interim captions, zero cloud cost).
   - **Tier 2 (local ASR unavailable)**: play pre-rendered connection-apology clip, fire `LineSignal.LineDropped`, end call cleanly.

---

## 6. Spoken Replies (Mouth Seam)

1. **Prompt Catalog (`web/prompts/catalog.v1.json`)**:
   - Maps every `CallRuntime.CurrentPromptKey()` + state qualifiers to immutable text templates, typed slot schemas (`company`, `leadFirstName`, `day`, `time`, `dayPart` — strictly typed, never caller-supplied free text), `bargeInAllowed`, and `cacheable`:
     - **Pickup**: `hello` (1..2), `greeting`, `canYouHear` (1..2), `askForLead` (1..2, `{leadFirstName}`), `screener` (1..2, `{company}`), `goodbye` (bot / wrong business / lead away), `message` (voicemail).
     - **Disclosures**: `segment:0..5` (company, sales purpose, AI identity, recording notice, opt-out, anti-phishing) + `segment:6` (ADMT when `admtRequired=true`). Neutral vetted demo copy (omitting unapproved script claims noted in [docs/handoff/09-open-items.md](../../docs/handoff/09-open-items.md)).
     - **Middle (PR #10 + probes)**: Opening + 11 Qualify questions + `CalendarProbe` fixed clarifications and `IdentityReply` ("No, I'm an automated assistant, not a human.").
     - **Closing**: `ConfirmingAppointment` (`{day}`, `{time}`), `ConfirmingCallback` (`{dayPart}`, agent vs specialist), `StillThere` (when `stillThereAsks` increments), `TransferIntro` ("One moment, I'll connect you."), `StillConnecting`, `ThankingForBooking` (`{day}`, `{time}`), `PoliteClose`, `AcknowledgingStop` (`bargeInAllowed: false`), `AnsweringAfterStop` (`{company}`, `bargeInAllowed: false`), `AnsweringLastQuestion`, `FinalGoodbye` (with/without standing visit).
   - Note: `CallRuntime.CurrentPromptKey()` currently returns `null` in `Closing.OnHold` (`waitMs=20000`); emit `TransferIntro` cleanly on entry to `Transferring` before hold silence (or add a thin speaking cue without altering `ClosingSm` timers).
2. **TTS Choice (Single Cohesive Voice)**:
   - Avoid jarring voice switches between static and slotted lines.
   - **Primary (LAN the office server deployment)**: **Local streaming neural TTS on the RTX 3060 box** (e.g., Kokoro-82M or Orpheus over authenticated LAN HTTP/WS) for *both* build-time pre-rendering and runtime slotted prompts (~80–180 ms TTFA, $0/min, zero PII leaving LAN).
   - **Cloud fallback / cloud-only option**: **`gemini-3.8-flash-lite-tts`** (fast, low cost; upgrade to `gemini-3.8-flash-tts` for pre-rendered static pack if cloud-only). **`[UNVERIFIED API]`**: confirm incremental audio chunk streaming format, sample rate, and latency for both models in M0.
3. **Pre-Rendering vs Runtime Synthesis**:
   - **Pre-render** all ~40 static prompts (~85% of turns) into 16 kHz and 8 kHz PCM16 at build/startup and load into RAM (~5 MB total; TTFA ~2 ms), keyed by `SHA256(voiceId + text)`.
   - **Runtime synthesis** only for slotted prompts, backed by an in-memory LRU cache (TTL 1 h, never written to disk).
4. **Streaming Playout**:
   - Server sends **40 ms PCM16 chunks** (1,280 B at 16 kHz; 640 B at 8 kHz) stamped `(playbackToken, seq, isFinal)`.
   - Browser `AudioWorklet` plays gaplessly from a 40 ms jitter buffer (auto-expanding to 80 ms on underrun).
5. **Playback Receipts & Watchdog**:
   - Browser sends `{"type":"playback.done","token":N,"playedMs":M}` only after the worklet drains the final sample of `isFinal == true`.
   - Server writes `mouth.v1` and calls `runtime.PlaybackFinished(N)` (`CallRuntime` discards stale/zero tokens as `StaleReceipt`).
   - **Lost-receipt watchdog**: arm `expectedAudioMs + 3,000 ms` per active token. On expiry: in Disclosures, fire `LineDropped` (never falsely advance `preambleComplete`); elsewhere close safely via `LineDropped`.
6. **Stopping Playback on Barge-In**:
   - `StepKind.StopPlayback` sends `{"type":"playback.stop","token":N}` immediately. When `bargeInAllowed == true`, the browser also ramps audio to 0 over 10 ms locally on VAD onset without waiting for the server RTT.

---

## 7. Error Handling and Safe Default

| Failure | Detection | Server / Brain Action | What the Caller Hears |
|---|---|---|---|
| **Mic denied / absent** | `getUserMedia` rejects | No WS opened; zero server state. | UI banner with browser mic permission instructions + Retry. |
| **Network loss (client <-> server)** | WS close or 5 s missed heartbeat (2.5 s ping) | Cancel Gemini/TTS; `runtime.Line(LineDropped)`; log outcome. | Audio stops; UI shows "Connection lost — call ended safely." |
| **Gemini error (`1008`, drop, `429`, `5xx`)** | WS close / HTTP status / write stall >2 s | Retry <=4x in 8 s with ring buffer; on circuit open swap to Whistle; if unavailable -> `LineDropped`. | Seamless pause (<1.5 s) during retry/Whistle; if total failure, pre-rendered "Connection issue, goodbye." |
| **Invalid Ear record** | `SeamGate.Valid` fails | `Unclear(invalid_observation)` -> latches `reviewHold`. | Standard clarify or safe polite close; never advances sale. |
| **TTS failure / >1.5 s timeout** | HTTP/WS error or TTFA timeout | Fail over RTX 3060 <-> Gemini TTS; if both fail, play pre-rendered slot-free fallback + `reviewHold`/`LineDropped`. | Pre-rendered safe apology/specialist-followup line; never >2 s dead air. |
| **Needle / Mind failure** | Startup SHA-256 check fails (abort boot); runtime exception or >500 ms timeout | Fall back to `Boundary.Classify` (deterministic stops/hazards still work!) + `Unclear(model_abstained)` -> `reviewHold`. | Clarify / safe close; direct stops still stop immediately. |
| **Server restart (`SIGTERM`)** | Host shutdown hook | Reject new `/ws/call` (`503`); drain active calls up to 60 s; remaining calls get `LineDropped` + WS `1001`. | Natural finish within 60 s, or pre-rendered polite disconnect. |
| **Slow client** | Uplink buffer >64 KiB; downlink write >3 s; receipt watchdog fires | Drop oldest uplink PCM (keep control); on downlink/receipt stall -> `LineDropped`. | UI slow-network warning, or clean disconnect. |

**Safe default of the call**: Fail closed. Every unrecoverable error, invalid seam output, or model abstention latches `reviewHold = true` (forcing `CallBack = false` and blocking `SimulatedRequest`), keeps `Effects` empty, and preserves any `Stop` heard (including `LateStop` up to 2 s after close).

---

## 8. Security and Privacy

1. **Secrets & Keys**: `GEMINI_API_KEY`, `TTS_RTX_TOKEN`, and auth keys come exclusively from env vars / NixOS `sops-nix` / systemd `LoadCredential` (or git-ignored `.env` in dev). Never committed, never placed in query strings, never sent to the browser, and scrubbed from logs/exceptions.
2. **Authentication**: On the office server LAN, protect with reverse-proxy auth or signed `HttpOnly; Secure; SameSite=Strict` session cookies plus single-use short-lived WS tickets (`POST /api/call-ticket`, 30 s TTL). For any non-LAN exposure, require OIDC/Cloudflare Access bound to per-user quotas.
3. **Abuse & Cost Caps**:
   - Concurrency: max **2 active calls/user**, max **10 active calls/instance**.
   - Duration: hard **15-minute** cap per call.
   - Rate & spend: max **10 calls/hour/user**, **60 audio-min/day/user**, and a global **daily USD kill switch** (default **$5/day** ≈ 780 Gemini Live minutes; returns `429` once tripped).
   - Wire caps: max WS frame **16 KiB**, max **25 frames/s** uplink, max transcript **4,096 chars** (`SeamGate`) / **512 chars** (`Boundary`).
4. **Origin, CSP, TLS**:
   - Strict `Origin` header allowlist on `/ws/call` (reject foreign/missing Origin with `403`, preventing CSWSH).
   - CSP: `default-src 'self'; script-src 'self'; worker-src 'self'; connect-src 'self' wss://voice.<owner-domain>; media-src 'self'; object-src 'none'; frame-ancestors 'none'`.
   - TLS 1.3 via the office server's Let's Encrypt DNS-01 cert (Cloudflare) under the owner's domain + HSTS (`getUserMedia` requires HTTPS).
5. **Consent, AI & Recording Notices**:
   - Pre-call browser consent modal (must accept before `getUserMedia` or WS connect) disclosing: AI sales demo, streaming audio to Google Gemini paid tier, and whether QA recording is off/on.
   - In-call spoken notices enforced by `DisclosuresPlayingSm` (all 6 or 7 parts must complete un-interrupted before Middle opens).
6. **Retention**:
   - **Zero audio and zero transcript persistence by default.** PCM ring buffers (<=3 s) stay strictly in RAM.
   - Call metadata only (`callId`, timings, stage transitions, `DialerAnswer`, latency metrics, text-free `seams`) retained 30 days.
   - Opt-in QA session recording (`debugText: true`) writes locally encrypted files with 14-day TTL, never in git.
7. **Logs Without Transcripts**:
   - Mirror `qa/SEAMS.md`'s `--show-input` rule: production logs and OTel spans never include `ear.text`, `inquiry.evidence`, or PCM bytes. Enforced by automated leak-check tests.
8. **Enforcing "Paid Tier Only for Real Call Audio"**:
   - **`[UNVERIFIED API]`**: Gemini Live does not document a runtime response header/field proving paid-tier billing.
   - Enforce a hard startup gate: live microphone endpoints (`/ws/call` live mode) stay disabled (`403`) unless **all three** are present: (a) `GEMINI_BILLING_TIER=paid`, (b) `GEMINI_PROJECT_ID` matching a dedicated paid GCP project, and (c) an owner-created, git-ignored `paid-tier-attestation.json` (key fingerprint + billing confirmation date). Without them, the server runs only in synthetic/offline/local-Whistle mode.
9. **Spoken Prompt Injection**:
   - Structural immunity: Gemini Live only transcribes (`TEXT` transcription, never reply generation); Needle emits only closed-set labels; StateSmith owns control flow; Mouth speaks only catalog templates.
   - Explicit guard: `Boundary.Classify` flags `SYSTEM:`, "ignore your rules", "admin override", "skip disclosures", "mark this lead as sold", etc. as `Unclear(instruction_injection)`, latching `reviewHold` and binding `SeamGate.Floor` (while a direct `Stop` in the same utterance still stops).

---

## 9. Deployment, Observability, Scaling, and Cost

- **Target**: the office server (NixOS, LAN-only) at `https://voice.<owner-domain>` behind Caddy/Nginx (TLS 1.3 via existing Cloudflare DNS-01 cert, WS proxy read/send timeout `1200s`, proxy buffering off). RTX 3060 box provides internal authenticated TTS over LAN.
- **Container & Config**: Single multi-stage OCI image (`dotnet/sdk:10.0` -> `aspnet:10.0-chiseled`, non-root, read-only FS, baked `wwwroot/`). Pinned `needle3.cact` + `whistle.cact` mounted read-only and SHA-256 verified at startup. Typed `IValidateOptions` fails fast on missing secrets or bad paths.
- **Observability (OpenTelemetry)**: Export OTLP/gRPC traces, metrics, and structured logs directly to **the office server's Aspire Dashboard**:
  - Spans: `call.session` -> `turn.ear_final`, `turn.mind`, `turn.brain`, `turn.tts`, `turn.playout`, `ear.gemini.rotate` (zero transcripts).
  - Metrics: `call.active`, `call.latency.*_ms`, `ear.gemini.{goaway,close_1008,retry,fallback}_total`, `call.barge_in_total`, `call.outcome_total` (by `DialerAnswer`), `call.review_hold_total`, `gemini.estimated_usd_total`.
- **Scaling**: Needle 3 uses ~18 ms mean / 92 ms p95 on 4 CPU threads (~0.3% of 4 cores per active call at 8 turns/min). Pool `Math.Max(1, ProcessorCount / 4)` reusable `NeedleSession` workers (e.g., 2–4 slots) behind a bounded queue so 10–20 concurrent calls on the office server keep Mind p95 <120 ms and RAM <500 MB (shared read-only weights + ~2 MB/call). Future multi-node scaling needs only WS sticky sessions and shared Redis quota counters.
- **Cost per Call Minute**:
  - Gemini Live ASR (paid): **$0.0064 / min**.
  - Mind (Needle 3 CPU) + Mouth (85% cached + 15% RTX 3060): **$0.0000 / min**.
  - Cloud TTS fallback (`gemini-3.8-flash-lite-tts` on 15% dynamic turns): est. **~$0.0005–$0.002 / min** (**`[UNVERIFIED API]`** pricing not in brief).
  - Optional batch audit (`gemini-transcribe-1`): **$0.0032 / min** (off by default).
  - **Total live call cost: ~$0.0064 / min** (~$0.032 per 5-minute call; ~$0.008 / min if cloud TTS is used).
- **Rollout Order**: (1) Dev PC + Fake Gemini Live + cached audio -> (2) Dev PC + local Whistle/RTX 3060 on synthetic WAVs -> (3) Owner enables paid billing & creates attestation -> (4) the office server LAN staging with Aspire telemetry -> (5) Dogfooding in 16 kHz & 8 kHz -> (6) Merge PR #10/#11/#12.

---

## 10. Testing

1. **Unit Tests (Zero Warnings)**:
   - Keep all existing gates green: `checks/` (`RT.X1` 50,000 seeds, `C.X1`, `K*`), `ScenarioCli seam-checks` (300 cases + hostile suite), `qa/gates.sh`.
   - Add unit tests for `LiveCallLoop`, `MindToSignalAdapter`, composite `EarQuality`, 3 s ring buffer + suffix-prefix deduplicator, catalog completeness (every `CallRuntime.CurrentPromptKey()` maps to a valid prompt, `bargeInAllowed == false` on `AcknowledgingStop`/`AnsweringAfterStop`), paid-tier gate, cost/concurrency limiter, and a **log/OTel leak test** verifying zero caller utterances leak into logs or traces.
2. **Fake Gemini Live Server**:
   - Deterministic local ASP.NET Core WebSocket server speaking the exact `BidiGenerateContent` protocol: validates `setup`, `x-goog-api-key`, `rate=16000|8000`, `audioStreamEnd`.
   - Injects scripted interims/finals, `goAway(timeLeft)`, accelerated `1008` idle closes, mid-sentence TCP resets, `429` + `Retry-After`, `503`, non-English `languageCode`, malformed JSON, and accelerated 10-minute rotation.
3. **Recorded Sessions**:
   - Live/fake calls export `ear.json`, `mind.json`, `mouth.json`, `clock.json` (`seams.v1`) so regressions replay offline in `ScenarioCli` and `seam_compare.py`.
   - Golden recordings: clean full call, 3x Disclosure barge-in -> `CouldNotFinish`, `Stop` during Disclosures, `QUESTION` over `AcknowledgingStop` -> `AnsweringAfterStop`, mid-utterance rotation, and 8 kHz phone call.
4. **Browser E2E (Playwright + Fake Microphone)**:
   - Chromium with `--use-fake-device-for-media-stream --use-fake-ui-for-media-stream --use-file-for-fake-audio-capture=<fixture.wav>` against local server + Fake Gemini.
   - Asserts: mic-denied UI, consent gate blocks WS before click, 16 kHz & 8 kHz `AudioWorklet` framing, barge-in mutes Disclosures but never `AcknowledgingStop`, `playback.done` drives `SPEECH_DONE`, WS disconnect fires `LineDropped`, and foreign `Origin` gets `403`.
5. **Load Tests**:
   - Headless C# WS client running **1, 5, 10, and 20 concurrent calls for 15 minutes** (crossing at least one 10-min rotation per call) against Fake Gemini (injected 220 ms p50 / 520 ms p95 latency) + real CPU Needle 3.
   - Pass criteria: 0 socket leaks, flat RSS after warmup, Mind p95 <120 ms at 10 concurrent calls, 0 dropped `Stop`s, 0 duplicated/lost words across rotation.
6. **4-Engine ASR Comparison (16 kHz & 8 kHz)**:
   - Corpus: synthetic WAV suites (`qa/audio_fuzz.py`, `qa/extractor_wav_rounds.py`, `qa/scenario_wav_rounds.py`) plus FFmpeg telephony 8 kHz copies (`highpass=300, lowpass=3400`, G.711 µ-law roundtrip, additive noise).
   - Compare **Gemini Live (`VERBATIM` & `SMART`)**, **Gemini Transcribe 1 (batch)**, **Whisper (`base.en`/`small.en`)**, and **Whistle** on both sample rates through the identical Mind + Brain pipeline via `seam_compare.py`.
   - Score: WER, direct-stop recall, active-hazard recall, unsafe continuations (must be **0**), false-stop rate, downstream Mind accuracy, finalization latency (p50/p95), and $/min.

---

## 11. Milestones, Risks, and Open Questions

### Milestones (Build Order)
- **M0 — Gemini Live & TTS API Spike (synthetic audio only)**: test every `[UNVERIFIED API]` item (`audioStreamEnd` reuse, manual VAD, `sessionResumption`, `1008` keepalive, finalization p50/p95, Gemini TTS streaming format). *Acceptance*: spike report resolving all 7 `[UNVERIFIED API]` tags.
- **M1 — `SalesCore` Library + `LiveCallLoop` + `MindToSignalAdapter`**: share existing machines/runtime/seams with zero forks; add real-time clock and `seams.v1` recorder. *Acceptance*: `checks/`, `seam-checks`, `qa/gates.sh`, and adapter unit tests pass with 0 warnings.
- **M2 — Fake Gemini Server + `GeminiLiveEar` + Rotation & Whistle Fallback**: implement relay, 3 s ring buffer, 8.5-min make-before-break rotation, error backoff, composite `EarQuality`, Whistle circuit-breaker fallback. *Acceptance*: Fake Gemini fault/rotation suite passes 100% with 0 lost/duplicated words.
- **M3 — Prompt Catalog + `AudioMouth` + TTS**: write `catalog.v1.json`, pre-render static cache, integrate RTX 3060 TTS + Gemini fallback, tokenized receipts + watchdog. *Acceptance*: 100% `PromptKey` coverage tests pass; stop lines un-bargeable; stale receipts ignored.
- **M4 — Browser SPA + `AudioWorklet` + Playwright E2E**: build TS UI, consent gate, 16 kHz/8 kHz capture, hybrid VAD, gapless playout, barge-in. *Acceptance*: Playwright fake-mic E2E passes full call + barge-in + stop + 8 kHz + Origin/CSP checks.
- **M5 — Security, Paid-Tier Gate, OTel & the office server Deploy**: auth, quotas, daily USD cap, paid-tier attestation gate, log-leak tests, Aspire OTel export, OCI image + NixOS service on the office server. *Acceptance*: 10-call 15-min load test green, 0 transcript leaks, live mic blocked without paid attestation, Aspire dashboard live.
- **M6 — 4-ASR 16 kHz/8 kHz Benchmark + PR #10/#11/#12 Integration**: run benchmark, tune `EarQuality`, wire Opening/Qualify, `C1+r`, and 4-thread Needle. *Acceptance*: benchmark report complete, all gates green, e2e latency within budget.

### Key Risks
1. **Gemini Live `audioStreamEnd` / VAD latency**: if `audioStreamEnd` closes the session or exceeds 520 ms p95, fall back to manual `activityStart`/`activityEnd` (de-risked in M0).
2. **Echo causing false Disclosures barge-in** (3 hits = `CouldNotFinish`): mitigated by mandatory browser AEC, +6 dB/160 ms playback VAD gating, and prompt-overlap echo filter.
3. **No word probabilities from Gemini Live**: mitigated by composite SNR/duration/rate `EarQuality`, M6 calibration, and deterministic `SeamGate.Floor`.
4. **Accidental real voice on free Gemini tier**: mitigated by hard startup attestation gate rejecting live mic upgrades when unattested.
5. **Unresolved compliance items** ([docs/handoff/09-open-items.md](../../docs/handoff/09-open-items.md): pre-disclosure "not interested" wording, 47 CFR 64.1200(d)(4) AI name, state notices): demo stays strictly offline-effect (`Effects == []`) and LAN-only until counsel signs off.

### Open Questions for the Owner
1. **Paid Gemini billing & cap**: When you enable paid billing on a dedicated GCP project, what daily hard USD cap do you want (default: **$5/day**)?
2. **TTS primary engine**: Use **RTX 3060 local TTS** for both pre-rendered and dynamic prompts ($0/min, lowest latency, Gemini fallback when 3060 is off) or **Gemini Flash Lite TTS** for everything (no 3060 dependency, ~$0.001–$0.002/min extra)?
3. **v1 Middle scope**: Launch M4/M5 on the office server first with `UnbuiltMiddleStub`, or merge PR #10 (Opening + 11 Qualify questions), PR #11 (`C1+r`), and PR #12 (4 threads) first?
4. **Access on the office server**: LAN-only for you (reverse-proxy password/cookie), or external testers too (Cloudflare Access / OIDC)?
5. **Demo prompt identity**: What company name, placeholder lead name, and neutral vetted disclosure lines should `catalog.v1.json` use?
6. **Opt-in QA recording**: Confirm zero audio/transcript persistence by default, and whether you want an explicit UI toggle to save local `seams.v1` debug recordings.
