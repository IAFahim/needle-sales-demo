# Soler voice test · December 17, 2026

The comparison uses three synthetic Emma lines and no caller recordings. Visitors can listen at **Compare samples** when the authenticated site has its sample directory configured.

1. Hi, this is Emma from the solar assessment team. Am I speaking with Sam Rivera?
2. Do you own the panels, or are they leased?
3. Is PG&E your electric utility?

## Time to synthesize a complete WAV

Each entry is one timed run after the greeting. The CPU rows include the private SSH round trip to a four-thread Ryzen 5 8500G worker. The GPU rows measure local synthesis on an RTX 3060 12 GB. Model loading, microphone time, ASR, decision logic and speaker playback are excluded. Peak allocated GPU memory is from PyTorch. Total memory use can be higher.

| Voice | Compute | Panel question | Utility question | Peak GPU allocation |
| --- | --- | ---: | ---: | ---: |
| Kokoro Heart | CPU | 0.56 s | 0.71 s | — |
| Pocket TTS Alba | CPU | 1.18 s | 1.31 s | — |
| Ming 3.0 US Emma | CPU | 5.72 s | 5.73 s | — |
| Ming 3.0 US Emma | GPU | 1.49 s | 1.59 s | 2,915 MiB |
| Fish Audio S2 Pro Q8 speaker 0 | CPU | 12.85 s | 15.22 s | — |
| Qwen3-TTS 1.7B Serena | GPU | 2.04 s | 2.44 s | 4,174 MiB |
| Qwen3-TTS 1.7B Serena with CUDA graphs | GPU | 1.20 s | 1.49 s | 4,254 MiB |

Cohere Transcribe 2 recovered the words of all three sample lines for each runner, allowing spelling of PG&E, punctuation and capitalization differences. This small intelligibility check cannot rate naturalness, warmth or prosody. Listen to the recordings for those differences. The December 17 build used Kokoro by default. The December 18 deployment selects Ming when the local voice worker is configured and retains Piper as a backup. The Fish samples are for private, non-commercial research only.

Ming and Qwen each have 43 prepared lines. The standalone Qwen True-Up question first came back as “truck bill.” Rendering “True Up” separately fixed the transcription. Keep checking new lines and especially names, numbers and abbreviations when changing the model, voice or seed.

## Reproduction notes

The [renderer](render_voices.py) uses the Ming 0.5B US Emma preset and the [Qwen3-TTS 1.7B CustomVoice](https://huggingface.co/Qwen/Qwen3-TTS-12Hz-1.7B-CustomVoice) Serena preset. The original Qwen runner used qwen-tts 0.1.1 and Transformers 4.57.3. The accelerated test used [Faster Qwen3-TTS](https://github.com/andimarafioti/faster-qwen3-tts) 0.5.4 with Transformers 5.17.0 and a local compatibility adjustment to read the rotary embedding base from the Mimi configuration's `rope_parameters["rope_theta"]` when `rope_theta` was absent. The standard runner does not require this change.

Use [the local MCP tools](README.md#agent-tests-via-mcp) to check the deployed stack. Use `sales_classify` for slot-specific tests, `sales_benchmark` for state transitions, `sales_simulate` for WebSocket speech delivery and `sales_audio_check` for synthetic microphone input. A cache hit measures delivery of an existing recording. Compare it separately from fresh synthesis.

## End-to-end check · December 18, 2026

A browser signed in to the Cloudflare site and fed synthetic caller speech from Piper into a microphone MediaStream. The browser used its normal AudioWorklet and secure WebSocket. The run used Silero, Cohere Transcribe 2, the question-specific rules and Needle, StateSmith, Qwen4-35B-A3B and Ming 3.0 US Emma. No human microphone or live phone line was used.

The eleven spoken replies reached a simulated Google Meet booking for Tuesday at 6:30 PM Pacific. The public session returned mono 44.1 kHz WAVs from Ming for both prepared and newly synthesized lines. Cohere transcribed the generated confirmation back to the requested day, time and meeting format. The stop request in a separate simulated call ended it with a spoken acknowledgement.

These checks cover one successful booking path and a stop. They do not measure performance on live microphones, accents or noisy rooms. Longer uncached lines can take several seconds because the player receives each completed WAV.

## Open Cascade evaluation · December 18, 2026

The [three-PC configuration](CASCADE.md) used the upstream Qwen3-ASR 0.6B speech server on Windows, Qwen4-35B-A3B on the LLM PC, and the LiveKit rooms and speech synthesis on the simulator PC. All three machines have a 12 GiB RTX 3060.

The authenticated browser test fed eleven synthetic microphone turns into the Cloudflare site. The agent accepted “They are owned”, selected the True-Up branch, and read back Tuesday at 6:30 PM Pacific via Google Meet. The first five replies used Qwen4 wording. The flow used two Needle model passes in this run. The rest of the answers used local rules. Cohere independently transcribed the final audio and recovered the same day, time, time zone and meeting format. No real appointment was made.

### Measured GPU memory

These are the highest total device readings in 36 samples during the first part of the call. They include the desktop and other processes. The Windows recognizer also had Cohere loaded.

| Host | Active role | Highest sampled VRAM |
| --- | --- | ---: |
| Simulator | LiveKit, call rules, Mika | 10,177 MiB |
| LLM | Qwen4 | 11,083 MiB |
| Windows | Qwen3-ASR | 7,522 MiB |

### Voice latency and cache

The direct Mika worker began returning audio after 217–312 ms on two test lines once warm. Loading it through the UI after Caramel took about 38 seconds. The Caramel 2 female preset generated the 4.32-second preview in 3.2 seconds. The two preview recordings use the same text. Both transcribed correctly through Cohere.

The local MCP test replayed six typed answers with the model loaded. The second run used the persisted sentence bank after a simulator restart. The measurements cover the full WAV response, including the decision. The cold pass ran while other clips were being prepared. These figures cannot predict microphone endpointing, network delay or the time to the first streamed sample.

| Six-turn run | Cache hits | Median | p95 |
| --- | ---: | ---: | ---: |
| Fresh synthesis | 0 | 4,730 ms | 6,333 ms |
| Prepared clips | 6 | 9.5 ms | 229 ms |

A separate HTTPS browser test measured 4.68 seconds for a fresh Mika preview and 228 ms on immediate replay. Each was a single observation. Use the same machine and line when comparing voices.
