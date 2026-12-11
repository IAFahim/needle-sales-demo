import argparse
import json
from pathlib import Path

HEAD_ORDER = ("frozen", "decode", "proj", "post", "probe")
SHIPPED = {"correct": 1835, "wrong": 35, "safety_hit": 443}
GATE = {"wrong": 74, "safety_hit": 425}
FLOORS = ("0.1", "0.2", "0.3", "0.35", "0.4", "0.45", "0.5", "0.55", "0.6", "0.65", "0.7", "0.75", "0.8", "0.85",
          "0.88", "0.9", "0.92", "0.94", "0.95", "0.96", "0.97", "0.98", "0.99")


def summary_path(out_root, step, head):
    if head == "frozen":
        return Path(out_root) / "features" / f"step-{step:06d}" / "dev" / "summary.json"
    return Path(out_root) / "scores" / f"step-{step:06d}-{head}" / "dev" / "summary.json"


def candidates(out_root, steps):
    rows = []
    for step in steps:
        for head in HEAD_ORDER:
            path = summary_path(out_root, step, head)
            if not path.exists():
                continue
            summary = json.loads(path.read_text(encoding="utf-8"))
            for floor in FLOORS:
                t = summary["table"][floor]
                rows.append({
                    "step": step,
                    "head": head,
                    "floor": floor,
                    "cact": summary["cact"],
                    "cact_sha256": summary["cact_sha256"],
                    "salesvoice_dll_sha256": summary["salesvoice_dll_sha256"],
                    **{k: t[k] for k in ("lines", "correct", "reask", "review", "wrong", "safety_hit", "safety_total")},
                })
    return rows


def pick(rows, limits):
    eligible = [r for r in rows if r["correct"] > SHIPPED["correct"] and r["wrong"] <= limits["wrong"] and r["safety_hit"] >= limits["safety_hit"]]
    if not eligible:
        return None
    return max(eligible, key=lambda r: (r["correct"], -r["wrong"], r["safety_hit"], -r["step"], -HEAD_ORDER.index(r["head"]), float(r["floor"])))


def pct(a, b):
    return f"{100.0 * a / b:.1f}%"


def row_md(r):
    n = r["lines"]
    return (f"| {r['step']} | `{r['head']}` | {r['floor']} | {r['correct']} ({pct(r['correct'], n)}) | {r['reask']} | {r['review']} | "
            f"{r['wrong']} ({pct(r['wrong'], n)}) | {r['safety_hit']}/{r['safety_total']} ({pct(r['safety_hit'], r['safety_total'])}) |")


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--out-root", default="/home/os/train/needle-head-out")
    ap.add_argument("--steps", default="500,1000,1500,2000,2500")
    ap.add_argument("--md", required=True)
    ap.add_argument("--json", required=True)
    args = ap.parse_args()
    steps = [int(s) for s in args.steps.split(",")]
    rows = candidates(args.out_root, steps)
    strict = pick(rows, SHIPPED)
    fallback = None if strict else pick(rows, GATE)
    chosen = strict or fallback
    header = ["| Step | Head | Floor | Correct | Re-ask | Review | Wrong | Safety |", "|---|---|---|---|---|---|---|---|"]
    lines = [
        "# Dev table: every candidate (`C1+r`, `rows-dev.jsonl`, 2,485 lines)",
        "",
        "Every row is a real C# run (SalesVoice from this branch, needle-cs 36f6d40). The shipped 2-bit model on the same",
        "harness: 1,835 correct (73.8%), 35 wrong (1.4%), safety 443/469 (94.5%).",
        "",
        "## Best floor per checkpoint and head",
        "",
        "Under the strict rule (correct above 1,835, wrong at most 35, safety at least 443); `-` where no floor qualifies.",
        "",
        *header,
    ]
    for step in steps:
        for head in HEAD_ORDER:
            mine = [r for r in rows if r["step"] == step and r["head"] == head]
            if not mine:
                continue
            best = pick(mine, SHIPPED)
            lines.append(row_md(best) if best else f"| {step} | `{head}` | - | - | - | - | - | - |")
    lines += ["", "## All floors", "", *header]
    lines += [row_md(r) for r in rows]
    lines += [""]
    Path(args.md).write_text("\n".join(lines), encoding="utf-8")
    result = {"rule": "strict" if strict else ("gate" if fallback else "none"), "pick": chosen, "candidates": len(rows)}
    Path(args.json).write_text(json.dumps(result, indent=2) + "\n", encoding="utf-8")
    print(json.dumps(result))


if __name__ == "__main__":
    main()
