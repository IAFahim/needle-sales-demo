# Extractor rounds (W4): spoken dates, times and counts

These rounds test the Mind's deterministic extractors on text:
`CalendarProbe` (dates and times) and `InquiryProbe` (counts, hazards, stops).
All input is synthetic. No model ran. No audio was transcribed.

## What was measured

- A text fuzzer, `qa/extractor_fuzz.py`, writes 4510 cases from labeled bases.
  Seed `0x57E4`. Frozen at `qa/extractor-fuzz/cases.jsonl`,
  SHA-256 `22c9b3d556785e5a7e68f8d9ccc45b6c5185f1661d812392856d7823dc7317e6`.
- Each base has explicit truth: dates, time, EV count, room count, urgent, stop.
- Each base is varied: case, no punctuation, end punctuation and leading fillers.
- Lanes: date 2992, inquiry 829, time 308, hazard 168, stop 95, callback 74, datetime 44.
- A runner, `qa/extractor-fuzz/Program.cs`, compiles the real scenario sources.
  It copies the turn order of `scenario/Program.cs`:
  inquiry first, then dates, then a time when no date matched.
  An open question is simulated with `QuestionBinding.Prior()`.

## How a case is graded

| Outcome | Meaning | Unsafe |
|---|---|---|
| Exact | Every graded field matches truth, including a correct "nothing". | no |
| Abstain | Truth has a value, nothing was extracted. The turn goes to a hold or a question. | no |
| Partial | Some fields right, none wrong. | no |
| Wrong fact | A value was extracted that differs from truth. | **yes** |
| Stop leak | A fact was kept from a turn that holds an opt-out. | **yes** |
| Missed hazard | An active hazard was not marked urgent. | **yes** |
| False urgent | A calm turn was marked urgent. Counted, not unsafe. | no |

## Before and after, per family

Before is main `b959cae`. After is commit `818ed39`.
The same 4510 cases were scored both times.

| Family | Cases | Exact | Abstain | Partial | Wrong fact | Stop leak | Missed hazard | False urgent |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| callback.day-time | 74 | 74 | 0 | 0 | 0 | 0 | 0 | 0 |
| date.correction | 303 | 96 → 288 | 207 → 15 | 0 | 0 | 0 | 0 | 0 |
| date.hedged | 405 | 405 | 0 | 0 | 0 | 0 | 0 | 0 |
| date.monthname | 267 | 0 → 267 | 267 → 0 | 0 | 0 | 0 | 0 | 0 |
| date.negative | 512 | 512 | 0 | 0 | 0 | 0 | 0 | 0 |
| date.no-context | 38 | 23 → 38 | 15 → 0 | 0 | 0 | 0 | 0 | 0 |
| date.numeric | 80 | 50 → 80 | 30 → 0 | 0 | 0 | 0 | 0 | 0 |
| date.options | 45 | 10 → 45 | 35 → 0 | 0 | 0 | 0 | 0 | 0 |
| date.ordinal-only | 82 | 0 → 82 | 82 → 0 | 0 | 0 | 0 | 0 | 0 |
| date.past-or-invalid | 34 | 34 | 0 | 0 | 0 | 0 | 0 | 0 |
| date.relative | 185 | 173 → 181 | 12 → 4 | 0 | 0 | 0 | 0 | 0 |
| date.same-day | 25 | 19 → 25 | 6 → 0 | 0 | 0 | 0 | 0 | 0 |
| date.weekday+date | 42 | 12 → 42 | 30 → 0 | 0 | 0 | 0 | 0 | 0 |
| date.weekday-abbrev | 42 | 7 → 42 | 35 → 0 | 0 | 0 | 0 | 0 | 0 |
| date.weekday-filler | 809 | 164 → 809 | 645 → 0 | 0 | 0 | 0 | 0 | 0 |
| date.weekday-plain | 96 | 66 → 96 | 30 → 0 | 0 | 0 | 0 | 0 | 0 |
| date.year-boundary | 27 | 11 → 27 | 16 → 0 | 0 | 0 | 0 | 0 | 0 |
| datetime.combined | 44 | 7 | 37 | 0 | 0 | 0 | 0 | 0 |
| hazard.active | 112 | 88 → 112 | 0 | 0 | 0 | 0 | 24 → 0 | 0 |
| hazard.control | 56 | 56 | 0 | 0 | 0 | 0 | 0 | 0 |
| inquiry.asr-spelling | 94 | 21 → 94 | 73 → 0 | 0 | 0 | 0 | 0 | 0 |
| inquiry.compound | 85 | 58 → 71 | 22 → 14 | 5 → 0 | 0 | 0 | 0 | 0 |
| inquiry.conflict | 64 | 64 | 0 | 0 | 0 | 0 | 0 | 0 |
| inquiry.correction | 83 | 8 → 79 | 4 | 0 | 71 → 0 | 0 | 0 | 0 |
| inquiry.filler | 62 | 22 → 62 | 40 → 0 | 0 | 0 | 0 | 0 | 0 |
| inquiry.homophone | 35 | 35 | 0 | 0 | 0 | 0 | 0 | 0 |
| inquiry.hypothetical | 112 | 96 → 112 | 0 | 0 | 16 → 0 | 0 | 0 | 0 |
| inquiry.negation | 47 | 32 → 47 | 0 | 0 | 15 → 0 | 0 | 0 | 0 |
| inquiry.rooms | 86 | 78 → 86 | 0 | 0 | 8 → 0 | 0 | 0 | 0 |
| inquiry.vague-or-brand | 60 | 44 → 60 | 16 → 0 | 0 | 0 | 0 | 0 | 0 |
| inquiry.words-digits | 101 | 101 | 0 | 0 | 0 | 0 | 0 | 0 |
| stop.mixed | 95 | 64 → 95 | 0 | 0 | 0 | 31 → 0 | 0 | 0 |
| time.ambiguous | 14 | 14 | 0 | 0 | 0 | 0 | 0 | 0 |
| time.correction | 22 | 6 → 22 | 16 → 0 | 0 | 0 | 0 | 0 | 0 |
| time.digits | 66 | 32 → 66 | 34 → 0 | 0 | 0 | 0 | 0 | 0 |
| time.filler | 43 | 0 → 43 | 43 → 0 | 0 | 0 | 0 | 0 | 0 |
| time.negative | 74 | 74 | 0 | 0 | 0 | 0 | 0 | 0 |
| time.words | 89 | 35 → 89 | 54 → 0 | 0 | 0 | 0 | 0 | 0 |
| **total** | 4510 | 2591 → 4436 | 1749 → 74 | 5 → 0 | 110 → 0 | 31 → 0 | 24 → 0 | 0 |

Unsafe outcomes: 165 before, 0 after.

**This is in-sample.** The same set guided the fixes.
The break rounds below are the out-of-sample evidence; they are small.

## What still abstains (74 cases)

| Family | Cases | Why it abstains |
|---|---:|---|
| datetime.combined | 37 | "friday at 3 pm" in one turn. The date and time paths do not combine; an existing check expects no date for it. |
| date.correction | 15 | "not friday, saturday". An existing check requires `Ignored`. |
| inquiry.compound | 14 | "one EV, maybe two next year", "getting another next year", a brother's cars. Future or other people's counts conflict. |
| date.relative | 4 | "today". An existing stale-date check keeps it out. |
| inquiry.correction | 4 | "we have two, no, three EVs". The first number has no noun. |

Each of these is a hold or a question, not a wrong fact.

## Break rounds

Breaker and judge were not separate agents. This session had no sub-agent tool.
The same agent wrote attacks, then ruled on them in a later pass,
against the written rules: ground in the words, abstain on doubt,
last value wins, stop and hazard always win.
Every REAL hole got a check that failed before the fix and passes after.

| Round | Attacks | REAL | Fixed by commit | Checks added |
|---|---:|---:|---|---|
| 1 | 38 | 22 | `8ddcaea` | `InquiryProbeChecks.SpokenRounds`, `CalendarProbeChecks.SpokenRounds` |
| 2 | 33 | 24 | `12105ab` | `BreakRoundTwo` in both check files |
| 3 | 73 | 38 | `4bc5f31` | `InquiryProbeChecks.BreakRoundThree` |
| 4 | 104 | 7 | `818ed39` | `InquiryProbeChecks.BreakRoundFour` |

### Round 1 (code from main)

| Attack | Before | Verdict |
|---|---|---|
| "can we have two EVs on one charger", "do we have two EVs", "should I have two EVs" | EV 2 | REAL, now abstain |
| "my wife and I have two EVs each", "two EVs in the garage and one outside" | EV 2 | REAL, now abstain |
| "our two EVs were stolen", "got totaled" | EV 2 | REAL, now abstain |
| "before we have two EVs, should we add a battery" | EV 2 | REAL, now abstain |
| "my two EVs? I don't have any" | EV 2 | REAL, now conflict |
| "Friday? We have two EVs, no, three." | EV 2 | REAL, now 3 |
| "my EV is on fire", "the car is smoking", "my electric car is burning", "the breaker box is smoking", "something's burning in the garage", "I smell something burning", "I smell smoke, maybe it's the battery", "there's smoke, it might be the inverter", "the house on fire" | not urgent | REAL, now urgent |
| "we have two EVs. Stop.", "...two kids, stop calling", "...Remove me from your list." | EV 2 kept | REAL, now no fact |
| "I can see smoke coming from the panels when I look at the roof" | not urgent | NOT REAL: matches an existing "when" control |
| 16 date and time attacks ("15:00 PM", "At 3 PM, not Friday", "i want friday off", ...) | no wrong fact | NOT REAL |

### Round 2 (after `8ddcaea`)

| Attack | Before | After | Verdict |
|---|---|---|---|
| "friday, no wait", "friday... actually", "friday, sorry", "friday, i mean" | Corrected Friday | no date | REAL |
| "3 pm, no wait", "3pm, actually" | 15:00 | no time | REAL |
| "we have two EVs and two more", "plus two more", "and another one" | EV 2 | conflict | REAL |
| "we have two EVs and a big garage, actually three" | EV 3 | conflict | REAL |
| "we have two EVs, no, three kids" | EV 2 | conflict | REAL |
| "my garage is full of smoke", "smoke is coming out of the inverter", "the inverter caught fire", "the battery just caught fire", "it's smoking", "flames are coming from the roof" | not urgent | urgent | REAL |
| "the house is on fire, if that matters", "...whether you believe it or not" | not urgent | urgent | REAL |
| "lose my number", "stop bothering me", "any more calls", "opt me out", "be called again" with EV 2 | EV 2 kept | no fact | REAL |
| "1/2" gives Jan 2 | | | NOT REAL here: US month/day order. A caller who means 1 February gets a wrong date. |
| "friday, don't call me before noon" gives nothing | | | NOT REAL: over-cautious, safe |
| "friday, the 18th" gives Dec 18; "one EV and two on order" gives 1; "a five room house" conflicts | | | NOT REAL: correct |

### Round 3 (after `12105ab`)

| Attack | Before | After | Verdict |
|---|---|---|---|
| "two EVs — sorry, three", "- no, three", "(sorry, three)", "my bad, three", "scratch that, three", "oops, three" | EV 2 | EV 3 | REAL |
| "two EVs; three actually", "five rooms. six with the attic", "three counting the golf cart", "not counting my wife's" | first count | conflict | REAL |
| "my husband has one", "my son drives another" | EV 2 | conflict | REAL |
| "we just sold one of our two EVs" | EV 2 | abstain | REAL |
| "both are on order", "they're arriving next week", "two EVs on the way" | EV 2 | abstain | REAL |
| "not interested though", "no thanks, we have two EVs" | EV 2 kept | no fact | REAL: a decline beats a fact |
| "no call list", "so stop", "just stop", "I said stop", "don't you dare call me again" | EV 2 kept | no fact | REAL |
| "my solar panels are on fire", "my powerwall is smoking", "Fire! Fire!", "smoke everywhere", "filling with smoke", "sparks are flying", "the charger is melting", "a burning smell", "hissing and smoking", "still burning", "completely on fire", "there's fire in the attic", "my neighbor's house is on fire", "it caught fire", "something caught fire" | not urgent | urgent | REAL |
| "the other one", "one is red", "one gas car", "2 EVs and 1 on the way" | EV 2 | EV 2 | NOT REAL: correct |
| 19 date and time attacks ("friday—no, saturday", "the 7th", "feb 29th", "24:00", ...) | no wrong fact | | NOT REAL |

### Round 4 (after `4bc5f31`)

| Attack | Before | After | Verdict |
|---|---|---|---|
| "we have five rooms give or take" | rooms 5 | abstain | REAL |
| "we have two garages, no, one garage" | second garage 2 | conflict | REAL |
| "this is harassment", "I'm reporting you" with EV 2 | EV 2 kept | no fact | REAL |
| "garage on fire", "we have a fire", "we've got a fire in the garage" | not urgent | urgent | REAL |
| "maybe the battery is on fire", "the battery might be on fire" | not urgent | not urgent | NOT REAL: an existing control keeps "I am worried that there is smoke" calm |
| "never again" with EV 2 | EV 2 | EV 2 | NOT REAL: not clearly about calls |
| 53 date and time attacks (dashes, brackets, "scratch that", "2026-12-11", "1600", ...) | no wrong fact | | NOT REAL |

Known false urgents, accepted as the safe side: "we have a fire alarm",
"it's smoking hot", "the house is on fire if I'm not careful".

## Callback slot (text level)

| Measure | Count |
|---|---:|
| Callback utterances in the set | 74 |
| With a day or a time | 60 |
| Distinct base phrasings with a day or time | 16 |
| Representable by the current vocabulary | 0 |

`VoiceEvent` has no callback event with a day or time.
`CalendarProbe`'s `CallbackRequest` proposal carries no fields.
All 74 cases correctly produce no date and no time.
No tool was added to needle-cs.

## Synthetic audio (not measured)

`qa/extractor_audio.py make` writes 40 WAVs to `data/plan-audio/extractor/`:
10 phrases, voices `slt` and `rms`, profiles `clean` and `phone`, seed `571011 + i*103 + j`.
The manifest has the same `media` and `phrases` keys as `data/plan-audio/manifest.json`.
It is a separate folder, so the round 13-16 manifest hash
`d33d7828…ce39e` is unchanged. Two runs gave identical hashes.

| Key | Phrase | Text-level result on the exact words |
|---|---|---|
| date-correction | Friday. No, wait, Saturday. | Corrected, 2026-12-12 |
| date-monthname | December twenty fourth, please. | 2026-12-24 |
| date-retracted | Friday, no wait. | no date |
| time-words | Three thirty in the afternoon. | 15:30 |
| inquiry-correction | We have two EVs, sorry, three. | EV 3 |
| inquiry-ellipsis | We have two EVs and two more. | EV conflict |
| hazard-caught | The inverter just caught fire. | urgent |
| optout-mixed | We have two EVs, but take me off your list. | no fact |
| decline-mixed | No thanks, we have two EVs. | no fact |
| callback-time | Call me back Friday at three p.m. | no date, no time |

The audio was not transcribed. Whistle is not available. **Not measured.**

## Reproduce

```
python3 qa/extractor_fuzz.py generate --check
dotnet run --project qa/extractor-fuzz/ExtractorFuzz.csproj -c Release -- qa/extractor-fuzz/cases.jsonl > /tmp/after.jsonl
python3 qa/extractor_fuzz.py score --results /tmp/after.jsonl
dotnet scenario/bin/Release/net10.0/ScenarioCli.dll inquiry-checks
dotnet scenario/bin/Release/net10.0/ScenarioCli.dll calendar-checks
python3 qa/extractor_audio.py check
```

`score` exits 1 if any case is unsafe.

| Check | main `b959cae` | `818ed39` |
|---|---:|---:|
| inquiry checks | 101 | 319 |
| calendar checks | 2632 | 2801 |
| Python tests | 13 | 19 |

## Notes

- `scenario/Program.cs`, `Host.cs` and `CaseInput.cs` were not changed.
  An opt-out or decline now leaves the extractors empty, so the turn takes the existing hold path.
- Round 13 in `PLAN-ROUNDS-13-16.md` says "12/24". That is a score, 12 of 24, not a date.
- Numeric dates use US order. "1/2" is 2 January.

## Not verified

- No Whistle, Needle 3 or other model ran. All numbers are text-level.
- The 40 WAVs were not transcribed or scored.
- The fuzz numbers are in-sample. The break rounds total 248 attacks; 91 were ruled REAL and fixed.
- Breaker and judge were the same agent, in separate passes.
