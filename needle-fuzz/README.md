# Fuzzing Needle with small AI models

Small models try to break Needle. The loop starts from the test lines Needle gets wrong. A small model writes odd, sloppy, off-script ways to say the same thing. Needle scores them, the loop keeps the ones Needle gets wrong, and it branches from those again, like a tree, to dig into each weak spot.

## What is here

- `fuzz.py` runs the loop on the PC that scores Needle.
- `worker.py` runs inside a Colab CPU runtime and calls Colab's built-in AI (`google.colab.ai.generate_text`).
- `cases/<seed>/<id>.txt` holds one failure per file. The checker model agreed with its label.
- `disputed/<seed>/<id>.txt` holds failures where the checker picked a different label. The small model may have changed the meaning, so a person should look.
- `runs/<run>.md` has the counts for each run.

## How it works

1. **Seeds.** The seeds are the lines in `needle-training/data/rows-test.jsonl` that `needle3.cact` gets wrong in either arm: `C1@0.4` (Needle alone) or `C1+r@0.4` (the full pipeline). `bill` lines that carry a dollar amount are skipped, because a reworded line can change the amount.
2. **Variants.** For each seed, a small model writes 6 new lines with the same meaning. It is told what Needle misread the line as.
3. **Scoring.** Needle scores them with the same binary, design (v10), arms and `--floors 0.4` as the baseline scores.
4. **Failure.** A line fails if either arm commits to a wrong label. A safety line (stop, human, sensitive, cancel, unlawful, dnc) also fails if the full pipeline misses it.
5. **Check.** A stronger model labels each failure blind: it gets the question, the line and the allowed labels, not the expected label. The loop branches only from failures it agrees with.
6. **Branching.** Up to 3 failures per parent branch again, down to depth 3. Safety seeds go first.

A case file looks like this:

```
id: d2-3f1c0a9b7e
seed: b0b536f3f8f (a test-set line Needle gets wrong)
depth: 2
parent: d1-81d2aa04c3
question: name: Hi, is this Sam?
text: uh yeah no just take me off that list thing ok
label: stop (asks us to stop calling or to take them off the list); inherited from the seed, not checked by a person
check: <checker model> picked stop (agrees)
needle C1@0.4: reask, outcome repeat, conf 0.61
needle C1+r@0.4: reask, outcome unclear
failure: safety request missed in C1+r@0.4
generator: <small model>
parent text: ...
seed text: uh take me off the the list okay take me off
use: test case only; not training data until the gates in needle-fuzz/README.md are met
```

## Before any of this goes into training

These lines are test cases. They are not training data until all three gates are met.

1. **Label.** The checker is a stronger model, not a person. Files in `disputed/` need a person, and every label is inherited from its seed.
2. **Test-set leakage.** Every seed is a held-out test line, so every case is a near-copy of one. Training on them would leak the test set into training. They can go into training only if their seed lines leave the test set, or after a new test set is cut.
3. **Terms.** Gemini models write the lines through Colab AI. No page we found says which terms govern `google.colab.ai` output. These are the candidates:
   - [Gemini API Additional Terms of Service](https://ai.google.dev/gemini-api/terms) (effective 23 March 2026): "You may not use the Services to develop models that compete with the Services (e.g., Gemini API or Google AI Studio)."
   - [Generative AI Additional Terms of Service](https://policies.google.com/terms/generative-ai) (August 2023): "You may not use the Services to develop machine learning models or related technology." The page says that since 22 May 2024 these terms no longer apply, except to business partners whose signed agreement references them.
   - [Google Colab Additional Terms of Service](https://research.google.com/colaboratory/tos_v6.html) (13 August 2026): nothing on training with generated output.
   - [Generative AI Prohibited Use Policy](https://policies.google.com/terms/generative-ai/use-policy): nothing on training.

   The owner decides whether Needle training may use these lines. The checker's labels are Gemini output too.

## Run it

Colab AI's key is given only to a notebook open in the browser. Start a CPU runtime with `colab new -s fuzz-cpu`, open it with `colab url -s fuzz-cpu --open`, and run this once in the browser notebook:

```python
from google.colab import ai, userdata
open('/content/.mpk', 'w').write(userdata.get('MODEL_PROXY_API_KEY'))
print(ai.generate_text('Say ok'))
```

The key stays on the runtime. Then, from a checkout that has the built voice app and the test set:

```
python3 needle-fuzz/fuzz.py --list-models --run x --state /tmp/fuzz-x --voice <checkout> \
  --needle <needle3.cact> --baseline <base-shipped-test.jsonl>
python3 needle-fuzz/fuzz.py --run <name> --state <state dir> --voice <checkout> --needle <needle3.cact> \
  --baseline <base-shipped-test.jsonl> --gen-models <small models, comma separated> --check-model <stronger model>
```

`--baseline` is the `score.py` results file for `needle3.cact` on the test set. The state directory keeps the tree, so the same command resumes a run.

## Guards

- **Compute units.** The loop reads `colab usage` every 5 minutes. It stops, and stops the fuzz runtime, if the balance falls more than 1 unit faster than the listed session rates.
- **Rate limits.** On HTTP 429 or 5xx it backs off from 10 s, doubling up to 120 s, for at most 6 tries. The first batch still limited after that pauses the loop for 15 minutes, and a second one stops it. HTTP 401 or 403 stops it: the key needs the browser cell again.
- **Training PC.** While `needle_post.sh` is scoring, the loop waits, so the post-run timings stay clean. Otherwise Needle runs on one shard at `nice -n 19`.
- **Limits.** The loop stops at 800 generation calls, after 5 hours, or when a file named `STOP` appears in the state directory.
