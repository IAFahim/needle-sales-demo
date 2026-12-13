import argparse
import json
import random
from collections import Counter, defaultdict
from pathlib import Path

from prepare_data import SAFETY, load_jsonl, sha256_file
from prepare_h100_data import family, group_rows, overlap, write_rows
from render import CALLS, render


PINS = {
    "fresh": "d3343fe03de5af9599cb0d1773f3a5d5e6de3344e222df9f95e33da5e114c677",
    "clean_train": "1ec439fd7ce0e54d0df0a31ea45dce5445920e20cffc1dbee31ce908130eb67b",
    "clean_dev": "acfcd6c9a9360943c9d7ae7bd79d639c6a62e5502a95d69254f6dca0278608c1",
    "calibration": "8f1358e3d116d8eeb3cbebafed6830127bebfab7a76f942b2bcba57b6380842e",
    "challenge": "aba61d12dfa132c35e44059da710e1f52065ea508a02dc9d514b46a0b0c9b0f7",
    "base": "892183f29c5e06f25fbae929fb0663e879e7a1c71785bff1b03023b7faaf4957",
}


def cell(row):
    return row["q"], row["outcome"]


def safety(row):
    return row["outcome"] in SAFETY


def describe(rows):
    return {
        "rows": len(rows),
        "safety": sum(map(safety, rows)),
        "outcomes": dict(Counter(row["outcome"] for row in rows)),
        "questions": dict(Counter(row["q"] for row in rows)),
        "question_outcomes": {f"{q}/{outcome}": count for (q, outcome), count in Counter(map(cell, rows)).items()},
    }


def check_overlap(left, right):
    return {key: [len(a), len(b)] for key, (a, b) in overlap(left, right).items()}


def match_control(pool, mixture):
    target = Counter(map(cell, mixture))
    questions = Counter(row["q"] for row in mixture)
    outcomes = Counter(row["outcome"] for row in mixture)
    buckets = defaultdict(list)
    for row in pool:
        buckets[cell(row)].append(row)

    chosen = []
    missing = Counter()
    for key, count in sorted(target.items()):
        bucket = buckets[key]
        taken = bucket[:count]
        chosen.extend(taken)
        del bucket[:count]
        q, outcome = key
        questions[q] -= len(taken)
        outcomes[outcome] -= len(taken)
        missing[outcome in SAFETY] += count - len(taken)

    for is_safety, count in sorted(missing.items()):
        for _ in range(count):
            options = (key for key, rows in buckets.items() if rows and (key[1] in SAFETY) == is_safety)
            q, outcome = min(options, key=lambda key: (-outcomes[key[1]], -questions[key[0]], key))
            chosen.append(buckets[q, outcome].pop())
            questions[q] -= 1
            outcomes[outcome] -= 1
    return chosen


def write_arm(out, name, rows):
    rendered = out / f"{name}.jsonl"
    order = out / f"{name}-order.jsonl"
    write_rows(rendered, map(render, rows))
    write_rows(order, ({"id": r["id"], "family": family(r), "source": r["src"]} for r in rows))
    return {**describe(rows), "rendered_sha256": sha256_file(rendered), "order_sha256": sha256_file(order)}


def main():
    parser = argparse.ArgumentParser()
    for name in (*PINS, "out"):
        parser.add_argument(f"--{name.replace('_', '-')}", required=True, type=Path)
    args = parser.parse_args()
    for key, sha in PINS.items():
        if sha256_file(getattr(args, key)) != sha:
            raise ValueError(f"unexpected {key} digest")

    fresh = load_jsonl(args.fresh)
    required = {"id", "family", "q", "text", "expect", "accept", "also", "value", "src", "tag", "split"}
    for row in fresh:
        if set(row) != required or row["split"] != "train" or row["value"] is not None:
            raise ValueError(f"unexpected training contract for {row.get('id')}")
        if not row["text"].strip() or row["expect"] not in CALLS.get(row["q"], {}):
            raise ValueError(f"unexpected text or question label for {row['id']}")
        if row["accept"] or row["also"]:
            raise ValueError(f"unexpected alternate training label for {row['id']}")
        row["outcome"] = row["expect"]

    labels = Counter(row["outcome"] for row in fresh if safety(row))
    if len(fresh) != 7995 or labels != {"stop": 900, "cancel": 600, "human": 650, "sensitive": 900, "unlawful": 1100, "dnc": 250}:
        raise ValueError("unexpected training label quotas")
    if len(group_rows(fresh)) != len(fresh):
        raise ValueError("fresh rows share an ID, family or text match")
    if len({row["id"] for row in fresh}) != len(fresh):
        raise ValueError("duplicate fresh row IDs")

    clean = load_jsonl(args.clean_train)
    checks = {"fresh_clean_train": check_overlap(fresh, clean)}
    for key in ("clean_dev", "calibration", "challenge"):
        reserved = load_jsonl(getattr(args, key))
        checks[f"fresh_{key}"] = check_overlap(fresh, reserved)
        checks[f"clean_train_{key}"] = check_overlap(clean, reserved)
    if any(check["any"] != [0, 0] for check in checks.values()):
        raise ValueError(f"training pool overlap: {checks}")

    rng = random.Random(731)
    rng.shuffle(clean)
    replay = [row for row in clean if safety(row)][:3200]
    replay.extend([row for row in clean if not safety(row)][:4805])
    mixture = fresh + replay
    control = match_control(clean, mixture)
    for rows in (control, mixture):
        if len(rows) != 16000 or sum(map(safety, rows)) != 7600 or len({r["id"] for r in rows}) != 16000:
            raise ValueError("unexpected sampled arm size, safety quota or duplicate ID")
        rng.shuffle(rows)

    args.out.mkdir(parents=True, exist_ok=True)
    manifest = {
        "input_sha256": PINS,
        "source_rows": {"fresh": len(fresh), "clean_train": len(clean)},
        "fresh_audit": "manager-supplied corpus after independent sealed-panel auditing",
        "overlap": checks,
        "fresh": {**describe(fresh), "stresses": dict(Counter(row["tag"] for row in fresh))},
        "replay": describe(replay),
        "seed": {"sample": 731, "training": 0},
        "training": {"mode": "2bit", "steps": 1200, "batch_size": 8, "max_len": 1024,
                     "lr": 5e-5, "save_every": 400},
        "arms": {
            "A": {"rank": 32, "alpha": 64, **write_arm(args.out, "control", control)},
            "B": {"rank": 32, "alpha": 64, **write_arm(args.out, "mixture", mixture)},
            "C": {"rank": 64, "alpha": 128, "same_rows_and_order_as": "B"},
        },
    }
    (args.out / "manifest.json").write_text(json.dumps(manifest, indent=2, sort_keys=True) + "\n", encoding="utf-8")


if __name__ == "__main__":
    main()
