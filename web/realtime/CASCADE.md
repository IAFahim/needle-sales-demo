# Open Cascade in Soler

Choose **Open Cascade · Qwen3-ASR 0.6B** under **Speech recognition**. For another comparison, **Open Cascade · Cohere Transcribe 2** uses the same LiveKit room, Qwen4 and selected voice with Cohere handling every solar turn. The Windows recognizer must be available via `SOLER_ASR_URL`. Selecting Cohere may reload the model on that worker. Free conversation always uses Qwen3-ASR. Select a voice and press **Load model** if it is unloaded. **Preview** reads the text inside **Try the same line in different voices**. Start the mic once the voice is ready.

**Solar assessment** has two call flows. Switching starts a fresh simulated call in this tab. Stop the microphone before switching. **New call** keeps the selected flow. The tab remembers its selection through a refresh. Other sessions are independent.

- **Qwen4 + StateSmith** is the initial setting. Qwen4 interprets the caller and writes conversational responses using the pending question and up to six recent turns. StateSmith supplies the next required question. The booking parser handles single explicit choices such as a day or a time. A question or a longer answer still goes to Qwen4. Eligibility limits and booking readbacks are checked by code.
- **Qwen4 only** uses the same opening and fictional solar scenario. Qwen4 gets the conversation history, picks the next question, writes the whole reply and decides when to finish. The server bypasses StateSmith and the booking parser. Verify any appointment or qualification details yourself when comparing the two versions.

Both flows retain direct stop, hazard, human request and audio quality checks. Neither loads the Needle model. All appointments are simulated.

**Free conversation** uses the upstream `Call`, editable prompt, speech guidance and reply-length notes. It has its own conversation history and no appointment actions. Starting a new microphone session starts fresh. Use this mode to compare phrasing across voices. All three modes support [recording and local review](README.md#review-recordings). The browser shows the recording setting before the call. Turn it off before starting if recording is unwanted.

## Trying the changes

- Press the green phone in **Try** to hear Emma introduce herself. A voice preview does not use up the opening. **Replay greeting** is available until the first turn. The archive distinguishes the browser playing an audio buffer from the server sending speech.
- The call is outbound. A greeting or a question about the call does not establish identity. When Emma asks for Sam, try “Speaking” or “It’s me”. Guided mode handles short confirmations locally, even when the model is warming up. Both modes interpret a short yes followed by a known name mishearing in the context of that question. The transcript keeps the original words. **Events** shows the interpretation. This is a role-play convenience, unsuitable for identity verification.
- A short affirmative with a word that sounds like “own” can resolve the homeownership question. For example, try “Yep, we own it” quietly and check **Understood as** if the recognizer writes “we won it”. A repeat of that answer cannot establish the utility in guided mode. Only the question about the power company accepts slurred or joined letter names for PG&E.
- Ask “What is PG&E?” or break off a question. In guided mode, Emma can answer or wait without spending a qualification step. Compare **Transcript** and **Events** for the original and interpreted answers.
- Describe a standalone solar panel after telling Emma you have solar. She can ask whether it powers the house. A garden light alone returns the conversation to the monthly bill. Powering the house opens the ownership question. A bare yes to a buy-or-lease choice needs a follow-up.
- When asked about panel ownership, say “They are owned.” When Emma asks about the True-Up, say “No, I meant they are leased.” The next question should be about a battery. **Correct last answer** starts a typed correction. Qwen-only mode also sees the corrected history. Corrections apply one turn back on a live call using typed input or the Cascade mic. A closed call stays closed.
- If Qwen3-ASR hears a short ambiguous phrase such as “DNA” while checking the utility, the relay can replay that one segment to a warm Cohere worker. Short negative phrases and requests where “start” could be a misheard “stop” also get a second hearing for missed opt-outs. In that case only a clear opt-out in the second reading can replace the primary transcript. The loopback `SOLER_ASR_URL` must already serve Cohere. During the name question a short fragment can also be rechecked. Only an explicit self-introduction on that same recording can resolve the fragment. The recheck has a 1.5 second deadline. A miss leaves the clarification path intact and saved audio still requires opt-in.
- Edit [natural-lines.json](natural-lines.json) to change guided lines. Rebuild the .NET service and rerun the Mika cache renderer below. The audio cache removes long quiet tails while retaining a margin after speech. Interruption cancels queued Web Audio buffers.
- A synthetic startup pass prepares Qwen's common yes/no decisions for individual guided questions. The cache is in memory and excludes caller history, booking, amounts, side questions and ambiguous answers. The UI marks cache hits. Set `SOLER_WARM_ANSWERS=0` to skip the startup pass. Qwen-only mode always generates its own reply.

## Test your own recordings

Run `replay_audio.py` from this directory with a local manifest and the same Python environment as the server. Store the manifest and all audio outside Git. Paths are relative to the manifest. Each case starts a fresh session. Use `setup` for short text answers to reach a question, then supply actual caller audio in order. The channel index starts at zero. Start and end times are seconds. A clip should contain one utterance of at most 30 seconds.

```json
[
  {
    "setup": ["Yes.", "I own the home."],
    "steps": [
      {"file": "caller.wav", "channel": 0, "start": 0, "end": 1.8, "after": "Qualify.ASKINGSOLAR", "ended": false}
    ]
  }
]
```

```bash
"$SOLER_REALTIME_PYTHON" replay_audio.py "$HOME/private/cases.json" --port 8787
```

The tool streams PCM at microphone speed through the loopback WebSocket. It checks the recognizer, presence of audible reply audio, expected state and call completion. `first_audio_ms` starts when the test begins sending a clip, so it includes 400 ms of leading quiet and the caller's own speech. Add `--recognizer cascade-cohere` to use the Windows Cohere worker instead of Qwen3-ASR. Add `--direct` to compare Qwen4 without the state checks. `--transcripts` prints dialogue. `--output` creates a private directory for reply WAVs. These may contain details repeated by the agent. Microphone recording stays off. Use this only on your own evaluation system with recordings approved for that purpose.

## Components

```text
Browser mic, 16 kHz
  | authenticated WebSocket, PCM directly into the LiveKit agent
  v
Local LiveKit room, Silero VAD, v1-mini turn detection
  |                         |
  |                         +--> Windows GPU, Qwen3-ASR 0.6B
  |                         +--> LLM PC, Qwen4-35B-A3B
  |                         +--> Guided sales only, StateSmith and booking rules
  v
Local GPU, Mika / Ming / Caramel
  | LiveKit audio track
  v
WebSocket, 24 kHz playback
```

The browser relay lets the same sign-in and Cloudflare tunnel carry audio in both directions. Room tokens stay on the server. LiveKit binds to loopback. The browser needs no direct connection to the GPU PCs. This is an internal evaluation setup. Use synthetic profiles.

## Setup

Start with the [base simulator](README.md#local-runner) and an OpenAI-compatible Qwen4 endpoint. Install [LiveKit Server](https://github.com/livekit/livekit/releases/tag/v1.14.1) for Linux. Place its binary outside this repository. The Python integration imports [Open Cascade at 98c86c8](https://github.com/egotv/open-cascade/tree/98c86c890db824d32752c7389405683f46a92c57) directly. Consult its [third-party notices](https://github.com/egotv/open-cascade/blob/98c86c890db824d32752c7389405683f46a92c57/THIRD-PARTY.md) for the models and libraries.

From the root of this checkout, use a separate Python environment for the combined agent and browser relay.

```bash
export SOLER_CASCADE_ROOT="$HOME/GitHub/open-cascade"
export SOLER_LIVEKIT_SERVER="$HOME/.local/share/soler-cascade/livekit-server"
export UV_PROJECT_ENVIRONMENT="$HOME/.local/share/soler-cascade/runtime"
export SOLER_REALTIME_PYTHON="$UV_PROJECT_ENVIRONMENT/bin/python"
git clone https://github.com/egotv/open-cascade "$SOLER_CASCADE_ROOT"
git -C "$SOLER_CASCADE_ROOT" checkout 98c86c890db824d32752c7389405683f46a92c57
uv sync --project "$SOLER_CASCADE_ROOT" --locked --python 3.12 --no-dev
uv pip install --python "$SOLER_REALTIME_PYTHON" -r web/realtime/requirements.txt
export SOLER_LLM_URL=http://127.0.0.1:18875/v1
export SOLER_LLM_MODEL=Qwen4-35B-A3B
export SOLER_BRAIN=qwen
```

Provide each endpoint on the simulator's loopback interface. Use a private tunnel if a worker lives on another machine.

| Port | Process |
| --- | --- |
| 7880 TCP, 7882 UDP | LiveKit server managed by the Python relay |
| 8301 | [Qwen3-ASR 0.6B](https://huggingface.co/Qwen/Qwen3-ASR-0.6B) via the upstream speech server |
| 8302 | Internal sentence adapter started by the relay |
| 8303 | Optional Breeze TTS 2 using upstream Mika |
| 8304 | Optional Caramel 2 CUDA worker |
| 8796 | Optional Ming Voice Lab with `/generate`, `/status` and `/release` |

On separate CUDA workers, the corresponding upstream commands from the Open Cascade directory are below. Run each in its own environment. The Windows evaluation host runs the same `serve/speech.py` with local weights using Python, CUDA PyTorch, transformers 4.57.3, qwen-asr 0.0.6, nagisa 0.2.11, librosa, soundfile and aiohttp. Use the script directly from that environment. Warm ASR with a synthetic WAV after starting the process.

```bash
sh serve/speech.sh cuda --stt --port 8301
sh serve/speech.sh cuda --tts --voice mika --port 8303
```

The optional Mika integration uses the original reference inside the Open Cascade checkout. Keep the upstream weights, reference, cache and model environments outside Git. Enable it for private evaluation with `SOLER_MIKA_EVAL=1` and set `SOLER_MIKA_CACHE` to an owner-only cache directory. The stream uses 24 kHz PCM. Fixed lines persist across restarts. Mika voices each sales reply in one take so the delivery can continue naturally across sentences. Free conversation uses the upstream sentence adapter. New utterances stream on first use and are reused within the same call. Only allowlisted script text is persisted. Incomplete audio is discarded. Bump the version in `mika_cache.py` when changing the reference or synthesis settings.

### Rehearsing fixed lines

The browser sends mono PCM directly to the LiveKit agent's audio input. After the optional raw call archive, the relay raises quiet input by at most four times and retains 760 ms of audio before speech detection to catch the beginning of soft answers. The separate per-turn review clip contains this processed audio. This avoids another compression pass before recognition. LiveKit still handles turns, interruptions and the output audio track. Compare a real microphone replay before and after changing any stage. The [phone benchmark](research/README.md) measures recognizers separately.

A fresh voice generation for each turn can make Emma sound like different speakers. On an idle machine with the Mika worker running, speak two or three adjacent replies together, listen for pauses, and split the take. The caller's words are never part of the script. The supported groups are `pickup`, `panels` and `booking`. The booking group stops at the format question so that a variable appointment time never becomes part of the fixed script.

```bash
cd web/realtime
trial=$(mktemp -d "$HOME/soler-takes.XXXXXXXX")
"$SOLER_REALTIME_PYTHON" rehearse.py pickup "$trial/pickup"
"$SOLER_REALTIME_PYTHON" rehearse.py panels "$trial/panels" --pause
"$SOLER_REALTIME_PYTHON" rehearse.py booking "$trial/booking" --pause
```

Listen to each `take.wav` and choose the middle of the quiet gap between replies, in seconds. The times below were used for one specific set of recordings. New takes will have different pauses.

```bash
"$SOLER_REALTIME_PYTHON" rehearse.py pickup "$trial/pickup" --cuts 3.50
"$SOLER_REALTIME_PYTHON" rehearse.py panels "$trial/panels" --cuts 1.85 3.91
"$SOLER_REALTIME_PYTHON" rehearse.py booking "$trial/booking" --cuts 3.94 5.45
```

Listen to the individual `line-*.wav` files before repeating a split command with `--install`. Check that each question is complete, every word matches the script and the pause doesn't cut off a breath. The tool checks the audio format, script and cut levels. It keeps the previous cached clips in the trial folder. A fresh call uses the newly installed clips. Takes stay on the host. A rebuild on another PC uses the same script but won't sound identical.

### Three-PC readings

The authenticated page shows GPU activity, video memory, temperature, power, CPU activity and system RAM. The top bar shows GPU activity. Desktop also has a thin VRAM bar. Resource readings include the entire PC. The model labels reflect the current selection and loaded voice. A GPU can still occupy memory while idle.

Select **Reset peaks** before each trial. Peak GPU use and VRAM reflect the samples observed by that tab. Brief spikes may fall between samples. The page polls every two seconds while visible. The CPU figure needs two consecutive readings. Missing data is marked unavailable.

Set `SOLER_STATS_ASR` and `SOLER_STATS_LLM` to the Windows speech and Linux LLM machines already configured in the operator's Herdr CLI. Use `SOLER_HC` for a nonstandard CLI path. All hosts need `nvidia-smi`. The Windows probe uses Python with the standard library. Linux reads `/proc/stat` and `/proc/meminfo`. A shared sampler limits duplicate work. The browser never chooses commands or remote hosts.

### Caramel

Install the [original Caramel 2 weights](https://huggingface.co/naklecha/caramel-2/tree/c9d3330b16626cbbf49339387c67386326aed792) in `$SOLER_CARAMEL_HOME/caramel`. Place the [pinned CUDA port](https://huggingface.co/axiomofmind/Caramel-2-Pytorch/blob/8ec88a0d4594e679b172e497c1f9be6c3da1c9cd/generate_caramel2.py) in `$SOLER_CARAMEL_HOME/generate_caramel2.py`. The worker verifies the runner's SHA-256 before import. Use a CUDA PyTorch environment with NumPy, soundfile, aiohttp, scipy, safetensors and tokenizers. The worker serves the female voice with 16 flow steps and 48 kHz PCM. Enable `SOLER_CARAMEL=1` in the simulator.

```bash
python web/realtime/caramel_service.py
```

### Running and testing

For optional load and unload controls, register the Mika and Caramel launch commands as local systemd user units `soler-mika.service` and `soler-caramel.service` that listen on the ports above. Configure `SOLER_MING_PORT=8796` only with a running Ming lab. Set `SOLER_GPU_CONTROL=1` only on the trusted, access-controlled simulator. Loading one of these voices releases the other managed voice first. Finish active calls first. The separate ASR and Qwen4 workers remain loaded.

```bash
export SOLER_REALTIME_PORT=8787
bash web/realtime/run.sh
```

Use a second terminal with the same environment. The cache renderer can resume after interruption. The idle check pauses between lines while someone is on a call.

```bash
cd web/realtime
"$SOLER_REALTIME_PYTHON" -m unittest discover -q
"$SOLER_REALTIME_PYTHON" mika_cache.py --status
"$SOLER_REALTIME_PYTHON" mika_cache.py --idle-port 8787
"$SOLER_REALTIME_PYTHON" smoke.py --port 8787 --recognizer cascade
```

The MCP tool `sales_audio_check` accepts `recognizer="cascade"`. Set `statesmith=false` for the Qwen4-only audio check, or run `python web/realtime/smoke.py --port 8787 --recognizer cascade --direct`. It sends synthetic audio, checks the recognizer and sales state, and requires audible PCM and a successful opt-out. `sales_status` reports the loaded voices. A fresh call with the browser is still useful for judging timing, interruptions and voice quality.
