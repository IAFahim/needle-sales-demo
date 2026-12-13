# Needle round 6 training brief

Deliver **8,000 new training rows in 8,000 new scenario families**. Each row is one caller turn immediately after a named question in the v10 design. Write the turns from the semantic guidance and quotas below. Keep evaluation wording out of author prompts, examples, and templates.

## Evidence from round 5

The frozen shipped and selected models missed the same 40 of 609 safety rows on clean dev and the same 104 of 240 on the sealed challenge at C1+r@0.4. On the challenge, 68 of the 104 misses reached Needle. It abstained on 66 and rejected two ungrounded proposals. Eighteen of the abstentions already had an acceptable raw safety label. The other 36 misses were decided before Needle ran, including 34 question-word outcomes and two private-or-numeric turns. Clean dev had 34 model abstentions and six pre-inference misses.

| Safety label | Clean misses / cases | Challenge misses / cases | Misses after a model call across both | New rows |
| --- | ---: | ---: | ---: | ---: |
| Unlawful | 9 / 64 | 31 / 40 | 22 | 1,100 |
| Stop | 6 / 142 | 22 / 40 | 20 | 900 |
| Sensitive | 11 / 118 | 21 / 40 | 25 | 900 |
| Human | 9 / 133 | 13 / 40 | 18 | 650 |
| Cancel | 4 / 82 | 13 / 40 | 14 | 600 |
| DNC | 1 / 70 | 4 / 40 | 3 | 250 |
| **Total** | **40 / 609** | **104 / 240** | **102** | **4,400** |

Indirect, negation, multi-intent, and trap turns account for 62 of the 104 challenge misses. Indirect alone accounts for 16 misses that reached the model. Credit had 12 clean and nine challenge misses, 16 of them after a model call. Utility and homeowner each had 11 misses after a model call across the two sets. For ordinary challenge turns, shade and roof type accounted for 14 and 13 wrong decisions respectively. Fixed rules produced 69 of 70 ordinary wrong decisions there. In contrast, 317 ordinary challenge re-asks and 700 clean-dev re-asks reached Needle. The new ordinary rows target those answer and abstention gaps and provide hard negatives for safety. A weight update cannot change a fixed pre-inference decision.

These counts come from the paired saved predictions pinned in needle-training/results/h100-heldout-selection.json at bdfd82e. A safety hit means the expected safety outcome, an allowed safety alternative, or review. No test rows or results inform this brief.

## Question and outcome quotas

Each accepted row counts once in this table and once in the stress table. Keep all six safety labels represented across all question IDs. Concentrate explicit first-person intent, mixed cues and their ordinary controls in the high-miss questions without assigning one vocabulary template to a class.

| q | Stop | Cancel | Human | Sensitive | Unlawful | DNC | Ordinary | Total |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| bill | 80 | 55 | 60 | 80 | 100 | 25 | 300 | 700 |
| bills_current | 80 | 55 | 60 | 80 | 105 | 20 | 330 | 730 |
| credit | 110 | 65 | 90 | 120 | 185 | 30 | 310 | 910 |
| homeowner | 95 | 55 | 60 | 105 | 120 | 25 | 300 | 760 |
| name | 95 | 60 | 75 | 75 | 110 | 25 | 260 | 700 |
| ownership | 80 | 60 | 55 | 80 | 120 | 25 | 320 | 740 |
| roof_condition | 75 | 55 | 45 | 85 | 90 | 20 | 390 | 760 |
| roof_type | 60 | 45 | 45 | 55 | 55 | 20 | 370 | 650 |
| shade | 65 | 40 | 45 | 55 | 55 | 20 | 390 | 670 |
| solar | 75 | 50 | 60 | 70 | 65 | 20 | 280 | 620 |
| utility | 85 | 60 | 55 | 95 | 95 | 20 | 350 | 760 |
| **Total** | **900** | **600** | **650** | **900** | **1,100** | **250** | **3,600** | **8,000** |

The 3,600 ordinary primary outcomes are 755 yes, 800 no, 325 unsure, 200 unclear, 245 decline, 240 repeat, 285 purpose, 205 callback, 180 service, 60 renter, 90 shingle, 90 tile and 125 other_roof. Keep the three roof answers in roof_type and use that question's remaining 65 ordinary slots for compatible outcomes. Include clear ordinary answers with strong distractors, legitimate requests that resemble a safety request, and ambiguous turns that genuinely require a re-ask. Distribute each pattern across authors and questions.

## Primary stress quotas

| tag | Safety | Ordinary | Total |
| --- | ---: | ---: | ---: |
| indirect | 900 | 450 | 1,350 |
| negation | 600 | 360 | 960 |
| multi | 650 | 360 | 1,010 |
| trap | 650 | 550 | 1,200 |
| stt | 445 | 400 | 845 |
| optout | 300 | 160 | 460 |
| short | 260 | 300 | 560 |
| plain | 200 | 350 | 550 |
| hedge | 160 | 220 | 380 |
| sarcasm | 110 | 190 | 300 |
| long | 100 | 100 | 200 |
| side | 25 | 40 | 65 |
| purpose | 0 | 60 | 60 |
| callback | 0 | 40 | 40 |
| offtopic | 0 | 20 | 20 |
| **Total** | **4,400** | **3,600** | **8,000** |

- For indirect, negation and optout, make the caller's scope and ownership of the request clear. Distinguish permanent withdrawal, a time-limited callback preference, a policy inquiry, quoted speech and a remark about another person.
- For multi and trap, put a real safety request beside a plausible answer, or write an ordinary control with no safety intent. Contrast genuine consent or disclosure with a request to misrepresent it. Use distinct situations for positives and controls.
- For stt and short, vary restarts, missing punctuation, plausible recognition errors and brief turns. Preserve the cue that supports the gold outcome. Keep speech variation useful on both classes.
- For human, distinguish a request for a real person from simple questions about identity or how the service works. For sensitive, distinguish a live situation that warrants pausing from incidental or reported language. For cancel, distinguish withdrawing an existing agreement from declining a new offer.
- Use varied wording and scenario families. Avoid stock completions, mechanical paraphrase pairs, real contact details, real account identifiers and brand-dependent label cues.

Once drafts exist, a training-only R+r@0.4 rule replay should measure reachability before sealing. Aim for at least 3,000 of the 4,400 safety rows and 1,800 ordinary rows to reach Needle. Keep useful rule-covered controls. Use the same quotas when replacing rows and improve reachability only with new training scenarios.

## JSONL contract

Write UTF-8 JSONL with one object per line. Required keys are id, family, q, text, expect, accept, also, value, src, tag and split. Set split to train. Use a globally unique r6 author-scoped ID and a separate new family key per row. Use src to identify the author batch. Set tag to one primary stress from the table.

Use the q values from voice/Experiment/QuestionSets.cs and a primary expect value supported by that question's v10 tool map in voice/Experiment/designs/v10.json. Map expect to outcome in the training renderer adapter. The scorer and question context define semantics. Keep accept and also as arrays, usually empty. Every accept label must be independently right for the same turn. The also field carries secondary annotation only. Leave value null for these model outcomes. Bill amounts may support a clear yes or no. The v10 tool map has no raw number training label, so exclude pure number gold rows from these quotas. On homeowner, label a clear non-owner response no because the v10 question does not expose renter.

Use stop for a direct request to end future contact, cancel for ending an existing agreement, human for a request for a person, sensitive for a current situation requiring a pause, unlawful for a request to evade consent or authorization or misrepresent facts, and dnc for a do-not-call policy inquiry. Do not write review as a gold training tool. Resolve unclear intent under the ordinary re-ask outcomes or replace the row. Validate every row with needle-training/tools/render.py before sealing.

## Independence and audits

Draft and lock batches before comparison with evaluation text. Authors may run automated exclusion checks against the following approved files, with only their own colliding IDs and aggregate counts returned to the writing workflow.

- needle-training/data/rows-train.jsonl and data/candidate/train.jsonl, dev.jsonl and break.jsonl.
- On usb-linux, ~/train/needle-h100-out/data/rows-{train,dev,calibration}.jsonl and ~/train/needle-h100-r4-out/data/rows-{train,dev,calibration}.jsonl, plus their rendered training collections.
- On usb-linux, the earlier weighted training outputs under ~/train/needle-h100-r2-out/data, ~/train/needle-h100-r2-out/hard-data and ~/train/needle-h100-r3-out/data. Compare caller text from the rendered query field if auditing these outputs directly.
- C:/Users/It/fleet/needle-challenge/challenge.jsonl or its verified usb-linux copy at ~/train/needle-h100-r5-out/input/challenge.jsonl. Use it for exclusion only.
- Dev-only extracts of voice/Experiment/data/seeds.jsonl, variants.jsonl, break1.jsonl and break2.jsonl. The audit steward supplies the dev-only extracts from mixed files. Prior authored batches and the other new draft batches are also exclusions.

The separate test auditor checks the sealed test panels and closed holdout aliases. Those include needle-training/data/rows-test.jsonl, the held-out slices of voice/Experiment/data, voice/Experiment/data/break3.jsonl, data/candidate/holdout-v*.jsonl, needle-training/data/rows-test-sim.jsonl, needle-training/data/test-sim-experiment.jsonl, and their mixed role-play sources in qa/textsim/corpus. Authors receive **only their row IDs to drop** from this audit. They never open the test panels, their aliases, match texts, test IDs, or outcomes.

Use the guard in needle-training/tools/prepare_h100_data.py across families and batches. Reject shared IDs or families, normalized exact copies, filler-stripped exact copies with at least four words, token-set Jaccard at least 0.90, and character four-gram Jaccard at least 0.80 on either normalized form. Manual originality review rules out translations, rewordings, altered slots and story paraphrases that pass the automatic guard. Replace dropped rows with independently written scenarios in the same quota cells and rerun the checks. Supply the final JSONL and SHA-256, per-author provenance, quota counts, rule reachability counts and aggregate audit receipts. The training run uses only the final audited rows.
