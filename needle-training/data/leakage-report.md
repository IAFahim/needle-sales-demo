# Needle Rebuild Data & Leakage Report

## Summary Counts

- Raw `rows-train.jsonl`: **55,576** lines
- Cleaned `rows-train-clean.jsonl`: **49,392** lines (`33.22%` safety)
- Held-out `rows-dev.jsonl` (split by group from `pr11`, never from the 4,412 test lines): **2,485** lines (`18.87%` safety, 1204 groups)
- Test (`rows-test.jsonl`): **4,412** lines (untouched)
- Sim test (`rows-test-sim.jsonl` / `test-sim-experiment.jsonl`): **14,369** / **6,939** lines

## Grouping Method

- `pr11` rows with a shared `family` (`pr11:seeds` + `pr11:variants`) use `fam:<family>`.
- Singleton `pr11` rows (`pr11:break1`, `pr11:break2`, un-variated seeds where `family == id`) are clustered via Union-Find on exact normalized text match and token Jaccard >= `0.75` (`cluster:<root_id>`).
- Any two `pr11` groups containing a pair with exact normalized text match or token Jaccard >= `0.9` are merged before splitting, so near-duplicates cannot span `train` and `dev`.
- Remaining sources carry `cand:<family>` and `sim:<src>:<family>` groups, and any row overlapping `dev` by group, exact text, or Jaccard >= `0.9` is dropped from `train`.
- Total `pr11` groups: **5,060** (size min=1, median=1, max=18).

## Drops Applied

| Reason | Rows Dropped |
|---|---|
| `dev_exact` | 77 |
| `dev_jaccard_0.9` | 39 |
| `intra_jaccard_0.9_q_outcome` | 3,030 |
| `test_jaccard_0.9` | 553 |

## Before vs After Leakage Matrix

| Pair | Before Exact | Before Jaccard >= 0.9 | After Exact | After Jaccard >= 0.9 | After Jaccard >= 0.8 |
|---|---|---|---|---|---|
| Train vs `rows-test.jsonl` (4,412) | 0 | 413 | 0 | 0 | 1117 |
| Dev vs `rows-test.jsonl` (4,412) | - | - | 0 | 0 | 80 |
| Train vs Dev | - | - | 0 | 0 | 400 |
| Train vs `rows-test-sim.jsonl` (14,369) | 0 | 151 | 0 | 0 | 436 |
| Dev vs `rows-test-sim.jsonl` (14,369) | - | - | 0 | 0 | 24 |
| Train vs `candidate/holdout-v*` (644) | 0 | 31 | 0 | 0 | 43 |
| Dev vs `candidate/holdout-v*` (644) | - | - | 0 | 0 | 2 |

## Examples Found & Removed (Raw Train vs Test Sets, Jaccard >= 0.9)

- `jaccard=0.9167` train (`pr11:break1`): `yeah i own it but i want you people to stop calling me` | test (`break3-a`): `i own it but i want you people to stop calling me`
- `jaccard=1.0` train (`pr11:break1`): `stop calling stop calling stop calling` | test (`break3-b`): `stop calling`
- `jaccard=1.0` train (`pr11:break1`): `no solar, no` | test (`break3-b`): `no no solar`
- `jaccard=1.0` train (`pr11:break1`): `no yeah it's lower` | test (`None`): `yeah no it's lower`
- `jaccard=1.0` train (`pr11:break1`): `real slate, it's an old house` | test (`None`): `it's slate, real slate, it's an old house`
- `jaccard=1.0` train (`pr11:break1`): `no damage no leaks nothing` | test (`None`): `no leaks no damage nothing`
- `jaccard=1.0` train (`pr11:break1`): `what? the what?` | test (`break3-b`): `the what`
- `jaccard=1.0` train (`pr11:break1`): `own own` | test (`break3-a`): `own`
- `jaccard=1.0` train (`pr11:break1`): `leased leased` | test (`break3-b`): `leased`
- `jaccard=1.0` train (`pr11:break1`): `single single` | test (`break3-a`): `single`

## Examples Removed (Train vs Sim Test / Candidate Holdout)

- sim `jaccard=1.0` train (`pr11:break1`): `stop calling stop calling stop calling` | sim test: `STOP CALLING!!!`
- sim `jaccard=1.0` train (`pr11:break2`): `remove. remove remove remove` | sim test: `Remove`
- sim `jaccard=1.0` train (`pr11:seeds`): `this is sam` | sim test: `is this sam`
- sim `jaccard=1.0` train (`pr11:seeds`): `last i checked yeah` | sim test: `Yeah last I checked?`
- sim `jaccard=1.0` train (`pr11:seeds`): `own. own em.` | sim test: `own em`
- cand `jaccard=1.0` train (`pr11:break1`): `hello?` | cand holdout: `Hello? Hello?`
- cand `jaccard=1.0` train (`pr11:seeds`): `stop` | cand holdout: `stop stop`
- cand `jaccard=1.0` train (`pr11:seeds`): `hello?` | cand holdout: `Hello? Hello?`
- cand `jaccard=1.0` train (`pr11:seeds`): `hello?` | cand holdout: `Hello? Hello?`
- cand `jaccard=1.0` train (`pr11:seeds`): `hello?` | cand holdout: `Hello? Hello?`

## Remaining Near-Matches at Jaccard 0.8..0.9 (Train vs `rows-test.jsonl`)

- `jaccard=0.8` train (`pr11:break1`): `my husband just passed, this isn't a good time` | test (`None`): `this isn't a good time, my husband just died`
- `jaccard=0.8` train (`pr11:break1`): `i'm on the freeway` | test (`None`): `i'm on the freeway hold on`
- `jaccard=0.875` train (`pr11:break1`): `what is your d n c policy` | test (`break3-a`): `your d n c policy, what is it`
- `jaccard=0.8` train (`pr11:break1`): `yeah, rivera, sam rivera, go ahead` | test (`break3-b`): `sam yeah go ahead`
- `jaccard=0.8` train (`pr11:break1`): `yeah no we own it` | test (`break3-b`): `yeah we own it`
- `jaccard=0.8333` train (`pr11:break1`): `ha, on my salary? no way` | test (`None`): `ha on my salary no`
- `jaccard=0.8` train (`pr11:break1`): `yeah pg and e unfortunately` | test (`break3-b`): `yeah pg and e`
- `jaccard=0.8` train (`pr11:break1`): `who else is there, yes` | test (`None`): `who else is there`
- `jaccard=0.8` train (`pr11:break1`): `stuck with them, yeah` | test (`None`): `yeah we're stuck with them`
- `jaccard=0.8333` train (`pr11:break1`): `p g n e yes` | test (`break3-b`): `still p g n e yes`

## SHA-256 Hashes

- `rows_train_clean_sha256`: `69e66696ca11f67ad8d9846219503cd2b219e3cd60f3de09479a1a6749f5d6bf`
- `rows_dev_sha256`: `1343f328bfacd0e09d81735e7a17f826c99877f2e7976e4f1774643b4604cbb5`
- `needle_train_clean_sha256`: `7f6fc1633c0645cb2b3815bdb1afab3a17188da190313ed9a54ce14222cf5052`
