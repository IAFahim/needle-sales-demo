import argparse
import collections
import json
import re
from pathlib import Path

import numpy as np

ROOT = Path(__file__).resolve().parents[2]


def question_lines():
    text = (ROOT / "voice" / "Experiment" / "QuestionSets.cs").read_text(encoding="utf-8")
    return {m.group(1): m.group(2) for m in re.finditer(r'new\("(\w+)", "((?:[^"\\]|\\.)*)"', text)}


def question_of_system(system, lines):
    found = [q for q, line in lines.items() if f'"{line}"' in system]
    if len(found) != 1:
        raise SystemExit(f"cannot tell the question of system prompt: {system[:120]}")
    return found[0]


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--rows-train", required=True)
    ap.add_argument("--rendered-train", required=True)
    ap.add_argument("--checkpoint", required=True)
    ap.add_argument("--out", required=True)
    ap.add_argument("--summary", required=True)
    args = ap.parse_args()

    lines = question_lines()
    rows = [json.loads(l) for l in open(args.rows_train, encoding="utf-8")]
    by_key = {(r["q"], r["text"]): r for r in rows}
    if len(by_key) != len(rows):
        raise SystemExit("train rows repeat a (question, text) pair")
    rendered_rows = []
    for line in open(args.rendered_train, encoding="utf-8"):
        example = json.loads(line)
        q = question_of_system(example["system"], lines)
        rendered_rows.append(by_key[(q, example["query"])])
    if len(rendered_rows) != len(rows):
        raise SystemExit("rendered train file and train rows differ in length")

    saved = np.load(args.checkpoint, allow_pickle=False)
    meta = json.loads(str(saved["meta"]))
    order = np.asarray(saved["epoch_order"], dtype=np.int64)
    if meta["epoch"] != 0 or meta["count"] != len(rows):
        raise SystemExit(f"checkpoint is not inside the first epoch of these rows: {meta}")
    seen_until = int(meta["epoch_offset"])
    seen = {rendered_rows[i]["id"] for i in order[:seen_until]}
    seen_groups = {rendered_rows[i]["group"] for i in order[:seen_until]}
    out_rows = []
    for position in range(seen_until, len(order)):
        r = rendered_rows[order[position]]
        if r["id"] in seen:
            raise SystemExit("a line is both seen and unseen")
        out_rows.append({
            "id": r["id"],
            "q": r["q"],
            "text": r["text"],
            "expect": r["outcome"],
            "outcome": r["outcome"],
            "accept": [],
            "also": [],
            "value": None,
            "src": r["src"],
            "family": r["family"],
            "group": r["group"],
            "order_position": position,
            "group_seen": r["group"] in seen_groups,
        })
    out = Path(args.out)
    out.parent.mkdir(parents=True, exist_ok=True)
    with open(out, "w", encoding="utf-8") as f:
        for r in out_rows:
            f.write(json.dumps(r, ensure_ascii=False) + "\n")
    summary = {
        "checkpoint": str(args.checkpoint),
        "checkpoint_step": int(meta["step"]),
        "seen_lines": seen_until,
        "unseen_lines": len(out_rows),
        "unseen_by_source": dict(collections.Counter(r["src"].split(":")[0] for r in out_rows)),
        "unseen_in_a_seen_group": sum(1 for r in out_rows if r["group_seen"]),
        "unseen_by_outcome": dict(collections.Counter(r["expect"] for r in out_rows).most_common()),
    }
    Path(args.summary).write_text(json.dumps(summary, indent=2) + "\n", encoding="utf-8")
    print(json.dumps(summary))


if __name__ == "__main__":
    main()
