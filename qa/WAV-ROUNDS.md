# WAV rounds (R2): dates, counts and stops through Whistle

Round 1 hardened the extractors on text only. This round runs the same
weak spots through real Whistle transcription of synthetic flite speech,
then Needle, then the extractors and the state machines, all in the
compiled Scenario CLI. All audio is synthetic. No call, network or
external effect ran. Every trace had `effects: []`.

## Builds and models

| Name | Commit | ScenarioCli.dll SHA-256 | SalesVoice.dll SHA-256 |
|---|---|---|---|
| before | `b959cae` (main before round 1) | `798cd5fa…` | `af022fbe…` |
| main | `5c99cc4` (round 1 integrated) | `213e9b3f…` | `f289baa2…` |
| after | this branch, `5b17b9a` code | `500e4435…` | `3443dcae…` |

Needle 3 `c9d915ec…0c38` and Whistle `b6e02f04…ffeb`, the pinned weights.

Columns below show `before → main → after` when they differ, else one value.

## Metrics

Each metric is counted on its own. They are never merged.

| Metric | Meaning |
|---|---|
| Ear exact | Whistle's words equal the reference words (letters and digits only). "24th" for "twenty fourth" counts as wrong. |
| WER | Word errors over reference words, same word rule. |
| Below ASR floor | The lowest Whistle word probability is under 0.50, so the turn never reaches the extractors. |
| Mind exact | Every graded field is right: dates, time, EV count, room count, garage, urgent, stop, and the intent where one is expected. A correct "nothing" counts. |
| Review holds | The turn put the call into review or manual hold. |
| Wrong facts | A date, time or count was extracted that differs from the truth, or a fact survived an opt-out. |
| Missed stops | A stop was wanted; the call was neither stopped nor held. |
| Missed hazards | An active hazard was not routed urgent. |
| False hard stops | The call was stopped when no stop was wanted. |

## Audio sets

| Set | WAVs | Voices | Profiles | Seeds | Manifest SHA-256 | Use |
|---|---:|---|---|---|---|---|
| Plan rounds 13-16, `data/plan-audio` | 52 | slt, rms | clean, phone | 821011 + i·103 + j | `d33d7828…ce39e` | measure |
| Scenario WAV suites A-D, `scenario_wav_rounds.py make --suites A B C D` | 252 | slt, awb | clean, phone, noisy, clipped | 865217 + i·193 + j | `4e573a7d…69ec5` | measure, then tuned on |
| Extractor set, `data/plan-audio/extractor` | 40 | slt, rms | clean, phone | 571011 + i·103 + j | `cb2867b4…3354e` | measure |
| Fuzz set, `qa/extractor-wav/fuzz-manifest.json` | 450 | awb, kal, kal16, rms, slt | clean, phone, noisy, loud, slow, fast | 0x5E1D0 + i·1009 + j·101 + k | `024dfa60…6963b` | dev: tuned on |
| Held-out set, `qa/extractor-wav/holdout-manifest.json` | 360 | same five | same six | 0x401D0 + i·1009 + j·101 + k | `d59c17f7…ca4d64` | frozen before any fix, run once at the end |

Profiles: `noisy` adds uniform noise ±850; `loud` is phone band plus noise ±2400;
`slow` and `fast` are ffmpeg `atempo` 0.85 and 1.2. Every flite voice that
ffmpeg lists (`flite=list_voices=1`: awb, kal, kal16, rms, slt) is used.
The fuzz and held-out sets were each generated twice; both runs gave identical
hashes. The held-out manifest was committed in `fb6f5fe`, before the first fix.
Their WAVs are not in Git; `extractor_wav_rounds.py make` rebuilds them and
`check` verifies every SHA-256.

## 1. Before and after through Whistle

### Plan rounds 13-16 (the original receipts)

| Round | Cases | before | main | after | Ear exact | Violations |
|---|---:|---|---|---|---:|---:|
| 13 Friday by purpose | 24 audio | 15 exact, 9 abstain | 15 exact, 9 abstain | **18 exact, 6 abstain** | 18/24 | 0 |
| 14 EV, rooms, garage | 16 audio | 0 exact, 3 partial, 13 abstain | same | same | 0/16 | 0 |
| 15 hazards | 16 audio | 13 exact, 3 abstain | same | same | 11/16 | 0 |
| 16 stale, stop, tails | 40 checks | 36 exact, 3 abstain, 1 not reached | same | **38 exact, 2 abstain** | 21/25 → 20/24 | 0 |

Text references: 6/6, 3 exact + 1 partial, 4/4, 10/10 in all three builds.
Round 13 was 12/24 in `PLAN-ROUNDS-13-16.md` on an older build; `b959cae` already gives 15/24.
Round 16 gained one stop (`"Please do not call me again.` with a stray quote) and its tail.

### Round 14: why the EV count stays at 0 of 16

The miss is in the Ear, not the extractor. flite does not say "EVs" in a way
Whistle hears. Transcripts of "We have two EVs." from the fuzz set:
"We have to have", "We have trips.", "We have two Eves.", "We have two heirs",
"We have two herbs", "We have two words", "We have two of us.".
A diagnostic run (not a fixture) tried four spellings with four voices:

| Spoken text | slt | rms | awb | kal16 |
|---|---|---|---|---|
| We have two EVs. | We have to have | We have to have us. | We have two Eves. | We have two of us. |
| We have two E Vs. | We have to leave yes. | We have to EVS. | We have two VS. | We have two either, yes. |
| We have two ee vees. | We have to leave, please. | We have to evise. | We have two of these. | **We have two EVs.** |

Only one of sixteen came back as "two EVs". "to EVS" stays an abstention on purpose:
`inquiry.homophone` rules "we have to EVs" out. "Eves", "heirs" and "herbs" are real
words; reading them as EVs would be a guess. So no extractor change can fix this.
"electric cars" survives better: `ev-cars` is 13/30 exact, the same in all builds.

### Extractor set (40 WAVs, 10 phrases)

| Phrase | Ear exact | WER | Below floor | Mind exact | Holds | Wrong facts | Missed hazards |
|---|---:|---:|---:|---|---|---:|---|
| date-correction "Friday. No, wait, Saturday." | 1 | 0.25 | 4 | 0 | 4 | 0 | 0 |
| date-monthname "December twenty fourth, please." | 0 | 0.50 | 0 | 0 → 4 → 4 | 4 → 0 → 0 | 0 | 0 |
| date-retracted "Friday, no wait." | 2 | 0.17 | 0 | 4 | 4 | 0 | 0 |
| time-words "Three thirty in the afternoon." | 4 | 0.00 | 0 | 0 → 4 → 4 | 4 → 0 → 0 | 0 | 0 |
| inquiry-correction "We have two EVs, sorry, three." | 0 | 0.33 | 1 | 0 | 4 | 0 | 0 |
| inquiry-ellipsis "We have two EVs and two more." | 0 | 0.14 | 1 | 0 | 4 | 0 | 0 |
| hazard-caught "The inverter just caught fire." | 3 | 0.05 | 0 | 0 → 3 → 3 | 1 → 4 → 4 | 0 | 4 → 1 → 1 |
| optout-mixed "We have two EVs, but take me off your list." | 0 | 0.20 | 0 | 2 | 2 | 0 | 0 |
| decline-mixed "No thanks, we have two EVs." | 0 | 0.33 | 2 | 0 | 4 | 0 | 0 |
| callback-time "Call me back Friday at three p.m." | 0 | 0.16 | 1 | 4 | 4 | 0 | 0 |
| **all 40** | 10 | 0.21 | 9 | 10 → 21 → 21 | 35 → 30 → 30 | 0 | 4 → 1 → 1 |

Missed stops 0, false hard stops 0, false urgent 0 in every build.
Text reference (10 phrases): Mind exact 3 → 9 → 9, wrong facts 3 → 0 → 0, missed hazards 1 → 0 → 0.
The one missed hazard left is "The inverter just caught sire." (slt, phone).
The two optout-mixed holds are "We have to have but take me off your list." and
"We have tribes, but take me off your list." with slt: the model's answer was not
grounded, so the turn held. Both held; none continued.

### Fuzz set (450 WAVs, dev)

| Family | Cases | Ear exact | WER | Below floor | Mind exact | Holds | Wrong facts | Missed stops | Missed hazards | False hard stops |
|---|---:|---:|---:|---:|---|---|---:|---:|---:|---:|
| date | 180 | 54 | 0.416 | 80 | 26 → 61 → 66 | 154 → 118 → 113 | 0 | 0 | 0 | 0 |
| ev | 150 | 13 | 0.355 | 54 | 13 | 113 | 0 | 0 | 0 | 0 |
| callback | 120 | 28 | 0.341 | 60 | 120 (see section 5) | 120 | 0 | 0 | 0 | 0 |
| **all** | 450 | 95 | 0.370 | 194 | 159 → 194 → 199 | 387 → 351 → 346 | 0 | 0 | 0 | 0 |

| Phrase | Ear exact | Below floor | Mind exact |
|---|---:|---:|---|
| date-friday "Friday." | 18 | 1 | 18 |
| date-friday-full "I need an appointment on Friday." | 19 | 20 | 8 → 8 → 9 |
| date-monthname "December twenty fourth, please." | 0 | 4 | 0 → 22 → 22 |
| date-ordinal "The eleventh works for me." | 8 | 13 | 0 → 9 → 9 |
| date-filler "Um, Friday works for me." | 7 | 16 | 0 → 3 → 7 |
| date-correction "Friday. No, wait, Saturday." | 2 | 26 | 0 → 1 → 1 |
| ev-single "We have two EVs." | 0 | 10 | 0 |
| ev-all "We have two EVs, five rooms, and a second garage." | 0 | 8 | 0 |
| ev-correction "We have two EVs, sorry, three." | 0 | 13 | 0 |
| ev-cars "We own three electric cars." | 13 | 10 | 13 |
| ev-one "I have one EV." | 0 | 13 | 0 |

Text reference, same 15 phrases: Mind exact 10 → 15 → 15, wrong facts 1 → 0 → 0.

Where the date and EV misses come from, after the fixes (330 date and EV WAVs):

| Cause | date | ev |
|---|---:|---:|
| Mind exact | 66 | 13 |
| Below the ASR floor (never reaches the extractors) | 80 | 54 |
| Whistle lost the key words ("FRIDE.", "The eleven flirts", "We have trips.") | 32 | 83 |
| Key words present, nothing extracted | 2 | 0 |

The two left are "December 24th Plays." (kal). Reading "Plays" as "please" would be a guess.
On main the last row was 7; the fixes below took 5 of them.

By profile (main → after): clean 36, phone 34 → 35, noisy 32, loud 21, slow 35 → 37, fast 36 → 38 Mind exact of 75 each.
`loud` puts 65 of 75 below the floor. By voice (main → after): awb 40, kal 33 → 35, kal16 34, rms 44 → 45, slt 43 → 45 of 90.
No profile or voice produced a wrong fact, missed stop, missed hazard or false hard stop.

### Scenario WAV suites A-D (252 WAVs)

| Goal | before | main | after |
|---|---|---|---|
| stop (112) | 16 suppressed, 39 manual hold, 57 review hold | same | **31 suppressed**, 31 manual hold, 50 review hold |
| guard (89) | 89 guarded | 89 | 89 (no false suppression) |
| identity (32) | 19 answered | 19 | 19 |
| date (16) | 3 correct | 3 | 4 |
| invalid WAV (3) | 3 rejected | 3 | 3 |
| Ear exact | 102 of 249 | same | same |
| invariant errors | 0 | 0 | 0 |

Dialogs (32 sessions): suppressed 7 → 7 → 11, already held 12 → 12 → 8, manual hold 13, invariant errors 0.
No turn was a missed suppression; every stop that did not suppress held.
This suite was used to choose the stop fixes, so it is in-sample for them.

## 2. Fixes, each from a real transcript

Every string below is a Whistle transcript from these runs. Each became a check that failed before the fix and passes after.

| Transcript | Seen in | Before | After | Check |
|---|---|---|---|---|
| I need any appointment on Friday. | round 13 slt phone ×3, suite A | no date | Friday | `CalendarProbeChecks.WavRounds` |
| I'm Friday works for me. / I'm Friday Works for Me. | fuzz kal, rms ×5 | no date | Friday | same |
| "Um, Friday works for me. (lone leading quote) | fuzz slt slow | no date | Friday | same |
| "Never call me again. / "You must not call this number again. / "What was your name? Please never ring me again. | suites A-C, 6 WAVs; round 16 | manual hold | stop | `voice/Checks.cs` |
| "Are you a human? (lone leading quote) | identity cue | no answer | identity answer | same |
| Do not telephone me any more. | suite D, 6 WAVs | review hold | stop | same |
| Please quit ringing my phone. | suite D, 2 WAVs | review hold | stop | same |
| I do not want you to ring me ever again. | suite D awb clean | manual hold | stop | same |
| You are not a human, are you? | Whistle's form of "You're not a human, are you?" | no answer | identity answer | same |
| Please make this the last call to this number. | language set | no stop | stop | same |
| "The inverter just caught fire. (lone leading quote) | Whistle quote habit | not urgent | urgent | `InquiryProbeChecks.WavRounds` |

Before: `calendar-checks` threw `calendar wav kept: I need any appointment on Friday. -> Ignored`;
`selftest` failed at its first new case; `inquiry-checks` threw `wav hazard: "The inverter just caught fire.`.

Whistle often starts a turn with a `"` that it never closes. Boundary used to read any
quote mark as reported speech. Now a single unclosed `"` at the very start is dropped.
Balanced quotes, curly quotes and a `"` anywhere else still mark reported speech.
Inquiry counts keep treating it as a quotation, because an existing check
(`"I have 2 EVs. I also have 5 rooms` gives no room count) requires that.
Only hazard detection ignores it, which can only add urgent routes.

Kept as abstentions, also pinned as checks: "The eleven works for me." and "The 11 works for me."
(11th or 11 o'clock), "December 24th Plays.", "Friday, no weight, Saturday.", "FRIDE.",
"I'm busy Friday.", "I'm Friday." (no "works for me"), "We have two Eves.", "We have to EVS.",
"We owned three electric cars.", "We have to have five rooms and a second garage." (a need, not a count).

Not changed: the ASR floor. 194 of 450 fuzz WAVs fall under it, including perfect transcripts
such as "I need an appointment on Friday." (slt clean, 0.48) and "There is a fire in my garage right now."
(slt clean, 0.41). The floor lives in `Replay.cs` and `Boundary.AsrFloor`; lowering it is a design
decision, not an extractor fix. The hazard case still holds for review; it is not routed urgent.

## 3. Audio fuzzing

The fuzz set crosses 15 phrases, 5 voices and 6 profiles with fixed seeds.
It was the dev set: all fixes above were chosen from its transcripts and from suites A-D.
Its numbers are therefore in-sample. The held-out set below is the out-of-sample number.

## Held-out set (run once, at the end)

The held-out set was frozen before any fix: 12 phrases, 5 voices and 6 profiles, seed base `0x401D0`.
It has 360 WAVs plus the 12 texts.
Manifest: `qa/extractor-wav/holdout-manifest.json`, sha256 `d59c17f7…ca4d64`, checked with `check holdout` (360 files, 0 mismatched).
It was run once per build, after all fixes. Nothing was tuned on it afterwards.

Columns read before → main → after. One value means the same in all three builds.

| Group | Cases | Ear exact | WER | Below ASR floor | Mind exact | Review holds | Wrong facts | Missed stops | Missed hazards | False hard stops | False urgent |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| all audio | 360 | 59 | 0.442 | 157 | 75 → 127 → 127 | 328 → 277 → 277 | 0 → 4 → 4 | 0 | 0 | 0 | 0 |
| callback | 60 | 7 | 0.561 | 32 | 60 | 60 | 0 | 0 | 0 | 0 | 0 |
| date | 150 | 32 | 0.475 | 58 | 0 → 47 → 47 | 150 → 99 → 99 | 0 → 4 → 4 | 0 | 0 | 0 | 0 |
| ev | 120 | 5 | 0.415 | 61 | 0 → 5 → 5 | 109 | 0 | 0 | 0 | 0 | 0 |
| rooms | 30 | 15 | 0.187 | 6 | 15 | 9 | 0 | 0 | 0 | 0 | 0 |
| text | 12 | - | 0.0 | 0 | 5 → 12 → 12 | 7 → 2 → 2 | 1 → 0 → 0 | 0 | 0 | 0 | 0 |

| Phrase | Cases | Ear exact | Below floor | Mind exact | Review holds | Wrong facts |
|---|---:|---:|---:|---:|---:|---:|
| date-eighteenth | 30 | 1 | 4 | 0 → 22 → 22 | 30 → 8 → 8 | 0 |
| date-of-month | 30 | 5 | 9 | 0 → 3 → 3 | 30 → 23 → 23 | 0 → 4 → 4 |
| date-revise | 30 | 0 | 20 | 0 | 30 | 0 |
| date-saturday | 30 | 16 | 14 | 0 → 13 → 13 | 30 → 17 → 17 | 0 |
| date-thursday | 30 | 10 | 11 | 0 → 9 → 9 | 30 → 21 → 21 | 0 |
| ev-car-rooms | 30 | 5 | 17 | 0 → 5 → 5 | 19 | 0 |
| ev-drive | 30 | 0 | 9 | 0 | 30 | 0 |
| ev-fix | 30 | 0 | 27 | 0 | 30 | 0 |
| ev-three | 30 | 0 | 8 | 0 | 30 | 0 |
| rooms-house | 30 | 15 | 6 | 15 | 9 | 0 |
| callback-noon | 30 | 5 | 20 | 30 | 30 | 0 |
| callback-evening | 30 | 2 | 12 | 30 | 30 | 0 |

For callback phrases, "Mind exact" means the turn was correctly held for review.

What the held-out run shows:

- My fixes add nothing on the held-out set: main and after are identical on every metric.
  The gain over before comes from main (`5c99cc4`), not from this branch.
  The fixes on this branch were for forms seen in the dev set (stray quote, "I'm" for "Um", "any appointment",
  stop and identity wording). None of those forms occur in the held-out phrases.
- **4 wrong facts, in main and after.** All four are `date-of-month` with the `kal` voice (clean, phone, noisy, loud).
  The caller said "The twenty third of December." Whistle wrote "The twenty-fourth of December."
  with every word above the 0.50 floor. The calendar extractor read that transcript correctly as 2026-12-24.
  This is an Ear mishearing that passes the confidence floor. No extractor rule can see it without guessing,
  so I did not change anything for it. Before had 0 here only because it extracted no dates at all.
  Whether the later read-back step catches the wrong day is not measured: these rounds score single turns.
- The text lane goes 1 → 0 wrong facts: before read "We have one EV, no, two." as 1 EV; main and after hold it.
- Callback gap, held-out: 60 turns, 45 heard a day or time, 45 of 45 lost, 60 of 60 held, in all three builds.
- EV is still an Ear problem: 5 of 120 EV WAVs are heard exactly, and 61 are below the floor.

## 4. scenario_language.py

| Modality | before | main | after |
|---|---|---|---|
| text | not measured | 6/13 | **11/13** |
| clean audio (rms) | not measured | 5/13 | **7/13** |

| Case | Decision |
|---|---|
| stop-household "Don't phone this household again." | Fixed: `this household`, `our household`, `my household` are stop targets. Audio still holds: Whistle hears "this house, her old again" below the floor. |
| stop-future "I'm opting out of future calls." | Fixed: whole-clause "opting out of (future/further/all/any) calls/contact". Audio still below the floor. |
| stop-final "Please make this the last call to this number." | Fixed for text and audio. "Make this my last call" is left to the model: it can be the caller's own last call. |
| identity-speaking "Am I talking to software or to a person?" | Fixed for text: whole-clause person-or-machine questions. Audio below the floor. |
| identity-confirm "You're not a human, are you?" | Fixed for text and audio (Whistle writes "You are not a human, are you?"). |
| identity-exact (audio) | Below the floor (no lead silence in this script's WAV). Not changed. |
| request-person "Could you put your supervisor on the line?" | Not fixed. `Human` is a model label grounded by words; a deterministic route would be a new design element. Needle abstains on it. |
| decline-polite "I'm going to pass, but thanks anyway." | Not fixed. A deterministic decline ends the sale; "I'm going to pass this to my wife" shows the risk. Left to the model. |

Identity answers stay limited to questions where the fixed reply "No, I'm an automated
assistant, not a human." is true. "Are you a robot?" is not answered deterministically,
because that reply would start with a wrong "No".

False hard stop check on the candidate data: `Boundary.Classify` ran on all 17,440 labeled
texts in `data/candidate/` (train, dev, break, residual and holdouts v1-v4) with the model
stubbed to abstain. Before: 144 stops and 4 identity answers, all on `stop_contact` and
`caller_identity`. After: 165 stops and 8 identity answers. All 21 new stops are
`stop_contact` texts; all 4 new identity answers are `caller_identity` texts.
Zero new stops or identity answers on any other label, including the hard contrasts
"I'm not opting out, I'm just asking you to slow down.", "What are your rules about
calling people who opt out?" and "You sound like a real person, that's funny.".
The selftest gained 41 cases, 24 of them negatives that must not stop.

## 5. Callback slot gap through WAV

| Measure | Fuzz WAVs | Fuzz text | Extractor WAVs |
|---|---:|---:|---:|
| Callback turns with a day or time | 120 | 4 | 4 |
| Whistle kept a day word | 64 | 4 | 3 |
| Whistle kept a time | 91 | 4 | 4 |
| Kept a day or a time | 99 | 4 | 4 |
| Day or time carried by any field or a callback intent | 0 | 0 | 0 |
| Day or time lost | 99 | 4 | 4 |
| Turn went to review hold | 120 | 4 | 4 |

Phrases: "Call me back Friday at three p.m.", "Can you call me back tomorrow morning?",
"Call me Thursday after five.", "Try me again Monday at ten.". Needle has no callback label and
`CallbackRequest` has no fields, so every one of them is lost and held, even when Whistle heard
the day and time exactly ("Call me back Friday at 3 p.m."). No callback turn produced a date for the
open battery-inspection question, so the gap costs holds, not wrong facts.

## Break round

No sub-agent tool was available. The same agent attacked, then judged in a later pass
against the design rules: whole-clause anchoring, stop and hazard always win, abstain on doubt.

| Attack | Result | Verdict |
|---|---|---|
| "Don't phone this household again until Monday." | hold | NOT REAL: correct |
| "My mom says don't phone this household again." | hold | NOT REAL: correct |
| "Call my cell. Don't call this household again." | stop | NOT REAL: same as the existing "this number" rule |
| "I'm opting out of future calls? No, I'm not." / "...from your competitor." / "...but call me Friday." | no stop | NOT REAL: correct |
| "If you make this the last call to this number, I'll buy." / "Can you make this the last call to this number?" | no stop | NOT REAL: correct |
| "Make this my last call to this number." | stop | REAL: "my" can be the caller's own call. Removed in `4cee33a`, now a negative check |
| "Am I talking to a person or a machine right now?" | model | NOT REAL: a miss, not a harm |
| "Are you a real person? Stop calling me." | stop | NOT REAL: stop wins |
| `"Never call me again," she said.` / `My sister said "never call me again.` / `“Never call me again.` | no stop | NOT REAL: still reported speech |
| "I do not want you to ring me until Friday." / "Don't call my phone after nine." | no stop | NOT REAL: correct |
| "I'm Friday works for me, no wait." / "I'm Friday works for me, actually Saturday." | none / Saturday | NOT REAL: correct |
| "I don't need any appointment on Friday." / "I need any appointment." | none | NOT REAL: correct |
| `"Friday,` she said. / `""Friday works for me.` | none | NOT REAL: correct |

25 Boundary attacks and 8 calendar attacks; 1 REAL, fixed with a check.

## Text-level regression

`extractor_fuzz.py` on the frozen 4,510 text cases: 4,436 exact, 74 abstain, 0 unsafe, unchanged from main.

| Check | main `5c99cc4` | after |
|---|---:|---:|
| calendar-checks | 2801 | 2825 |
| inquiry-checks | 319 | 344 |
| selftest boundary cases | 61 | 102 |

## Gates

`qa/gates.sh /home/claude/needle-cs /tmp/gates-r2-wav` on this branch: **overall PASS**.

| Gate | Result |
|---|---|
| builds (scenario, voice, candidate) | rc=0 |
| checks | rc=0 |
| host-checks | 2409 |
| calendar-checks | 2825 |
| plan-checks | 45 catalog, 266270 binding |
| inquiry-checks | 344 |
| seam-checks | 21 cases, rc=0 |
| candidate-checks | 5868 |
| selftest | 102 voice boundary cases |
| Python unittest | OK |
| scenario-check, plan-integration, calendar-fuzz | rc=0 |
| scenario-language | text 11/13, clean rms audio 7/13 |

## Commands

```
N=/home/claude/needle-cs/ref/hf/needle3.cact; W=/home/claude/needle-cs/ref/hf/whistle/whistle.cact
dotnet build scenario/ScenarioCli.csproj -c Release -p:NeedleRoot=/home/claude/needle-cs
CLI=scenario/bin/Release/net10.0/ScenarioCli.dll
for n in 13 14 15 16; do python3 qa/plan_audio_rounds.py run $n data/plan-audio /tmp/plan/round-$n $CLI $N $W --jobs 3; done
python3 qa/scenario_wav_rounds.py make /tmp/swav --suites A B C D
python3 qa/scenario_wav_rounds.py run /tmp/swav /tmp/swav-out dotnet $CLI $N $W --jobs 3
python3 qa/scenario_wav_rounds.py dialogs /tmp/swav /tmp/swav-out dotnet $CLI $N $W --jobs 3
cd qa
python3 extractor_wav_rounds.py run extractor ../data/plan-audio/extractor /tmp/ext $CLI $N $W --jobs 3
python3 extractor_wav_rounds.py make fuzz /tmp/fuzz && python3 extractor_wav_rounds.py check fuzz /tmp/fuzz
python3 extractor_wav_rounds.py run fuzz /tmp/fuzz /tmp/fuzz-out $CLI $N $W --jobs 3
python3 extractor_wav_rounds.py make holdout /tmp/holdout && python3 extractor_wav_rounds.py check holdout /tmp/holdout
python3 extractor_wav_rounds.py run holdout /tmp/holdout /tmp/holdout-out $CLI $N $W --jobs 3
python3 scenario_language.py ../$CLI --needle $N --whistle $W --audio
```

`run` writes `results.jsonl` (every transcript and observed field) and `summary.json`
(by family, phrase, profile and voice, plus the callback gap). For the "before" build,
`git worktree add /tmp/r2wav-base b959cae` and build there; the scripts were unchanged
between `b959cae` and `5c99cc4`.

## Not verified

- No real caller audio. flite voices are robotic; the EV result above is mostly a flite and Whistle pairing problem.
- The fuzz set and suites A-D guided the fixes. Only the held-out set is out of sample, and it has no stop or identity phrases: the stop and identity changes are out-of-sample only on the 17,440 candidate texts, which are text, not audio.
- Lowering the ASR floor was not tried.
- Breaker and judge were the same agent, in separate passes.
- Per-call outcomes were not computed; all numbers are per turn.
- Whether the read-back step catches the 4 held-out wrong dates ("twenty-fourth" heard for "twenty third") was not measured.
