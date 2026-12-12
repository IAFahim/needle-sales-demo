import argparse
import json
import random
from collections import Counter, defaultdict
from pathlib import Path

from prepare_data import SAFETY, find_internal_jaccard_pairs, find_jaccard_matches, load_jsonl, make_uf, norm, sha256_file, token_set
from render import render


CORE = {"pr11:seeds", "pr11:variants"}
CHALLENGE = {"pr11:break1", "pr11:break2"}
TRAIN = CORE | {"cand:train", "cand:dev", "sim:lines"}
JACCARD = 0.9


def write_rows(path, rows):
    with path.open("w", encoding="utf-8") as out:
        for row in rows:
            out.write(json.dumps(row, ensure_ascii=False, separators=(",", ":")) + "\n")


def match_indices(rows, against):
    ids = {r["id"] for r in against}
    texts = {norm(r["text"]) for r in against}
    matches, _, _ = find_jaccard_matches(
        [token_set(r["text"]) for r in rows],
        [token_set(r["text"]) for r in against],
        JACCARD,
    )
    return {i for i, r in enumerate(rows) if i in matches or r["id"] in ids or norm(r["text"]) in texts}


def group_rows(rows):
    find, union = make_uf(len(rows))
    owner = {}
    for i, r in enumerate(rows):
        for key in (("group", r["group"]), ("family", r["family"] or r["id"]), ("text", norm(r["text"]))):
            union(i, owner.setdefault(key, i))
    pairs = find_internal_jaccard_pairs([token_set(r["text"]) for r in rows], JACCARD)
    for a, b, _ in pairs:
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


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--repo", type=Path, required=True)
    ap.add_argument("--clean-train", type=Path, required=True)
    ap.add_argument("--legacy-dev", type=Path, required=True)
    ap.add_argument("--out", type=Path, required=True)
    ap.add_argument("--seed", type=int, default=731)
    args = ap.parse_args()

    training = args.repo / "needle-training" / "data"
    holdouts = [training / "rows-test.jsonl", training / "rows-test-sim.jsonl"]
    holdouts.extend(sorted((args.repo / "data" / "candidate").glob("holdout-v*.jsonl")))
    reserved = [r for path in holdouts for r in load_jsonl(path)]
    test_families = {r.get("seed", r["id"]) for r in load_jsonl(holdouts[0])}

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
        if row["src"] in sources and row["family"] not in test_families:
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
        "inputs": {p.name: sha256_file(p) for p in [args.clean_train, args.legacy_dev, *holdouts]},
        "outputs": {p.name: sha256_file(p) for p in outputs},
        "splits": {name: describe(rows) for name, rows in splits.items()},
        "dev_panels": {panel: describe([r for r in dev if r["panel"] == panel]) for panel in ("core", "challenge")},
        "excluded_near_holdout_in_pool": len(leaked),
        "excluded_near_reserved_in_train": len(excluded),
    }
    (args.out / "split-summary.json").write_text(json.dumps(summary, indent=2) + "\n", encoding="utf-8")
    print(json.dumps({name: describe(rows) for name, rows in splits.items()}), flush=True)


if __name__ == "__main__":
    main()
