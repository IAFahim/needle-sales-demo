# Comparing the plans

Three models planned from the same [brief](brief.md):
- **Codex:** gpt-6.2-sol at xhigh effort, [codex.md](codex.md).
- **Gemini:** Gemini 4 Neon at xhigh effort, through Antigravity, [gemini.md](gemini.md).
- **Claude:** Opus 5.5. Claude wrote the final plan, [../PLAN.md](../PLAN.md).

Both outside plans read the repo before answering. Claude then checked the disputed points against the code and against the live API test in [../asr-check/](../asr-check/).

## Where all three agree

- One ASP.NET Core (.NET 10) server and a TypeScript browser client, on the same origin.
- The server owns the call. Needle and the StateSmith machines run in process. The machines are shared through one library that links the existing files, never copies them.
- The browser talks to the server over one secure WebSocket: binary audio frames plus JSON control messages. WebRTC can wait until a phone line or a lossy mobile network needs it.
- The browser never talks to Gemini directly, even with ephemeral tokens. The server must stay the trust boundary, the meter and the place where the 10-minute rotation happens.
- `VERBATIM` mode, not `SMART`. SMART rewrites earlier words, and the safety rules need the words as spoken.
- Interim text is shown as a caption only. It never reaches the Mind or the Brain.
- Hybrid VAD: a local VAD decides when to send `audioStreamEnd`, and Gemini's own VAD stays on as a backstop.
- Session resumption is not relied on. Rotation is make-before-break at a silence.
- Pre-rendered audio for fixed prompts. Playback receipts carry the token and are sent only after the last sample plays. A watchdog covers lost receipts.
- The stop acknowledgement can't be talked over.
- A cost and abuse cap, an Origin check on the WebSocket upgrade, a one-use call ticket, CSP, TLS, and no transcripts in logs.
- Real call audio stays off until the paid tier is switched on.
- First deployment on the office server on the LAN, with OpenTelemetry sent to the Aspire dashboard there.
- A fake Gemini Live server for deterministic tests, Playwright with a fake microphone, and a 4-way ASR comparison.

## Where they differ, and what the final plan takes

| Topic | Codex | Gemini | Final plan, and why |
|---|---|---|---|
| Silence before `audioStreamEnd` | 280 ms | 500 ms (900 ms on relay calls) | **Send it at 300 ms, commit at 700 ms.** Both are right about something. A short wait is fast, but a caller who pauses mid-sentence gets split, and an unclear half-sentence latches a review hold. So the final text is fetched early (300 ms), but the turn is committed only after 700 ms of silence. Speech that resumes before that joins the same turn. The test showed the session keeps working after `audioStreamEnd`, and finals arrive about 0.1 to 0.5 s after it. |
| Audio queue too slow | Never drop inside a turn; past 500 ms the turn becomes invalid | Drop the oldest frames, reconnect after a 2 s stall | **Codex's rule.** A dropped "don't" changes the meaning. A turn with a gap is never classified; the caller is asked again. Frames may be dropped only in silence. |
| Losing the socket mid-turn | Replay the whole turn on a new socket | Replay the last 1 s and remove repeated words | **Codex's rule.** Removing "duplicate" words can delete words the caller really repeated. The whole turn is kept in memory (30 s at 16 kHz is 960 KB) and replayed. If that can't be done quickly, the caller is asked again. |
| Late finals | not covered | not covered | **New rule from the test.** In the first run, one clip's final never came after `audioStreamEnd`. It arrived later, glued to the next clip's text, and the next clip lost its last words. Live finals carry no timestamps, so text can't be split back into turns. If a turn's final hasn't come 1.5 s after `audioStreamEnd`, the turn is unclear and that Gemini session is retired. Anything it sends later is dropped. |
| Gemini down or busy | Cached apology line and end the call | Fall back to Whistle, then end | **Codex's rule for now.** Whistle was trained on synthetic voices and has no real-speech measurement yet. A quick retry (up to 2 s, with the turn replayed) comes first. The test saw one "model experiencing high demand" close (1011), so retries matter. Whistle goes into the ASR comparison, and the fallback is reconsidered after it. |
| Spoken replies | Gemini 3.8 Flash TTS: pre-render fixed lines, stream the rest at runtime | Local TTS on the RTX 3060 box, Gemini Flash Lite TTS as fallback | **Pre-render every line, including every slot combination,** with Gemini 3.8 Flash TTS. The slots are closed sets: weekday, a time from a fixed grid, a part of the day, and the test profile's name. That is a few hundred short clips, rendered once and checked by ear. Runtime TTS exists only as a fallback for a missing combination, and the build fails if a reachable prompt has no audio. The RTX 3060 box runs no models by default, so the product can't depend on it. |
| Talking over a disclosure | Barge-in at speech onset | Barge-in at speech onset, with playback-aware VAD and an echo filter | **Tentative barge-in.** Playback fades at onset straight away, but the machine gets `BARGE_IN` only when real words arrive (not an echo of the prompt) within 800 ms. Otherwise playback resumes where it paused. Three false barge-ins would end the call, so noise and echo must not count. The echo layers from Gemini's plan are kept. |
| Quality signal | An accepted or unclear verdict from turn completeness, gaps, VAD agreement, clipping and echo | A 0 to 1 score from audio health, speaking rate and language | **Both, in one new record `ear.v2`:** `quality` stays 0 to 1 so the existing 0.50 gate works, and `reasons` lists what lowered it (gap, late final, clipping, too quiet, too fast, wrong language, echo). The thresholds are calibrated in milestone 6. |
| Mic gain control | Off at first | On | **On by default, both recorded.** Laptop mics at varying distance need it. The actual track settings are logged per call (no audio), and the ASR comparison checks both. |
| Paid-tier check | Check the project and account at startup | Startup gate: an env setting, the project id and an owner-signed attestation file | **Gemini's gate.** An API key can't tell you its billing tier, so an attestation the owner writes is the only honest check. Without it, real-voice calls are open only to the owner's own test account, with a spoken and on-screen warning. |
| Caps | 1 call per user, 20 min per call, 30 min per user per day, 4 calls at once | 2 calls per user, 15 min per call, 60 min per day, 10 at once, a $5-a-day kill switch | **1 call per user, 15 min per call, 60 min per user per day, 4 calls at once, 300 audio minutes a day for the whole project** (about $2 at the paid rate). Raised after measuring CPU and quota. |
| Rotation start | 9:00, switch by 9:25 | 8:30, force at 9:30 | **Look for a silence from 8:30, force by 9:30.** That leaves room for a 30 s turn plus its replay before Google's 10:00 limit. |

## What the test changed in the plan

Numbers from [../asr-check/results/2026-12-11.md](../asr-check/results/2026-12-11.md). In those runs, 300 ms of silence came before each `audioStreamEnd`.

- **Final text:** a median of 202 ms after `audioStreamEnd` at 16 kHz and 224 ms at 8 kHz, at most 503 ms. With Gemini's own VAD alone, the median was 991 ms after the speech ended. The latency budget uses these numbers.
- **8 kHz phone quality** is as good as 16 kHz:
  - live recognition: 2.7% word errors at 8 kHz, 3.4% at 16 kHz;
  - the batch model: 1.5% at both;
  - Whisper large-v3-turbo: 1.9% at 8 kHz, 2.4% at 16 kHz.

  Phone mode is a first-class mode.
- **Two real failures to design for:**
  - 5 "high demand" closes (1011) in about half an hour;
  - in all 6 complete live sessions (three runs), the same clip's final never came and its words merged into the next clip's final, which lost its own last words. This is the reason for the late-final rule above.

  The first attempt, with no silence before `audioStreamEnd`, showed the same merge.
