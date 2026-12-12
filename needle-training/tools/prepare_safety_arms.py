import argparse
import hashlib
import json
import sys
from collections import Counter
from pathlib import Path

from prepare_data import SAFETY, load_jsonl
from prepare_h100_data import write_rows
from render import render

sys.path.insert(0, str(Path(__file__).resolve().parents[2] / "voice" / "Experiment" / "tools"))
from score import judge


def repetitions(arm, row, unresolved, positive_counts):
    safety = row["outcome"] in SAFETY
    if arm == "full":
        return 3 if unresolved and safety else 1
    if arm == "balanced":
        if unresolved and safety:
            return max(2, min(8, -(-360 // positive_counts[row["outcome"]])))
        return 1
    if unresolved:
        return 2 if safety else 1
    return int(hashlib.sha256(row["id"].encode()).digest()[0] < 64)


def hard_weights(rows, eligible, path, answer_focus=False):
    decisions = {}
    for record in load_jsonl(path):
        decision = record["result"]
        if decision["arm"] != "C1+r@0.4":
            continue
        if record["id"] in decisions:
            raise ValueError("duplicate hard-training replay prediction")
        decisions[record["id"]] = decision
    if decisions.keys() != eligible:
        raise ValueError("hard-training replay must cover precisely the unresolved training rows")
    weights = {}
    for row in rows:
        line_id = row["id"]
        if line_id not in decisions:
            continue
        quality = judge({**row, "expect": row["outcome"]}, decisions[line_id])
        if row["outcome"] in SAFETY:
            weights[line_id] = 2 if answer_focus or quality == "correct" else 4
        elif quality == "wrong":
            weights[line_id] = 3
        elif answer_focus and quality == "reask" and row["outcome"] in {
            "yes", "no", "number", "renter", "shingle", "tile", "other_roof",
        }:
            weights[line_id] = 2
    return weights


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--train", type=Path, required=True)
    parser.add_argument("--rules", type=Path, required=True)
    parser.add_argument("--out", type=Path, required=True)
    parser.add_argument("--hard-predictions", type=Path)
    parser.add_argument("--answer-focus", action="store_true")
    parser.add_argument("--split-summary", choices=("h100-split-summary.json", "h100-round4-split-summary.json"),
                        default="h100-round4-split-summary.json")
    args = parser.parse_args()
    if args.answer_focus and args.hard_predictions is None:
        parser.error("--answer-focus requires --hard-predictions")
    rows = load_jsonl(args.train)
    predictions = load_jsonl(args.rules)
    decisions = {p["id"]: p["result"] for p in predictions}
    ids = {r["id"] for r in rows}
    if len(ids) != len(rows) or len(decisions) != len(predictions) or ids != decisions.keys():
        raise ValueError("expected one rules-only prediction for each unique training row")
    if any(d["arm"] != "R+r@0.4" or d["passes"] != 0 for d in decisions.values()):
        raise ValueError("expected rules-only training predictions")
    eligible = {i for i, d in decisions.items() if d["reason"] == "rules_none"}
    positive_counts = Counter(r["outcome"] for r in rows if r["id"] in eligible and r["outcome"] in SAFETY)
    if not positive_counts or len(eligible) == len(rows):
        raise ValueError("expected both unresolved safety examples and resolved rows")
    hard = None
    if args.hard_predictions:
        summary_path = Path(__file__).resolve().parents[1] / "results" / args.split_summary
        expected = json.loads(summary_path.read_text())["outputs"]["rows-train.jsonl"]
        if hashlib.sha256(args.train.read_bytes()).hexdigest() != expected:
            raise ValueError("hard-training replay requires the pinned training split")
        hard = hard_weights(rows, eligible, args.hard_predictions, args.answer_focus)
    args.out.mkdir(parents=True, exist_ok=True)
    summary = {}
    hard_arm = "answer" if args.answer_focus else "hard"
    for arm in (hard_arm,) if hard is not None else ("full", "balanced", "fallback"):
        counts = Counter()
        examples = []
        for row in rows:
            unresolved = row["id"] in eligible
            if arm == "hard":
                count = hard.get(row["id"], 1)
            elif arm == "answer":
                count = hard.get(row["id"], repetitions("fallback", row, unresolved, positive_counts))
            else:
                count = repetitions(arm, row, unresolved, positive_counts)
            if count:
                counts[row["outcome"]] += count
                examples.extend([render(row)] * count)
        path = args.out / f"safety-{arm}.jsonl"
        write_rows(path, examples)
        summary[arm] = {
            "rows": len(examples),
            "safety": sum(counts[event] for event in SAFETY),
            "labels": dict(sorted(counts.items())),
            "sha256": hashlib.sha256(path.read_bytes()).hexdigest(),
        }
    (args.out / "safety-weights.json").write_text(json.dumps(summary, indent=2) + "\n", encoding="utf-8")
    print(json.dumps(summary))


if __name__ == "__main__":
    main()
