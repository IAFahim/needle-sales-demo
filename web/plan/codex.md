# Codex plan (gpt-6.2-sol, xhigh effort)

Received 2026-12-11 from the brief in [brief.md](brief.md). Unedited below this line, except that internal host names were replaced.

---

# Needle voice web app plan

## 1. Components and shared C# runtime

Serve a TypeScript browser client and a same-origin voice WebSocket from ASP.NET Core on .NET 10. The browser captures and plays audio. The server owns the call, runs Needle 3 in process, and connects to Gemini Transcribe Live 1 for the Ear. Google receives microphone audio for transcription and approved prompt text for synthesis.

Extract a shared C# library around `CallRuntime`, `CallLinks`, `Stages`, and the generated StateSmith machines. Reuse `Boundary`, the extractors, `SeamGate`, and the review behavior exercised by `ScenarioHost` and `VoiceFlow`. Keep `ScenarioHost` as a replay harness because it exposes fixture events and simulated receipts. Give each live call one serialized event loop and drive runtime deadlines from a monotonic clock. Keep the virtual clock for replay. Snapshot the active question and revision for inference, then recheck them when applying the result.

Start with Pickup, Disclosures, an explicitly scripted `UnbuiltMiddleStub`, and Closing. Integrate #10 for Opening and the 11 qualification questions after review. Evaluate #11’s question-aware C1+r and #12’s four-thread setting together before pinning the release. Transfers stay simulated and business effects stay empty.

## 2. Streaming audio path

1. After consent and a Start click, request mono mic capture with echo cancellation and noise suppression enabled and automatic gain disabled initially. Inspect actual track settings. Run capture and VAD in an `AudioWorklet`. Low-pass and resample from the actual context rate to 16 kHz, then quantize to signed little-endian PCM16. Keep 200 ms of speech preroll.
2. Send 20 ms binary frames with a sequence number and capture sample index. At 16 kHz each carries 640 bytes. Phone mode selects 8 kHz for the call, with anti-alias filtering and 320-byte frames. Use native 8 kHz inputs in tests too.
3. Use same-origin WSS for ordered audio and typed control messages. This fits the LAN pilot and avoids ICE, TURN and an Opus decode hop. TCP stalls are visible in queue age and covered by the failure policy.
4. The relay waits for `setupComplete` on Gemini’s v1beta `BidiGenerateContent` socket. Configure `models/gemini-transcribe-live-1`, `TEXT`, and English `VERBATIM`. Start with an empty custom vocabulary. Send five frames per base64 PCM message, 3,200 bytes at 16 kHz or 1,600 at 8 kHz before encoding. Flush the remainder before `audioStreamEnd`. [Google Live transcription guide](https://aistudio.google.com/docs/live-api/live-transcribe)
5. Use server ingress acknowledgements and queue-age limits. Above 250 ms queued on either uplink, report degraded connectivity. At 500 ms, invalidate the turn and recover or close. Bound playback buffering as well. A gap never becomes a valid answer. Keep Gemini connections server-side even though constrained ephemeral tokens are documented. The relay enforces billing and quotas and keeps transcripts and call decisions under server control. [Google ephemeral token example](https://aistudio.google.com/docs/live-api/live-transcribe#ephemeral-tokens-in-client-applications)

## 3. Turn-taking and quality

Start with hybrid VAD. Confirm speech onset over three 20 ms frames and send `audioStreamEnd` after about 280 ms of local silence, with Gemini’s automatic VAD still running. Keep capturing during prompts. Interim text stays `Pending` and can drive an opt-in caption preview. Append finalized `VERBATIM` segments for the active utterance. Run the Mind once after a verified turn boundary. **Verify on the Developer API** how multiple final segments, completion markers, and repeated `audioStreamEnd` calls behave. If hybrid cannot delimit turns reliably, test manual `activityStart` and `activityEnd` with push-to-talk. An unresolved boundary produces a hold. `SMART` is cumulative and can rewrite earlier words, so use `VERBATIM` for intent. [Google endpointing guide](https://aistudio.google.com/docs/live-api/live-transcribe#voice-activity-detection-vad-strategies)

At speech onset, the browser cuts interruptible audio and reports barge-in with its token. An onset before playback ends wins the receipt race. In Disclosures dispatch `BARGE_IN`, apply final safety decisions before `CALLER_DONE`, and let the machine replay the same segment or give up on the third interruption. Preserve the 30 s `TALK_TIMEOUT` and relay behavior. Protect Closing’s stop lines from interruption. Keep mic processing active with browser echo cancellation, test speaker leakage and double-talk, and offer headset or push-to-talk mode when echo is persistent.

Gemini has no documented word probability for this model. Use an explicit accepted/unclear verdict based on a complete English final, contiguous capture, VAD agreement, clipping and echo checks. Calibrate on held-out audio. Preserve `ear.v1` for replay and version the new Ear record for the verdict. Reuse the deterministic floor before applying any model result. A clear direct stop wins, including over stale inference. Ambiguous opt-outs, injection, hazards and unclear finals follow the existing safety and review paths.

## 4. Latency budget

Targets for a healthy call with a pre-rendered reply, measured from the last voiced mic sample to first audible reply.

| Step | Median budget | p95 budget |
|---|---:|---:|
| Local endpoint detection | 280 ms | 450 ms |
| Tail flush and outbound transit | 40 ms | 115 ms |
| Gemini finalization and return | 150 ms | 420 ms |
| Safety rules, Needle and inference queue | 20 ms | 110 ms |
| Brain dispatch and prompt lookup | 15 ms | 35 ms |
| Downlink, playout buffer and device output | 85 ms | 170 ms |
| **End-to-end target** | **600 ms** | **1,300 ms** |

For runtime TTS, target 900 ms median and 1,900 ms p95 overall. Report actual end-to-end percentiles separately from component budgets. Measure the VAD’s last voiced sample and first rendered sample on the browser clock, estimating device output time. Validate the estimate with audio loopback. Use server spans for relay, finalization, inference, dispatch and synthesis. Report timeouts and failed replies separately so they remain visible.

## 5. Ten-minute rotation and recovery

Start looking for a quiet boundary at **9:00** and route all new turns to a replacement by **9:25**, leaving time for an active 30 s turn and its final. Open the replacement before switching. Drain the old session through its verified final, then switch at a single sample index. Buffer speech during setup. Each utterance has a call-wide turn ID and a single committing socket generation. Keep that turn’s PCM in RAM until commit, up to 960 KB at 16 kHz for 30 s. Fence late messages from retired generations. Deduplicate by turn ID, preserving repeated words.

On `goAway`, use the earlier deadline from `timeLeft`. If the old socket cannot drain, or drops mid-turn, discard its uncommitted transcript and retry the **whole contiguous turn** once on the new socket. **Verify** replay pacing and catch-up limits. If replay cannot complete within the recovery window, mark the turn unclear and ask for repetition or close. Planned rotation preserves frames without overlap. An abrupt loss with missing frames cannot guarantee word recovery.

On idle 1008, reopen at the next speech onset with preroll. Other 1008 reasons require configuration diagnosis. For 429 and 5xx, use jittered backoff starting at 250 ms and respect a longer `Retry-After`. Give an in-call retry at most 2 s and open a circuit on repeated failures. Resumption is documented for this model on Google Cloud. **Developer API support and replay semantics remain unverified**, so leave resumption disabled. During an outage, use a cached service-unavailable line and end the call. [Live session management](https://aistudio.google.com/docs/live-api/session-management), [Google Cloud model guide](https://docs.cloud.google.com/gemini/platform/models/gemini/transcribe-1#stream-continuously-with-session-resumption)

## 6. Spoken replies

Create a versioned catalog keyed by stable prompt ID and variant, separate from the runtime’s playback token. Cover every reachable speaking state, the six disclosure parts and optional seventh, and failure lines. For example, `Closing.PoliteClose` says “Thanks for your time. Have a good day.” Read-backs use typed, machine-selected day and time slots. Stop acknowledgements describe stopping the demo. The catalog uses approved wording and normalized slot values.

Use Gemini 3.8 Flash TTS to render and listen-check the fixed catalog and common slot combinations before release. This puts disclosures and stop lines on the fastest, most reliable path. For remaining approved slot combinations, use the same voice and stream 24 kHz mono PCM from the server. The Interactions API documents streaming for this model. **Verify project access, time to first chunk, pacing and cancellation behavior** before enabling runtime TTS. [Google streaming TTS](https://aistudio.google.com/docs/speech-generation#streaming)

Tag all playback chunks with the token. Emit `mouth.v1` only after the final sample renders. The server accepts one completed receipt for the active token and calls `PlaybackFinished`, which dispatches `SPEECH_DONE`, `SEGMENT_DONE`, or the appropriate Pickup event. Barge-in flushes the browser buffer and cancels upstream work. An interrupted token cannot advance the call.

## 7. Failures and safe outcomes

| Failure | Caller experience and server action |
|---|---|
| Mic denied, missing or revoked | Show permission and device controls. If already in a call, play a cached mic-loss line and close. |
| Browser network loss, server restart or slow client | Stop capture and playback. Play the browser-cached disconnect line where possible and show Start again. Close the server session and cancel outstanding work. |
| Gemini error, bad final or missing audio | Show “Reconnecting” during bounded recovery. Use a fixed re-ask on recovery, or play “Speech recognition is unavailable. I’m ending the demo.” |
| TTS failure | Use the cached equivalent if playback has yet to start. If playback stalls mid-line or the receipt misses expected duration plus 2 s, end as a line failure. Use a bundled error line where audio is available. |
| Needle timeout or invalid proposal | Run the deterministic floor, preserve any stop, then latch review hold and use the approved clarification or goodbye. |

A held or failed call cannot proceed to a sale, transfer or callback. A late clear stop still records the simulated stop disposition.

## 8. Security and privacy

Require invited adult users through OIDC and a secure HttpOnly same-site session cookie. Check exact WebSocket Origin and authorization at upgrade, using a one-use call ticket obtained through a CSRF-protected POST. Enforce TLS, HSTS, same-origin CSP, `frame-ancestors 'none'` and `Permissions-Policy: microphone=(self)`. Validate control schemas, frame lengths and rates. The browser can send media and transport events only. Speech enters the typed proposal path, where the deterministic floor holds injection attempts.

Keep credentials in environment secrets or a git-ignored secret file. Bind the production key to a dedicated approved paid project. Verify the project and active account at startup, admission, socket creation and periodically during calls. Restrict billing changes and close the relay before planned billing changes. **Verify that the chosen route rejects requests when paid service lapses.** Keep real audio disabled until this can be enforced. The free key is confined to a separate fixture runner with synthetic audio and no mic path. [Google billing](https://aistudio.google.com/docs/billing), [Paid-service terms](https://aistudio.google.com/docs/terms#paid-services)

Show AI identity, processing purpose, Google as processor, retention and opt-out before opening the mic. Get affirmative consent and give users a persistent End call button. Use approved spoken disclosures, including truthful recording wording and the optional notice where required. Keep call audio and transcript in memory only and clear them when no longer needed. Disable content logging and session sharing. Keep payload-free telemetry and minimal consent records for 30 days initially. Disclose Google’s limited paid-service retention. [Google data-use terms](https://aistudio.google.com/docs/terms#data-use-paid)

## 9. Deployment and cost

Deploy a pinned, non-root .NET container on LAN-only the office server. Use the existing Cloudflare DNS and Let’s Encrypt DNS-01 setup for a dedicated hostname. Configure WebSocket upgrades and drain active calls on deploy. Mount pinned, hash-verified weights and the prompt bundle read-only. Send OpenTelemetry to the existing Aspire dashboard for latency, rotation, retries, audio minutes, queue depth and missing receipts. Strip request bodies and credentials from telemetry.

Start with one call per user, 20 minutes per call, 30 minutes per user per day and 1,000 submitted minutes per project per day. Count retries toward the cap. Start with at most four concurrent calls, subject to measured CPU and Google quota. Add replicas with each WebSocket pinned for its lifetime and quota counters shared. Roll out from local fake provider to synthetic Google contract tests, then a paid LAN canary and invited pilot.

Live costs about **$0.0064 per submitted audio minute**, or **$0.032 for five submitted minutes**, plus hosting, replay and any runtime TTS. Pre-rendered prompts incur zero synthesis cost during calls. Batch evaluation costs about **$0.0032 per audio minute**. Reconcile actual usage with billing. [Google rates](https://aistudio.google.com/docs/pricing#gemini-transcribe-live-1)

## 10. Testing

- Unit-test resampling, frame counts, quality, caps, review and stop precedence, question revisions, monotonic deadlines, catalog coverage and playback receipts. Run existing seam gates and the 50,000-seed runtime search.
- A deterministic fake Gemini WebSocket drives delayed setup, overlapping interims, segmented finals, `goAway`, idle 1008, drops, 429 and 5xx. Replay `ear`, `mind`, `mouth` and `clock` fixtures against expected Brain snapshots. Keep the three private recordings restricted pending owner approval.
- Run Playwright with fake microphone audio for both rates, permission denial, echo, interruption races, three disclosure interruptions, missing receipts, a call beyond ten minutes, and restart. Run a two-hour soak at the pilot cap and burst at twice the cap. Require bounded queues, clean rejection and the latency targets at admitted load.
- Compare Gemini Live, Gemini Transcribe 1, pinned Whisper `base.en` and Whistle on the same 1,000 human-labeled turns at 16 kHz and 8 kHz. Include native phone audio where approved, accents, noise, echo and at least 200 direct stop examples plus guarded contrasts. Report word error rate, key-field errors, stop and hazard recall, false stops, unsafe continuation, re-asks, latency and cost. Use identical downstream Mind settings and paid Google endpoints for every approved real recording.

## 11. Milestones, risks and owner decisions

1. **Shared runtime and local audio.** Existing replays still match. Browser fake-mic test completes a stub call with zero warnings and zero business effects.
2. **Gemini relay.** Synthetic wire tests pass at both rates. A 12-minute call commits each turn once. Fault injection produces a hold or clean close.
3. **Prompts and interruption.** Every reachable prompt has reviewed audio. Stale receipts fail. The third disclosure interruption gives up, and stop lines finish when the connection stays open.
4. **Paid LAN pilot.** Verify the billing shutoff, privacy controls, capacity and latency gates. Release requires zero unsafe continuation on the curated regression suite.
5. **Question-aware pilot.** Review #10–#12 in small changes. Exercise all 11 questions, global exits and stale-answer rejection before widening access.

The main risks are misrecognition of short opt-outs, echo counting as disclosure interruption, ambiguous final boundaries, and CPU queueing with four-thread inference. The pilot gates measure each directly.

Owner decisions are whether to enable billing and at what spend cap, who can access the LAN pilot, which company wording and voice to approve, who signs off on the notices and early exits, whether the private recordings may be transcribed, and whether qualification is required for the first audience.
