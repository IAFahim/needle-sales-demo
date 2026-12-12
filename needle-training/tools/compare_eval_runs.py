import argparse
import json
import sys
from collections import Counter
from pathlib import Path

from eval_checkpoint import sha256_file, write_text_atomic
from prepare_data import load_jsonl


def read_predictions(path, arm, ids):
    result = {}
    for row in load_jsonl(path):
        prediction = row["result"]
        if prediction["arm"] != arm:
            continue
        if row["id"] in result:
            raise ValueError(f"duplicate prediction for {row['id']}")
        result[row["id"]] = prediction
    if result.keys() != ids:
        raise ValueError(f"{path} does not cover the requested rows")
    return result


def compare(repo, rows_path, baseline, candidate, arm):
    sys.path.insert(0, str(repo / "voice" / "Experiment" / "tools"))
    from score import judge

    old_meta, new_meta = (json.loads(p.with_suffix(".json").read_text(encoding="utf-8")) for p in (baseline, candidate))
    signature = old_meta.get("evaluation")
    if not signature or signature != new_meta.get("evaluation") or signature["dataset_sha256"] != sha256_file(rows_path):
        raise ValueError("paired scoring requires identical evaluation fingerprints and rows")
    rows = load_jsonl(rows_path)
    ids = {r["id"] for r in rows}
    if len(ids) != len(rows):
        raise ValueError("duplicate evaluation row IDs")
    old = read_predictions(baseline, arm, ids)
    new = read_predictions(candidate, arm, ids)
    totals = Counter()
    transitions = Counter()
    changes = []
    for r in rows:
        before, after = old[r["id"]], new[r["id"]]
        before_judge, after_judge = judge(r, before), judge(r, after)
        transitions[f"{before_judge} -> {after_judge}"] += 1
        totals["outcome_changed"] += before["outcome"] != after["outcome"]
        first = ("outcome", "reason", "number", "passes")
        if any(before.get(key) != after.get(key) for key in first):
            changes.append({
                "id": r["id"],
                "panel": r.get("panel"),
                "baseline": {**{k: before.get(k) for k in first}, "judgement": before_judge},
                "candidate": {**{k: after.get(k) for k in first}, "judgement": after_judge},
            })
        for left, right in zip(before.get("raw", []), after.get("raw", [])):
            if left.get("pass") != right.get("pass"):
                continue
            totals["aligned_calls"] += 1
            totals["raw_label_changed"] += left.get("label") != right.get("label")
            totals["raw_confidence_changed"] += left.get("conf") != right.get("conf")
    return {
        "arm": arm,
        "rows": len(rows),
        "decision_changed": len(changes),
        "transitions": dict(sorted(transitions.items())),
        **totals,
    }, changes


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--repo", type=Path, required=True)
    parser.add_argument("--rows", type=Path, required=True)
    parser.add_argument("--baseline", type=Path, required=True)
    parser.add_argument("--candidate", type=Path, required=True)
    parser.add_argument("--arm", default="C1+r@0.4")
    parser.add_argument("--changes", type=Path)
    args = parser.parse_args()
    summary, changes = compare(args.repo, args.rows, args.baseline, args.candidate, args.arm)
    print(json.dumps(summary, indent=2))
    if args.changes is not None:
        write_text_atomic(args.changes, "".join(json.dumps(row) + "\n" for row in changes))


if __name__ == "__main__":
    main()
