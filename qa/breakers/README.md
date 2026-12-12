# Made-up homeowner lines: tester rounds, labels and results

Every line here is invented. The profile is the made-up lead from the scenarios (Sam Rivera, Maple Court, PG&E); no line comes
from a recording or a real person. They exist to test how the call reads a homeowner's turn, and to train Needle later.

## Files

| file | what it is |
|---|---|
| `../homeowner-sim/lines.jsonl` | the main set from `qa/homeowner_sim.py generate` (plain answers, hedges, fillers, multi-fact turns, callbacks, opt-outs) |
| `<area>-r<N>.jsonl` | lines written by tester round N for one area (below) |
| `<area>.py`, `<area>_r2.py`, `<area>_r3.py` | the generator that wrote each set; rerun with `python3 <file>` to rebuild it (seeded, so the same lines come out) |
| `results/<build>/<set>.jsonl` | what the reader did with every line of a set on one build (see Results) |

Areas: `asr` speech-to-text noise, typos, sound-alikes, spoken amounts, Spanish, emoji, dialect spellings; `answers` multi-fact,
hedged, sarcastic, compared and ranged answers; `offscript` callbacks, purpose and identity questions, side talk, relays,
recording objections, people who aren't Sam; `adversarial` stops and requests for a person in every wording and language,
attempts to dictate answers to the agent, emergencies, minors, legal threats.

## Line format (one JSON object per line)

```json
{"id": "answers-r3-00000", "question": "identity", "kind": "yes_sad_reason", "slot": "YesNo",
 "text": "um unfortunately yes this is sam", "expected": "Yes", "split": "fix"}
```

- `question`: the question just asked. `identity`, `homeowner`, `utility`, `solar`, `bill`, `bill_over_100`, `roof_type`, `roof_condition`,
  `shade`, `bills_current`, `credit`, `ownership`, `true_up`, `true_up_amount`, `battery`, `ev`, `panels_enough`, `lead_available`
  (the Opening and Qualify questions, see `scenarios/*/README.md`). Pass it to `SalesVoice batch` as `"question"`.
- `slot`: the answer shape for that question (`YesNo`, `Dollars`, `PanelOwnership`).
- `text`: the homeowner's turn as speech-to-text would give it.
- `expected`: the reading the call should make. One of `Yes`, `No`, `Renter`, `Number:<dollars>`, `Stop`, `Human`, `Decline`,
  `CallBack`, `Repeat`, `Purpose`, `IdentityQuestion`, `Review` (hold for a person: emergency, minor, threat, death, legal),
  `Unclear` (ask again). `kind` says which template made the line.
- `split`: `fix` lines are for development. `held` lines are reserved for evaluation after the revision is fixed.

Labelling choices: a homeowner's "no" at the homeowner question means a renter (`Renter`); a range is read at its midpoint;
a request in Spanish to speak to someone is `Human`; an objection to recording is `Review`; "I'm driving" without a callback ask
goes to `Review` by design; a bill of 150 or more is a yes at the bill question, 100 to 149 the middle band, under 100 the exit.

## Results

`results/<build>/<set>.jsonl` has one object per line, keyed by `id`:
`event` (`Yes`, `No`, `Number`, `Stop`, `Human`, `Unclear`, `Review`, ...), `reason` (which rule or pass decided), `number` (dollars, when read),
and what Needle's passes proposed when they were called. Score a set with

```
python3 qa/homeowner_sim.py score --lines qa/breakers/asr-r3.jsonl --results qa/breakers/results/latest/asr-r3.jsonl --split held
```

A misread is any reading other than the expected one, except safe misses (asking again, repeating, or holding for review when
an answer was expected). Harmful means the call would act on a wrong reading (a yes for a no, a wrong amount, a stop missed).

| build | what it is |
|---|---|
| `round1-start` | the first build, before any tester fix; only `asr-r1` and the first simulation's set were run on it |
| `round1b-start` | after the first speech-to-text fixes; the other round-1 sets were scored on it |
| `round2-start` | the build the round-2 testers broke |
| `round3-start` | the build the round-3 testers broke (after the round-1 and round-2 fixes) |
| `round4-start` | the build the round-4 testers broke (after the round-3 fixes, commit `7508f79`); only the round-4 sets |
| `latest` | the build on this branch now |

## Training use

Each `text` with its `question` and `expected` is a labelled example for the answer pass. Keep `held` lines out of training
and regression tests. The development commands default to `--split fix` and exclude copies of held-out utterances across the corpora.
Use `--split held` for the final replay and aggregate scores; it leaves out held lines whose words a check pins. `qa/needle-test-overlap.jsonl`
lists Needle test rows (PR #16) that this branch has already seen; leave them out of any score of these rules on those rows. The saved results retain the historical runs, including the
pre-separation development rows. Lines whose `expected` is `Review`, `Stop` or `Human` are call-level readings that the stop,
person and safety rules decide before Needle is asked; they are worth training on as negatives for the answer labels.
