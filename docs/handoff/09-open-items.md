# Open items

What is left, as of 2026-12-06.

## Waiting on Fahim

- **Transcribing the recordings.** Needs a whisper model (for example `ggml-base.en.bin`) attached to release `v0.0.1`, because model hosts were unreachable from the sandbox, and Fahim's own yes to build and run `whisper.cpp`. Transcripts go to the project files, never the repos. See [06-recordings.md](06-recordings.md).
- **Merging this hand-off folder** (and the full plan in the learning repo) from branch `claude/handoff` into `main`.
- **`claude/pickup-split`**: the split experiment. Kept for reference; the recommendation is not to merge it ([04-pickup.md](04-pickup.md)).

## Known gaps in the built machines

Closing: the three gaps listed here before are fixed (checks `C.G1` to `C.G3`, search `C.X2`). Rounds 6 to 8 followed: 4 more real holes fixed in round 6 (3 Closing, 1 Pickup), 1 in round 7, none in round 8. See `scenarios/Closing/rounds.md` and `scenarios/Pickup/rounds.md`. Still open:

1. A hand-off with both `appointmentBooked` and `humanAsked` reads back the visit and never offers the person, because `WhyClosing` takes the first true flag. The commit stage, when it is built, should not hand over both unless the person request was already answered.
2. Rounds 6 to 8 were played by one session as breaker and judge, not by separate agents (no subagent tool was available). A fresh round by independent agents would be stronger evidence.
3. `ClosingSm.png` and `PickupSm.png` are stale: `tools/render5.mjs` needs `npm install` (mermaid, puppeteer and chromium) and could not run offline here. The simulators (`.sim.html`) are current.

Pickup: the 15 s pickup timeout and 2 s silence tick are assumptions, not measured.

Closing's 20 s transfer wait is a guess.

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

Built offline on 2026-12-07: see [11-runtime.md](11-runtime.md). A virtual-clock runtime (`checks/CallRuntime.cs`) sends `SILENCE_TICK` after `waitMs` of quiet and re-arms when `waitMs` changes, sends `SPEECH_DONE` on the current playback receipt, caps the transfer leg at 20 s and pulls it back on `cancelTransfer`, and handles a hang-up from either side at any moment. Pickup, Disclosures playing, a clearly named middle stub and Closing run as one call. 105 checks, including a seeded search over 50,000 calls.

Still open:

- **Needle itself**: the training data per event (about 120 examples per tool), and the two passes per turn described in the plan.
- **A real transport.** The runtime assumes every playback receipt arrives (or the line fails) and that pulling a transfer leg back is instant. A production transport must keep both promises, or report a connect that raced the pull-back in order.
- **Waits not measured**: the 30 s turn cut, Pickup's 2 s and 15 s, the 20 s transfer cap.
- **The middle stages** are a stub with scripted outcomes until they are built.

Stage machine changes the runtime work points to (not made; no `.puml` was edited):

1. **Disclosures playing** handles only `STOP` and `HANGUP`. "Can I talk to a real person?" or "not interested" during the opening is dropped, and the call carries on to the pitch. It needs the global exits the plan lists (`HUMAN_ASKED`, `NOT_INTERESTED` at least).
2. **Pickup** has no "not interested" or "a real person" either; the runtime maps those to `PERSON_SPEAKS`, so the call goes on to the disclosures.
3. **Closing** answers a question after a stop: in `AcknowledgingStop`, `QUESTION` goes to `AnsweringLastQuestion`, which cuts off the "I've taken your number off our list" line before it finishes. A second question goes to `FinalGoodbye`, whose README line is "The specialist will cover that on Tuesday", though a stop has just cancelled any visit. Replay: `--rt-replay "-" "s:PersonSpeaks s:Stop s:Question drain"`. A guard such as `Goodbye : QUESTION [stopRequested]` answered only by an identity line, or `AcknowledgingStop : QUESTION` consumed until the line ends, would close it. The runtime's search allows these two prompts after a stop for now and says so.
4. **Relay mode** stops at Pickup. Disclosures and Closing have no relay flag, so a relay call gets the normal 4.5 s answer wait. Closing would need an input like `relayMode` that lengthens `waitMs`.
5. **A talk-over timeout in Disclosures**, like Pickup's `PICKUP_TIMEOUT` in `AlreadyTalking`, would let the machine decide what happens to an endless talker. Today the runtime's 30 s turn cut and the interruption budget end it.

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
