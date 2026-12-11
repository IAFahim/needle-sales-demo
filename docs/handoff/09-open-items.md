# Open items

What is left, as of 2026-12-07.

## Waiting on Fahim

- **Transcribing the recordings.** Needs a whisper model (for example `ggml-base.en.bin`) attached to release `v0.0.1`, because model hosts were unreachable from the sandbox, and Fahim's own yes to build and run `whisper.cpp`. Transcripts go to the project files, never the repos. See [06-recordings.md](06-recordings.md).
- **Merging this hand-off folder** (and the full plan in the learning repo) from branch `claude/handoff` into `main`.
- **`claude/pickup-split`**: the split experiment. Kept for reference; the recommendation is not to merge it ([04-pickup.md](04-pickup.md)).

## Known gaps in the built machines

Closing: the three gaps listed here before are fixed (checks `C.G1` to `C.G3`, search `C.X2`). Rounds 6 to 8 followed: 4 more real holes fixed in round 6 (3 Closing, 1 Pickup), 1 in round 7, none in round 8. Round 9 (2026-12-07) fixed the stage-machine items the runtime pointed to, and the gap of a hand-off with both `appointmentBooked` and `humanAsked`: the person is now offered first and the visit is kept unconfirmed (checks `K5a` to `K5d`). See `scenarios/Closing/rounds.md`, `scenarios/Pickup/rounds.md` and `scenarios/DisclosuresPlaying/rounds.md`. Still open:

1. Rounds 6 to 9 were played by one session as breaker and judge, not by separate agents (no subagent tool was available). A fresh round by independent agents would be stronger evidence.
2. `ClosingSm.png`, `PickupSm.png` and `DisclosuresPlayingSm.png` are stale: `tools/render5.mjs` needs `npm install` (mermaid, puppeteer and chromium) and could not run offline here. The simulators (`.sim.html`) are current.
3. A call transferred to a rep after a booked visit keeps `appointmentTentative` on. The rep must confirm or cancel the visit; nothing in the machines does it.
4. "Not interested" or "a real person" said before the opening has played reaches Closing, whose lines do not name the company or say that the caller is an AI. Closing has no input that says the opening has not played. The opening stage, when it is built, should decide what the first line after such an exit must say.

Pickup: the 15 s pickup timeout and 2 s silence tick are assumptions, not measured.

Relay calls: the two extra waits in Closing (13.5 s for an answer, 6 s for the bye) and in the disclosures (two more 30 s talk-over waits) are guesses, not measured. Relay mode is set only by Pickup; a relay operator heard after the pickup is treated as an ordinary caller. A relay talker's interjections still count towards the disclosures' interruption budget.

Closing's 20 s transfer wait is a guess.

## Odd calls (2026-12-11)

See [12-odd-calls.md](12-odd-calls.md). Open:

1. Most pipeline misses are Whistle on the flite voice: about 40% of clips score under the boundary's 0.50 floor. A run with real human voices, or a better synthetic voice, is needed before the pipeline number means much. Whether to change the floor is Fahim's call.
2. Five expectations were loosened as policy choices (a business answering may get a callback, an AI assistant may be marked do not call, and three more). Fahim may want them stricter.
3. Side talk in the same voice cannot be told apart from the caller.
4. `hold-in-middle` waits for the middle stage: the stub cannot hold.
5. `DisclosuresPlayingSm.png` and `ClosingSm.png` are staler still: they lack holds, fetching and the new exits.

## The next stages to build

The 96-state list in the learning repo (`states/`) and the plan's "StateSmith call structure" section are the map. In call order, still to build:

0. **Pre-dial gate**: code before any audio (consent, do-not-call lists, calling hours, jurisdiction and more). Probably plain code, not a machine.
1. **Opening and preamble**: Pickup hands a live person to `ReadyForOpening`. `DisclosuresPlaying` already plays the fixed disclosures; the rest of the preamble and the turn after it are not built.
2. **Identity**: challenge-response against the lead record.
3. **Icebreaker and discovery.**
4. **Qualify and suitability**, with the honest "not suitable" exit.
5. **Quote.**
6. **Read-back.**
7. **Commit**: this is where Closing's `BackToBooking` would land, and what sets Closing's `appointmentBooked` and `callbackAsked`.
8. **Contract sent, sale pending.**

Plus the **global exits** that fire from any state: stop, cancel or rescind, a sensitive event, a request for a human, a hostile or unlawful request, distress, "send me something in writing", and the others the plan lists. In this repo they go on each stage's outer composite, as Pickup and Closing do with stop, hang-up and a person asked for.

For each: one machine per stage, a `Stages.cs` function for each hand-off, five break rounds, invariants added to a search check like `C.X1`.

## Runtime

Built offline on 2026-12-07: see [11-runtime.md](11-runtime.md). A virtual-clock runtime (`checks/CallRuntime.cs`) sends `SILENCE_TICK` after `waitMs` of quiet and re-arms when `waitMs` changes, sends `SPEECH_DONE` on the current playback receipt, caps the transfer leg at 20 s and pulls it back on `cancelTransfer`, and handles a hang-up from either side at any moment. Pickup, Disclosures playing, a clearly named middle stub and Closing run as one call. Its checks include a seeded search over 50,000 calls (`RT.X1`); sizes are now set with `--rt-seeds`, `--rt-steps`, `--depth` and `--time` instead of environment variables.

Still open:

- **Needle itself**: the training data per event (about 120 examples per tool), and the two passes per turn described in the plan.
- **A real transport.** The runtime assumes every playback receipt arrives (or the line fails) and that pulling a transfer leg back is instant. A production transport must keep both promises, or report a connect that raced the pull-back in order.
- **Waits not measured**: the 30 s turn cut (now sent to the disclosures as `TALK_TIMEOUT`), Pickup's 2 s and 15 s, the 20 s transfer cap, the relay waits.
- **The middle stages** are a stub with scripted outcomes until they are built.

Stage machine changes the runtime work pointed to: all five were made on 2026-12-07 (branch `claude/r2-machines`), each with checks that failed before and pass after:

1. **Disclosures playing** now has `HUMAN_ASKED` and `NOT_INTERESTED` exits, handed to Closing (`K2a` to `K2h`).
2. **Pickup** has both exits too; the runtime no longer maps them to `PERSON_SPEAKS` (`K3a` to `K3i`).
3. **Closing** lets the stop acknowledgement play to its end. A question asked over it is answered after it by one neutral line, then the call ends; nothing after a stop promises a visit or a callback. The runtime's allowance for other lines after a stop is gone (`K1a` to `K1j`, `K6a` to `K6c`, `C.X1`, `RT.X1`).
4. **Relay mode** is carried from Pickup through the disclosures, the middle stub and Closing (`K4a` to `K4i`).
5. **A talk-over timeout in Disclosures**: the runtime's 30 s turn cut sends `TALK_TIMEOUT`, and the machine resumes the part (`K2d`, `K2e`, `K2i`).

## The script

The real call script makes claims like "state-sponsored" and "never pay for energy again". They need a compliance check before an agent says anything like them.

## Open items in the final plan

Copied from the plan's last section (`plan/final-plan.md` in the learning repo, once merged):

- Counsel: does a disclosed AI designation satisfy the "individual caller" name under 47 CFR 64.1200(d)(4)?
- Audit lead-vendor consent records before any number enters the dialer.
- Relay calls: video relay interpreters may not say "GA", so relay turn-taking needs live testing.
- Delayed labels (install, rescission) slow learning. Decide how long the review window is.
- A voice "stop" that Needle misses is caught by the sweep after the call, not instantly. Measure the false-continue rate.
- Euphemisms can slip past the sensitive-event and stop lexicons. Keep growing the strata from live misses.
- State emergency declarations lag the event. Keep a manual compliance override.
- Teach-back is weak against parroting. Test a delayed teach-back.
- Landline customers can't get an SMS OTP. Choose a mailed or voice OTP fallback.
- Colorado SB 26-189 takes effect January 1, 2027, if the attorney general's rules are done. Recheck the final rules.
- Counsel approves consent wording state by state and attests every guard. Budget that as a standing cost on each release.
- The pooled group bound still needs enough audited calls from small accent and speech-disability groups. Track time-to-quote for those groups.
- New York's algorithmic-pricing notice and the Massachusetts and California junk-fee rules are recent. Recheck them before launch.
- Confirm each lender's FTC Holder notice text before admitting its documents.

These are the judges' notes from Nov 25; none of the law in them has been rechecked since.
