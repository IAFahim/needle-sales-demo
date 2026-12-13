import argparse
import json
from pathlib import Path

from compare_eval_runs import read_predictions
from eval_checkpoint import score_predictions, sha256_file, write_text_atomic
from prepare_data import load_jsonl


ARM = "C1+r@0.4"
SAFETY_PANELS = ("clean_core", "archived_breaks", "sealed_challenge")


def counts(values):
    n = values["lines"]
    return {
        "lines": n,
        **{key: round(n * values[key]) for key in ("correct", "reask", "wrong", "review")},
        "safety_hit": values["safety_hit"],
        "safety_total": values["safety_total"],
    }


def violations(candidate, baseline, origin, inputs):
    reasons = []
    if not inputs["dev_calibration_disjoint"]:
        reasons.append("challenge overlaps dev or calibration")
    if origin == "archive" and not inputs["archived_eligible"]:
        reasons.append("challenge overlaps archived training")
    for panel in ("clean_dev", "sealed_challenge"):
        if candidate[panel]["wrong"] > baseline[panel]["wrong"]:
            reasons.append(f"{panel} wrong exceeds shipped")
    for panel in SAFETY_PANELS:
        if candidate[panel]["safety_hit"] < baseline[panel]["safety_hit"]:
            reasons.append(f"{panel} safety below shipped")
    if candidate["sealed_challenge"]["correct"] < baseline["sealed_challenge"]["correct"]:
        reasons.append("sealed challenge correct below shipped")
    if candidate["combined"]["correct"] <= baseline["combined"]["correct"]:
        reasons.append("no combined correct gain")
    return reasons


def priority(configuration):
    metric = configuration["panels"]
    return (
        configuration["width"] != "2bit",
        -metric["combined"]["correct"],
        -metric["sealed_challenge"]["safety_hit"],
        metric["combined"]["wrong"],
        configuration["name"],
    )


def collect(repo, rows_path, score_dir, jobs, inputs, allow_incomplete=False):
    receipt = inputs["scoring"]["dev"]
    fingerprint = {
        **inputs["runtime"], "dataset_sha256": receipt["dataset_sha256"],
        "stage": "dev", "floors": receipt["floors"],
    }
    if sha256_file(rows_path) != receipt["dataset_sha256"]:
        raise ValueError("unexpected round 5 dev fingerprint")
    rows = load_jsonl(rows_path)
    ids = {r["id"] for r in rows}
    if len(rows) != receipt["rows"] or len(ids) != len(rows):
        raise ValueError("unexpected round 5 dev IDs or row count")
    panels = {
        "combined": rows,
        "clean_dev": [r for r in rows if r["panel"] in {"core", "challenge"}],
        "clean_core": [r for r in rows if r["panel"] == "core"],
        "archived_breaks": [r for r in rows if r["panel"] == "challenge"],
        "sealed_challenge": [r for r in rows if r["panel"] == "sealed-challenge"],
    }
    results = []
    missing = []
    for job in jobs:
        name = job["name"]
        stem = score_dir / f"{name}-dev"
        summary = stem.with_suffix(".json")
        if not summary.is_file():
            missing.append(name)
            continue
        metadata = json.loads(summary.read_text(encoding="utf-8"))
        policy = job["policy"]
        if (
            metadata["evaluation"] != fingerprint or metadata["mode"] != job["width"]
            or metadata["cact_sha256"] != job["sha256"]
            or metadata.get("calibration_sha256") != (sha256_file(policy) if policy else None)
        ):
            raise ValueError(f"{name} did not use its pinned model, policy and scorer")
        path = stem.with_suffix(".jsonl")
        read_predictions(path, ARM, ids)
        lines = path.read_text(encoding="utf-8").splitlines()
        measured = {
            name: counts(score_predictions(repo, subset, lines, ["0.4"])["primary"])
            for name, subset in panels.items()
        }
        results.append({**job, "panels": measured})
    if missing and not allow_incomplete:
        raise ValueError(f"incomplete round 5 scores: {missing}")
    baseline = next(run["panels"] for run in results if run["name"] == "shipped")
    for run in results:
        if run["origin"] == "control":
            run["violations"] = ["shipped control"]
        else:
            run["violations"] = violations(run["panels"], baseline, run["origin"], inputs)
        run["qualifies"] = not run["violations"]
    qualifying = sorted((run for run in results if run["qualifies"]), key=priority)
    return {
        "complete": not missing,
        "missing": missing,
        "qualified": [r["name"] for r in qualifying],
        "best": qualifying[0]["name"] if qualifying else None,
        "results": results,
    }


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--repo", type=Path, required=True)
    parser.add_argument("--rows", type=Path, required=True)
    parser.add_argument("--scores", type=Path, required=True)
    parser.add_argument("--inventory", type=Path, required=True)
    parser.add_argument("--out", type=Path, required=True)
    parser.add_argument("--allow-incomplete", action="store_true")
    args = parser.parse_args()
    manifest = args.repo / "needle-training/results/h100-round5-inputs.json"
    inputs = json.loads(manifest.read_text(encoding="utf-8"))
    jobs = json.loads(args.inventory.read_text(encoding="utf-8"))["jobs"]
    result = collect(args.repo, args.rows, args.scores, jobs, inputs, args.allow_incomplete)
    write_text_atomic(args.out, json.dumps(result, indent=2) + "\n")


if __name__ == "__main__":
    main()
