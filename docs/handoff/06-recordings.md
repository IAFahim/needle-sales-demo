# The three real call recordings

On Dec 1 Fahim attached three real sales call recordings and the call script ("Solar script.pdf") to release `v0.0.1` of `needle-sales-demo`.

**Privacy:** the recordings, the script and anything taken from them stay out of the repos and the Pages site. In the shared project files they are under `recordings/raw/`. The callees are not named anywhere in the repos; this page calls them Call 1, 2 and 3.

First attempt: the files were pasted into the release body as `user-attachments` links, which the sandbox proxy refused. Fahim then attached them as release assets, which worked. Each is an 8 kHz stereo mp3, one channel per side.

## What was measured, and how

No speech model was available (Hugging Face and similar hosts were unreachable, the release had no model, and the PyPI `pocketsphinx` output was unusable). So only **who talks when** was measured, not words.

`tools/turns.py`: decode to 8 kHz stereo, 50 ms frames; a frame is speech on a channel when it is above -40 dBFS and within 10 dB of the other channel (to drop echo), join frames into turns. Channel 0 was taken as the agent: it talks about three times more and starts the script. `tools/ending.py` did the same for the last 40 s of each call and measured reply gaps.

| Call | Length | Agent talk | Callee talk | First sound |
|---|---|---|---|---|
| 1 | 505 s | 295 s in 70 turns | 99 s in 48 | callee at 2.3 s |
| 2 | 233 s | 170 s in 45 | 22 s in 17 | agent at 4.7 s, after 4.6 s of silence |
| 3 | 340 s | 205 s in 74 | 97 s in 43 | callee at 1.1 s |

All three were live people.

## Findings

Pickup:

- The callee's "hello" is short, 0.2 to 0.3 s.
- The agent then spoke after 3.8 s on one call and 0.5 s on another. On the third, nobody spoke for 4.6 s and the agent went first.
- The agent's first line was 1.1 to 3.5 s ("Hi, (lead name)?" per the script), then a pause. On one call there was no reply in 2.2 s and the agent went on.
- Pickup was over in under 10 s on all three.

Mid-call:

- People answered the agent after 0.9 to 1.6 s (median per call), 3 s at the 90th percentile, 4.45 s at most.

Endings (all three the same):

- The agent's goodbye, then the person's short "bye" (0.6 to 0.8 s) about a second later, then the line closed about a second after that.

## How they set the machines

- Pickup: silence after pickup means something is wrong, so the agent says "Hello?" (up to twice) instead of waiting long.
- Closing: answer wait 4500 ms (just above the 4.45 s maximum), bye wait 2000 ms, hang-up wait 1000 ms. See [05-closing.md](05-closing.md).
- The 20 s transfer wait is a guess; none of the calls had a transfer.

## The script

Opens "Hi, (Lead Name)? (short pause)". It makes claims like "state-sponsored" and "never pay for energy again". Those were not checked and deserve a compliance look before an agent says anything like them; the research plan's rule is that every claim comes from one approved policy table.

## Not done

Transcription. It needs a whisper model (for example `ggml-base.en.bin`) attached to the release, because model hosts were unreachable, and Fahim's own yes to build and run `whisper.cpp`, because running a downloaded program needs his word. A coordinator note saying to go ahead was not taken as his yes. The question is still open. Transcripts would go to the project files, not the repos.

Since Dec 7, the Whistle speech model runs offline in this project ([03-tooling.md](03-tooling.md)). Nothing in the repos has run it on these recordings. Whether to transcribe them, and with which model, is still Fahim's call ([09-open-items.md](09-open-items.md)).
