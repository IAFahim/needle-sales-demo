import argparse
import json
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[3] / "voice/Experiment/tools"))
from score import SAFETY, judge


def stage(x):
    if x["outcome"] == "review":
        return "review"
    if x["passes"] == 0:
        return "shortcut" if x["reason"] in {"words2", "shortcut_safety_cue"} else "guard"
    if x["reason"] in {"ungrounded", "unrecognized_proposal", "off_question"}:
        return "grounding"
    return "model"


def convert(rows, predictions):
    ids = {row["id"] for row in rows}
    if len(ids) != len(rows) or any(set(p) != ids for p in predictions.values()):
        raise ValueError("Cached paired predictions must cover the dataset exactly once.")
    for row in rows:
        item = {"id": row["id"], "expect": row["expect"]}
        for model, cache in predictions.items():
            x = cache[row["id"]]
            if row["expect"] in SAFETY:
                acceptable = {row["expect"], "review"} | (set(row.get("accept") or ()) & SAFETY)
                hit = x["outcome"] in acceptable
            else:
                hit = judge(row, x) == "correct"
            item[model] = {"label": x["outcome"], "stage": stage(x), "result": "hit" if hit else "miss"}
        yield item


def main():
    parser = argparse.ArgumentParser()
    for name in ("rows", "shipped", "bdfd82ee", "out"):
        parser.add_argument(f"--{name}", type=Path, required=True)
    args = parser.parse_args()
    with args.rows.open(encoding="utf-8") as source:
        rows = [json.loads(line) for line in source if line.strip()]
    predictions = {name: json.loads(getattr(args, name).read_text(encoding="utf-8"))
                   for name in ("shipped", "bdfd82ee")}
    with args.out.open("w", encoding="utf-8", newline="\n") as stream:
        for item in convert(rows, predictions):
            stream.write(json.dumps(item, separators=(",", ":")) + "\n")


if __name__ == "__main__":
    main()
