# Voice web app: the plan

Written 2026-12-11 on branch `claude/voice-web`.

How this plan was made:
- Codex (gpt-6.2-sol) and Gemini (Gemini 4 Neon) each planned from the same [brief](plan/brief.md): [codex.md](plan/codex.md) and [gemini.md](plan/gemini.md).
- Claude (Opus 5.5) compared them in [plan/compare.md](plan/compare.md) and wrote this final version.
- A live API test, [asr-check/](asr-check/), settled the points the docs left open.

## What the API test found (step 2)

Eight public speech clips went to each system at 16 kHz and at phone quality (8 kHz, band-passed and sent through mu-law). Full results: [asr-check/results/2026-12-11.md](asr-check/results/2026-12-11.md).

| System | Word errors, 16 kHz | Word errors, 8 kHz |
|---|---:|---:|
| Gemini Transcribe 1 (batch) | 1.5% | 1.5% |
| Whisper large-v3-turbo (CPU) | 2.4% | 1.9% |
| Gemini Transcribe Live 1, recognition alone | 3.4% | 2.7% |
| Gemini Transcribe Live 1, all clips | 32.5% | 32.0% |

- Live transcripts come back at both rates. Phone quality is as good as 16 kHz.
- The final text arrives a median of 0.2 s after `audioStreamEnd`; the slowest took 0.5 s. With Gemini's own VAD alone, it took about 1 s after the speech ended. So the app sends `audioStreamEnd` itself.
- The gap between the two live rows is one failure, in every one of the 6 complete sessions (three runs):
  - the same clip's final never came;
  - its words arrived glued to the next clip's final;
  - that next clip lost its last words.

  The plan treats this as the main risk to design for (section 5, late finals).
- Google closed 5 live sessions in about half an hour with 1011 "this model is currently experiencing high demand". This was on the free tier. Retries and turn replay (section 7) are not optional.
- The batch model needs API version `v1beta`. On `v1` it answers 404.

## 1. What we are building

A web page where a person plays the homeowner in the solar sales call:
- They click Start and speak.
- Their voice streams to our server, which streams it to Gemini Transcribe Live 1.
- The finished words go through the Mind we already have (the safety rules, Needle 3, the extractors) and then to the StateSmith machines.
- The machines pick the next line. The page plays it as pre-recorded speech.

Nothing in the call has a real-world effect: no bookings, no transfers, no messages. It is still a demo of the call flow, now with a real voice in and out.

## 2. The decisions in one table

| Question | Decision |
|---|---|
| Server | ASP.NET Core on .NET 10, one process. One actor per call. Needle and the machines run in process. |
| Browser | TypeScript, no framework, bundled with esbuild. AudioWorklet for capture and playback. |
| Browser to server | One secure WebSocket on the same origin: binary 20 ms audio frames, JSON control messages. |
| Server to Google | One Gemini Live WebSocket per call, key in the `x-goog-api-key` header, `VERBATIM` mode, English. The browser never talks to Google. |
| Turn ends | Local VAD in the browser. `audioStreamEnd` after 300 ms of silence. The turn is committed after 700 ms of silence. Gemini's own VAD stays on as a backstop. |
| Ten-minute limit | A new Gemini session is opened at a silence from 8:30, at the latest by 9:30. The old one is drained, then closed. Resumption isn't used. |
| Spoken replies | Every line, with every slot value, pre-rendered with Gemini 3.8 Flash TTS in one voice. Checked by ear, shipped as files with SHA-256 sums. |
| When it breaks | Fail closed: no sale step on anything unclear. One quick retry for Gemini, then a polite pre-recorded goodbye. |
| Who can use it | Invited users only, through a signed cookie and a one-use call ticket. One call per user at a time. |
| Real voices | Only once the paid Gemini tier is on and the owner has signed the attestation file. Until then, only the owner's own test account can talk to it. |
| Where it runs | First on the office server, LAN only, with TLS, telemetry going to the Aspire dashboard. Wider access later through Cloudflare Access. |

## 3. Components

```
browser (TypeScript)                server (.NET 10)                        Google
mic -> AudioWorklet -> VAD          /ws/call  -> CallSession actor           gemini-transcribe-live-1
   20 ms PCM16 frames  ===WSS===>      Ear: GeminiLiveEar  ==WSS==>      (one session per call,
   control JSON        <==WSS===       Mind: Boundary, Needle 3, extractors       rotated by 9:30)
speaker <- AudioWorklet <- PCM         Brain: CallRuntime + StateSmith machines
   playback.done receipts              Mouth: prompt pack (pre-rendered audio)
```

Folder layout on this branch:

| Folder | What it holds |
|---|---|
| `web/mind/` | `SalesMind.csproj`. It compiles `voice/Boundary.cs` and `voice/Models.cs` by link, with Needle, the way `SalesVoice` does. It is its own project because those files need nullable annotations on and the machine files need them off. |
| `web/core/` | `SalesCore.csproj`. It compiles the existing machine, runtime and seam files by link (`scenarios/*/*.cs`, `checks/CallRuntime.cs`, `checks/CallLinks.cs`, `checks/Stages.cs`, `scenario/Seams.cs`, `scenario/CaseInput.cs`, `scenario/CandidateMind.cs`, the calendar and inquiry probes, `voice/WavInput.cs`). Nothing is copied, so the existing `checks/` and `scenario/` gates keep testing the same code. Its own code is the live call loop in `Live/`. |
| `web/server/` | The ASP.NET Core app: call sessions, the Gemini Ear, the Mouth, auth, caps, telemetry. |
| `web/client/` | The page and its two AudioWorklets (capture, playback). |
| `web/prompts/` | The prompt catalog (`catalog.v1.json`), the render tool and the audio pack manifest. |
| `web/tests/` | Unit tests, the fake Gemini Live server, Playwright tests, the load test. |
| `web/asr-check/` | The live API test from this plan (step 2). |
| `web/plan/` | The brief, the two outside plans and the comparison. |

**The call loop.** `CallRuntime` keeps its virtual clock and stays untouched. A `LiveCallLoop` owns one runtime per call. It runs on one channel, so events never race:
- Before each event it calls `Advance` with the real milliseconds elapsed, read from a monotonic clock.
- It arms one timer for the runtime's next deadline.
- It turns new `Play`, `StopPlayback`, `StartTransfer` and `PullTransfer` steps into messages for the browser.

So the 50,000-call search `RT.X1` and the live app run the same machines. A check drives one scripted call through the loop and the same signals straight into `CallRuntime`: every play, every stop and the outcome match.

How the loop feeds a turn to the runtime (decided in milestone 1):
- `StartsTalking` goes in when the caller's words are confirmed, not on raw voice activity (section 5).
- At the commit point the caller has been quiet for 700 ms, so `StopsTalking` goes in first and the turn's label after it. A "Hello?" at pickup therefore doesn't count as talking over the first disclosure part.
- A part that would start and stop at the same instant is never sent to the page.

Lines the loop plays itself:
- The middle stub's line and the outage goodbye.
- Their playback tokens start at 2^40, so their receipts can never finish a runtime prompt.
- The middle stub lasts its line plus 1 s, not the runtime's default minute of silence.

Every prompt has a watchdog: no receipt by the clip length plus 2 s, and the line counts as dropped.

**The Mind adapter.** It runs a final turn through the same `SeamGate` gate, floor and hazard floor as the scenario CLI. Then it maps the result to a `CallerSignal` for the stage the call is in at the commit point:

| The Mind says | Pickup | Disclosures, middle | Closing |
|---|---|---|---|
| Direct stop | `Stop` | `Stop` | `Stop` |
| Safety review, an active hazard, cancel, do-not-call policy, service issue, sensitive, unlawful | `HumanAsked`, review hold | the same | the same |
| A person asked for | `HumanAsked` | `HumanAsked` | `HumanAsked` |
| Not interested | `NotInterested` | `NotInterested` | `NotInterested` |
| Any other words | `PersonSpeaks` | nothing: talking over a part already replays it | the Closing reader |

- **The Closing reader** is a closed word list, read only when Needle labelled nothing:
  - The whole turn must be one of its yes, no, other-time or bye phrases.
  - A question mark makes it a question.
  - "Thanks" counts as a bye only while the agent is saying goodbye.
  - "OK" is never a yes. Anything mixed, numeric, poorly heard or longer becomes `PersonSpeaks`, so the machine asks again.
  - It goes once the question-aware Mind of milestone 7 lands.
- **The review hold** latches only on the rows marked above. A plain unclear turn is the machine's to handle, by asking again.
- Every live call can write `ear`, `mind`, `mouth` and `clock` records, so a session replays in `ScenarioCli`.

**The middle of the call.** The first versions run Pickup, the disclosures, the named middle stub, then Closing. In live mode the stub says one plain line ("This part of the call isn't built yet, so let's go to the end."). The demo panel chooses its scripted outcome. Opening and the 11 Qualify questions come in with PRs #10 to #12 (milestone 7).

## 4. The audio path

1. **Consent first.** Nothing touches the mic until the person has read the notice and clicked Start (section 9).
2. **Capture.**
   - `getUserMedia` with echo cancellation, noise suppression and gain control on.
   - The real track settings are recorded per call (settings only, never audio).
   - A capture AudioWorklet resamples from the device rate (44.1 or 48 kHz) to 16 kHz with an anti-alias filter, or to 8 kHz in phone mode, and converts to 16-bit little-endian PCM.
3. **Frames.**
   - Every 20 ms the worklet emits a frame: 640 bytes at 16 kHz, 320 at 8 kHz.
   - Each frame carries a 12-byte header: type, sequence number and capture sample index.
   - The local VAD runs on the same 20 ms frames.
   - The browser keeps 200 ms of audio from before speech starts, so the first syllable is never cut.
4. **To Gemini.**
   - The server groups five frames into one 100 ms message: `realtimeInput.audio` with `audio/pcm;rate=16000` or `rate=8000`, as the docs advise.
   - At an endpoint it sends the partial group at once, then `audioStreamEnd`.
   - The session setup is the one the test used: `models/gemini-transcribe-live-1`, `responseModalities: ["TEXT"]`, `inputAudioTranscription.languageCodes: ["en-US"]`.
   - Up to 1,000 `customVocabulary` terms (the company name, solar words, weekdays) are added only if the test set shows they help.
5. **Backpressure.**
   - Every queue measures its age.
   - Over 250 ms on either uplink, the page shows "connection is slow".
   - Over 500 ms, the current turn becomes invalid: it is never classified, and the caller is asked to repeat.
   - Audio is never dropped inside a turn, because a lost "don't" changes the meaning. Dropping is allowed only in silence.
   - If a queue loses input or a call ends with unhandled speech, the result blocks automated follow-up and requires review. A confirmed Stop remains a Stop.
6. **Phone mode.** One switch per call. The page band-passes 300 to 3,400 Hz and sends 8 kHz. Replies are played band-passed at 8 kHz too, so the whole call sounds like a phone line.
7. **No direct browser-to-Google path.** Ephemeral tokens exist, but the server has to stay the trust boundary:
   - a transcript the browser relays could be forged before the stop rules see it;
   - the 10-minute rotation and the cost meter live on the server.

## 5. Turns

**Two-step endpointing.**
- After 300 ms of local silence the server sends `audioStreamEnd`. Gemini then finalizes quickly: a median of 0.2 s in the test, at most 0.5 s.
- The Mind runs on that final straight away, as a guess.
- The turn is committed only after 700 ms of silence.
- If the caller starts again before then, the guess is dropped and the new words join the same turn. While a final is due, later audio is held on the server rather than sent into the still-pending turn.
- So a pause in the middle of a sentence doesn't split it, and the reply still starts quickly.
- The test showed the Gemini session keeps transcribing after `audioStreamEnd`, so one session serves many turns.

**Interim text** is a live caption on the page and nothing else. It never reaches the Mind.

**Late finals.**
- In every complete test session, one clip's final never arrived after `audioStreamEnd`. It was the same clip each time. Its text turned up glued to the next clip's final, which lost its own last words.
- Live finals carry no timestamps, so text can't be split back into turns afterwards.
- Rule: if a turn's final hasn't arrived 1.5 s after `audioStreamEnd` and words were seen, the turn is unclear and the caller is asked again. With no words, the turn commits as silence, without asking again. If its final is still outstanding, subsequent audio uses a new session. The old session accepts only a direct Stop received during the next 1.5 s, even if the actor processes it later. The response window starts when the actor writes the endpoint. If that write itself times out, the ear marks the turn unclear.
- If the caller resumed while a missing final held their audio and no interim words were seen, replay the complete turn once on the replacement. Do not use an ordinary final from before the replacement endpoint was written. An incomplete or ambiguous replay blocks automated follow-up and requires review.
- After the retirement window, anything sent by the retired session is dropped.
- Each final is fenced by its session generation and assigned to the active local turn. With no active turn, only a direct Stop is acted on.

**Talking over a prompt (barge-in).**
- The playback worklet fades out within 10 ms when the local VAD hears speech. It doesn't wait for the server.
- The machine gets `BARGE_IN` only when real words arrive within 1.3 s: an interim with at least one word that isn't an echo of the prompt.
  - The first plan said 800 ms. In the API test the first interim came 0.5 to 1.25 s after speech began, a median of 0.8 s, so 800 ms would miss about half of real interruptions.
- If no words come, playback resumes where it paused and the machine never hears of it.
- This matters in the disclosures: the third interruption ends the call, so noise and echo must not count as interruptions.
- The stop acknowledgement and the line after it are marked `bargeIn: false` in the catalog. They always play to the end. A question asked over them is still heard and answered afterwards, as the machines already do.

**Echo.** Three layers:
1. The browser's echo cancellation.
2. While a prompt plays, the VAD needs 6 dB more energy and 160 ms of speech before it fires.
3. A final whose words overlap the playing prompt by 75% or more is treated as echo, unless it holds a direct stop, which is never discarded.

The page suggests a headset when echo keeps firing.

**Quality, in place of Whistle's word probability.**
- Gemini gives no confidence score.
- The Ear writes a new record, `ear.v2`. `quality` stays a number from 0 to 1, so the existing 0.50 gate still works.
- A new `reasons` list says what lowered it: an audio gap, a late final, clipping, too quiet, words too fast for the audio length, a language other than English, or echo.
- A clean turn scores 1. Each problem scores 0.3 or less.
- Milestone 6 calibrates this against real calls.
- `ear.v2` is a new schema, so `ear.v1` readers refuse it, as `qa/SEAMS.md` requires.

## 6. Latency

From the caller's last voiced sample to the first sound of the reply:

| Step | Median | 95th percentile | Basis |
|---|---:|---:|---|
| Local VAD silence before `audioStreamEnd` | 300 ms | 300 ms | fixed |
| Gemini final after `audioStreamEnd`, including the trip to Google and back | 210 ms | 550 ms | test: median 202 ms at 16 kHz, 224 ms at 8 kHz, slowest 503 ms |
| Browser to server and back | 10 ms | 40 ms | LAN |
| Mind (rules, Needle 3) | 20 ms | 100 ms | PR #11: 18 ms mean, 92 ms p95 |
| Brain and prompt lookup | 2 ms | 5 ms | in process |
| Wait for the 700 ms commit point | 158 ms | 0 ms | the turn is committed 700 ms after the speech ends, or when the Mind is done, whichever is later |
| Server to browser, playback buffer, sound card | 60 ms | 150 ms | 40 ms jitter buffer |
| **Total** | **about 760 ms** | **about 1,150 ms** | |

**Targets:** median at most 900 ms, 95th percentile at most 1,500 ms. Runtime TTS for a missing line adds about 300 to 500 ms; it is a fallback, so it is reported separately.

**Measured in production without trusting two clocks:**
- The page measures from the VAD's last voiced frame to the first played sample, using `performance.now()` and the AudioContext's output latency, and reports it at the end of each turn.
- The server records each hop with `Stopwatch`: endpoint received, `audioStreamEnd` sent, final received, Mind done, first reply frame sent.
- Both are OpenTelemetry histograms, never with text.

## 7. The ten-minute limit and failures on the Gemini side

**Rotation.**
- From 8:30 into a session the server waits for silence. At the latest at 9:30 it acts anyway.
- It opens session B and waits for `setupComplete`, which is fast.
- It moves new audio to B at one frame boundary.
- It sends `audioStreamEnd` to A, waits up to 1.5 s for A's last final, then closes A.
- New audio is sent to only one session at a time. If a forced rotation interrupts a turn, the replacement replays it under the final deadline and the old generation's replies are ignored.
- A `goAway` message moves the deadline forward to what it allows.

**Losing a session in the middle of a turn** (drop, 1011 "high demand", 5xx):
- The server keeps the whole current turn's audio in memory: up to 30 s, 960 KB at 16 kHz.
- It opens a new session and replays that turn. Whatever the old session sent for the turn is thrown away.
- If the replay isn't finished within 2 s of the loss, the turn is unclear and the caller is asked again.
- Milestone 2 tests whether Gemini accepts faster-than-real-time replay. If it doesn't, the caller is asked again at once.

**Idle close (1008 after 120 s with no input).** It can't happen in a call, because the mic streams the whole time. If the page stops sending audio for 10 s, the call is ended as a dropped line.

**Retries.**
- 429 and 5xx: up to 2 s of retries with jitter (250 ms, then 500 ms, then 1 s), honoring `Retry-After`.
- A shared circuit breaker opens when three calls fail within 30 s. While it is open, new calls get "the demo is busy, try again in a minute".
- 400, 401 and 403 are configuration errors: no retry, an alert, and the call ends.

**When Gemini is down for longer.** A pre-recorded line ("Sorry, I'm having trouble hearing you right now. Let's try again later. Goodbye."), then `LineDropped`, so the machines close the call as a dropped line. The Whistle fallback is reconsidered after the ASR comparison.

**Resumption** is not used. The docs don't say it works for the transcription model, and the server holds all the call state anyway.

## 8. Spoken replies

**The catalog** (`web/prompts/catalog.v1.json`):
- One entry per prompt key and variant.
- Each entry holds the text, typed slots and `bargeIn`.
- It covers every prompt the runtime can ask for:
  - the Pickup lines;
  - the six disclosure parts, plus the automated-decision notice;
  - every Closing line;
  - the middle stub line;
  - the failure lines.
- Slots are closed sets: weekday, a time from the booking grid, a part of the day, the test profile's first name. Caller words never go into a slot.

**Rendering.**
- A render tool turns every entry, and every combination of its slot values, into audio with `gemini-3.8-flash-tts` in one voice: a few hundred clips of 1 to 5 s.
- Each clip is stored as 24 kHz PCM with an 8 kHz phone copy.
- A manifest holds the SHA-256 of each clip and of the catalog text, so changed text means a fresh render.
- Every clip is listened to once before release.
- A test fails the build if any prompt the runtime can reach has no clip.

**At runtime** the server loads the pack into memory (a few MB) and streams the clip in 40 ms chunks tagged with the playback token. A missing combination falls back to streaming TTS, off by default, logged and counted.

**Receipts.**
- The page sends `playback.done` with the token only after the worklet has played the last sample.
- The server calls `PlaybackFinished(token)`. The runtime already ignores stale tokens.
- A watchdog fires at the clip length plus 2 s: if no receipt has come, the line is treated as dropped.
- A `StopPlayback` step from the machine stops the clip at once.

## 9. Security and privacy

- **Keys.**
  - `GEMINI_API_KEY` comes from the environment. In development it is read from `~/.config/needle-voice/keys.env`, which is outside the repo; on the server, from a systemd credential.
  - It is sent only in a header, never in a URL. It is never sent to the browser, never logged, and scrubbed from error text.
- **Who can call.**
  - Invite links create a signed, `HttpOnly`, `Secure`, `SameSite=Strict` session cookie.
  - A call starts with a `POST` that returns a one-use ticket, valid for 30 s.
  - The WebSocket upgrade needs that ticket and an exact `Origin` match, so another site can't open a call in your name.
- **Headers.**
  - `Content-Security-Policy`: `default-src 'self'; connect-src 'self'; frame-ancestors 'none'; object-src 'none'`.
  - HSTS.
  - `Permissions-Policy: microphone=(self)`.
  - The server validates every control message against its schema, plus frame sizes and frame rate.
- **Caps.**
  - One active call per user; 15 minutes per call; 60 audio minutes per user per day.
  - 4 calls at once on the first server.
  - 300 audio minutes a day for the whole project, about $2 at the paid rate. Past that, new calls get a polite "come back tomorrow".
  - The caps are raised after measuring CPU and quota.
- **Consent.** Before the mic opens, the page says:
  - this is an AI sales demo;
  - the voice is sent to Google to be transcribed;
  - nothing is recorded or kept;
  - how to end the call, with an End button that stays visible the whole call.

  The spoken disclosures in the call are unchanged.
- **Retention.**
  - Audio and transcripts live only in memory during the call.
  - Kept for 30 days: call id, times, stage changes, the outcome, latency numbers and the `seams` records without text.
  - A debug recording (`--show-input` style) is possible only for the owner's test account. It is stored encrypted on the server for 14 days, never in git.
- **Logs.** No transcript, no audio and no key, ever. A test scans the logs and traces of a scripted call for its words.
- **Paid tier only for real voices.**
  - An API key can't report its billing tier, so the live mic is open to everyone only when all three are present:
    - `GEMINI_TIER=paid`;
    - the project id;
    - an `attestation.json` the owner writes after turning billing on (the date and the key's fingerprint).
  - Without them, only the owner's own account can call, and the page and the first line say "test mode, free tier: don't say anything private".
- **Speech that gives orders.** Gemini only transcribes. The Mind only proposes closed-set events. The Mouth only plays catalog lines. `Boundary.Classify` already turns "ignore your rules" and similar into a held, unclear turn, and a direct stop in the same breath still stops.

## 10. Deployment

- **Where.** First on the office server, LAN only, at a `voice.` name under the owner's domain:
  - TLS from the same Let's Encrypt DNS-01 setup the other LAN app uses, served by Kestrel directly;
  - one systemd service with the model files mounted read-only and checked against their SHA-256 at start;
  - a container image built at the same time, so moving to another host is a config change.
- **Telemetry.** OpenTelemetry traces and metrics go to the Aspire dashboard already running there:
  - active calls;
  - each latency hop;
  - Gemini rotations, retries, 1008 and 1011 closes;
  - barge-ins, review holds and outcomes;
  - estimated spend.

  Never text.
- **Scaling.** Needle uses about 20 ms of CPU per turn, so one server handles many calls. The limits are Gemini quota and the cost cap. A second server would need WebSocket-sticky routing and shared cap counters.
- **Cost.**
  - Live transcription: $0.0064 per audio minute, about $0.03 for a five-minute call.
  - Pre-rendered speech costs nothing per call. Rendering the whole pack once costs a few cents.
  - Batch transcription for audits, if wanted: $0.0032 per minute.
- **Rollout.**
  1. The dev PC with the fake Gemini server.
  2. The dev PC with real Gemini on the free tier and public test clips only.
  3. The owner turns billing on and signs the attestation.
  4. The office server, owner only.
  5. Invited testers.
  6. Wider access through Cloudflare Access.

## 11. Testing

- **Unit tests.**
  - Resampling, frame headers, the VAD state machine, two-step endpointing, turn fencing by session generation, the echo filter, the quality reasons.
  - Caps, tickets, the Origin check, the paid-tier gate.
  - Catalog coverage, receipt and token rules.

  Every existing gate (`checks/`, `seam-checks`, `qa/gates.sh`) stays green, with zero warnings.
- **A fake Gemini Live server.**
  - It speaks the real wire format: `setupComplete`, interims, finals, `voiceActivity`, `generationComplete`, `goAway`, 1008, 1011, 429, resets, slow finals, a final that never comes, a final glued to the next turn.
  - Every failure rule in sections 5 and 7 has a test against it, including a 12-minute call that rotates once with no lost or doubled words.
- **Recorded calls.** Golden `seams` recordings replay offline:
  - a clean call;
  - three barge-ins in the disclosures;
  - a stop in the disclosures;
  - a question over the stop acknowledgement;
  - a rotation in the middle of a turn;
  - a phone-mode call.
- **Browser end to end.** Playwright with Chromium's fake microphone fed from WAV files, at 16 kHz and 8 kHz:
  - consent blocks the mic;
  - mic denied;
  - a full call;
  - barge-in fades but a stop line doesn't;
  - receipts drive the machine;
  - a dropped socket ends the call;
  - a foreign `Origin` gets a 403.
- **Load.** 1, 4 and 10 calls for 15 minutes each against the fake server with real Needle. No leaked sockets, flat memory, Mind p95 under 120 ms, and no lost stop.
- **The ASR comparison.** Gemini Live, Gemini Transcribe 1, Whisper and Whistle, on the same turns at 16 and 8 kHz.
  - It reports word error rate, then what matters to the call: stop recall, false stops, wrong events, re-asks and latency.
  - [asr-check/](asr-check/) is its first, small version, on public clips.
  - Real call audio joins it only on the paid tier and with the owner's approval.

## 12. Milestones

| # | Milestone | Done when |
|---|---|---|
| 0 | API check (this plan, step 2) | Gemini Live and Transcribe 1 return transcripts for public clips at 16 and 8 kHz, compared with Whisper. **Done** (see the top of this plan) |
| 1 | `SalesCore` library and `LiveCallLoop` | All existing gates pass unchanged with zero warnings. A scripted call runs on the real clock with fake Ear and Mouth. **Done**: `web/check.sh` runs 110 checks. The existing gates give the same results with or without this branch. Four of them fail on the development PC either way: three need ffmpeg's `flite` voice, and one Python test fails on an argument. |
| 2 | Gemini Live Ear | The fake-server suite passes: endpointing, late finals, retries, the 12-minute rotation. A real free-tier session on public clips agrees with it |
| 3 | Prompt catalog and pack | Every reachable prompt has a clip; stop lines can't be talked over; stale receipts are ignored |
| 4 | The page | Playwright passes a full call, barge-in, a stop and phone mode with a fake mic |
| 5 | Security, caps, paid-tier gate, telemetry, deploy | The leak test, caps and Origin tests pass. The live mic stays shut without the attestation. The office server serves it with the dashboard live |
| 6 | Owner pilot on the paid tier | 50 real turns from the owner: latency inside the targets, quality reasons calibrated, the ASR comparison rerun on real speech |
| 7 | The middle of the call | PRs #10 to #12 merged. Opening and the 11 Qualify questions run live, with the question-aware Mind |

## 13. Risks

- **Gemini capacity.** The test saw 5 "high demand" closes (1011) in about half an hour on the free tier. Retries, turn replay and the circuit breaker are the answer. The paid tier is expected, not promised, to be steadier.
- **Turn boundaries.** A missing or merged final is the worst failure for this design, because a turn can lose words. Section 5's fencing rule handles it. Milestone 2 measures how often it happens.
- **Echo** counting as an interruption in the disclosures. Tentative barge-in and the three echo layers are the answer. Milestone 6 measures it on laptop speakers.
- **Short stop phrases misheard.** The ASR comparison counts stop recall on its own, not just word error rate.
- **The middle of the call** is a stub until PRs #10 to #12 land, so early demos jump from the disclosures to the close.

## 14. Only the owner can decide

1. Turning on Gemini billing for the project, and the daily spending cap (the plan assumes about $2 a day).
2. The company name and the exact disclosure wording the demo may say.
3. Who outside the office may use it, and when it may leave the LAN.

Everything else in this plan was decided by the planning round, and can be changed later.
