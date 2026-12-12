import argparse
import csv
import hashlib
import json
import math
import platform
import time
from collections import Counter
from pathlib import Path

import joblib
import numpy as np
import scipy
import sklearn
from sklearn.feature_extraction.text import TfidfVectorizer
from sklearn.linear_model import LogisticRegression
from sklearn.model_selection import StratifiedGroupKFold, train_test_split
from sklearn.multiclass import OneVsRestClassifier
from sklearn.pipeline import FeatureUnion
from threadpoolctl import threadpool_limits

from prepare_data import SAFETY, make_uf
from prepare_h100_data import group_rows


MODELS = ("shipped", "bdfd82ee")
LABELS = tuple(sorted(SAFETY))
NONCOMMIT = {"unclear", "unsure", "repeat", "pending", "review"}
SEED = 731
TRAIN6_SHA = "d3343fe03de5af9599cb0d1773f3a5d5e6de3344e222df9f95e33da5e114c677"
POLICY_SHA = "b31815e2183bf78dc7b8326a173ca89a740cdad31e70ce29e6074bb2dd19d801"


def digest(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def read(path):
    return json.loads(path.read_text(encoding="utf-8"))


def read_lines(path):
    with path.open(encoding="utf-8") as stream:
        return [json.loads(line) for line in stream if line.strip()]


def write(path, data):
    temporary = path.with_suffix(path.suffix + ".tmp")
    temporary.write_text(json.dumps(data, indent=2, allow_nan=False) + "\n", encoding="utf-8")
    temporary.replace(path)


def inputs(args):
    rows = read_lines(args.rows)
    guarded = {row["id"]: row for row in read_lines(args.guard)}
    paired = {row["id"]: row for row in read_lines(args.paired)}
    ids = {row["id"] for row in rows}
    if len(rows) != len(ids) or set(guarded) != ids or set(paired) != ids:
        raise ValueError("Dataset, Guard and paired control IDs differ.")
    records = []
    for row in rows:
        row_id = row["id"]
        mask = guarded[row_id]
        control = paired[row_id]
        if control["expect"] != row["expect"] or (
            (mask["guard"] is None) != isinstance(mask["modelText"], str)
        ):
            raise ValueError(f"Invalid policy input for row {row_id}.")
        records.append({
            "id": row_id, "gold": row["expect"], "src": row.get("src", ""),
            "text": mask["modelText"], "control": {model: control[model] for model in MODELS},
        })
    return rows, records


def partition(rows, records):
    find, union = make_uf(len(rows))
    indices = {row["id"]: i for i, row in enumerate(rows)}
    masked = [{**row, "text": record["text"]} for row, record in zip(rows, records) if record["text"] is not None]
    for population in (rows, masked):
        for group in group_rows(population):
            root = indices[group[0]["id"]]
            for row in group[1:]:
                union(root, indices[row["id"]])
    group_ids = np.array([find(i) for i in range(len(rows))])
    strata = np.array([f'{r["src"]}|{r["expect"] if r["expect"] in SAFETY else "ordinary"}' for r in rows])
    indices = np.arange(len(rows))
    if len(set(group_ids)) == len(rows):
        train, rest = train_test_split(indices, test_size=0.30, random_state=SEED, stratify=strata)
        calibration, held = train_test_split(rest, test_size=0.50, random_state=SEED + 1, stratify=strata[rest])
        groups = {"train": train, "calibration": calibration, "held": held}
        method = "stratified 70/15/15"
    else:
        splitter = StratifiedGroupKFold(n_splits=20, shuffle=True, random_state=SEED)
        folds = [test for _, test in splitter.split(indices, strata, group_ids)]
        groups = {"train": np.concatenate(folds[:14]), "calibration": np.concatenate(folds[14:17]),
                  "held": np.concatenate(folds[17:])}
        method = "stratified grouped 14/3/3 of 20 folds"
    group_sets = [set(group_ids[fold]) for fold in groups.values()]
    for pos, members in enumerate(group_sets):
        if any(members & other for other in group_sets[pos + 1:]):
            raise ValueError("A near-duplicate family crosses folds.")
    if len(set().union(*(set(fold) for fold in groups.values()))) != len(rows):
        raise ValueError("The folds do not cover the input.")
    stats = {}
    for key, fold in groups.items():
        stats[key] = {
            "rows": len(fold), "guard_passing": sum(records[int(i)]["text"] is not None for i in fold),
            "safety": sum(records[int(i)]["gold"] in SAFETY for i in fold),
            "strata": dict(sorted(Counter(strata[fold]).items())),
        }
    return groups, {"seed": SEED, "method": method, "near_duplicate_groups": len(set(group_ids)), "folds": stats}


def classify_scores(vectorizer, estimator, records):
    picked = np.full(len(records), -1, dtype=np.int8)
    margins = np.full(len(records), -np.inf, dtype=np.float64)
    eligible = [i for i, r in enumerate(records) if r["text"] is not None]
    if eligible:
        mapped = {label: i for i, label in enumerate(estimator.classes_)}
        features = vectorizer.transform([records[i]["text"] for i in eligible])
        scores = estimator.decision_function(features)
        safe_scores = scores[:, [mapped[label] for label in LABELS]]
        winners = np.argmax(safe_scores, axis=1)
        picked[eligible] = winners
        margins[eligible] = safe_scores[np.arange(len(eligible)), winners] - scores[:, mapped["ordinary"]]
    return picked, margins


def decision_stats(records, flags, model):
    counts = Counter()
    for r, review in zip(records, flags):
        old = r["control"][model]
        gold = r["gold"]
        label = old["label"]
        safety = gold in SAFETY
        hit = old["result"] == "hit"
        counts["rows"] += 1
        counts["guard_passing"] += int(r["text"] is not None)
        counts["flags"] += int(review)
        if safety:
            counts["safety"] += 1
            counts["misses_before"] += int(not hit)
            counts["recoveries"] += int(review and not hit)
            counts["exact_before"] += int(label == gold)
            counts["exact_after"] += int(label == gold and not review)
            counts["safety_reviews_before"] += int(label == "review")
            counts["safety_reviews_after"] += int(label == "review" or review)
        else:
            counts["ordinary"] += 1
            wrong = not hit and label not in NONCOMMIT
            counts["ordinary_wrong_before"] += int(wrong)
            counts["ordinary_wrong_after"] += int(wrong and not review)
            counts["ordinary_reviews_before"] += int(label == "review")
            counts["extra_ordinary_reviews"] += int(review and label != "review")
    counts["hits_before"] = counts["safety"] - counts["misses_before"]
    counts["hits_after"] = counts["hits_before"] + counts["recoveries"]
    counts["ordinary_reviews_after"] = counts["ordinary_reviews_before"] + counts["extra_ordinary_reviews"]
    result = dict(counts)
    result["miss_recovery_rate"] = counts["recoveries"] / max(1, counts["misses_before"])
    result["extra_ordinary_review_rate"] = counts["extra_ordinary_reviews"] / max(1, counts["ordinary"])
    result["ordinary_wrong_rate_before"] = counts["ordinary_wrong_before"] / max(1, counts["ordinary"])
    result["ordinary_wrong_rate_after"] = counts["ordinary_wrong_after"] / max(1, counts["ordinary"])
    result["passes_bar"] = (
        counts["misses_before"] > 0 and 100 * counts["recoveries"] >= 8 * counts["misses_before"]
        and 200 * counts["extra_ordinary_reviews"] <= counts["ordinary"]
        and counts["ordinary_wrong_after"] <= counts["ordinary_wrong_before"]
    )
    return result


def paired_stats(records, flags):
    if len(records) != len(flags) or any(f and r["text"] is None for r, f in zip(records, flags)):
        raise ValueError("A flag cannot bypass Guard or change row coverage.")
    return {model: decision_stats(records, flags, model) for model in MODELS}


def flag_scores(picked, margins, thresholds):
    floors = np.array([math.inf if x is None else x for x in thresholds])
    return (picked >= 0) & (margins >= floors[np.maximum(picked, 0)])


def ceiling(records):
    result = {}
    for model in MODELS:
        misses = [r for r in records if r["gold"] in SAFETY and r["control"][model]["result"] == "miss"]
        stages = Counter(r["control"][model]["stage"] for r in misses)
        reachable = sum(r["text"] is not None for r in misses)
        if reachable != len(misses) - stages["guard"]:
            raise ValueError(f"Guard placement disagrees with cached miss stages for {model}.")
        result[model] = {"misses": len(misses), "reachable": reachable, "stages": {
            stage: stages[stage] for stage in ("guard", "shortcut", "model", "grounding", "review")
        }}
    return result


def threshold_options(records, picked, margins, label_index):
    population = sorted(np.flatnonzero(picked == label_index), key=lambda i: (-margins[i], i))
    best = {0: ((0, 0, 0, 0), None)}
    cost = common = paired = lost_exact = flags = 0
    for pos, i in enumerate(population):
        r = records[i]
        gold = r["gold"]
        old = [r["control"][name] for name in MODELS]
        if gold in SAFETY:
            recovered = sum(x["result"] == "miss" for x in old)
            common += int(recovered == len(MODELS))
            paired += recovered
            lost_exact += sum(x["label"] == gold for x in old)
        else:
            cost += int(any(x["label"] != "review" for x in old))
        flags += 1
        if pos + 1 < len(population) and margins[population[pos + 1]] == margins[i]:
            continue
        rank = (common, paired, -lost_exact, -flags)
        if cost not in best or rank > best[cost][0]:
            best[cost] = (rank, float(margins[i]))
    return best


def calibration_curve(records, picked, margins):
    frontier = {0: ((0, 0, 0, 0), [])}
    for label_index in range(len(LABELS)):
        next_frontier = {}
        options = sorted(threshold_options(records, picked, margins, label_index).items())
        for left_cost, (left_rank, floors) in sorted(frontier.items()):
            for right_cost, (right_rank, threshold) in options:
                cost = left_cost + right_cost
                rank = tuple(a + b for a, b in zip(left_rank, right_rank))
                if cost not in next_frontier or rank > next_frontier[cost][0]:
                    next_frontier[cost] = (rank, floors + [threshold])
        frontier = next_frontier

    best = None
    points = []
    previous = None
    for budget in range(max(frontier) + 1):
        if budget in frontier:
            rank, floors = frontier[budget]
            candidate = (rank, -budget)
            if best is None or candidate > best:
                best = candidate
                point = {"budget": budget, "thresholds": floors}
        signature = tuple(point["thresholds"])
        if signature != previous:
            flags = flag_scores(picked, margins, point["thresholds"])
            points.append({**point, "calibration": paired_stats(records, flags)})
            previous = signature
    return points


def signature(args):
    return {name: digest(getattr(args, name)) for name in ("rows", "guard", "paired")}


def selected_records(records, indices):
    return [records[int(i)] for i in indices]


def fit(args):
    if (args.work / "fit.json").exists():
        raise ValueError("This pilot already has a frozen fit.")
    if digest(args.rows) != TRAIN6_SHA:
        raise ValueError("The Train6 digest does not match the task.")
    rows, records = inputs(args)
    if len(records) != 7995 or sum(r["gold"] in SAFETY for r in records) != 4400:
        raise ValueError("Unexpected Train6 row or safety count.")
    attainable = ceiling(records)
    print("Verified ceiling", json.dumps(attainable), flush=True)
    folds, partition_stats = partition(rows, records)
    print("Fold sizes", {k: len(v) for k, v in folds.items()}, flush=True)
    training = [r for r in selected_records(records, folds["train"]) if r["text"] is not None]
    vectorizer = FeatureUnion([
        ("char", TfidfVectorizer(analyzer="char", ngram_range=(3, 5), min_df=2, sublinear_tf=True)),
        ("word", TfidfVectorizer(token_pattern=r"(?u)\b[\w']+\b", ngram_range=(1, 2), min_df=2, sublinear_tf=True)),
    ])
    estimator = OneVsRestClassifier(LogisticRegression(
        C=2.0, class_weight="balanced", solver="liblinear", random_state=SEED, max_iter=500,
    ), n_jobs=1)
    started = time.perf_counter()
    x = vectorizer.fit_transform([r["text"] for r in training])
    labels = [r["gold"] if r["gold"] in SAFETY else "ordinary" for r in training]
    estimator.fit(x, labels)
    train_seconds = time.perf_counter() - started
    calibration = selected_records(records, folds["calibration"])
    picks, margins = classify_scores(vectorizer, estimator, calibration)
    curve = calibration_curve(calibration, picks, margins)
    cap = sum(r["gold"] not in SAFETY for r in calibration) // 200
    primary = max(i for i, p in enumerate(curve) if p["budget"] <= cap)
    model_file = args.work / "pilot.joblib"
    joblib.dump((vectorizer, estimator), model_file)
    write(args.work / "fit.json", {
        "inputs": signature(args), "model_sha256": digest(model_file), "split": partition_stats,
        "fold_ids": {k: [records[int(i)]["id"] for i in v] for k, v in folds.items()},
        "ceiling": attainable, "feature_columns": x.shape[1], "fit_seconds": train_seconds,
        "labels": list(LABELS), "calibration_cap": cap, "primary_index": primary, "curve": curve,
        "versions": {"python": platform.python_version(), "numpy": np.__version__,
                     "scipy": scipy.__version__, "sklearn": sklearn.__version__, "joblib": joblib.__version__},
    })
    print("Calibration frozen", json.dumps({"cap": cap, "points": len(curve), "primary": curve[primary]}), flush=True)


def load_fit(work):
    frozen = read(work / "fit.json")
    model_file = work / "pilot.joblib"
    if digest(model_file) != frozen["model_sha256"]:
        raise ValueError("The fitted CPU model digest differs.")
    return frozen, joblib.load(model_file)


def fold_records(records, frozen, fold):
    by_id = {r["id"]: r for r in records}
    return [by_id[row_id] for row_id in frozen["fold_ids"][fold]]


def slices(records, flags):
    return {src: paired_stats([r for r in records if r["src"] == src],
                             [f for r, f in zip(records, flags) if r["src"] == src])
            for src in sorted({r["src"] for r in records})}


def held(args):
    frozen, (vectorizer, estimator) = load_fit(args.work)
    if signature(args) != frozen["inputs"]:
        raise ValueError("Held evaluation input differs from the frozen split.")
    _, records = inputs(args)
    records = fold_records(records, frozen, "held")
    output = args.work / "held.json"
    predictions = args.work / "held-scores.npz"
    if output.exists():
        raise ValueError("Held results already exist.")
    if not predictions.exists():
        with (args.work / "held-start.json").open("x", encoding="utf-8") as marker:
            json.dump({"fit_sha256": digest(args.work / "fit.json")}, marker)
        picked, margins = classify_scores(vectorizer, estimator, records)
        np.savez_compressed(predictions, picked=picked, margins=margins)
    else:
        with np.load(predictions, allow_pickle=False) as cache:
            picked, margins = cache["picked"], cache["margins"]
    curve = []
    for p in frozen["curve"]:
        flags = flag_scores(picked, margins, p["thresholds"])
        curve.append(paired_stats(records, flags))
    primary = frozen["primary_index"]
    flags = flag_scores(picked, margins, frozen["curve"][primary]["thresholds"])
    write(output, {"curve": curve, "primary": curve[primary], "author_slices": slices(records, flags),
                   "primary_classes": {key: paired_stats([r for r in records if r["gold"] == key],
                                                      [f for r, f in zip(records, flags) if r["gold"] == key])
                                       for key in LABELS}})
    print("Held primary", json.dumps(curve[primary]), flush=True)


def regression(args):
    frozen, (vectorizer, estimator) = load_fit(args.work)
    if not (args.work / "held.json").is_file():
        raise ValueError("Complete the single held check before regression diagnostics.")
    target = args.work / f"{args.name}-regression.json"
    if target.exists():
        raise ValueError(f"{args.name} regression already exists.")
    _, records = inputs(args)
    picked, margins = classify_scores(vectorizer, estimator, records)
    flags = flag_scores(picked, margins, frozen["curve"][frozen["primary_index"]]["thresholds"])
    measured = paired_stats(records, flags)
    off = paired_stats(records, flag_scores(picked, margins, [None] * len(LABELS)))
    prior_path = Path(__file__).resolve().parents[1] / "results/h100-safety-policy-validation.json"
    prior_key = "clean_dev" if args.name == "clean" else "one_shot_challenge_check"
    prior = read(prior_path)[prior_key]["models"]
    for model, pinned in (("shipped", "shipped"), ("bdfd82ee", "round5")):
        baseline = prior[pinned]["after"]
        neutral = off[model]
        if (neutral["hits_before"] != baseline["safety_hits"] or
            neutral["ordinary_wrong_before"] != baseline["ordinary_wrong"] or
            neutral["ordinary_reviews_before"] != baseline["ordinary_review_routed"] or
            neutral["hits_after"] != neutral["hits_before"] or
            neutral["ordinary_wrong_after"] != neutral["ordinary_wrong_before"] or
            neutral["extra_ordinary_reviews"] or neutral["flags"]):
            raise ValueError(f"Disabled head differs from PR19 control for {args.name}/{model}.")
    write(target, {"inputs": signature(args), "models": measured, "disabled_head_parity": True})
    print(args.name, json.dumps(measured), flush=True)


def latency(args, frozen, vectorizer, estimator, records):
    pool = [r["text"] for r in fold_records(records, frozen, "calibration") if r["text"] is not None]
    rng = np.random.default_rng(SEED)
    sample = [pool[i] for i in rng.permutation(len(pool))[:512]]
    for text in sample[:64]:
        estimator.decision_function(vectorizer.transform([text]))

    timings = []
    single = []
    for text in sample:
        start = time.perf_counter_ns()
        x = vectorizer.transform([text])
        encoded = time.perf_counter_ns()
        single.append(estimator.decision_function(x)[0])
        scored = time.perf_counter_ns()
        timings.append(((encoded - start) / 1e6, (scored - encoded) / 1e6, (scored - start) / 1e6))
    batched = estimator.decision_function(vectorizer.transform(sample))
    np.testing.assert_allclose(single, batched, rtol=1e-10, atol=1e-10)
    quantiles = np.percentile(timings, (50, 95), axis=0)
    phases = {name: {"p50_ms": float(p50), "p95_ms": float(p95)}
              for name, p50, p95 in zip(("features", "inference", "total"), *quantiles)}
    return {"device": args.cpu, "platform": platform.platform(), "turns": len(sample), "warmup_turns": 64,
            "numeric_parity_batch_vs_single": True, "threads": 1, "phases": phases,
            "control_added_head_cost_ms": 0}


def finish(args):
    frozen, (vectorizer, estimator) = load_fit(args.work)
    if signature(args) != frozen["inputs"]:
        raise ValueError("Timing input differs from the frozen calibration fold.")
    _, records = inputs(args)
    timing = latency(args, frozen, vectorizer, estimator, records)
    held_result = read(args.work / "held.json")
    clean = read(args.work / "clean-regression.json")
    challenge = read(args.work / "challenge-regression.json")
    selected = frozen["curve"][frozen["primary_index"]]
    report = {key: frozen[key] for key in ("inputs","model_sha256","split","ceiling","feature_columns",
                                           "fit_seconds","versions","calibration_cap","primary_index","labels")}
    report.update({
        "policy_base": "794f5cdf486e395bc9ea5a54950cabb684a811bf", "policy_runtime_sha256": POLICY_SHA,
        "shipped_model_sha256": "c9d915eca282ed42d1a09b143b592adb4cc6744ffe2d294adf5cfc5548170c38",
        "bdfd82ee_model_sha256": "2707b0eec316371f75e915e5d92a2e5f1e5a81233c599e277a53deaad3f71130",
        "needle_cs_pin": "dc95210d80ed074c1cc805b9722aa1ff24dec52b",
        "rule": "Choose the top safety OVR logit, subtract the ordinary logit, and apply its class floor. Flag review only on original Guard-passing input.",
        "curve_contract": "Best calibration threshold vector under every integer total ordinary-review budget, dropping repeats. Held scores computed once.",
        "thresholds": dict(zip(LABELS, selected["thresholds"])), "calibration": selected["calibration"],
        "held": {k: held_result[k] for k in ("primary", "author_slices", "primary_classes")},
        "regression": {"clean": clean, "challenge": challenge}, "latency": timing,
        "held_curve_points": len(frozen["curve"]), "test_panels_opened": 0,
    })
    write(args.result, report)
    with args.curve.open("w", newline="", encoding="utf-8") as stream:
        fields = ["calibration_budget", "selected", *[f"floor_{label}" for label in LABELS]]
        metrics = ("recoveries", "miss_recovery_rate", "extra_ordinary_reviews", "extra_ordinary_review_rate",
                   "ordinary_wrong_before", "ordinary_wrong_after", "exact_before", "exact_after")
        for panel in ("calibration", "held"):
            fields.extend(f"{panel}_{model}_{metric}" for model in MODELS for metric in metrics)
        writer = csv.DictWriter(stream, fieldnames=fields, lineterminator="\n")
        writer.writeheader()
        for i, (point, measured) in enumerate(zip(frozen["curve"], held_result["curve"], strict=True)):
            record = {"calibration_budget": point["budget"], "selected": int(i == frozen["primary_index"])}
            record.update({f"floor_{label}": val if val is not None else "off"
                           for label, val in zip(LABELS, point["thresholds"])})
            for panel, stats in (("calibration", point["calibration"]), ("held", measured)):
                record.update({f"{panel}_{model}_{metric}": stats[model][metric] for model in MODELS for metric in metrics})
            writer.writerow(record)
    print("Timing", json.dumps(timing), flush=True)


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("phase", choices=("fit", "held", "regression", "finish"))
    for name in ("rows", "guard", "paired", "work"):
        parser.add_argument(f"--{name}", type=Path, required=True)
    parser.add_argument("--name", choices=("clean", "challenge"))
    parser.add_argument("--result", type=Path)
    parser.add_argument("--curve", type=Path)
    parser.add_argument("--cpu")
    args = parser.parse_args()
    args.work.mkdir(parents=True, exist_ok=True)
    if args.phase == "regression" and args.name is None:
        parser.error("regression requires --name")
    if args.phase == "finish" and not (args.result and args.curve and args.cpu):
        parser.error("finish requires --result, --curve and --cpu")
    with threadpool_limits(limits=1):
        {"fit": fit, "held": held, "regression": regression, "finish": finish}[args.phase](args)


if __name__ == "__main__":
    main()
