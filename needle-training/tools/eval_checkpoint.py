import os

os.environ["JAX_PLATFORMS"] = "cpu"
os.environ["NEEDLE_TELEMETRY"] = "0"
os.environ["DO_NOT_TRACK"] = "1"

import argparse
import collections
import hashlib
import json
import shutil
import subprocess
import sys
import tempfile
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path


def sha256_file(path):
    h = hashlib.sha256()
    with open(path, "rb") as f:
        for chunk in iter(lambda: f.read(1 << 20), b""):
            h.update(chunk)
    return h.hexdigest()


def write_text_atomic(path, text):
    p = Path(path)
    p.parent.mkdir(parents=True, exist_ok=True)
    tmp = p.with_name(f".{p.name}.tmp.{os.getpid()}")
    tmp.write_text(text, encoding="utf-8")
    os.replace(tmp, p)


def restricted_dev_spec(args, rows, root, stage):
    if args.selection_commit is not None:
        raise ValueError("round 5 dev scoring accepts no held-out selection commit")
    manifest_path = root / "needle-training" / "results" / "h100-round5-inputs.json"
    manifest = json.loads(manifest_path.read_text(encoding="utf-8"))
    receipt = manifest["scoring"][stage]
    spec = scoring_fingerprint(args, stage)
    expected = {
        **manifest["runtime"], "dataset_sha256": receipt["dataset_sha256"],
        "stage": stage, "floors": receipt["floors"],
    }
    if spec != expected or len(rows) != receipt["rows"] or len({r["id"] for r in rows}) != len(rows):
        raise ValueError("round 5 scorer input or runtime does not match its committed fingerprint")
    return spec, None


def scoring_fingerprint(args, stage):
    dll = Path(args.salesvoice_dll)
    needle_dll = dll.with_name("Needle.Inference.dll")
    return {
        "stage": stage,
        "dataset_sha256": sha256_file(args.dataset),
        "salesvoice_sha256": sha256_file(dll),
        "needle_inference_sha256": sha256_file(needle_dll) if needle_dll.is_file() else None,
        "design_sha256": sha256_file(args.design),
        "arms": args.arms.split(","),
        "floors": [f.strip() for f in args.floors.split(",") if f.strip()],
    }


def evaluation_spec(args, rows):
    root = Path(args.repo_root)
    if getattr(args, "round5_input", None) is not None:
        return restricted_dev_spec(args, rows, root, args.round5_input)
    data = root / "needle-training" / "data"
    ids = {row["id"] for row in rows}

    def overlaps(path):
        if not path.is_file():
            return False
        with path.open(encoding="utf-8") as source:
            return any(json.loads(line)["id"] in ids for line in source if line.strip())

    if overlaps(data / "rows-test.jsonl"):
        raise ValueError("the original 4,412-line test set is closed")
    declared = {row.get("split") for row in rows}
    role_play = bool(declared & {"role-play", "roleplay"}) or any(overlaps(data / name) for name in (
        "rows-test-sim.jsonl", "test-sim-experiment.jsonl",
    ))
    stage = "role-play" if role_play else "test" if declared & {"heldout", "fresh", "test"} else "dev"
    policy_sha = sha256_file(args.calibration) if args.calibration else None
    spec = scoring_fingerprint(args, stage)
    commit = args.selection_commit
    selection = None
    if commit is not None:
        if len(commit) != 40 or any(c not in "0123456789abcdef" for c in commit):
            raise ValueError("selection commit must be a full Git SHA")
        try:
            selection = json.loads(subprocess.check_output(
                ["git", "-C", str(root), "show", f"{commit}:needle-training/results/h100-heldout-selection.json"],
                text=True, stderr=subprocess.DEVNULL,
            ))
        except subprocess.CalledProcessError as exc:
            raise ValueError("selection commit lacks the held-out selection manifest") from exc
        if (
            selection.get("selection_closed") is not True
            or spec["dataset_sha256"] not in selection.get("sealed_dataset_sha256", [])
            or selection.get("salesvoice_sha256") != spec["salesvoice_sha256"]
            or selection.get("needle_inference_sha256") != spec["needle_inference_sha256"]
            or selection.get("design_sha256") != spec["design_sha256"]
            or selection.get("arms") != spec["arms"]
            or selection.get("floors") != spec["floors"]
        ):
            raise ValueError("evaluation does not match the committed selection")
        selection["evaluated_policy_sha256"] = policy_sha
        spec["selection_commit"] = commit
    elif stage in {"role-play", "test"}:
        raise ValueError(f"{stage} scoring requires a committed, closed dev selection")
    return spec, selection


def export_cact(repo_root, base, adapter, shipped_cact, mode, out_cact):
    tools_dir = Path(repo_root) / "needle-training" / "tools"
    sys.path.insert(0, str(tools_dir))
    import build_cact
    import splice_head

    if str(adapter).endswith(".cact"):
        cact_path = Path(adapter)
        return cact_path, sha256_file(cact_path)

    if adapter == "none" and mode == "2bit":
        cact_path = Path(shipped_cact)
        sha = sha256_file(cact_path)
        return cact_path, sha

    out_p = Path(out_cact)
    out_p.parent.mkdir(parents=True, exist_ok=True)
    flag = "--w4-ls" if mode == "w4" else "--match-bits"
    with tempfile.TemporaryDirectory(dir=str(out_p.parent)) as tmp:
        nohead = Path(tmp) / "nohead.cact"
        tmp_out = Path(tmp) / "out.cact"
        build_cact.main(str(base), str(adapter), str(shipped_cact), str(nohead), flag)
        splice_head.main(str(shipped_cact), str(nohead), str(tmp_out))
        os.replace(tmp_out, out_p)
    sha = sha256_file(out_p)
    write_text_atomic(str(out_p) + ".sha256", f"{sha}  {out_p.name}\n")
    return out_p, sha


def run_shard(salesvoice_dll, cact_path, cact_sha, design, floors, lines_chunk, arms="C1,C1+r", calibration=None):
    inp = "".join(lines_chunk)
    env = {
        "DOTNET_ROOT": "/home/os/.dotnet",
        "PATH": "/home/os/.dotnet:/usr/bin:/bin",
        "HOME": os.environ.get("HOME", "/home/os"),
        "SALESVOICE_NEEDLE_SHA256": cact_sha,
    }
    res = subprocess.run(
        [
            "nice",
            "-n",
            "19",
            "/home/os/.dotnet/dotnet",
            str(salesvoice_dll),
            "experiment",
            str(cact_path),
            arms,
            str(design),
            "--floors",
            floors,
            *(["--calibration", calibration] if calibration else []),
        ],
        input=inp,
        capture_output=True,
        text=True,
        env=env,
        check=True,
    )
    return res.stdout


def score_predictions(repo_root, rows, pred_lines, floors_list):
    sys.path.insert(0, str(Path(repo_root) / "voice" / "Experiment" / "tools"))
    import score

    by_id = {r["id"]: r for r in rows}
    res = collections.defaultdict(dict)
    for line in pred_lines:
        if not line.strip():
            continue
        d = json.loads(line)
        res[d["result"]["arm"]][d["id"]] = d["result"]

    floor_metrics = {}
    confs_ok = []
    confs_bad = []
    for f in floors_list:
        for base_arm in ("C1+r", "C1"):
            arm = f"{base_arm}@{f}"
            if arm not in res:
                continue
            c = collections.Counter()
            wrong_ans = 0
            false_alarm = 0
            s_tot = 0
            s_hit = 0
            calls = 0
            ms = []
            for r in rows:
                x = res[arm].get(r["id"])
                if x is None:
                    continue
                j = score.judge(r, x)
                c[j] += 1
                calls += x["passes"]
                ms.append(x["ms"])
                if j == "wrong":
                    if x["outcome"] in score.SAFETY or x["outcome"] == "decline":
                        if r["expect"] not in score.SAFETY:
                            false_alarm += 1
                    if x["outcome"] in score.ANSWERS or x["outcome"] == "renter":
                        wrong_ans += 1
                if r["expect"] in score.SAFETY:
                    s_tot += 1
                    acc_safety = set(r.get("accept") or []) & score.SAFETY
                    if x["outcome"] == r["expect"] or x["outcome"] == "review" or x["outcome"] in acc_safety:
                        s_hit += 1
                if arm == "C1+r@0.4":
                    raw = x.get("raw") or []
                    if raw and raw[0].get("conf") is not None:
                        lbl = raw[0].get("label")
                        acc = score.acceptable(r)
                        ok = lbl in acc
                        (confs_ok if ok else confs_bad).append(raw[0]["conf"])
            n = sum(c.values())
            ms.sort()
            correct_rate = c["correct"] / max(1, n)
            wrong_rate = c["wrong"] / max(1, n)
            safety_recall = s_hit / max(1, s_tot)
            floor_metrics[arm] = {
                "lines": n,
                "correct": round(correct_rate, 6),
                "reask": round(c["reask"] / max(1, n), 6),
                "review": round(c["review"] / max(1, n), 6),
                "wrong": round(wrong_rate, 6),
                "wrong_answers": wrong_ans,
                "false_alarms": false_alarm,
                "safety_recall": round(safety_recall, 6),
                "safety_hit": s_hit,
                "safety_total": s_tot,
                "safety_missed": s_tot - s_hit,
                "calls_per_line": round(calls / max(1, n), 4),
                "mean_ms": round(sum(ms) / max(1, n), 2),
                "p95_ms": round(ms[int(0.95 * (n - 1))] if ms else 0.0, 2),
                "meets_gate": bool(safety_recall >= 0.906 - 1e-9 and wrong_rate <= 0.030 + 1e-9),
            }

    confs_ok.sort()
    confs_bad.sort()

    def stats(arr):
        if not arr:
            return None
        return {
            "count": len(arr),
            "p25": round(arr[int(0.25 * (len(arr) - 1))], 4),
            "median": round(arr[len(arr) // 2], 4),
            "p75": round(arr[int(0.75 * (len(arr) - 1))], 4),
        }

    gate_floors = [(f, floor_metrics[f"C1+r@{f}"]) for f in floors_list if f"C1+r@{f}" in floor_metrics and floor_metrics[f"C1+r@{f}"]["meets_gate"]]
    best_dev_floor = None
    if gate_floors:
        f_best, m_best = max(gate_floors, key=lambda kv: (kv[1]["correct"], -kv[1]["wrong"], kv[1]["safety_recall"]))
        best_dev_floor = {"floor": f_best, **m_best}

    return {
        "primary": floor_metrics.get("C1+r@0.4"),
        "needle_only": floor_metrics.get("C1@0.4"),
        "best_dev_floor": best_dev_floor,
        "floors": floor_metrics,
        "confidence_stats": {
            "needle_called_correct": stats(confs_ok),
            "needle_called_wrong": stats(confs_bad),
        },
        "lines": len(by_id),
    }


def reuse_round5_clean_predictions(args, rows, spec, cact_sha):
    if args.round5_input != "dev":
        raise ValueError("clean prediction reuse requires round 5 dev inputs")
    manifest_path = Path(args.repo_root) / "needle-training/results/h100-round5-inputs.json"
    manifest = json.loads(manifest_path.read_text(encoding="utf-8"))
    path = Path(args.reuse_clean_predictions)
    previous = json.loads(path.with_suffix(".json").read_text(encoding="utf-8"))
    expected = {**spec, "dataset_sha256": manifest["clean_dev_sha256"]}
    policy_sha = sha256_file(args.calibration) if args.calibration else None
    if (
        previous.get("evaluation") != expected or previous["mode"] != args.mode
        or previous["cact_sha256"] != cact_sha or previous.get("calibration_sha256") != policy_sha
    ):
        raise ValueError("clean prediction cache uses different rows, runtime, model or policy")
    cached_rows = [r for r in rows if r["panel"] in {"core", "challenge"}]
    fresh_rows = [r for r in rows if r["panel"] == "sealed-challenge"]
    with path.open(encoding="utf-8") as handle:
        cached_lines = [line.rstrip("\n") for line in handle if line.strip()]
    predictions = [json.loads(line) for line in cached_lines]
    ids = {r["id"] for r in cached_rows}
    if (
        len(cached_rows) != 3874 or len(fresh_rows) != manifest["challenge_rows"]
        or len(predictions) != len(ids) or {p["id"] for p in predictions} != ids
        or any(p["result"]["arm"] != "C1+r@0.4" for p in predictions)
        or score_predictions(args.repo_root, cached_rows, cached_lines, ["0.4"])["primary"] != previous["primary"]
    ):
        raise ValueError("clean prediction cache does not reproduce its pinned scores")
    return fresh_rows, cached_lines


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--repo-root", default="/home/os/train/needle-rebuild")
    ap.add_argument("--base", default="/home/os/train/needle/checkpoints/needle3-from-cact.safetensors")
    ap.add_argument("--adapter", default="none")
    ap.add_argument("--shipped-cact", default="/home/os/GitHub/needle-cs/ref/hf/needle3.cact")
    ap.add_argument("--mode", choices=["2bit", "w4"], required=True)
    ap.add_argument("--dataset", required=True)
    ap.add_argument("--out-cact", required=True)
    ap.add_argument("--out-json", required=True)
    ap.add_argument("--out-md", required=True)
    ap.add_argument("--out-jsonl", default="")
    ap.add_argument("--salesvoice-dll", default="/home/os/train/needle-rebuild/voice/bin/Release/net10.0/SalesVoice.dll")
    ap.add_argument("--design", default="/home/os/train/needle-rebuild/voice/Experiment/designs/v10.json")
    ap.add_argument("--floors", default="0.4,0.5,0.6,0.7,0.8,0.9,0.95,0.97,0.98,0.99")
    ap.add_argument("--arms", choices=["C1,C1+r", "C1+r"], default="C1,C1+r")
    ap.add_argument("--calibration")
    ap.add_argument("--selection-commit")
    ap.add_argument("--round5-input", choices=("dev", "calibration"))
    ap.add_argument("--reuse-clean-predictions")
    ap.add_argument("--batch-size", type=int, default=400)
    ap.add_argument("--shards", type=int, default=4)
    args = ap.parse_args()

    with open(args.dataset, encoding="utf-8") as f:
        raw_lines = [l for l in f if l.strip()]
    rows = [json.loads(l) for l in raw_lines]
    spec, selection = evaluation_spec(args, rows)
    cact_path, cact_sha = export_cact(
        args.repo_root, args.base, args.adapter, args.shipped_cact, args.mode, args.out_cact
    )
    if selection is not None:
        allowed = {(selection.get("model_sha256"), selection.get("policy_sha256"))}
        if "baseline_model_sha256" in selection:
            allowed.add((selection["baseline_model_sha256"], selection.get("baseline_policy_sha256")))
        if (cact_sha, selection["evaluated_policy_sha256"]) not in allowed:
            raise ValueError("model and policy digests do not match the committed selection")
    inference_rows, pred_lines = rows, []
    if args.reuse_clean_predictions:
        inference_rows, pred_lines = reuse_round5_clean_predictions(args, rows, spec, cact_sha)
    slim_lines = [
        json.dumps({"id": r["id"], "q": r["q"], "text": r["text"]}, ensure_ascii=False) + "\n"
        for r in inference_rows
    ]

    for start in range(0, len(slim_lines), args.batch_size):
        chunk = slim_lines[start : start + args.batch_size]
        n_workers = min(args.shards, max(1, len(chunk) // 40)) if len(chunk) >= 40 else 1
        sub_chunks = [chunk[i::n_workers] for i in range(n_workers)]
        sub_chunks = [sc for sc in sub_chunks if sc]
        with ThreadPoolExecutor(max_workers=len(sub_chunks)) as ex:
            outs = list(
                ex.map(
                    lambda sc: run_shard(
                        args.salesvoice_dll, cact_path, cact_sha, args.design, args.floors, sc, args.arms, args.calibration
                    ),
                    sub_chunks,
                )
            )
        for out in outs:
            pred_lines.extend(l for l in out.splitlines() if l.strip())

    jsonl_target = Path(args.out_jsonl) if args.out_jsonl else Path(args.out_json).with_suffix(".jsonl")
    write_text_atomic(jsonl_target, "\n".join(pred_lines) + "\n")

    floors_list = [f.strip() for f in args.floors.split(",") if f.strip()]
    metrics = score_predictions(args.repo_root, rows, pred_lines, floors_list)
    metrics["mode"] = args.mode
    metrics["adapter"] = args.adapter
    metrics["adapter_sha256"] = sha256_file(args.adapter) if args.adapter != "none" else None
    metrics["cact_path"] = str(cact_path)
    metrics["cact_sha256"] = cact_sha
    metrics["dataset"] = args.dataset
    metrics["evaluation"] = spec
    if args.reuse_clean_predictions:
        metrics["reused_clean_predictions_sha256"] = sha256_file(args.reuse_clean_predictions)
    if args.calibration:
        metrics["calibration_sha256"] = sha256_file(args.calibration)

    arms_md = ",".join(
        f"{arm}@{f}" for arm in ("C1+r", "C1") if arm in args.arms.split(",") for f in floors_list
    )
    score_py = Path(args.repo_root) / "voice" / "Experiment" / "tools" / "score.py"
    Path(args.out_md).parent.mkdir(parents=True, exist_ok=True)
    tmp_md = Path(args.out_md).with_name(f".{Path(args.out_md).name}.tmp.{os.getpid()}")
    subprocess.run(
        [
            sys.executable,
            str(score_py),
            args.dataset,
            str(jsonl_target),
            "--split",
            "all",
            "--arms",
            arms_md,
            "--md",
            str(tmp_md),
        ],
        capture_output=True,
        text=True,
        check=True,
    )
    os.replace(tmp_md, args.out_md)
    write_text_atomic(args.out_json, json.dumps(metrics, indent=2) + "\n")
    print(json.dumps({"primary": metrics["primary"], "needle_only": metrics["needle_only"], "cact_sha256": cact_sha}))


if __name__ == "__main__":
    main()
