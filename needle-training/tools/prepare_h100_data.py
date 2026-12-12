import argparse
import json
import random
import re
from collections import Counter, defaultdict
from itertools import groupby
from pathlib import Path

from prepare_data import SAFETY, find_internal_jaccard_pairs, find_jaccard_matches, load_jsonl, make_uf, norm, sha256_file, token_set
from render import render


CORE = {"pr11:seeds", "pr11:variants"}
CHALLENGE = {"pr11:break1", "pr11:break2"}
TRAIN = CORE | {"cand:train", "cand:dev", "sim:lines"}
JACCARD = 0.9
CHAR_JACCARD = 0.8
FILLERS = frozenset("um umm uh uhh uhm er erm hmm hm ah so oh well like okay please anyway".split())
FILLER_PHRASE = re.compile(r"\byou know\b")


def write_rows(path, rows):
    with path.open("w", encoding="utf-8") as out:
        for row in rows:
            out.write(json.dumps(row, ensure_ascii=False, separators=(",", ":")) + "\n")


def filler_key(text):
    words = FILLER_PHRASE.sub(" ", norm(text)).split()
    collapsed = [word for word, _ in groupby(w for w in words if w not in FILLERS)]
    return " ".join(collapsed) if len(collapsed) >= 4 else ""


def char_grams(text):
    text = norm(text)
    return frozenset(text[i:i + 4] for i in range(len(text) - 3))


def filler_char_grams(text):
    return char_grams(filler_key(text))


def family(row):
    return row.get("family") or row.get("seed") or row["id"]


def exact_matches(left, right):
    shared = (set(left) & set(right)) - {""}
    return {i for i, key in enumerate(left) if key in shared}, {i for i, key in enumerate(right) if key in shared}


def overlap(rows, against):
    checks = {}
    for name, key in (
        ("id", lambda r: r["id"]), ("family", family),
        ("normalized", lambda r: norm(r["text"])), ("filler_exact", lambda r: filler_key(r["text"])),
    ):
        checks[name] = exact_matches([key(r) for r in rows], [key(r) for r in against])
    for name, tokens, threshold in (
        ("token_jaccard", token_set, JACCARD),
        ("char4_jaccard", char_grams, CHAR_JACCARD),
        ("filler_char4_jaccard", filler_char_grams, CHAR_JACCARD),
    ):
        left, right, _ = find_jaccard_matches(
            [tokens(r["text"]) for r in rows], [tokens(r["text"]) for r in against], threshold,
        )
        checks[name] = set(left), right
    checks["any"] = tuple(set().union(*(hit[side] for hit in checks.values())) for side in (0, 1))
    return checks


def match_indices(rows, against):
    return overlap(rows, against)["any"][0]


def overlap_counts(rows, against):
    def count(data, indices):
        return {
            "rows": len(indices),
            "safety": sum(data[i].get("expect", data[i].get("outcome")) in SAFETY for i in indices),
        }

    return {
        check: {"left": count(rows, left), "right": count(against, right)}
        for check, (left, right) in overlap(rows, against).items()
    }


def group_rows(rows):
    find, union = make_uf(len(rows))
    owner = {}
    for i, r in enumerate(rows):
        for key in (("group", r.get("group")), ("family", family(r)), ("text", norm(r["text"])),
                    ("filler", filler_key(r["text"]))):
            if key[1]:
                union(i, owner.setdefault(key, i))
    for tokens, threshold in ((token_set, JACCARD), (char_grams, CHAR_JACCARD), (filler_char_grams, CHAR_JACCARD)):
        for a, b, _ in find_internal_jaccard_pairs([tokens(r["text"]) for r in rows], threshold):
            union(a, b)
    groups = defaultdict(list)
    for i, row in enumerate(rows):
        groups[find(i)].append(row)
    return list(groups.values())


def reserve(groups, core_target, challenge_target, rng):
    groups = list(groups)
    rng.shuffle(groups)
    targets = {"core": core_target, "challenge": challenge_target}
    chosen = []
    remainder = []
    counts = Counter()
    for group in groups:
        amounts = Counter(r["panel"] for r in group)
        if any(counts[panel] < targets[panel] for panel in amounts):
            chosen.extend(group)
            counts.update(amounts)
        else:
            remainder.append(group)
    if any(counts[p] < 0.95 * n for p, n in targets.items()):
        raise RuntimeError(f"not enough independent families for {targets}: {dict(counts)}")
    return chosen, remainder


def describe(rows):
    return {
        "rows": len(rows),
        "sources": dict(sorted(Counter(r["src"] for r in rows).items())),
        "questions": dict(sorted(Counter(r["q"] for r in rows).items())),
        "outcomes": dict(sorted(Counter(r["outcome"] for r in rows).items())),
        "safety": sum(r["outcome"] in SAFETY for r in rows),
    }


def remove_matches(rows, against):
    hits = match_indices(rows, against)
    return [r for i, r in enumerate(rows) if i not in hits], len(hits)


def retrospective_split(repo, historical, holdouts):
    previous = {name: load_jsonl(historical / f"rows-{name}.jsonl") for name in ("train", "dev", "calibration")}
    history = previous["train"] + previous["dev"] + previous["calibration"]
    core = [r for r in previous["dev"] if r["panel"] == "core"]
    core, excluded_core = remove_matches(core, holdouts + previous["train"] + previous["calibration"])
    archived = []
    for source in sorted(CHALLENGE):
        name = source.split(":", 1)[1]
        for row in load_jsonl(repo / "voice" / "Experiment" / "data" / f"{name}.jsonl"):
            if row["split"] == "dev":
                archived.append({**row, "src": source, "outcome": row["expect"], "panel": "challenge", "family": family(row)})
    challenge, excluded_challenge = remove_matches(archived, holdouts + history)
    if not core or not challenge:
        raise RuntimeError("expected an unexposed archive challenge and a retained dev core")
    dev = core + challenge
    calibration, excluded_calibration = remove_matches(previous["calibration"], holdouts + previous["train"] + dev)
    fit, excluded_train = remove_matches(previous["train"], holdouts + dev + calibration)
    counts = {
        "diagnostic_only": True,
        "historical_split_sha256": {name: sha256_file(historical / f"rows-{name}.jsonl") for name in previous},
        "retired_challenge_rows": sum(r["panel"] == "challenge" for r in previous["dev"]),
        "excluded_historical_core": excluded_core,
        "excluded_archived_challenge": excluded_challenge,
        "excluded_historical_calibration": excluded_calibration,
        "excluded_historical_train": excluded_train,
        "retrospective_challenge_tags": dict(sorted(Counter(r["tag"] for r in challenge).items())),
    }
    return fit, dev, calibration, previous, counts


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--repo", type=Path, required=True)
    ap.add_argument("--clean-train", type=Path)
    ap.add_argument("--legacy-dev", type=Path)
    ap.add_argument("--historical-splits", type=Path)
    ap.add_argument("--out", type=Path, required=True)
    ap.add_argument("--seed", type=int, default=731)
    args = ap.parse_args()

    training = args.repo / "needle-training" / "data"
    holdouts = [training / "rows-test.jsonl", training / "rows-test-sim.jsonl"]
    holdouts.append(training / "test-sim-experiment.jsonl")
    holdouts.extend(sorted((args.repo / "data" / "candidate").glob("holdout-v*.jsonl")))
    reserved = [r for path in holdouts for r in load_jsonl(path)]
    closed_test = load_jsonl(holdouts[0])
    if args.historical_splits is not None:
        if args.clean_train is not None or args.legacy_dev is not None:
            ap.error("--historical-splits cannot be combined with --clean-train or --legacy-dev")
        fit, dev, calibration, before, details = retrospective_split(args.repo, args.historical_splits, reserved)
        inputs = [*holdouts, *(args.repo / "voice" / "Experiment" / "data" / f"break{n}.jsonl" for n in (1, 2))]
    elif args.clean_train is None or args.legacy_dev is None:
        ap.error("provide both --clean-train and --legacy-dev, or --historical-splits")
    else:
        fit, dev, calibration, details = fresh_split(args, reserved, {family(r) for r in closed_test})
        before = None
        inputs = [args.clean_train, args.legacy_dev, *holdouts]
    write_splits(args, fit, dev, calibration, reserved, closed_test, inputs, before, details)


def fresh_split(args, reserved, test_families):
    cleaned = load_jsonl(args.clean_train)
    legacy = load_jsonl(args.legacy_dev)
    meta = {
        r["id"]: r
        for path in sorted((args.repo / "voice" / "Experiment" / "data").glob("*.jsonl"))
        for r in load_jsonl(path)
        if r.get("split") == "dev"
    }
    sources = CORE | CHALLENGE
    pool = []
    for row in cleaned + legacy:
        if row["src"] in sources and family(row) not in test_families:
            r = meta[row["id"]]
            pool.append({
                **row, "expect": r["expect"], "accept": r.get("accept") or [],
                "also": r.get("also") or [], "value": r.get("value"),
                "tag": r.get("tag", ""), "panel": "core" if row["src"] in CORE else "challenge",
            })
    leaked = match_indices(pool, reserved)
    rng = random.Random(args.seed)
    groups = group_rows([r for i, r in enumerate(pool) if i not in leaked])
    dev, rest = reserve(groups, 3000, 1000, rng)
    calibration, rest = reserve(rest, 1500, 500, rng)
    fit = [r for g in rest for r in g if r["src"] in CORE]
    fit += [r for r in cleaned if r["src"] in TRAIN - CORE]
    excluded = match_indices(fit, reserved + dev + calibration)
    fit = [r for i, r in enumerate(fit) if i not in excluded]
    rng.shuffle(fit)
    return fit, dev, calibration, {
        "excluded_near_holdout_in_pool": len(leaked),
        "excluded_near_reserved_in_train": len(excluded),
    }


def write_splits(args, fit, dev, calibration, reserved, closed_test, inputs, before, details):
    for name, rows, against in (
        ("dev", dev, reserved + calibration),
        ("calibration", calibration, reserved),
        ("train", fit, reserved + dev + calibration),
    ):
        if len({r["id"] for r in rows}) != len(rows) or match_indices(rows, against):
            raise RuntimeError(f"overlap or duplicate ID in {name}")

    if len(fit) == 0:
        raise RuntimeError("no eligible training examples")
    args.out.mkdir(parents=True, exist_ok=True)
    splits = {"train": fit, "dev": dev, "calibration": calibration}
    outputs = []
    for name, rows in splits.items():
        path = args.out / f"rows-{name}.jsonl"
        write_rows(path, rows)
        outputs.append(path)
    rendered = args.out / "needle-train.jsonl"
    write_rows(rendered, (render(r) for r in fit))
    outputs.append(rendered)
    summary = {
        "seed": args.seed,
        "jaccard_threshold": JACCARD,
        "char4_jaccard_threshold": CHAR_JACCARD,
        "filler_exact_min_words": 4,
        "inputs": {str(p.relative_to(args.repo)) if p.is_relative_to(args.repo) else p.name: sha256_file(p) for p in inputs},
        "outputs": {p.name: sha256_file(p) for p in outputs},
        "splits": {name: describe(rows) for name, rows in splits.items()},
        "dev_panels": {panel: describe([r for r in dev if r["panel"] == panel]) for panel in ("core", "challenge")},
        **details,
    }
    def audit(train, dev):
        role_play = load_jsonl(args.repo / "needle-training" / "data" / "test-sim-experiment.jsonl")
        return {
            "train_dev": overlap_counts(train, dev),
            "train_test": overlap_counts(train, closed_test),
            "dev_test": overlap_counts(dev, closed_test),
            "train_role_play": overlap_counts(train, role_play),
        }

    if before is not None:
        summary["overlap_before"] = audit(before["train"], before["dev"])
    summary["overlap_after"] = audit(fit, dev)
    (args.out / "split-summary.json").write_text(json.dumps(summary, indent=2) + "\n", encoding="utf-8")
    print(json.dumps({name: describe(rows) for name, rows in splits.items()}), flush=True)


if __name__ == "__main__":
    main()
