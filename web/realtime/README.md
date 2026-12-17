# Soler realtime voice

This runner gives the solar role-play a live microphone, turn detection, and spoken replies. You play the fictional homeowner Sam Rivera. The conversation trace shows what Whistle heard, the accepted label, the StateSmith transition, and the reply source.

```mermaid
flowchart LR
    mic[Microphone] --> atd[Fish Audio turn detection]
    atd -->|Committed audio turn| stt[Whistle]
    stt --> needle[Needle and answer rules]
    needle --> flow[StateSmith call flow]
    flow --> reply[Approved reply]
    flow -.-> qwen[Qwen on the LLM PC]
    qwen -.-> reply
    reply --> piper[Piper]
    piper --> speaker[Speaker]
```

Fish ATD detects when the caller takes the floor and finishes speaking. The caller's committed audio goes to the existing Soler WAV endpoint. Whistle transcribes it, and the Soler voice boundary uses its word rules and Needle to interpret it. StateSmith advances the call and selects the approved script. The configured Qwen model can choose a short acknowledgment and can suggest a label for the existing bounded fallback questions. Piper speaks the approved reply. The runner also accepts typed replies and manual microphone turns while the ATD weights are downloading.

Soler asks Whistle to decode English on every turn. If a word falls below the confidence threshold or Whistle returns no speech, Emma repeats the question without spending a StateSmith retry. Safety checks still apply. During the opening, a conflicting name or a short quoted introduction prompts a separate yes or no. Say the answer, type it, or use **Yes, I’m Sam** or **No, I’m not Sam**. The browser shows the lowest word score for each new spoken turn when Whistle supplies one.

## Run locally

Use Linux, Python 3.11, .NET 10, and a sibling `needle-cs` checkout with the pinned model files described in the [Soler README](../README.md). The Fish model uses a CUDA GPU with BF16 support. The browser and Soler each bind to a loopback port.

```bash
export SOLER_REALTIME_HOME="$HOME/.local/share/fish-realtime-local"
uv venv --python 3.11 "$SOLER_REALTIME_HOME/.venv"
uv pip install --python "$SOLER_REALTIME_HOME/.venv/bin/python" -r web/realtime/requirements.txt
bash web/realtime/fetch-assets.sh
```

Set the OpenAI-compatible URL and model ID for the LLM PC. For a private SSH forward like the one on the development PC, use the local forwarded address.

```bash
export SOLER_LLM_URL=http://127.0.0.1:18875/v1
export SOLER_LLM_MODEL=Qwen4-35B-A3B
bash web/realtime/run.sh
```

Open [Soler realtime voice](http://127.0.0.1:8784/) and click **Start mic**. Allow microphone access when the browser asks. Use **Stop mic** to send a manual turn. With Fish ATD ready, leave the mic on and speak naturally. **New call** resets the simulated scenario. `SOLER_REALTIME_PORT` and `SOLER_REALTIME_API_PORT` override ports `8784` and `8875`. `NEEDLE_SOURCE`, `DOTNET_BIN`, and `SOLER_REALTIME_PYTHON` override the checkout and runtimes.

## Verify

```bash
"$SOLER_REALTIME_HOME/.venv/bin/python" web/realtime/smoke.py
"$SOLER_REALTIME_HOME/.venv/bin/python" web/realtime/smoke.py --require-atd
```

The smoke run sends repeated silent WAVs directly to the Soler API, then tests a synthetic microphone reply over the browser connection. It checks the English transcript, the homeowner and utility questions, and the opt-out. Set `SOLER_REALTIME_API_PORT` in the test shell if the API uses a different port. When ATD loads, `atd-sample-results.json` in the assets directory records its decoded labels and timing against Fish’s bundled reference.

Model weights and local credentials stay in the assets directory. [Fish Audio ATD](https://huggingface.co/fishaudio/realtime1-mini-atd) · [Piper voice](https://huggingface.co/rhasspy/piper-voices/tree/main/en/en_US/lessac/medium)
