import argparse
import json
import subprocess
import sys
from collections import Counter
from pathlib import Path

from candidate_mind import LABELS, normalize, parse_source, sha256

ROOT = Path(__file__).resolve().parents[1]
DATA = ROOT / "data" / "candidate"
SEED = 20261207
SPLITS = {
    "dev": ("dev.jsonl", ["dev.txt"], "development: model selection and threshold calibration"),
    "holdout": ("holdout-v4.jsonl", ["holdout-v4.txt"], "active fresh holdout: score once per frozen model"),
    "holdout_v3": ("holdout-v3.jsonl", ["holdout-v3.txt"], "retired holdout: scored once for model 0677c0a8, now a regression set"),
    "holdout_v2": ("holdout-v2.jsonl", ["holdout-v2.txt"], "retired holdout: scored once for model c170b74c, now a regression set"),
    "holdout_v1": ("holdout-v1.jsonl", ["holdout-v1.txt"], "retired holdout: scored once for model 359512f5, now a regression set"),
    "break": ("break.jsonl", ["break-r1.txt", "break-r2.txt", "break-r3.txt", "break-r4.txt", "break-r6.txt"], "break-round attacks: regression set, informs fixes, never a holdout"),
    "residual": ("residual.jsonl", ["residual-r5.txt"], "break round 5 after the last holdout: scored once for model 8424b9e2, open holes not fixed"),
}

def grams(text):
    s = " " + " ".join(normalize(text)) + " "
    return {s[i:i + 4] for i in range(len(s) - 3)}

def write(path, rows):
    with path.open("w", encoding="utf-8", newline="\n") as stream:
        for row in rows:
            stream.write(json.dumps(row, ensure_ascii=False, separators=(",", ":")) + "\n")

def check(splits):
    ids, families = set(), {}
    for name, rows in splits.items():
        for r in rows:
            if r["id"] in ids or r["label"] not in LABELS:
                raise ValueError("duplicate id or bad label: " + r["id"])
            ids.add(r["id"])
            if families.setdefault(r["family"], name) != name:
                raise ValueError("family crosses splits: " + r["family"])
    keys = {name: {(" ".join(normalize(r["text"])), r["purpose"]) for r in rows} for name, rows in splits.items()}
    report, blocking = {}, 0
    names = list(splits)
    for i, a in enumerate(names):
        for b in names[:i]:
            exact = keys[a] & keys[b]
            same_text = {k[0] for k in keys[a]} & {k[0] for k in keys[b]}
            report[f"{a}_vs_{b}_exact_text_and_purpose"] = len(exact)
            report[f"{a}_vs_{b}_same_text_examples"] = sorted(same_text)[:10]
            if "holdout" in (a, b) or {a, b} == {"dev", "train"}:
                blocking += len(exact)
    train_grams = [grams(r["text"]) for r in splits["train"]]
    for name in SPLITS:
        values = sorted(max((len(g & t) / len(g | t) for t in train_grams if t), default=0.0)
                        for g in (grams(r["text"]) for r in splits[name]))
        report[f"{name}_max_char4_jaccard_to_train_median"] = round(values[len(values) // 2], 3)
        report[f"{name}_rows_jaccard_ge_0.8_to_train"] = sum(v >= 0.8 for v in values)
        report[f"{name}_rows_jaccard_ge_0.6_to_train"] = sum(v >= 0.6 for v in values)
    return report, blocking

def main(argv=None):
    p = argparse.ArgumentParser(description="Build and freeze the candidate Mind splits.")
    p.add_argument("--check-only", action="store_true")
    p.add_argument("--note", default=None)
    a = p.parse_args(argv)
    generated = subprocess.run([sys.executable, str(ROOT / "qa" / "candidate_gen_train.py"), str(SEED)],
                               check=True, capture_output=True, text=True).stdout
    splits = {"train": [json.loads(l) for l in generated.splitlines() if l.strip()]}
    for name, (_, sources, _) in SPLITS.items():
        splits[name] = [r for s in sources for r in parse_source(DATA / "source" / s, "holdout" if name.startswith("holdout") else name)]
    overlap, blocking = check(splits)
    if blocking:
        print(json.dumps(overlap, indent=2))
        raise ValueError("an exact text and purpose pair crosses a protected split")
    if a.check_only:
        print(json.dumps(overlap, indent=2))
        return 0
    manifest = dict(frozen_before_training=True, seed=SEED, files={}, roles={}, counts={}, leakage=overlap,
                    generators={"train": "qa/candidate_gen_train.py"} | {k: [f"data/candidate/source/{s}" for s in v[1]] for k, v in SPLITS.items()},
                    historical_not_independent={"path": "data/historical/needle/holdout-62.json",
                                                "sha256": sha256(ROOT / "data/historical/needle/holdout-62.json")})
    old = DATA / "manifest.json"
    if old.exists():
        previous = json.loads(old.read_text(encoding="utf-8"))
        manifest["history"] = previous.get("history", [])
        manifest["history"].append({k: v["sha256"] for k, v in previous["files"].items() if "rows" in v} | {"note": a.note})
    files = {"train": "train.jsonl"} | {k: v[0] for k, v in SPLITS.items()}
    for name, rows in splits.items():
        path = DATA / files[name]
        write(path, rows)
        manifest["files"][name] = {"path": f"data/candidate/{files[name]}", "sha256": sha256(path), "rows": len(rows),
                                   "families": len({r["family"] for r in rows})}
        manifest["roles"][name] = "training" if name == "train" else SPLITS[name][2]
        manifest["counts"][name] = dict(sorted(Counter(r["label"] for r in rows).items()))
    manifest["files"]["train_generator"] = {"path": "qa/candidate_gen_train.py", "sha256": sha256(ROOT / "qa/candidate_gen_train.py")}
    for name, (_, sources, _) in SPLITS.items():
        for s in sources:
            manifest["files"][f"source_{s}"] = {"path": f"data/candidate/source/{s}", "sha256": sha256(DATA / "source" / s)}
    (DATA / "manifest.json").write_text(json.dumps(manifest, indent=2) + "\n", encoding="utf-8")
    print(json.dumps({k: v for k, v in manifest.items() if k in ("files", "counts")}, indent=2))
    print(json.dumps(overlap, indent=2))
    return 0

if __name__ == "__main__":
    try:
        sys.exit(main())
    except (OSError, ValueError, subprocess.CalledProcessError) as error:
        print(error, file=sys.stderr)
        sys.exit(2)
