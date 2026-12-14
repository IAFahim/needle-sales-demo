# Voice web app

A web page where a person plays the homeowner in the solar sales call and talks to it by voice:
- Gemini Transcribe Live 1 transcribes the voice as it streams.
- The existing Mind (the safety rules, Needle 3, the extractors) and the StateSmith machines decide what happens.
- Pre-rendered speech answers.

Nothing in the call has an effect outside it.

Status on 11 December 2026: planned, API checked, not built yet.

| Read | What it holds |
|---|---|
| [PLAN.md](PLAN.md) | the final plan: architecture, audio path, latency, the 10-minute limit, failures, security, deployment, tests, milestones |
| [plan/](plan/) | the brief, the Codex and Gemini plans, and how they were compared |
| [asr-check/](asr-check/) | the live test: Gemini Transcribe Live 1, Gemini Transcribe 1 and Whisper on public clips at 16 kHz and 8 kHz |

Keys never go into this repo. Scripts read `GEMINI_API_KEY` from the environment or from `~/.config/needle-voice/keys.env`, outside the repo.
