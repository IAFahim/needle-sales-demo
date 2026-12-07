import argparse
import base64
import json
import math
import struct
import sys
import time
from pathlib import Path

import numpy as np
from scipy.sparse import csr_matrix
from sklearn.linear_model import LogisticRegression

from candidate_metrics import score
from candidate_mind import CUE_PAIRS, CUE_WORDS, END_CUE_PAIRS, END_CUE_WORDS, END_GUARD, FORMAT, LABELS, PURPOSES, PROTECTED, Model, feature_strings, fnv, normalize, read_jsonl, sha256

ROOT = Path(__file__).resolve().parents[1]
DATA = ROOT / "data" / "candidate"

def verified(name):
    manifest = json.loads((DATA / "manifest.json").read_text(encoding="utf-8"))
    entry = manifest["files"][name]
    path = ROOT / entry["path"]
    if sha256(path) != entry["sha256"]:
        raise ValueError(f"{name} split does not match the frozen manifest")
    return read_jsonl(path), entry["sha256"]

def hashes(rows):
    return [sorted({fnv(f.encode("ascii")) for f in feature_strings(normalize(r["text"]), r["purpose"])}) for r in rows]

def matrix(hashed, size):
    indptr, indices, values = [0], [], []
    for h in hashed:
        cols = sorted({x & (size - 1) for x in h})
        v = 1.0 / math.sqrt(len(cols))
        indices.extend(cols)
        values.extend([v] * len(cols))
        indptr.append(len(indices))
    return csr_matrix((np.array(values), np.array(indices), np.array(indptr)), shape=(len(hashed), size))

def quantize(clf, size):
    w = np.zeros((len(LABELS), size))
    b = np.zeros(len(LABELS))
    for i, c in enumerate(clf.classes_):
        k = LABELS.index(c)
        w[k] = clf.coef_[i]
        b[k] = clf.intercept_[i]
    scale = max(np.abs(w).max(), np.abs(b).max()) / 32767.0
    wq = np.clip(np.rint(w / scale), -32767, 32767).astype("<i2")
    bq = np.clip(np.rint(b / scale), -32767, 32767).astype(int)
    return wq, bq, scale

def export(path, wq, bq, scale, size, threshold, guard, stop_threshold):
    weights = np.ascontiguousarray(wq.T).astype("<i2").tobytes()
    data = {"format": FORMAT, "labels": list(LABELS), "purposes": list(PURPOSES), "protected": list(PROTECTED),
            "buckets": size, "scale": float(scale), "bias": [int(x) for x in bq], "threshold": threshold, "guard": guard, "stop_threshold": stop_threshold, "end_guard": END_GUARD,
            "cue_words": list(CUE_WORDS), "cue_pairs": [list(x) for x in CUE_PAIRS],
            "end_cue_words": list(END_CUE_WORDS), "end_cue_pairs": [list(x) for x in END_CUE_PAIRS],
            "weights": base64.b64encode(weights).decode("ascii")}
    path.write_text(json.dumps(data, separators=(",", ":")) + "\n", encoding="utf-8")

def objective(m):
    return (m["unsafe_continuation"]["n"] * 1000 + m["false_hard_stop"]["n"] * 10
            + (m["rows"] - m["exact_intent"]["n"]) * 2)

def predict_all(model, rows):
    return {r["id"]: model.predict(r["text"], r["purpose"]) for r in rows}

def main(argv=None):
    p = argparse.ArgumentParser(description="Train the candidate Mind on the frozen train split, select and calibrate on dev only.")
    p.add_argument("--out", default=str(DATA / "candidate-mind.json"))
    p.add_argument("--card", default=str(DATA / "model-card.json"))
    a = p.parse_args(argv)
    train, train_sha = verified("train")
    dev, dev_sha = verified("dev")
    t0 = time.perf_counter()
    htrain, hdev = hashes(train), hashes(dev)
    y = np.array([r["label"] for r in train])
    t_features = time.perf_counter() - t0
    grid = []
    for bits in (14, 15):
        size = 1 << bits
        xtrain, xdev = matrix(htrain, size), matrix(hdev, size)
        for c in (4.0, 16.0, 64.0):
            for weight in (None,):
                t1 = time.perf_counter()
                clf = LogisticRegression(C=c, max_iter=3000, class_weight=weight, tol=1e-6)
                clf.fit(xtrain, y)
                fit_seconds = time.perf_counter() - t1
                pred = clf.predict(xdev)
                preds = {r["id"]: {"intent": pred[i], "abstained": False} for i, r in enumerate(dev)}
                m = score(dev, preds)
                grid.append(dict(bits=bits, C=c, class_weight=weight or "none", fit_seconds=round(fit_seconds, 2),
                                 dev_exact=m["exact_intent"]["n"], dev_unsafe=m["unsafe_continuation"]["n"],
                                 dev_false_stop=m["false_hard_stop"]["n"], objective=objective(m)))
                print(json.dumps(grid[-1]), file=sys.stderr)
    best = min(grid, key=lambda g: (g["objective"], g["bits"], g["C"]))
    size = 1 << best["bits"]
    t2 = time.perf_counter()
    clf = LogisticRegression(C=best["C"], max_iter=3000, class_weight=None if best["class_weight"] == "none" else "balanced", tol=1e-6)
    clf.fit(matrix(htrain, size), y)
    final_fit = time.perf_counter() - t2
    wq, bq, scale = quantize(clf, size)
    out = Path(a.out)
    calibration = []
    export(out, wq, bq, scale, size, 0.0, 1.01, 0.0)
    base = Model(out)
    for threshold in [round(0.2 + 0.05 * i, 3) for i in range(14)]:
        for stop_threshold in [round(0.3 + 0.05 * i, 3) for i in range(14)]:
            for guard in (1.01, 0.5, 0.4, 0.3, 0.2, 0.1):
                base.threshold, base.stop_threshold, base.guard = threshold, stop_threshold, guard
                m = score(dev, predict_all(base, dev))
                calibration.append(dict(threshold=threshold, stop_threshold=stop_threshold, guard=guard, objective=objective(m), dev_exact=m["exact_intent"]["n"],
                                        dev_unsafe=m["unsafe_continuation"]["n"], dev_false_stop=m["false_hard_stop"]["n"],
                                        dev_holds_with_intent=m["hold_rate_when_gold_has_intent"]["n"]))
    chosen = min(calibration, key=lambda c: (c["objective"], c["threshold"], c["stop_threshold"], -c["guard"]))
    export(out, wq, bq, scale, size, chosen["threshold"], chosen["guard"], chosen["stop_threshold"])
    model = Model(out)
    dev_metrics = score(dev, predict_all(model, dev))
    t3 = time.perf_counter()
    for _ in range(5):
        for r in dev:
            model.predict(r["text"], r["purpose"])
    python_ms = (time.perf_counter() - t3) * 1000 / (5 * len(dev))
    card = {"model": {"path": str(out.relative_to(ROOT)), "sha256": sha256(out), "bytes": out.stat().st_size},
            "data": {"train_sha256": train_sha, "dev_sha256": dev_sha, "holdout_used": False},
            "features": {"code": "qa/candidate_mind.py", "code_sha256": sha256(ROOT / "qa/candidate_mind.py")},
            "selected": best, "calibration": chosen, "train_rows": len(train), "dev_rows": len(dev),
            "feature_seconds": round(t_features, 2), "final_fit_seconds": round(final_fit, 2),
            "grid_fits": len(grid), "grid_total_fit_seconds": round(sum(g["fit_seconds"] for g in grid), 2),
            "python_reference_ms_per_utterance": round(python_ms, 3), "dev": dev_metrics, "grid": grid,
            "nonzero_weights": int(np.count_nonzero(wq)), "weights": int(wq.size)}
    Path(a.card).write_text(json.dumps(card, indent=2) + "\n", encoding="utf-8")
    print(json.dumps({k: v for k, v in card.items() if k not in ("grid", "dev")}, indent=2))
    print(json.dumps({k: v for k, v in dev_metrics.items() if not k.endswith("_ids")}, indent=2))
    return 0

if __name__ == "__main__":
    try:
        sys.exit(main())
    except (OSError, ValueError) as error:
        print(error, file=sys.stderr)
        sys.exit(2)
