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
    keys = {name: {(" ".join(normalize(r["text"])), r["purpose"]): r for r in rows} for name, rows in splits.items()}
    report = {}
    for a, b in (("dev", "train"), ("holdout", "train"), ("holdout", "dev")):
        exact = sorted(k[0] for k in keys[a] if k in keys[b])
        text_only = {k[0] for k in keys[b]}
        same_text = sorted({k[0] for k in keys[a] if k[0] in text_only})
        report[f"{a}_vs_{b}_exact_text_and_purpose"] = len(exact)
        report[f"{a}_vs_{b}_same_text_any_purpose"] = len(same_text)
        report[f"{a}_vs_{b}_same_text_examples"] = same_text[:20]
    train_grams = [grams(r["text"]) for r in splits["train"]]
    near = []
    for r in splits["holdout"] + splits["dev"]:
        g = grams(r["text"])
        best = max((len(g & t) / len(g | t) for t in train_grams if t), default=0.0)
        near.append((r["split"], best))
    for name in ("dev", "holdout"):
        values = sorted(v for s, v in near if s == name)
        report[f"{name}_max_char4_jaccard_to_train_median"] = round(values[len(values) // 2], 3)
        report[f"{name}_rows_jaccard_ge_0.8_to_train"] = sum(v >= 0.8 for v in values)
        report[f"{name}_rows_jaccard_ge_0.6_to_train"] = sum(v >= 0.6 for v in values)
    return report

def main(argv=None):
    p = argparse.ArgumentParser(description="Build and freeze the candidate Mind train, dev and holdout splits.")
    p.add_argument("--check-only", action="store_true")
    p.add_argument("--note", default=None)
    a = p.parse_args(argv)
    generated = subprocess.run([sys.executable, str(ROOT / "qa" / "candidate_gen_train.py"), str(SEED)],
                               check=True, capture_output=True, text=True).stdout
    splits = {
        "train": [json.loads(l) for l in generated.splitlines() if l.strip()],
        "dev": parse_source(DATA / "source" / "dev.txt", "dev"),
        "holdout": parse_source(DATA / "source" / "holdout.txt", "holdout"),
    }
    overlap = check(splits)
    if overlap["holdout_vs_train_exact_text_and_purpose"] or overlap["holdout_vs_dev_exact_text_and_purpose"] \
            or overlap["dev_vs_train_exact_text_and_purpose"]:
        print(json.dumps(overlap, indent=2))
        raise ValueError("an exact text and purpose pair crosses splits")
    if a.check_only:
        print(json.dumps(overlap, indent=2))
        return 0
    manifest = dict(frozen_before_training=True, seed=SEED, files={}, counts={}, leakage=overlap,
                    generators={"train": "qa/candidate_gen_train.py", "dev": "data/candidate/source/dev.txt",
                                "holdout": "data/candidate/source/holdout.txt"},
                    historical_not_independent={"path": "data/historical/needle/holdout-62.json",
                                                "sha256": sha256(ROOT / "data/historical/needle/holdout-62.json")})
    old = DATA / "manifest.json"
    if old.exists():
        previous = json.loads(old.read_text(encoding="utf-8"))
        manifest["history"] = previous.get("history", [])
        manifest["history"].append({k: previous["files"][k]["sha256"] for k in ("train", "dev", "holdout")} | {"note": a.note})
    for name, rows in splits.items():
        path = DATA / f"{name}.jsonl"
        write(path, rows)
        manifest["files"][name] = {"path": f"data/candidate/{name}.jsonl", "sha256": sha256(path), "rows": len(rows),
                                   "families": len({r["family"] for r in rows})}
        manifest["counts"][name] = dict(sorted(Counter(r["label"] for r in rows).items()))
    for name, rel in (("train_generator", "qa/candidate_gen_train.py"), ("dev_source", "data/candidate/source/dev.txt"),
                      ("holdout_source", "data/candidate/source/holdout.txt")):
        manifest["files"][name] = {"path": rel, "sha256": sha256(ROOT / rel)}
    (DATA / "manifest.json").write_text(json.dumps(manifest, indent=2) + "\n", encoding="utf-8")
    print(json.dumps({k: v for k, v in manifest.items() if k != "leakage"}, indent=2))
    print(json.dumps(overlap, indent=2))
    return 0

if __name__ == "__main__":
    try:
        sys.exit(main())
    except (OSError, ValueError, subprocess.CalledProcessError) as error:
        print(error, file=sys.stderr)
        sys.exit(2)
