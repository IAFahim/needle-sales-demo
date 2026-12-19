# Soler realtime voice

For the three-PC demo, see [Open Cascade with Qwen4](CASCADE.md). Compare [telephone recognition trials](research/README.md) or [record adjacent lines together](CASCADE.md#rehearsing-fixed-lines) to tune the delivery. Use **Solar assessment** for the guided simulator or **Free conversation** to try a voice prompt. The local GPU controls switch among Mika, Ming and Caramel. The following diagram covers the original recognizers.

## Soler Studio

Press the green phone in **Try** to play Sam Rivera in a simulated solar call. Emma speaks first. The checkbox under the composer controls recording of both voices, transcripts and logs on the host. It starts on and remembers your preference in this browser. Turn it off before starting to skip archiving. **New call** clears the conversation. Use **Events** to see the recognizer, interpretation, state transitions and audio delivery. The PC monitor shows measurements for all three machines.

**Characters** opens your browser’s character list. Emma has a fixed solar role, name in conversation and scenario. Her image, list name, description and notes are local metadata. Choose **Free conversation** to start a custom character from the visible settings or **New character** to start blank. **Raw** edits the same character fields as JSON. Variables expand when the prompt is compiled. Save keeps the profile in the current browser. Use fictional details. Sign-out closes the connection and retains browser preferences and profiles.

Custom characters use Qwen4 with English speech recognition. Start a mic session before typing in this mode. The custom persona, conversational name, scene, relationship and backchannel preference go into the prompt. Select a voice separately to change how it sounds. Backchannels are prompting guidance. The microphone, speaker, recognizer, flow, preview, correction and call reset controls are connected to the live server.

```mermaid
flowchart LR
    mic[Microphone] --> detector[Silero on CPU or Fish ATD on GPU]
    detector -->|One utterance| stt[Selected speech recognizer]
    stt --> qwen[Qwen4 on the LLM PC]
    qwen --> flow[StateSmith and booking checks]
    flow --> reply[Emma's response]
    reply --> speech[Voice selector and cache]
    speech --> local[Prepared clips, live Ming or Piper]
    speech --> remote[Optional tts-bakeoff worker]
    local --> speaker[Speaker]
    remote --> speaker
```

Silero detects speech and waits about half a second for silence. Fish uses its own turn and interruption labels. The recognizer transcribes a complete utterance in English. Qwen4 handles the dialogue and intent. In the guided flow, StateSmith checks progression and supplies required questions. Choose **Qwen4 only** under **Call flow** to have the model run the entire simulated conversation. The trace identifies the recognizer, the applied decision, the question transition and the source of Emma’s reply.

The runner defaults to `SOLER_BRAIN=qwen` when the LLM URL and model are configured. This mode leaves Needle unloaded for typed and spoken calls. For the original offline implementation, set `SOLER_BRAIN=needle`. [Whistle and Earlybird comparison](ASR-RESULTS.md).

## Browser checks

Run in `web/realtime` with Open Cascade, Qwen4 and Mika loaded, the script cache prepared, and Chromium installed. The test uses a fresh browser profile and switches off archiving. Only the microphone is substituted. The test exercises the actual worklet, server, recognizer, conversation, speech synthesis and rendered Web Audio signal. The output WAV contains the browser’s reply audio and the gaps between turns. Add `--mix` to include the synthetic caller. It cannot measure a physical speaker, echo or room noise.

Prepare synthetic speech clips in a private folder. The local voice runtime can create them with Piper. For example, from the runtime environment that has the project dependencies installed, run

```bash
export CLIPS="$(mktemp -d)"
python - <<'PY'
from server import spoken_reply
from pathlib import Path
from os import environ
for key, line in {
    "sir": "Yes, sir.", "home": "I own the home.", "yes": "Yes.",
    "panels": "They are owned.", "day": "Tuesday.", "exact": "Six thirty in the evening.",
    "video": "Google Meet.", "stop": "Please do not call again.",
    "change": "Wednesday at five thirty P M on Google Meet.", "hello": "Hello?"
}.items():
    (Path(environ["CLIPS"]) / (key + ".wav")).write_bytes(spoken_reply(line))
PY
node --test playback.test.mjs
uv run --with playwright python browser_check.py "$CLIPS" --typed --output "$CLIPS/booking.wav"
uv run --with playwright python browser_check.py "$CLIPS" --barge --redial
uv run --with playwright python browser_check.py "$CLIPS" --correction
uv run --with playwright python studio_check.py
```

Use `--origin` for a different server. For an authenticated HTTPS deployment, also supply `--password-file` with a private local file path. Use synthetic clips for public tests. The runner verifies the first reply, voice selection, call outcome and playback continuity. Test the booking with **Tuesday at 6:30 PM Pacific** on Google Meet. The interruption case requires an actual interrupt followed by a stop. With `--redial` the browser also hangs up during the greeting, starts again at the first opportunity, and checks that both microphones close. The correction case changes Tuesday to Wednesday at 5:30 PM on Google Meet. After a connection check, the caller must hear the corrected readback and confirm separately.

`studio_check.py` runs independently of the services with a simulated session at desktop and mobile sizes. It exercises character settings, local drafts, recovery from unavailable speech recognition and voice preferences.

For Mika solar calls, the browser can preload the two fixed opening recordings. Matching the exact PCM lets the server reuse the in-memory copy. Other prepared lines arrive as a single audio buffer. LiveKit still runs interruption detection and records its room track when enabled. Live synthesis and free conversation use the streamed track. With recording enabled, the call events also include browser playback durations and detected buffer underruns. The room track alone cannot establish how the browser sounded.

## Local runner

Use Linux, Python 3.11, .NET 10 and a sibling `needle-cs` checkout with the pinned Whistle file and, for legacy tests, the Needle file described in the [Soler README](../README.md). Run these commands from the repository root.

```bash
export SOLER_REALTIME_HOME="$HOME/.local/share/fish-realtime-local"
uv venv --python 3.11 "$SOLER_REALTIME_HOME/.venv"
uv pip install --python "$SOLER_REALTIME_HOME/.venv/bin/python" -r web/realtime/requirements.txt
bash web/realtime/fetch-assets.sh
```

Silero is the default and needs no GPU. For Fish ATD, set `SOLER_TURN_ENGINE=fish` before both fetching assets and starting the runner. Install `requirements-fish.txt` in the same environment and provide the `hf` command. Fish requires a BF16-capable CUDA GPU. Its bundled sample test writes `atd-sample-results.json` in the assets directory. Manual capture is available while a detector loads. Click the red phone to submit the recording in manual mode.

```bash
# These two settings are optional. Use your own private OpenAI-compatible endpoint.
export SOLER_LLM_URL=http://127.0.0.1:18875/v1
export SOLER_LLM_MODEL=Qwen4-35B-A3B
export SOLER_REALTIME_PORT=8787
bash web/realtime/run.sh
```

Open [Soler voice on port 8787](http://127.0.0.1:8787/). With no overrides, the browser port is 8784 and the API port is 8875. `SOLER_REALTIME_API_PORT`, `NEEDLE_SOURCE`, `DOTNET_BIN` and `SOLER_REALTIME_PYTHON` override the API port, checkout and runtimes. The browser and API bind to loopback. Keep these two ports private because the local client can review recordings. The optional public listener has a separate password gate. Only the local page can review or delete recordings.

## Emma’s voice

See the [voice comparison and timing results](VOICE-RESULTS.md) for the measured synthesis times and pronunciation checks.

Select a voice and click **Preview** to try the greeting without changing the current question. **New call** resets the conversation and plays the opening. The line above the player identifies the actual voice and shows cache hits and fallback.

Piper runs locally. To use the optional voices, set `SOLER_TTS_HOST` to the SSH alias of a trusted host with the existing [tts-bakeoff](https://github.com/IAFahim/tts-bakeoff) lab at `~/tts-lab`, or put that alias in `$SOLER_REALTIME_HOME/tts-host`. The runner uses noninteractive SSH with pinned host keys and an offline CPU container. It sends the agent's reply text to that worker. The voices are Kokoro Heart, Ming US Emma and Pocket Alba. The worker exits after five minutes without a request. Common lines stay in a bounded memory cache. If synthesis fails, the interface identifies the backup voice.

For fast Ming playback, generate fixed prompts once on a CUDA host with the lab's Ming environment. Use the [Ming 3.0 inference code](https://github.com/inclusionAI/Ming-3.0-tts) and its 0.5B weights. Set the directory on the realtime host before starting the service.

```bash
export SOLER_MING_CLIPS="$SOLER_REALTIME_HOME/ming-clips"
python web/realtime/render_voices.py ming /path/to/ming-weights "$SOLER_MING_CLIPS" --source /path/to/ming-source
```

For [Qwen3-TTS 1.7B CustomVoice](https://huggingface.co/Qwen/Qwen3-TTS-12Hz-1.7B-CustomVoice), install the Qwen TTS package in an isolated CUDA environment. The optional `--accelerated` switch selects [Faster Qwen3-TTS](https://github.com/andimarafioti/faster-qwen3-tts) and requires a compatible Transformers version. The standard and accelerated runners use the Serena voice. Qwen uses pre-rendered lines only. New lines use Kokoro when available or Piper otherwise. The player identifies these substitutions.

```bash
export SOLER_QWEN_CLIPS="$SOLER_REALTIME_HOME/qwen-clips"
python web/realtime/render_voices.py qwen /path/to/custom-voice-weights "$SOLER_QWEN_CLIPS"
```

The clip name is derived from the full spoken line. Editing a line invalidates its previous clip. The generator reads only fixed prompts. Keep the generated audio outside Git.

### Live Ming on the simulator host

Set `SOLER_MING_PORT=8796` when the private voice lab runs on the simulator host. The simulator then defaults to Ming US Emma and uses prepared WAVs first. For an uncached reply, it sends only Emma’s text to the loopback worker. A failed request uses Kokoro if configured or Piper locally. The player names the voice that actually ran. With no port configured, the existing remote CPU path remains available.

The private worker accepts JSON via `POST http://127.0.0.1:8796/generate`. It expects `model` set to `ming`, `voice` set to `US_Emma`, integer `seed` 1895 and a `text` field. It returns `model` set to `ming` plus a base64 `wav` containing 44.1 kHz mono PCM16. Keep this service on loopback. The authenticated WebSocket supports guided replies, free conversation and voice previews.

A browser that has saved a previous selection keeps it. Select **Ming 3.0 · Emma** and **Cohere Transcribe 2** to compare the previous setup. The microphone needs HTTPS or localhost. The booking and callback outcomes are simulated.

## Password-protected public access

Set `SOLER_PUBLIC_HOST` to the exact public hostname and `SOLER_PUBLIC_PASSWORD_FILE` to an owner-only file containing the website password. Keep it separate from the generated internal API password. Without a public hostname the listener stays off. Route **only** that hostname through a TLS-terminating Cloudflare tunnel to `http://127.0.0.1:8790` (or override `SOLER_PUBLIC_PORT`). Preserve the original Host header. Keep the local UI, .NET API, inference backends and MCP private.

The public UI requires HTTPS and uses a secure WebSocket for the mic and replies. The login session lasts up to 12 hours and ends on logout or a server restart. There are at most four concurrent public sockets. Signed-in visitors can use the simulator. The browser indicates whether permanent recording is enabled before joining. Visitors cannot list, play or delete stored recordings. Submitted audio is processed for transcription and a live transcript is held for the call. Use fictional data.

An optional authenticated `/voices` page compares prerecorded clips without opening a call. Set `SOLER_VOICE_SAMPLES` to a dedicated directory containing only synthetic samples approved for sharing. The page expects WAVs for `minggpu`, `qwenfast`, `qwenbase`, `kokoro`, `pocket` and `s2pro` with suffixes `0.wav`, `1.wav`, `2.wav` for the three lines in [voices.html](voices.html). The samples and weights are excluded from this repository. Fish S2 Pro is for non-commercial research in this comparison.

## Agent tests via MCP

The repo's [MCP configuration](../../.mcp.json) starts a local stdio server. Start the simulator first. Use the same `SOLER_REALTIME_HOME`, `SOLER_REALTIME_API_PORT` and `SOLER_REALTIME_PORT` as the simulator. The MCP defaults to the example ports 8875 and 8787. For a client running outside the checkout, use the absolute file path.

```bash
uv run --python 3.12 --script web/realtime/sales_mcp.py
```

| Tool | What it measures |
| --- | --- |
| `sales_status` | Active brain, three-PC telemetry, recognizers, voices and turn detection |
| `sales_classify` | Tests single answers against a question slot without replaying earlier turns. Runs the [answer regression set](answer-cases.json) by default or accepts up to 1,000 synthetic samples. Reports how many Needle passes actually ran |
| `sales_simulate` | A fresh call using typed replies and an optional voice ID. Omitting it uses the server default. Reports the real labels, decisions, source, cache status and time to receive each complete WAV |
| `sales_audio_check` | Synthetic caller audio through the selected recognizer, the decision layer and speech output. Tests missed speech and opt-out without turning on a mic or saving a clip |
| `sales_benchmark` | Checks the repository replay suite or supplied text scenarios against the .NET backend with no synthesis. Reports failures, median and p95. Up to 1,000 turns per invocation |

The optional offline classifier needs the Release build of `voice/SalesVoice.csproj` and the pinned Needle file. It loads the weights once per batch. Each entry uses the same question-specific word rules and confidence checks as the running API, without conversation transitions or LLM calls. The supplied examples are regression fixtures used in development. A passing score does not estimate accuracy on new callers.

```json
{"samples":[{"slot":"PanelOwnership","text":"They are owned.","expected_event":"Yes"},{"slot":"PanelOwnership","text":"It might be a lease.","expected_event":"Unclear"}]}
```

The `sales_simulate`, `sales_audio_check` and `sales_benchmark` tools accept `"statesmith":false` for Qwen4 alone. For LiveKit audio, choose `"recognizer":"cascade"` or `"recognizer":"cascade-cohere"`. The [direct suite](direct-cases.json) checks the response mode and explicit opt-outs. Use identical custom replies for a head-to-head comparison, and allow the model to word its answers differently.

Use these arguments with `sales_simulate` to test correcting an earlier answer. A correction replaces the previous active turn while the visible transcript shows both versions.

```json
{"replies":["Yes.","Yes.","Yes.","Yes.","They are owned.","I meant they are leased.","Stop calling me."],"voice":"ming"}
```

For a synthetic recognition error in `sales_benchmark` or `web/replay.py`, set `"cascade":true` on a text turn. This exercises the same interpretation path as a transcribed microphone turn. It skips the audio detector and recognizer. Verify with [audio replay](CASCADE.md#test-your-own-recordings) too. An `interpreted` expectation checks the reading alongside the original transcript.

Pass `{}` to `sales_benchmark` for the active suite ([Qwen4 cases](qwen-cases.json) in Qwen mode) or send a case with explicit expectations.

```json
{"cases":[{"name":"Callback","turns":[{"text":"Can you call me later?","expect":{"ended":true,"applied":"Callback requested"}}]}],"repeat":3}
```

Audio arrival is measured from a typed WebSocket request. It excludes microphone capture, recognition and browser playback. Cached clips and newly synthesized speech have different latency. The server has no arbitrary URL, shell, file input or recording management tools.

## Optional Windows GPU worker

Copy `asr_service.py` and `fetch_asr.py` to a dedicated directory on the GPU PC. In PowerShell, change to that directory. The test host used Python 3.13, NVIDIA CUDA 12.8 PyTorch wheels and Transformers 5.27.1.

```powershell
uv venv --python 3.13 .gpu
uv pip install --python .gpu\Scripts\python.exe --torch-backend cu128 torch==2.10.0
uv pip install --python .gpu\Scripts\python.exe transformers==5.27.1 accelerate soundfile scipy numpy
.gpu\Scripts\python.exe fetch_asr.py cohere nano whisper
.gpu\Scripts\python.exe asr_service.py --preload cohere
```

The fetcher uses pinned revisions and verifies the SHA-256 of each model file before making it available. You can choose a subset of [Cohere Transcribe 2](https://huggingface.co/CohereLabs/cohere-transcribe-2.0), [Transcribe 2 Nano](https://huggingface.co/CohereLabs/cohere-transcribe-2.0-nano) and [Whisper large-v3-turbo](https://huggingface.co/openai/whisper-large-v3-turbo). The worker keeps one model on the GPU. The first turn after a switch may take several seconds.

The worker listens on Windows loopback at port 48851. Use a trusted SSH host alias on Linux to run the following forward in its own terminal. Replace `windows-asr` with your alias.

```bash
ssh -N -o ExitOnForwardFailure=yes -L 127.0.0.1:18879:127.0.0.1:48851 windows-asr
```

Set `SOLER_ASR_URL=http://127.0.0.1:18879` in the Linux runner shell, or write the URL to `$SOLER_REALTIME_HOME/asr-url`. Start the runner. The selector shows available models from the worker’s `/health` endpoint. A fresh browser prefers full Cohere when available. Whistle runs locally if selected or if the Windows recognizer fails, and the trace shows that fallback. A remote selection sends each committed clip over the private connection even when saving is off. The worker processes 16 kHz mono samples in memory. It accepts no audio URLs or file paths.

Whistle reports the lowest word probability. The GPU worker reports the geometric mean probability of generated non-special tokens. These scores have different scales and neither is calibrated. Low scores and failed transcriptions prompt clarification without consuming the normal retry. A conflicting name and phone-related phrases cannot establish identity or ownership.

## Review recordings

Both the local and signed-in remote UI show a recording checkbox. New browsers start with it checked. With recording enabled, the host keeps call data until the owner deletes it. **New call**, logout and restarts do not erase saved calls. The server records only sessions whose client explicitly requests an archive. The replay tool and MCP smoke checks leave it off.

- Each call gets an owner-only folder in `$SOLER_REALTIME_HOME/calls` (default `~/.local/share/fish-realtime-local/calls`). `events.jsonl` records time-stamped call settings, ASR, dialogue, decisions, interruptions, playback events and errors. Logins, model credentials and other users’ clips are excluded.
- Each mic connection starts a fresh caller WAV and a separate WAV for the outgoing LiveKit audio. For non-streaming playback the service keeps the individual reply WAVs. For cached Mika replies the browser plays the original take and the archive captures the corresponding LiveKit track. Browser scheduling, device volume and speakers are outside the recording.
- For sales turns, individual caller WAV and JSON pairs also live under `$SOLER_REALTIME_HOME/recordings`. The loopback **Saved voice clips** panel shows the newest 100 and supports playback and deletion. Deleting these clips leaves the separate full call archive intact. There is no time or count expiry on disk.
- The archive is private to the host account. It is never served by the public listener. Monitor free disk space. A two-track live call can use roughly 5 MB per minute plus logs and individual clips.

```bash
python3 web/realtime/review.py
python3 web/realtime/review.py --id latest
python3 web/realtime/review.py --id latest --compare nano whisper cohere
```

The comparison command sends the exact saved audio to the chosen worker models and prints each transcript. It does not modify the original decision. Keep personal clips and terminal output out of Git and shared test fixtures.

## Checks

```bash
python3 web/realtime/test_recordings.py
python3 web/replay.py --url http://127.0.0.1:8875 --password-file "$SOLER_REALTIME_HOME/soler-password"
python="$SOLER_REALTIME_HOME/.venv/bin/python"
"$python" web/realtime/smoke.py --port 8787 --require-atd --recognizer cohere --capture
"$python" web/realtime/compare_asr.py whistle nano whisper cohere
```

Use `--recognizer whistle` without a remote worker. The smoke test sends repeated silence, exercises a synthetic voice turn, checks progression and validates an opt-out. `--capture` also saves, replays and deletes one synthetic homeowner clip. The comparison generates 24 short lines with Piper and uses the same waveforms for each selected recognizer. It ignores case and punctuation, counts exact matches and excludes a warm-up from median latency. Remote timings exclude transport and loading. Local Whistle timing includes the local answer reader. Synthetic results can vary between runs and do not predict performance for a particular speaker.
