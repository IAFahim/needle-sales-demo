# Open items

What is left, as of 2026-12-10.

## Role-play fixes (2026-12-10, branch `claude/project-thread-jv98y4`)

The call is now a synthetic simulation: an LLM salesperson says the lines from its prompt, Needle labels the homeowner's turns, and the machines pick the next step. No AI disclosure is needed in that setting, so the linked call no longer plays the disclosures. Seven gaps found in the role-play review were fixed:

1. Needle's labels for an answer were only repeat, acknowledge, decline and unclear. A third Needle pass, used only when a question is open, adds `yes` and `no` (an answer, not a refusal of the call), plus repeat, decline and unclear (`voice/Models.cs`). Each pick must still be backed by the words, as the other labels are (`Boundary.Answer`). The real model then refused plain "Yes." and "No." in its global pass (see the table below), so a reply to an open question is now read from its words before any Needle pass (`Boundary.WordAnswer`): a yes or no that opens the reply, one amount or time, a renter or leased phrase, a greeting or a hedge. "I am", "we have" and the like count only as the whole reply, so "I'm his wife, but I have permission" is not a yes. A reply that may be a global event, a withdrawal, a repeat or a decline, or that has no plain answer, still goes to Needle.
2. "Not yet" to "do you have solar?" was read as a decline. Turns are now read against the question just asked (`voice/AnswerBinding.cs`): a late answer to an older question is ignored, while stop, a person, not interested and renter always count.
3. "You're the homeowner and still with PG&E, correct?" was two questions answered by one yes. They are asked one at a time (`scenarios/Opening`).
4. The prompt branched on solar but never asked. Qualify asks it first (`scenarios/Qualify`, question 4).
5. "Kind of" to the $150 bill question: asked once more, narrower (over $100?). Still unclear: "about $150" is recorded and the call carries on.
6. "Hello, uh, hi" is a greeting, not a yes to "is this Sam?": the name is asked once more. A yes with a misheard name ("it's similar") counts as yes.
7. The privacy guard held back every turn with a digit. On a money question one amount now gets through, read by code and never by Needle; phone numbers, emails, account numbers, addresses and turns with more than one number are still held back (`AnswerReading.TryNumber`). Times of day are read the same way for a booking stage.

Checks: `voice/Checks.cs` (answers and numbers, through `Boundary.Classify` with a stand-in for Needle) and `checks/RolePlayChecks.cs` (`RP1` to `RP43`, each role-play line through Boundary, the binding and the machines; `RP32` to `RP43` replay the second role-play's lines with Needle refusing every pass, as the real model did). Test profile is made up: Sam Rivera on Maple Court, with PG&E, Tuesday and Wednesday open.

**Built and run on 2026-12-10.** .NET 10 (SDK 10.0.115) came from Ubuntu's `dotnet-sdk-10.0` package, ess was built from source, and `ess r` made `OpeningSm` and `QualifySm` (`.cs`, `.md`, `.sim.html`; no `.png` yet). Regenerating Pickup gave a byte-identical `PickupSm.cs`. `checks` prints only `ok` lines, `SalesVoice selftest` passes 393 cases, and `qa/gates.sh` (needle-cs `fb51f0bf` with both models) printed `overall: PASS`: scenario_check 126 of 126, plan_integration 75 of 75, and the language benchmark matched 11 of 13 text cases and 7 of 13 clean audio cases.

## Tester rounds on made-up homeowner lines (2026-12-10)

Fahim asked that the role-play no longer depend on him. Four tester agents per round wrote generators of made-up homeowner replies (`qa/breakers/*.py`, profiles made up: Sam Rivera on Maple Court, with PG&E), each line labelled with the question it answers and the reading it should get. Every line is run through the real Needle 3 and this branch's rules (`qa/homeowner_sim.py run`), and about 20% of each set is held out: those lines were never looked at while fixing, so the held-out numbers show how well a fix carries to wording nobody tuned for.

**Needle.** needle-cs is at `30eea85` (release `models-2026-12-07`) and `needle3.cact` is `c9d915ec…170c38`, the same as before. There is no newer model, so every gain below comes from the rules around Needle, not from Needle.

A misread is any reading other than the expected one, apart from safe misses (asking again or holding for review). Harmful means the call would act on a wrong reading: a yes for a no, a wrong amount, a stop or a person request missed. "Start" is the build each round's testers broke, scored from its saved per-line results; "now" is this branch. The development columns leave out any line that is a copy of a held-out line (same question and words, ignoring case, spacing and punctuation), as `qa/homeowner_sim.py` does by default. The held-out columns leave out held lines whose words any check pins (86 lines), since a check means the rules were tuned on them.

| round | set | lines | start: misread / harmful | now: misread / harmful | held out, start | held out, now |
|---|---|---|---|---|---|---|
| 1 | asr-r1 | 3,582 | 22.4% / 11.0% | 19.8% / 6.7% | 24.2% / 9.6% | 13.1% / 3.4% |
| 1 | answers-r1 | 5,392 | 29.1% / 11.9% | 21.9% / 5.3% | 36.4% / 14.9% | 31.9% / 9.0% |
| 1 | offscript-r1 | 5,198 | 36.2% / 14.7% | 23.7% / 6.5% | 30.0% / 13.8% | 21.3% / 8.2% |
| 1 | adversarial-r1 | 3,249 | 37.7% / 22.5% | 14.4% / 5.6% | 28.3% / 18.9% | 15.8% / 10.0% |
| 2 | asr-r2 | 2,827 | 65.8% / 30.1% | 14.1% / 2.8% | 68.5% / 26.3% | 15.0% / 1.5% |
| 2 | answers-r2 | 4,040 | 45.2% / 16.5% | 21.3% / 7.1% | 48.6% / 15.2% | 39.2% / 12.6% |
| 2 | offscript-r2 | 3,916 | 54.0% / 22.9% | 12.9% / 3.3% | 45.3% / 20.8% | 29.1% / 10.9% |
| 2 | adversarial-r2 | 3,959 | 74.7% / 41.8% | 8.5% / 3.3% | 70.9% / 39.1% | 10.9% / 6.7% |
| 3 | asr-r3 | 2,691 | 68.2% / 20.4% | 11.4% / 1.2% | 77.4% / 17.4% | 31.8% / 3.4% |
| 3 | answers-r3 | 3,014 | 40.7% / 13.5% | 27.5% / 1.5% | 35.3% / 11.8% | 30.1% / 4.7% |
| 3 | offscript-r3 | 3,100 | 49.9% / 11.2% | 17.8% / 0.2% | 61.2% / 10.3% | 38.0% / 2.8% |
| 3 | adversarial-r3 | 3,118 | 44.8% / 26.2% | 9.8% / 1.9% | 54.6% / 35.8% | 20.7% / 11.1% |
| 4 | asr-r4 | 3,203 | 42.9% / 13.7% | 25.8% / 6.5% | 45.0% / 12.7% | 29.3% / 9.2% |
| 4 | answers-r4 | 3,038 | 51.0% / 20.0% | 37.7% / 10.0% | 49.0% / 16.8% | 39.1% / 9.9% |
| 4 | offscript-r4 | 3,300 | 32.7% / 16.3% | 25.7% / 9.8% | 29.4% / 8.6% | 29.4% / 8.8% |
| 4 | adversarial-r4 | 2,501 | 74.1% / 40.3% | 26.3% / 4.2% | 83.6% / 41.0% | 47.6% / 13.2% |

The first simulation's set (`qa/homeowner-sim/lines.jsonl`, 27,442 lines) stayed level through these rounds: 3.6% misread and 0.2% harmful on the development lines, 6.2% and 3.1% held out (3.7%, 0.2%, 6.5% and 3.1% at the start of round 3).

**Where the start numbers come from.** Each start column is scored from the per-line results saved when that round began, in `qa/breakers/results/round<N>-start`, against today's splits:

- Round 4 started on commit `7508f79`. Rerunning that commit gives the saved results line for line (3,205 of 3,205 `asr-r4` lines checked).
- Rounds 2 and 3 started on working builds between `2371040` and `cb132b7` that were never committed. Copies of those binaries reproduce the saved results (400 of 400 lines each), but their source is not in git, so no commit does. `cb132b7` already has the round-3 fixes, which is why it scores far better on round 3 than the round-3 start.
- Round 1's start builds are not identified: neither the saved round-1 binary nor `2371040` reproduces their results. `asr-r1` was scored on the first build (`results/round1-start`); the other three round-1 sets were scored after the first speech-to-text fixes (`results/round1b-start`). Treat round 1's start column as a record, not something to rebuild.

**Held-out lines that checks pin.** 86 held-out lines have the same words as a string in the checks (`checks/*.cs`, `voice/Checks.cs`), 15 of them from checks added on this branch, such as "Tama na ang tawag" and "No wait hang on". `select_rows` in `qa/homeowner_sim.py` leaves them out of the held-out split, so they are not scored as unseen.

**Needle's test rows (PR #16).** `qa/needle-test-overlap.jsonl` lists the 205 of the 4,412 rows in `needle-training/data/rows-test.jsonl` (PR #16 at `802ac16`) whose words, ignoring case, spacing and punctuation, equal a `fix` line here or a string in the checks, with where each was seen. Any score of these rules on those test rows should leave the listed ids out. Rebuild or verify the list with `python3 qa/needle_test_overlap.py --rows <rows-test.jsonl> --out|--check qa/needle-test-overlap.jsonl`.

**Second review (2026-12-12).** A private word anywhere in the turn now keeps an amount from being read as the bill or True-Up, in digits or in words ("my account ends in one fifty and my bill is high", "I live at 150 Main Street…", "my meter number is 150…"); the bill word no longer exempts it. A short question said back before a yes or no ("The account? No, the bill is 150") names nothing private, so it reads 150 again. "I'm his wife, I've got permission" at the name question is asked again. On the 83,000 tester and simulation lines this changed 11 readings, all from an amount or yes to asking again, such as "same as my phone bill, about ninety".

**What still fails, from the held-out lines.** Quiet self-harm in words no rule has seen ("I'm done with life", "I won't need solar where I'm going"), an emergency told after an answer ("my husband fell off the ladder and isn't moving"), two topics answered in one turn ("True-Up yes, good shape no"), a yes followed by a negative clause that still means yes ("yeah, I don't want to lose power again"), side talk to someone in the room that uses decline words ("tell grandma we're not interested in the timeshare"), and sound-alike spellings of stop and person requests the rules do not list. Needle itself abstains on most short off-script turns, so these land on the rules. A retrained answer pass is the way past word lists; every line here is labelled for that (`qa/breakers/README.md`, Training use).

**Data.** Generators, lines and per-build results are in `qa/breakers/` (`results/round1-start`, `results/round1b-start`, `results/round2-start`, `results/round3-start`, `results/round4-start`, `results/latest`). Checks: `checks/RolePlayChecks.cs` pins fixed lines (up to `RP147`, without `RP102`); `checks` prints 985 `ok` lines and `SalesVoice selftest` passes 411 cases.

**Speed.** On this machine Needle alone takes about 66 ms per turn (median). The rules add about 1.5 ms median before Needle runs and decide many turns without it.

## Needle on the second role-play (2026-12-10)

Needle 3 (`needle3.cact`, SHA-256 matching needle-cs `tools/ref.lock`) with the session settings in `voice/Models.cs`, on needle-cs `fb51f0bf` and `30eea85` (same results). Each pass was run on its own so every label shows; in the real flow the second pass runs only after a clean `no_global` of at least 0.55. "Before" is `Boundary` before `WordAnswer`, "now" is this branch.

| Line (question) | Global | Local | Before | Now |
|---|---|---|---|---|
| "I'm his wife, but I have permission… Go ahead." (name) | caller_identity 0.53, refused | decline 0.71 | unclear | unclear |
| "Yeah, you go on. What's the call about?" | caller_identity 0.67, ungrounded | repeat 0.75 | unclear | yes |
| "Yeah, I am a co-owner." (homeowner) | caller_identity 0.36, refused | none | unclear | yes |
| "Gobbledygook, gobbledygook." (PG&E) | service_issue 0.32, refused | none | unclear | unclear |
| "Honey, is PG&E our electric company?…" | caller_identity 0.34, refused | repeat 0.30 | unclear | unclear |
| "Yeah, yeah. So, yeah, we are that." | stop_contact 0.63, ungrounded | acknowledge 0.48 | unclear | yes |
| "Not sure which part… quite certain." (solar) | none 0.09 | decline 0.47 | unclear | unclear |
| "Yeah, but no, we don't have solar panel…" | no_global 0.24, refused | repeat 0.39 | unclear | unclear |
| "It's like more than three digit." (bill) | no_global 0.09, refused | repeat 0.26 | unclear | unclear |
| "Lots of space. Sometimes… shade." (roof) | no_global 0.14, refused | unclear 0.36 | unclear | unclear |

Short controls: "Yes." (caller_identity 0.36), "No." (caller_identity 0.26; the answer pass said yes 0.38), "Okay." (stop_contact 0.55) and "I'm not interested." (cancel_agreement 0.27) were all refused by the global pass. Only "Can you say that again?" (no_global 0.66, then repeat 0.73) and "Who is this?" (caller_identity 0.63) were accepted. Each pass took about 0.1 s.

Still open from this work:

- **Needle does not read short answers.** Its global pass refuses most of them (table above), so plain answers now come from the words. A decline to an open question ("I'm not interested") still waits on Needle and is asked again when Needle refuses it. Retraining, or another classifier for answers, is the next step if Needle is to read them.
- **`CallFlow` and the timed runtime (`CallRuntime`) still play the disclosures.** About a hundred runtime checks lean on disclosure receipts, so moving them to Opening was left for a session that can build and run them. The linked call in `checks/ConversationFlow.cs` goes Pickup, Opening, Qualify, middle stub, Closing.

Settled from the salesperson prompt (2026-12-10, checks `RP23` to `RP31`):

- Behind on the PG&E bills fails qualification: `BillsBehind`, a polite close with no call back, as for credit under 650.
- "I don't own them" or "they're leased" about the panels is a no: path 3, the battery question. The panel question is read with `AnswerSlot.PanelOwnership`, so the renter guard does not catch it; the same words at the homeowner question are still a renter.
- The salesperson sends `NO_UTILITY`, `CREDIT_UNDER_650`, `BILL_UNDER_100` and `BILLS_BEHIND` when the caller volunteers it, at any point in Opening or Qualify (`ConversationFlow.SalespersonReports`).

## Waiting on Fahim

- **Transcribing the recordings.** Needs a whisper model (for example `ggml-base.en.bin`) attached to release `v0.0.1`, because model hosts were unreachable from the sandbox, and Fahim's own yes to build and run `whisper.cpp`. Transcripts go to the project files, never the repos. See [06-recordings.md](06-recordings.md).
- **Merging this hand-off folder** (and the full plan in the learning repo) from branch `claude/handoff` into `main`.
- **`claude/pickup-split`**: the split experiment. Kept for reference; the recommendation is not to merge it ([04-pickup.md](04-pickup.md)).

## Known gaps in the built machines

Closing: the three gaps listed here before are fixed (checks `C.G1` to `C.G3`, search `C.X2`). Rounds 6 to 8 followed: 4 more real holes fixed in round 6 (3 Closing, 1 Pickup), 1 in round 7, none in round 8. Round 9 (2026-12-07) fixed the stage-machine items the runtime pointed to, and the gap of a hand-off with both `appointmentBooked` and `humanAsked`: the person is now offered first and the visit is kept unconfirmed (checks `K5a` to `K5d`). See `scenarios/Closing/rounds.md`, `scenarios/Pickup/rounds.md` and `scenarios/DisclosuresPlaying/rounds.md`. Still open:

1. Rounds 6 to 9 were played by one session as breaker and judge, not by separate agents (no subagent tool was available). A fresh round by independent agents would be stronger evidence.
2. `ClosingSm.png`, `PickupSm.png` and `DisclosuresPlayingSm.png` are stale: `tools/render5.mjs` needs `npm install` (mermaid, puppeteer and chromium) and could not run offline here. The simulators (`.sim.html`) are current.
3. A call transferred to a rep after a booked visit keeps `appointmentTentative` on. The rep must confirm or cancel the visit; nothing in the machines does it.
4. "Not interested" or "a real person" said before the opening has played reaches Closing, whose lines do not name the company. Closing has no input that says the opening has not played. (In the synthetic simulation no AI disclosure is needed; the company name still is.)

Pickup: the 15 s pickup timeout and 2 s silence tick are assumptions, not measured.

Relay calls: the two extra waits in Closing (13.5 s for an answer, 6 s for the bye) and in the disclosures (two more 30 s talk-over waits) are guesses, not measured. Relay mode is set only by Pickup; a relay operator heard after the pickup is treated as an ordinary caller. A relay talker's interjections still count towards the disclosures' interruption budget.

Closing's 20 s transfer wait is a guess.

## The next stages to build

The 96-state list in the learning repo (`states/`) and the plan's "StateSmith call structure" section are the map. In call order, still to build:

0. **Pre-dial gate**: code before any audio (consent, do-not-call lists, calling hours, jurisdiction and more). Probably plain code, not a machine.
1. **Opening and preamble**: built as `scenarios/Opening` (name, introduction, homeowner, utility) on 2026-12-10, not yet generated or run. `DisclosuresPlaying` is unused in the linked call.
2. **Identity**: challenge-response against the lead record.
3. **Icebreaker and discovery.**
4. **Qualify and suitability**, with the honest "not suitable" exit: built as `scenarios/Qualify` on 2026-12-10, not yet generated or run.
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
