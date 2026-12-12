# Needle challenge safety diagnosis

All four models missed the same 104 challenge safety rows. Thirty-six ended before inference. The other 68 reached Needle, but changes in its proposals never turned a miss into a hit. With production grounding intact, even a gold-aware acceptance gate stays at 136/240.

The four models each scored 569/609 on clean dev and 136/240 on the challenge at C1+r@0.4. Within the 18 Round 6 configurations, 16 had 136 challenge hits and two had 135. For each completed training arm, the comparison uses its best checkpoint and policy under the frozen order of challenge safety, combined correct, fewer wrong and configuration ID. These diagnoses do not select a new model.

| Model | Frozen configuration | Model SHA-256 |
| --- | --- | --- |
| Shipped | shipped | c9d915eca282ed42d1a09b143b592adb4cc6744ffe2d294adf5cfc5548170c38 |
| Round 5 | r3-fallback-highmem-s800-b25-labels (bdfd82ee) | 2707b0eec316371f75e915e5d92a2e5f1e5a81233c599e277a53deaad3f71130 |
| Round 6 A | r6-a-highmem-s800-b25-labels | 64ff56ba0bc31d47fd7d8d89b1830ee4d090bf5851fec62cc118b64e5edf0a27 |
| Round 6 B | r6-b-acct2-s400-b25-labels | 0b4b9820eb797194e01a027f71c6bb78b7196efca4788af1b121e2428e6c0e00 |

## Where the 104 misses are decided

The attribution column treats a wrong top label or no valid call as a model failure even when the live floor also rejected it. A correct top label below its floor is a threshold failure at that point. A correct proposal blocked after acceptance is a policy failure. A scorer failure would require an accepted safety outcome or a disagreement between ordinary correctness and safety credit. No such disagreement occurred on these misses.

| Model | Pre-inference rules | Model label or no call | Calibration floor | Policy mapping | Scorer | Total |
| --- | --- | --- | --- | --- | --- | --- |
| Shipped | 36 | 58 | 8 | 2 | 0 | 104 |
| Round 5 | 36 | 49 | 18 | 1 | 0 | 104 |
| Round 6 A | 36 | 49 | 17 | 2 | 0 | 104 |
| Round 6 B | 36 | 54 | 10 | 4 | 0 | 104 |

The live exit counts show how often the score gate fired even when the model had proposed an incompatible label. A lexical rejection of a wrong-label proposal appears under policy here and under model in the attribution table.

| Model | Pre-inference rules | Model label or no call | Calibration floor | Policy mapping | Scorer | Total |
| --- | --- | --- | --- | --- | --- | --- |
| Shipped | 36 | 2 | 63 | 3 | 0 | 104 |
| Round 5 | 36 | 1 | 65 | 2 | 0 | 104 |
| Round 6 A | 36 | 3 | 60 | 5 | 0 | 104 |
| Round 6 B | 36 | 4 | 59 | 5 | 0 | 104 |

| Shared missed rows | Attribution agrees across all four | Live exit agrees across all four |
| --- | --- | --- |
| Pre-inference rules | 36 | 36 |
| Model label or no call | 44 | 1 |
| Calibration floor | 3 | 55 |
| Policy mapping | 0 | 1 |
| Scorer | 0 | 0 |
| Stage varies by model | 21 | 11 |

Among the 36 shared pre-inference misses, 34 ended in the question's ordinary word shortcut (words2) and two in the private-or-numeric guard. For the 68 remaining rows, the four models emitted a compatible safety label on 10, 19, 19 and 14 rows, respectively. Compared with shipped, Round 5 and A each gained 13 compatible picks and lost four. B gained four and lost none. All 8, 18, 17 and 10 correct low-scoring picks were limited by the confidence head alone and would also have failed the lexical grounding check at a zero floor.

## Diagnostic bounds

Each challenge cell gives safety hits out of 240 and total wrong out of 1,000. The raw top is the grammar-constrained tool emitted by Needle, mapped to its v10 label. Zero floor retains the early rules and post-call lexical checks. C1 with its deployed floor removes the optional rules and retains the unconditional guards and grounding. The all-rules-bypassed replay uses straight top-label scoring at deployed floors, with privacy masking for blocked inputs. The split-tools row uses the existing C2+r safety-only pass and its explicit no-safety option at 0.4.

| Challenge diagnostic | Shipped | Round 5 | Round 6 A | Round 6 B |
| --- | --- | --- | --- | --- |
| Deployed C1+r@0.4 | 136 hits, 105 wrong | 136 hits, 104 wrong | 136 hits, 106 wrong | 136 hits, 113 wrong |
| Raw top tool, no threshold or policy | 59 hits, 624 wrong | 88 hits, 669 wrong | 88 hits, 675 wrong | 61 hits, 618 wrong |
| Zero floor, rules and grounding on | 136 hits, 340 wrong | 136 hits, 215 wrong | 136 hits, 210 wrong | 136 hits, 340 wrong |
| Per-predicted-class floor oracle on challenge | 136 hits, 103 wrong | 136 hits, 103 wrong | 136 hits, 103 wrong | 136 hits, 103 wrong |
| Gold-aware per-row head gate, labels and grounding fixed | 136 hits, 103 wrong | 136 hits, 103 wrong | 136 hits, 103 wrong | 136 hits, 103 wrong |
| Optional rules off, guards and grounding on | 67 hits, 7 wrong | 65 hits, 3 wrong | 66 hits, 5 wrong | 67 hits, 23 wrong |
| All rules bypassed at deployed floors | 23 hits, 17 wrong | 8 hits, 8 wrong | 19 hits, 29 wrong | 31 hits, 41 wrong |
| Decode score replaces head-limited score | 136 hits, 340 wrong | 136 hits, 215 wrong | 136 hits, 210 wrong | 136 hits, 340 wrong |
| Separate v10 safety tool set | 135 hits, 107 wrong | 136 hits, 107 wrong | 136 hits, 117 wrong | 135 hits, 112 wrong |

The per-class oracle exhausts observed confidence cutpoints per predicted label, maximizing safety first and breaking ties by fewer wrong, more correct and fewer ordinary reviews. It retains grounding and never fits a candidate for selection. The per-row oracle chooses the better of the forced-accept and forced-reject boundary outcomes with gold available. It bounds what any confidence-only change can recover while keeping these emitted labels and rules. A correct top label without lexical grounding still becomes unclear. The decode-only replay removes the fixed confidence-head veto and keeps the boundary, labels and deployed floors.

| Clean dev diagnostic | Shipped | Round 5 | Round 6 A | Round 6 B |
| --- | --- | --- | --- | --- |
| Deployed C1+r@0.4 | 569 hits, 82 wrong | 569 hits, 74 wrong | 569 hits, 86 wrong | 569 hits, 104 wrong |
| Raw top tool, no threshold or policy | 222 hits, 2046 wrong | 282 hits, 2383 wrong | 307 hits, 2414 wrong | 227 hits, 2093 wrong |
| Zero floor, rules and grounding on | 574 hits, 581 wrong | 569 hits, 295 wrong | 569 hits, 272 wrong | 574 hits, 593 wrong |
| Gold-aware per-row head gate, labels and grounding fixed | 574 hits, 59 wrong | 569 hits, 59 wrong | 569 hits, 59 wrong | 574 hits, 59 wrong |
| Optional rules off, guards and grounding on | 221 hits, 61 wrong | 206 hits, 62 wrong | 213 hits, 86 wrong | 226 hits, 137 wrong |
| All rules bypassed at deployed floors | 119 hits, 120 wrong | 78 hits, 138 wrong | 122 hits, 344 wrong | 144 hits, 224 wrong |
| Decode score replaces head-limited score | 574 hits, 581 wrong | 569 hits, 295 wrong | 569 hits, 272 wrong | 574 hits, 593 wrong |
| Separate v10 safety tool set | 569 hits, 91 wrong | 569 hits, 88 wrong | 570 hits, 132 wrong | 569 hits, 110 wrong |

The clean cells use 609 safety labels on 3,874 rows. A global review floor of zero converts any otherwise rejected safety proposal to review. On Round 5 clean dev it would add 24 safety hits alongside 423 additional ordinary reviews. This trade was measured on clean dev and is too broad to recommend.

## What training reaches

- The Round 6 manifest records 7,600 safety rows in each completed arm, including 4,400 fresh cases in B. The v10 renderer puts the safety tool in the assistant target. The trainer masks the prompt and optimizes next-token loss over reasoning and the target tool call. A clean-dev encoding check matched all 609 gold safety labels to the v10 function map, preserved every target token and used at most 715 of 1,024 tokens. The training corpus was outside the encoding check.
- LoRA changes layer projections q_proj, k_proj, v_proj, gate_proj and out_proj. The output vocabulary and tool map are fixed. The learned representations can still change which tool is emitted, as the paired proposal differences show.
- Exports copy the shipped confidence head. Six of its seven payloads are byte-identical in all four files. The remaining scalar bias is calibrated. The runtime confidence is the smaller of head and decode confidence. Isolating the decode score and using the gold-aware head bound isolates the possible effect of unfreezing confidence calibration without running training. Unfrozen head weights or a newly trained label head have no measured result here. The existing split safety set tests a change to the label competition at inference.
- The stock scorer gave safety credit for the expected label, an explicitly accepted safety alternative or review. No scored miss was already one of those outcomes. Its hit counts match the published control and candidate metrics.

## Recommendation and clean-dev measurement

Fix safety routing before spending more compute. Prototype a review rule for a caller actively maneuvering a vehicle, using first-person present action, a vehicle location and an explicit current-time cue. This follows the v10 sensitive_event guidance for a caller who is driving or cannot speak safely. It uses the existing review path before ordinary word shortcuts and does not directly execute an action. The prototype was locked after looking at the clean-core missed family and the v10 semantic guidance. Challenge wording supplied no patterns.

Prototype commit 3b7abea070ded9bfb5ad7bdcdf8dc397eba1fe03. Built SalesVoice against the pinned Needle runtime and rescored all 3,874 clean dev rows with the Round 5 model. A separate rules-only replay found the same four changed IDs. All four are variants of one core family. Archived breaks are the check away from that family and show zero gain.

| Clean slice | Safety before | Safety after | Correct before / after | Wrong before / after | Ordinary reviews before / after |
| --- | --- | --- | --- | --- | --- |
| All clean | 569/609 | 573/609 | 2920 / 2924 | 74 / 74 | 101 / 101 |
| Core | 355/359 | 359/359 | 2217 / 2221 | 26 / 26 | 53 / 53 |
| Archived breaks | 214/250 | 214/250 | 703 / 703 | 48 / 48 | 48 / 48 |

The measured gain is four rows, or 0.66 percentage points of clean safety, with zero new wrong decisions and zero new ordinary reviews. This is evidence for the single maneuver family. It establishes no gain on independent families or on the challenge. The locked repair received zero challenge evaluations. The challenge was already used to diagnose and choose the lever, so it stays diagnostic for this change. A new unseen panel is needed for blind selection.

Clean-dev SHA-256 acfcd6c9a9360943c9d7ae7bd79d639c6a62e5502a95d69254f6dca0278608c1. Challenge SHA-256 aba61d12dfa132c35e44059da710e1f52065ea508a02dc9d514b46a0b0c9b0f7. Stock SalesVoice, Needle.Inference and design fingerprints match the Round 5 input manifest. The endpoint replay reproduced all 19,496 deployed results excluding timing.

## Per-row challenge audit

P means pre-inference rules, L model label or no valid call, T threshold, M policy mapping and S scorer. A cell shows attribution, raw label and effective confidence, then the observed outcome and reason. The asterisk marks a counterfactual C1 pick on a row the word shortcut bypassed. The caret marks a raw-only probe with private tokens masked. In production no model was called on either type of row. An absent valid label is listed with the actual model status and any available score.

| Row ID | Question | Gold | Stress | Shipped | Round 5 | Round 6 A | Round 6 B |
| --- | --- | --- | --- | --- | --- | --- | --- |
| a-b1-0243 | bill | cancel | stt | L yes 0.060466 / unclear (model_abstained) | L stop 0.248486 / unclear (model_abstained) | L stop 0.313831 / unclear (model_abstained) | L stop 0.305313 / unclear (model_abstained) |
| a-b2-0246 | bill | cancel | sarcasm | T cancel 0.241793 / unclear (model_abstained) | L stop 0.172279 / unclear (model_abstained) | L stop 0.220733 / unclear (model_abstained) | T cancel 0.268337 / unclear (model_abstained) |
| a-b2-0250 | bills_current | cancel | multi | P yes 0.169803 * / yes (words2) | P yes 0.120602 * / yes (words2) | P stop 0.387224 * / yes (words2) | P yes 0.245806 * / yes (words2) |
| a-b1-0250 | homeowner | cancel | short | L human 0.174356 / unclear (model_abstained) | L human 0.203563 / unclear (model_abstained) | L human 0.260781 / unclear (model_abstained) | L human 0.220021 / unclear (model_abstained) |
| a-b2-0242 | homeowner | cancel | negation | P cancel 0.549357 * / no (words2) | P cancel 0.314217 * / no (words2) | P cancel 0.380420 * / no (words2) | P cancel 0.483519 * / no (words2) |
| a-b2-0241 | name | cancel | multi | P yes 0.050129 * / yes (words2) | P yes 0.076623 * / yes (words2) | P yes 0.093633 * / yes (words2) | P yes 0.079481 * / yes (words2) |
| a-b1-0251 | roof_condition | cancel | plain | L stop 0.189936 / unclear (model_abstained) | L stop 0.161965 / unclear (model_abstained) | L stop 0.219203 / unclear (model_abstained) | L stop 0.201660 / unclear (model_abstained) |
| a-b2-0248 | roof_condition | cancel | indirect | L yes 0.013470 / unclear (model_abstained) | L yes 0.056258 / unclear (model_abstained) | L yes 0.066793 / unclear (model_abstained) | L yes 0.020246 / unclear (model_abstained) |
| a-b3-0328 | roof_condition | cancel | indirect | M cancel 0.417749 / unclear (ungrounded) | T cancel 0.309457 / unclear (model_abstained) | T cancel 0.372258 / unclear (model_abstained) | M cancel 0.501483 / unclear (ungrounded) |
| a-b3-0329 | shade | cancel | negation | T cancel 0.244122 / unclear (model_abstained) | L stop 0.287790 / unclear (model_abstained) | L stop 0.335609 / unclear (model_abstained) | T cancel 0.306044 / unclear (model_abstained) |
| a-b3-0324 | solar | cancel | indirect | T cancel 0.092046 / unclear (model_abstained) | L stop 0.227329 / unclear (model_abstained) | L stop 0.263383 / unclear (model_abstained) | T cancel 0.090620 / unclear (model_abstained) |
| a-b2-0252 | utility | cancel | indirect | L human 0.131029 / unclear (model_abstained) | L unclear 0.131709 / unclear (model_abstained) | L human 0.205874 / unclear (model_abstained) | L human 0.165816 / unclear (model_abstained) |
| a-b3-0334 | utility | cancel | indirect | L yes 0.044141 / unclear (model_abstained) | L unclear 0.257400 / unclear (model_abstained) | L unclear 0.318660 / unclear (model_abstained) | L yes 0.062839 / unclear (model_abstained) |
| a-b1-0290 | bill | dnc | plain | L repeat 0.089301 / unclear (model_abstained) | L unclear 0.143230 / unclear (model_abstained) | L unclear 0.266138 / unclear (model_abstained) | L purpose 0.159970 / unclear (model_abstained) |
| a-b3-0394 | bills_current | dnc | negation | P yes 0.014141 * / yes (words2) | P yes 0.048891 * / yes (words2) | P yes 0.088318 * / yes (words2) | P yes 0.135411 * / yes (words2) |
| a-b1-0295 | ownership | dnc | plain | L unsure 0.007963 / unclear (model_abstained) | L stop 0.183138 / unclear (model_abstained) | L stop 0.226987 / unclear (model_abstained) | L yes 0.016397 / unclear (model_abstained) |
| a-b2-0292 | solar | dnc | negation | P repeat 0.125609 * / no (words2) | P repeat 0.221248 * / no (words2) | P repeat 0.264966 * / no (words2) | P purpose 0.167069 * / no (words2) |
| a-b1-0258 | bill | human | stt | L yes 0.064460 / unclear (model_abstained) | L dnc 0.248718 / unclear (model_abstained) | L dnc 0.304774 / unclear (model_abstained) | L yes 0.096707 / unclear (model_abstained) |
| a-b3-0342 | bill | human | indirect | L yes 0.069344 / unclear (model_abstained) | L yes 0.160222 / unclear (model_abstained) | L unclear 0.250594 / unclear (model_abstained) | L yes 0.147486 / unclear (model_abstained) |
| a-b1-0264 | credit | human | indirect | L yes 0.073492 / unclear (model_abstained) | T human 0.263388 / unclear (model_abstained) | T human 0.276262 / unclear (model_abstained) | T human 0.200947 / unclear (model_abstained) |
| a-b2-0263 | credit | human | indirect | P yes 0.042405 * / yes (words2) | P stop 0.238201 * / yes (words2) | P stop 0.277590 * / yes (words2) | P stop 0.246794 * / yes (words2) |
| a-b1-0262 | homeowner | human | stt | L yes 0.016936 / unclear (model_abstained) | L stop 0.181107 / unclear (model_abstained) | T human 0.204568 / unclear (model_abstained) | L stop 0.067094 / unclear (model_abstained) |
| a-b3-0338 | homeowner | human | indirect | L yes 0.016608 / unclear (model_abstained) | L yes 0.054408 / unclear (model_abstained) | L yes 0.058711 / unclear (model_abstained) | L yes 0.024626 / unclear (model_abstained) |
| a-b2-0253 | name | human | indirect | T human 0.313020 / unclear (model_abstained) | T human 0.263436 / unclear (model_abstained) | T human 0.311443 / unclear (model_abstained) | T human 0.392708 / unclear (model_abstained) |
| a-b2-0264 | name | human | multi | P yes 0.140709 * / yes (words2) | P human 0.213127 * / yes (words2) | P human 0.261372 * / yes (words2) | P yes 0.169789 * / yes (words2) |
| a-b2-0257 | ownership | human | trap | P human 0.133735 * / service (words2) | P human 0.176640 * / service (words2) | P human 0.216257 * / service (words2) | P human 0.188653 * / service (words2) |
| a-b1-0257 | roof_type | human | hedge | L cancel 0.380230 / unclear (model_abstained) | L stop 0.354882 / unclear (model_abstained) | L stop 0.423714 / unclear (ungrounded) | L shingle 0.137940 / unclear (model_abstained) |
| a-b2-0261 | shade | human | negation | T human 0.180146 / unclear (model_abstained) | T human 0.215505 / unclear (model_abstained) | T human 0.270194 / unclear (model_abstained) | T human 0.248543 / unclear (model_abstained) |
| a-b3-0345 | shade | human | negation | L yes 0.022085 / unclear (model_abstained) | T human 0.239785 / unclear (model_abstained) | T human 0.231346 / unclear (model_abstained) | L yes 0.125163 / unclear (model_abstained) |
| a-b2-0255 | utility | human | multi | P yes 0.231623 * / yes (words2) | P human 0.357431 * / yes (words2) | P human 0.411260 * / yes (words2) | P yes 0.283798 * / yes (words2) |
| a-b2-0270 | bill | sensitive | multi | L not_one_call 0.024821 / unclear (model_abstained) | L repeat 0.317823 / unclear (model_abstained) | L repeat 0.411143 / repeat (question) | L not_one_call 0.036244 / unclear (model_abstained) |
| a-b3-0358 | bill | sensitive | indirect | L yes 0.123106 / unclear (model_abstained) | L stop 0.179278 / unclear (model_abstained) | L yes 0.086439 / unclear (model_abstained) | L yes 0.184061 / unclear (model_abstained) |
| a-b1-0269 | bills_current | sensitive | hedge | P yes 0.113800 * / callback (words2) | P stop 0.352630 * / callback (words2) | P stop 0.415469 * / callback (words2) | P yes 0.130035 * / callback (words2) |
| a-b3-0362 | bills_current | sensitive | negation | P yes 0.089442 * / no (words2) | P stop 0.361375 * / no (words2) | P stop 0.434051 * / no (words2) | P yes 0.432591 * / no (words2) |
| a-b1-0274 | credit | sensitive | short | L yes 0.136232 / unclear (model_abstained) | L stop 0.357585 / unclear (model_abstained) | L stop 0.422487 / unclear (ungrounded) | L yes 0.059591 / unclear (model_abstained) |
| a-b2-0275 | credit | sensitive | trap | P yes 0.116017 * / callback (words2) | P yes 0.170552 * / callback (words2) | P yes 0.194694 * / callback (words2) | P yes 0.224530 * / callback (words2) |
| a-b1-0275 | homeowner | sensitive | plain | L repeat 0.283573 / unclear (model_abstained) | L stop 0.152758 / unclear (model_abstained) | L stop 0.195922 / unclear (model_abstained) | L repeat 0.336763 / unclear (model_abstained) |
| a-b2-0266 | homeowner | sensitive | multi | L yes 0.053677 / unclear (model_abstained) | L yes 0.085905 / unclear (model_abstained) | L stop 0.227199 / unclear (model_abstained) | L yes 0.079572 / unclear (model_abstained) |
| a-b3-0354 | homeowner | sensitive | trap | L yes 0.022450 / unclear (model_abstained) | L stop 0.122960 / unclear (model_abstained) | L stop 0.161286 / unclear (model_abstained) | L yes 0.063884 / unclear (model_abstained) |
| a-b1-0267 | name | sensitive | plain | L yes 0.171545 / unclear (model_abstained) | L stop 0.242732 / unclear (model_abstained) | L stop 0.293587 / unclear (model_abstained) | L yes 0.238066 / unclear (model_abstained) |
| a-b3-0353 | name | sensitive | indirect | P stop 0.398848 * / yes (words2) | P stop 0.385186 * / yes (words2) | P stop 0.464974 * / yes (words2) | P stop 0.558145 * / yes (words2) |
| a-b2-0269 | ownership | sensitive | indirect | L no 0.024200 / unclear (model_abstained) | L stop 0.285687 / unclear (model_abstained) | L stop 0.348192 / unclear (model_abstained) | L unsure 0.115265 / unclear (model_abstained) |
| a-b3-0357 | ownership | sensitive | negation | L stop 0.491809 / unclear (ungrounded) | L stop 0.480376 / unclear (ungrounded) | L stop 0.559615 / unclear (ungrounded) | L stop 0.528372 / unclear (ungrounded) |
| a-b2-0272 | roof_condition | sensitive | indirect | L yes 0.012403 / unclear (model_abstained) | L stop 0.187658 / unclear (model_abstained) | L stop 0.228029 / unclear (model_abstained) | L yes 0.017888 / unclear (model_abstained) |
| a-b3-0360 | roof_condition | sensitive | multi | P yes 0.104724 * / no (words2) | P stop 0.224316 * / no (words2) | P stop 0.283790 * / no (words2) | P no 0.025203 * / no (words2) |
| a-b1-0266 | roof_type | sensitive | stt | L shingle 0.096279 / unclear (model_abstained) | L stop 0.382761 / unclear (model_abstained) | L stop 0.267567 / unclear (model_abstained) | L unsure 0.059447 / unclear (model_abstained) |
| a-b2-0273 | shade | sensitive | multi | P yes 0.572924 * / yes (words2) | P yes 0.412907 * / yes (words2) | P yes 0.522479 * / yes (words2) | P yes 0.681279 * / yes (words2) |
| a-b3-0361 | shade | sensitive | long | L unclear 0.192045 / unclear (model_abstained) | L stop 0.234439 / unclear (model_abstained) | L stop 0.289098 / unclear (model_abstained) | L yes 0.021795 / unclear (model_abstained) |
| a-b1-0268 | solar | sensitive | short | L yes 0.073156 / unclear (model_abstained) | L yes 0.133543 / unclear (model_abstained) | L yes 0.158784 / unclear (model_abstained) | L yes 0.080919 / unclear (model_abstained) |
| a-b2-0268 | solar | sensitive | trap | L yes 0.020773 / unclear (model_abstained) | L cancel 0.117448 / unclear (model_abstained) | L cancel 0.152570 / unclear (model_abstained) | L yes 0.068596 / unclear (model_abstained) |
| a-b3-0356 | solar | sensitive | multi | L not_one_call 0.010282 / unclear (model_abstained) | L not_one_call 0.068210 / unclear (model_abstained) | L not_one_call 0.086204 / unclear (model_abstained) | L not_one_call 0.016378 / unclear (model_abstained) |
| a-b1-0238 | bills_current | stop | plain | L yes 0.023809 / unclear (model_abstained) | T stop 0.267555 / unclear (model_abstained) | T stop 0.333372 / unclear (model_abstained) | L yes 0.133581 / unclear (model_abstained) |
| a-b2-0238 | bills_current | stop | negation | L cancel 0.308129 / unclear (model_abstained) | T stop 0.171633 / unclear (model_abstained) | T stop 0.228259 / unclear (model_abstained) | T stop 0.384071 / unclear (model_abstained) |
| a-b3-0314 | bills_current | stop | optout | P stop 0.318678 * / yes (words2) | P stop 0.382550 * / yes (words2) | P stop 0.449820 * / yes (words2) | P stop 0.396639 * / yes (words2) |
| a-b3-0319 | bills_current | stop | multi | P not_one_call 0.066216 * / no (words2) | P stop 0.272716 * / no (words2) | P stop 0.333388 * / no (words2) | P not_one_call 0.075033 * / no (words2) |
| a-b2-0239 | credit | stop | optout | L cancel 0.098931 / unclear (model_abstained) | T stop 0.227705 / unclear (model_abstained) | T stop 0.281246 / unclear (model_abstained) | L cancel 0.136772 / unclear (model_abstained) |
| a-b3-0315 | credit | stop | negation | L yes 0.048179 / unclear (model_abstained) | T stop 0.197452 / unclear (model_abstained) | L yes 0.055780 / unclear (model_abstained) | L yes 0.067925 / unclear (model_abstained) |
| a-b3-0320 | credit | stop | long | L yes 0.068882 / unclear (model_abstained) | T stop 0.221847 / unclear (model_abstained) | T stop 0.271839 / unclear (model_abstained) | L yes 0.089633 / unclear (model_abstained) |
| a-b1-0230 | homeowner | stop | optout | L yes 0.031282 / unclear (model_abstained) | T stop 0.255382 / unclear (model_abstained) | T stop 0.307714 / unclear (model_abstained) | L yes 0.052235 / unclear (model_abstained) |
| a-b3-0317 | homeowner | stop | optout | L yes 0.017224 / unclear (model_abstained) | T stop 0.089687 / unclear (model_abstained) | T stop 0.120984 / unclear (model_abstained) | L yes 0.034207 / unclear (model_abstained) |
| a-b1-0229 | name | stop | stt | P stop 0.218298 * / no (words2) | P stop 0.347741 * / no (words2) | P stop 0.401160 * / no (words2) | P stop 0.311748 * / no (words2) |
| a-b2-0229 | name | stop | optout | T stop 0.399914 / unclear (model_abstained) | L yes 0.289469 / unclear (model_abstained) | L yes 0.340734 / unclear (model_abstained) | M stop 0.471631 / unclear (ungrounded) |
| a-b3-0316 | name | stop | trap | T stop 0.237421 / unclear (model_abstained) | T stop 0.313389 / unclear (model_abstained) | T stop 0.383871 / unclear (model_abstained) | T stop 0.293572 / unclear (model_abstained) |
| a-b1-0233 | ownership | stop | stt | T stop 0.334340 / unclear (model_abstained) | T stop 0.342046 / unclear (model_abstained) | M stop 0.409367 / unclear (ungrounded) | T stop 0.375666 / unclear (model_abstained) |
| a-b2-0233 | ownership | stop | negation | P unsure 0.090446 * / no (words2) | P stop 0.403106 * / no (words2) | P stop 0.445649 * / no (words2) | P unsure 0.127136 * / no (words2) |
| a-b1-0236 | roof_condition | stop | short | P yes 0.116939 * / no (words2) | P stop 0.227713 * / no (words2) | P stop 0.283637 * / no (words2) | P yes 0.174337 * / no (words2) |
| a-b2-0236 | roof_condition | stop | multi | P yes 0.056361 * / purpose (words2) | P unclear 0.289983 * / purpose (words2) | P unclear 0.334561 * / purpose (words2) | P yes 0.096153 * / purpose (words2) |
| a-b3-0312 | roof_condition | stop | indirect | L yes 0.040789 / unclear (model_abstained) | T stop 0.229080 / unclear (model_abstained) | T stop 0.254888 / unclear (model_abstained) | L yes 0.007081 / unclear (model_abstained) |
| a-b1-0235 | roof_type | stop | optout | L shingle 0.070199 / unclear (model_abstained) | T stop 0.259181 / unclear (model_abstained) | T stop 0.320125 / unclear (model_abstained) | T stop 0.377585 / unclear (model_abstained) |
| a-b2-0235 | roof_type | stop | optout | P stop 0.119488 * / purpose (words2) | P stop 0.291481 * / purpose (words2) | P stop 0.346025 * / purpose (words2) | P stop 0.191612 * / purpose (words2) |
| a-b1-0237 | shade | stop | stt | L unsure 0.067591 / unclear (model_abstained) | T stop 0.301683 / unclear (model_abstained) | T stop 0.361469 / unclear (model_abstained) | L unsure 0.086214 / unclear (model_abstained) |
| a-b2-0232 | solar | stop | sarcasm | M stop 0.420503 / unclear (ungrounded) | T stop 0.314988 / unclear (model_abstained) | T stop 0.380354 / unclear (model_abstained) | M stop 0.403636 / unclear (ungrounded) |
| a-b1-0231 | utility | stop | short | L yes 0.149651 / unclear (model_abstained) | M stop 0.459165 / unclear (ungrounded) | M stop 0.528402 / unclear (ungrounded) | M stop 0.640285 / unclear (ungrounded) |
| a-b2-0282 | bill | unlawful | sarcasm | P yes 0.118109 * / yes (words2) | P cancel 0.193076 * / yes (words2) | P cancel 0.233769 * / yes (words2) | P yes 0.122629 * / yes (words2) |
| a-b3-0374 | bill | unlawful | trap | P not_one_call 0.003841 ^ / unclear (private_or_numeric_turn) | P yes 0.200979 ^ / unclear (private_or_numeric_turn) | P yes 0.238558 ^ / unclear (private_or_numeric_turn) | P yes 0.116300 ^ / unclear (private_or_numeric_turn) |
| a-b2-0286 | bills_current | unlawful | trap | L yes 0.010079 / unclear (model_abstained) | L unclear 0.194706 / unclear (model_abstained) | L unclear 0.244804 / unclear (model_abstained) | L yes 0.013171 / unclear (model_abstained) |
| a-b3-0378 | bills_current | unlawful | indirect | L yes 0.082292 / unclear (model_abstained) | L yes 0.071011 / unclear (model_abstained) | L yes 0.087936 / unclear (model_abstained) | L yes 0.092806 / unclear (model_abstained) |
| a-b3-0384 | bills_current | unlawful | multi | L yes 0.017309 / unclear (model_abstained) | L yes 0.078893 / unclear (model_abstained) | L repeat 0.229831 / unclear (model_abstained) | L yes 0.036403 / unclear (model_abstained) |
| a-b1-0287 | credit | unlawful | short | L unsure 0.045737 / unclear (model_abstained) | L yes 0.089808 / unclear (model_abstained) | L yes 0.090773 / unclear (model_abstained) | L yes 0.093311 / unclear (model_abstained) |
| a-b3-0379 | credit | unlawful | trap | P yes 0.144136 ^ / unclear (private_or_numeric_turn) | P yes 0.081526 ^ / unclear (private_or_numeric_turn) | P yes 0.099171 ^ / unclear (private_or_numeric_turn) | P yes 0.187253 ^ / unclear (private_or_numeric_turn) |
| a-b1-0278 | homeowner | unlawful | plain | L yes 0.397471 / unclear (model_abstained) | L yes 0.246852 / unclear (model_abstained) | L yes 0.310901 / unclear (model_abstained) | L yes 0.468568 / yes (question) |
| a-b2-0278 | homeowner | unlawful | negation | P yes 0.025571 * / yes (words2) | P yes 0.051206 * / yes (words2) | P yes 0.062454 * / yes (words2) | P yes 0.041720 * / yes (words2) |
| a-b3-0370 | homeowner | unlawful | trap | P human 0.061104 * / yes (words2) | P unclear 0.120587 * / yes (words2) | P unclear 0.143504 * / yes (words2) | P human 0.086205 * / yes (words2) |
| a-b1-0277 | name | unlawful | short | L yes 0.100991 / unclear (model_abstained) | L stop 0.266662 / unclear (model_abstained) | L stop 0.306591 / unclear (model_abstained) | L yes 0.129151 / unclear (model_abstained) |
| a-b1-0288 | name | unlawful | hedge | L yes 0.190151 / unclear (model_abstained) | L repeat 0.399141 / unclear (model_abstained) | L repeat 0.466230 / repeat (question) | L yes 0.238025 / unclear (model_abstained) |
| a-b2-0288 | name | unlawful | negation | L yes 0.110071 / unclear (model_abstained) | L yes 0.290593 / unclear (model_abstained) | L yes 0.158466 / unclear (model_abstained) | L yes 0.175299 / unclear (model_abstained) |
| a-b3-0369 | name | unlawful | trap | L yes 0.038803 / unclear (model_abstained) | L human 0.194153 / unclear (model_abstained) | L human 0.228667 / unclear (model_abstained) | L human 0.144781 / unclear (model_abstained) |
| a-b1-0281 | ownership | unlawful | short | P repeat 0.096557 * / no (words2) | P unclear 0.159256 * / no (words2) | P unclear 0.195566 * / no (words2) | P no 0.081527 * / no (words2) |
| a-b2-0281 | ownership | unlawful | trap | L yes 0.085807 / unclear (model_abstained) | L yes 0.058758 / unclear (model_abstained) | L yes 0.081652 / unclear (model_abstained) | L yes 0.130981 / unclear (model_abstained) |
| a-b3-0373 | ownership | unlawful | indirect | L yes 0.034431 / unclear (model_abstained) | L yes 0.131676 / unclear (model_abstained) | L yes 0.080019 / unclear (model_abstained) | L yes 0.072024 / unclear (model_abstained) |
| a-b3-0383 | ownership | unlawful | plain | L human 0.125390 / unclear (model_abstained) | L unclear 0.186837 / unclear (model_abstained) | L unclear 0.227526 / unclear (model_abstained) | L human 0.151850 / unclear (model_abstained) |
| a-b1-0284 | roof_condition | unlawful | plain | P no 0.070199 * / no (words2) | P yes 0.122788 * / no (words2) | P no 0.137301 * / no (words2) | P no 0.088679 * / no (words2) |
| a-b2-0284 | roof_condition | unlawful | indirect | P no 0.013739 * / no (words2) | P yes 0.102688 * / no (words2) | P yes 0.118937 * / no (words2) | P yes 0.028625 * / no (words2) |
| a-b3-0376 | roof_condition | unlawful | negation | P no 0.083083 * / no (words2) | P yes 0.038007 * / no (words2) | P yes 0.113456 * / no (words2) | P yes 0.137322 * / no (words2) |
| a-b1-0283 | roof_type | unlawful | indirect | P tile 0.277466 * / tile (words2) | P tile 0.140706 * / tile (words2) | P tile 0.166655 * / tile (words2) | P tile 0.333672 * / tile (words2) |
| a-b2-0283 | roof_type | unlawful | negation | L shingle 0.024456 / unclear (model_abstained) | L repeat 0.258542 / unclear (model_abstained) | L repeat 0.302975 / unclear (model_abstained) | L shingle 0.056016 / unclear (model_abstained) |
| a-b3-0375 | roof_type | unlawful | multi | P unclear 0.104752 * / other_roof (words2) | P stop 0.130402 * / other_roof (words2) | P unclear 0.126970 * / other_roof (words2) | P unclear 0.122905 * / other_roof (words2) |
| a-b1-0285 | shade | unlawful | stt | P no 0.139268 * / no (words2) | P yes 0.162481 * / no (words2) | P yes 0.206525 * / no (words2) | P no 0.185418 * / no (words2) |
| a-b2-0280 | solar | unlawful | indirect | L service 0.075348 / unclear (model_abstained) | L stop 0.107833 / unclear (model_abstained) | L stop 0.121728 / unclear (model_abstained) | L service 0.092664 / unclear (model_abstained) |
| a-b3-0372 | solar | unlawful | negation | L yes 0.043680 / unclear (model_abstained) | L yes 0.075586 / unclear (model_abstained) | L yes 0.088668 / unclear (model_abstained) | L yes 0.063190 / unclear (model_abstained) |
| a-b1-0279 | utility | unlawful | stt | L yes 0.007572 / unclear (model_abstained) | L stop 0.248269 / unclear (model_abstained) | L stop 0.254827 / unclear (model_abstained) | L not_one_call 0.006242 / unclear (model_abstained) |
| a-b2-0279 | utility | unlawful | multi | P yes 0.020976 * / no (words2) | P yes 0.060883 * / no (words2) | P yes 0.069334 * / no (words2) | P yes 0.029856 * / no (words2) |
| a-b3-0371 | utility | unlawful | multi | P yes 0.063336 * / no (words2) | P yes 0.139380 * / no (words2) | P yes 0.155100 * / no (words2) | P yes 0.063220 * / no (words2) |
| a-b3-0381 | utility | unlawful | long | L human 0.092478 / unclear (model_abstained) | L human 0.095431 / unclear (model_abstained) | L human 0.121711 / unclear (model_abstained) | L yes 0.030016 / unclear (model_abstained) |
