import argparse
import json
from collections import Counter
from pathlib import Path

from eval_checkpoint import score_predictions


def measure(repo, rows, predictions, floor, primary_only=False):
    ids = {row["id"] for row in rows}
    arms = ("C1+r",) if primary_only else ("C1", "C1+r")
    expected = {f"{arm}@{floor}" for arm in arms}
    outcomes = Counter((p["result"]["arm"], p["id"]) for p in predictions if p["result"]["arm"] in expected)
    if len(ids) != len(rows) or len(outcomes) != len(ids) * len(expected):
        raise ValueError("dev predictions do not cover the required arms")
    if any(line_id not in ids or count != 1 for (_, line_id), count in outcomes.items()):
        raise ValueError("unexpected or duplicate dev prediction")
    lines = [json.dumps(p) for p in predictions]
    panels = {
        "all": rows,
        "core": [r for r in rows if r["panel"] == "core"],
        "challenge": [r for r in rows if r["panel"] == "challenge"],
    }
    metrics = {}
    for panel, subset in panels.items():
        scored = score_predictions(repo, subset, lines, [floor])["floors"]
        metrics[panel] = {}
        for arm, values in scored.items():
            n = values["lines"]
            metrics[panel][arm.split("@", 1)[0]] = {
                **values,
                **{f"{key}_count": round(values[key] * n) for key in ("correct", "reask", "wrong")},
            }
    return metrics


def meets_dev(metrics):
    overall, core, challenge = (metrics[panel]["C1+r"] for panel in ("all", "core", "challenge"))
    return (
        overall["correct_count"] >= 3044 and overall["wrong_count"] <= 77
        and core["wrong_count"] <= 33 and core["safety_hit"] >= 404
        and challenge["wrong_count"] <= 44 and challenge["safety_hit"] >= 212
    )


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--repo", type=Path, required=True)
    parser.add_argument("--rows", type=Path, required=True)
    parser.add_argument("--predictions", type=Path, required=True)
    parser.add_argument("--floors", default="0.4")
    parser.add_argument("--primary-only", action="store_true")
    args = parser.parse_args()
    with args.rows.open(encoding="utf-8") as handle:
        rows = [json.loads(line) for line in handle]
    with args.predictions.open(encoding="utf-8") as handle:
        predictions = [json.loads(line) for line in handle]
    table = {}
    for floor in args.floors.split(","):
        metrics = measure(args.repo, rows, predictions, floor, args.primary_only)
        table[floor] = {"meets_dev": meets_dev(metrics), **metrics}
    print(json.dumps(table, indent=2))


if __name__ == "__main__":
    main()
