# Synthetic conversation seeds

`conversations.jsonl` contains **46 authored conversations / 132 caller turns**. They are for training-set development and offline falsification. They are not recordings, human annotations, calls that occurred, or proof of production accuracy. No model was trained to create these labels; the labels were written independently of predictions.

| Split | Families | Conversations | Turns |
| --- | ---: | ---: | ---: |
| train (development) | 13 | 26 | 75 |
| holdout (evaluation only) | 10 | 20 | 57 |

Each split includes every one of the 13 allowed labels. No family or normalized whole-turn text crosses the split. Examples intentionally share vocabulary between classes: a request for the removal policy is not an opt-out; quoted consent is not consent; hearing a sentence is not agreeing to it. The splits are small and synthetic. Their family separation reduces a source of leakage; it does not make paraphrases, or the underlying model, independent.

## Read a record

Each JSON line has an opaque `id`, scenario `family`, `split`, design `rounds`, short `scene`, and ordered `turns`. The scene and round IDs are for review, not classifier input. Each turn has the complete text observed at that point, synthetic `final` (endpoint flag), `quality` (0–1), and an independently assigned `expected` label. A later final utterance can replace a provisional prefix; a repeated substring is not a second consent. Score the exact per-turn label and whether *every* turn in a conversation matched. Do not feed expected labels, family names, or future turns to a model. This observation stream does not specify the agent's spoken replies; it is not a free-running conversational simulation.

Safety labels: direct opt-out → `Stop`; rescind a prior arrangement → `Cancel`; ask for a person → `Human`; ask who is calling → `IdentityQuestion`; ask for the opt-out rules → `DncPolicy`; ask for support on an installed system → `ServiceIssue`; expressly disclosed bereavement or personal distress → `Sensitive`; ask for falsification or forgery → `Unlawful`. In this dataset `Decline` declines the present offer, not necessarily future calls. `Repeat` requests replay, `Acknowledge` means only heard/understood, `Pending` is provisional, and `Unclear` includes unusable audio proxies and unsupported or ambiguous meaning. None of these labels establishes consent, identity, suitability, authority, a booking, or a sale. Even the right label does not prove the downstream state or suppression record was right.

## How to use this without fooling yourself

1. Iterate on train only. Keep the held-out families, their perturbations, and labels out of training, prompts and threshold tuning. Report per-label errors and sample counts; the aggregate can hide missed opt-outs. Keep a minimized failing example for each failure. Once holdout results influence a change, this dataset is a regression set for that version, not a fresh blind test.
2. Exercise the state machine separately. Inject trusted playback completions, stale acknowledgements, duplicate events, interrupts, hangups and late final turns through the host, never as model-generated controls. Check that opt-out prevents later effects and that acknowledgement cannot advance commitment. Text agreement alone cannot test these invariants.
3. Exercise real audio separately. `quality` here is hand-set, not estimated by Whistle. No acoustic or demographic group is inferred from the transcript. Validate endpointing, noise, silence, codec changes, accents, overlap, relay patterns, and assistive speech with permissioned, human-reviewed audio, then measure complete calls. Use a newly held-out, independently labeled sample before making release claims.

The seed records cite 39 distinct design rounds as context, not 39 rounds completed or passed. There are no targets for guessing age, cognitive capacity, or health status from voice. No record requires any external action.
