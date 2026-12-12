import argparse
import hashlib
from collections import Counter
from pathlib import Path

from prepare_data import SAFETY, load_jsonl
from prepare_h100_data import write_rows
from render import render


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--train", type=Path, required=True)
    parser.add_argument("--rules", type=Path, required=True)
    parser.add_argument("--out", type=Path, required=True)
    args = parser.parse_args()

    rows = load_jsonl(args.train)
    predictions = load_jsonl(args.rules)
    decisions = {p["id"]: p["result"] for p in predictions}
    if len(decisions) != len(predictions) or set(decisions) != {r["id"] for r in rows}:
        raise ValueError("expected one rules-only decision for each training row")
    if any(p["arm"] != "R+r@0.4" or p["passes"] != 0 for p in decisions.values()):
        raise ValueError("expected R+r@0.4 without any Needle calls")

    counts = Counter()
    chosen = []
    for row in rows:
        fallback = decisions[row["id"]]["reason"] == "rules_none"
        counts["unhandled" if fallback else "rule_handled"] += 1
        if fallback or hashlib.sha256(row["id"].encode("utf-8")).digest()[0] < 64:
            chosen.append(row)
    if not counts["unhandled"] or not counts["rule_handled"]:
        raise ValueError("expected both handled and unhandled training rows")
    write_rows(args.out, (render(row) for row in chosen))
    print({**counts, "kept": len(chosen), "safety_kept": sum(row["outcome"] in SAFETY for row in chosen)})


if __name__ == "__main__":
    main()
