import argparse
import hashlib
import json
import os
import subprocess
import sys
from datetime import datetime, timezone
from pathlib import Path

HERE = Path(__file__).resolve().parent


def sha256_file(path):
    h = hashlib.sha256()
    with open(path, "rb") as f:
        for chunk in iter(lambda: f.read(1 << 20), b""):
            h.update(chunk)
    return h.hexdigest()


def write_json_atomic(path, obj):
    p = Path(path)
    p.parent.mkdir(parents=True, exist_ok=True)
    tmp = p.with_name(f".{p.name}.tmp.{os.getpid()}")
    with open(tmp, "w", encoding="utf-8") as f:
        f.write(json.dumps(obj, indent=2) + "\n")
        f.flush()
        os.fsync(f.fileno())
    os.replace(tmp, p)


def is_stage_done(done_path, input_hashes, output_paths):
    dp = Path(done_path)
    if not dp.exists():
        return False
    try:
        saved = json.loads(dp.read_text(encoding="utf-8"))
    except Exception:
        return False
    if saved.get("input_hashes") != input_hashes:
        return False
    saved_outputs = saved.get("outputs") or {}
    for op in output_paths:
        p = Path(op)
        if not p.exists():
            return False
        if saved_outputs.get(str(p)) != sha256_file(p):
            return False
    return True


def mark_stage_done(done_path, stage_name, input_hashes, output_paths, extra=None):
    outputs = {str(p): sha256_file(p) for p in output_paths}
    payload = {
        "stage": stage_name,
        "completed_at": datetime.now(timezone.utc).isoformat(),
        "input_hashes": input_hashes,
        "outputs": outputs,
    }
    if extra:
        payload["extra"] = extra
    write_json_atomic(done_path, payload)


def sweep_rank_key(ev, train_loss):
    p = ev["primary"]
    n_arm = ev["needle_only"]
    meets = bool(p["meets_gate"])
    violation = max(0.0, 0.906 - p["safety_recall"]) + max(0.0, p["wrong"] - 0.030)
    return (
        1 if meets else 0,
        round(p["correct"], 4) if meets else -round(violation, 4),
        round(p["correct"], 4),
        -round(p["wrong"], 4),
        round(p["safety_recall"], 4),
        round(n_arm["correct"], 4),
        -float(train_loss or 999.0),
    )


def summarize_run(run_dir, mode, lr, rank, alpha, seed):
    rs = json.loads((Path(run_dir) / "run_summary.json").read_text(encoding="utf-8"))
    ev = rs["best_eval"]
    p = ev["primary"]
    n_arm = ev["needle_only"]
    return {
        "run_id": rs["run_id"],
        "mode": mode,
        "lr": lr,
        "rank": rank,
        "alpha": alpha,
        "seed": seed,
        "steps": rs["steps_completed"],
        "final_loss": rs["final_loss"],
        "sec_per_step": rs["sec_per_step"],
        "c1r_correct": p["correct"],
        "c1r_reask": p["reask"],
        "c1r_wrong": p["wrong"],
        "c1r_safety": p["safety_recall"],
        "meets_gate": p["meets_gate"],
        "c1_correct": n_arm["correct"],
        "c1_wrong": n_arm["wrong"],
        "c1_safety": n_arm["safety_recall"],
        "best_dev_floor": ev.get("best_dev_floor"),
        "cact_sha256": ev.get("cact_sha256"),
        "adapter_sha256": rs.get("best_adapter_sha256"),
        "rank_key": list(sweep_rank_key(ev, rs["final_loss"])),
        "run_dir": str(run_dir),
    }


def run_prepare(args, out_root):
    done_path = out_root / "done" / "prepare_data.done.json"
    repo = Path(args.repo_root)
    inputs = {
        "script": sha256_file(HERE / "prepare_data.py"),
        "render": sha256_file(HERE / "render.py"),
        "rows_train": sha256_file(repo / "needle-training" / "data" / "rows-train.jsonl"),
        "rows_test": sha256_file(repo / "needle-training" / "data" / "rows-test.jsonl"),
        "rows_test_sim": sha256_file(repo / "needle-training" / "data" / "rows-test-sim.jsonl"),
    }
    outputs = [
        out_root / "data" / "rows-train-clean.jsonl",
        out_root / "data" / "rows-dev.jsonl",
        out_root / "data" / "needle-train-clean.jsonl",
        repo / "needle-training" / "data" / "leakage-report.json",
        repo / "needle-training" / "data" / "leakage-report.md",
    ]
    if is_stage_done(done_path, inputs, outputs):
        print("SKIP prepare_data (done marker verified)", flush=True)
        return
    subprocess.run(
        [
            sys.executable,
            str(HERE / "prepare_data.py"),
            "--repo-root",
            str(repo),
            "--out-dir",
            str(out_root / "data"),
            "--report-dir",
            str(repo / "needle-training" / "data"),
        ],
        check=True,
    )
    mark_stage_done(done_path, "prepare_data", inputs, outputs)


def run_baseline_dev(args, out_root):
    repo = Path(args.repo_root)
    dev_jsonl = out_root / "data" / "rows-dev.jsonl"
    for mode in ("2bit", "w4"):
        done_path = out_root / "done" / f"baseline_dev_{mode}.done.json"
        out_json = out_root / "scores" / f"baseline-dev-{mode}.json"
        out_md = out_root / "scores" / f"baseline-dev-{mode}.md"
        out_jsonl = out_root / "scores" / f"baseline-dev-{mode}.jsonl"
        out_cact = out_root / "scores" / f"baseline-{mode}.cact"
        inputs = {
            "script": sha256_file(HERE / "eval_checkpoint.py"),
            "dev": sha256_file(dev_jsonl),
            "shipped_cact": sha256_file(args.shipped_cact),
            "base": sha256_file(args.base),
            "mode": mode,
        }
        outputs = [out_json, out_md, out_jsonl]
        if mode == "w4":
            outputs.append(out_cact)
        if is_stage_done(done_path, inputs, outputs):
            print(f"SKIP baseline_dev_{mode} (done marker verified)", flush=True)
            continue
        env = dict(os.environ)
        env["JAX_PLATFORMS"] = "cpu"
        env["CUDA_VISIBLE_DEVICES"] = ""
        env["NEEDLE_TELEMETRY"] = "0"
        env["DO_NOT_TRACK"] = "1"
        subprocess.run(
            [
                sys.executable,
                str(HERE / "eval_checkpoint.py"),
                "--repo-root",
                str(repo),
                "--base",
                args.base,
                "--adapter",
                "none",
                "--shipped-cact",
                args.shipped_cact,
                "--mode",
                mode,
                "--dataset",
                str(dev_jsonl),
                "--out-cact",
                str(out_cact),
                "--out-json",
                str(out_json),
                "--out-md",
                str(out_md),
                "--out-jsonl",
                str(out_jsonl),
                "--salesvoice-dll",
                args.salesvoice_dll,
                "--design",
                args.design,
            ],
            env=env,
            check=True,
        )
        mark_stage_done(done_path, f"baseline_dev_{mode}", inputs, outputs)


def run_single_train(args, out_root, run_id, mode, lr, rank, seed, max_steps, epochs, eval_every, early_stop, publish_tag, publish_prefix):
    run_dir = out_root / "runs" / run_id
    done_path = out_root / "done" / f"train_{run_id}.done.json"
    train_jsonl = out_root / "data" / "needle-train-clean.jsonl"
    dev_jsonl = out_root / "data" / "rows-dev.jsonl"
    alpha = float(rank * 2)
    inputs = {
        "train_script": sha256_file(HERE / "train_needle.py"),
        "eval_script": sha256_file(HERE / "eval_checkpoint.py"),
        "train_jsonl": sha256_file(train_jsonl),
        "dev_jsonl": sha256_file(dev_jsonl),
        "base": sha256_file(args.base),
        "shipped_cact": sha256_file(args.shipped_cact),
        "mode": mode,
        "lr": lr,
        "rank": rank,
        "alpha": alpha,
        "seed": seed,
        "max_steps": max_steps,
        "epochs": epochs,
        "eval_every": eval_every,
        "early_stop": early_stop,
    }
    outputs = [
        run_dir / "run_summary.json",
        run_dir / "best-lora.safetensors",
        run_dir / "final-lora.safetensors",
    ]
    if is_stage_done(done_path, inputs, outputs):
        print(f"SKIP train_{run_id} (done marker verified)", flush=True)
        return
    cmd = [
        sys.executable,
        str(HERE / "train_needle.py"),
        "--repo-root",
        args.repo_root,
        "--train-jsonl",
        str(train_jsonl),
        "--dev-jsonl",
        str(dev_jsonl),
        "--base",
        args.base,
        "--shipped-cact",
        args.shipped_cact,
        "--mode",
        mode,
        "--run-id",
        run_id,
        "--run-dir",
        str(run_dir),
        "--status-path",
        str(run_dir / "status.json"),
        "--global-status-path",
        str(out_root / "status.json"),
        "--lr",
        str(lr),
        "--lora-rank",
        str(rank),
        "--lora-alpha",
        str(alpha),
        "--batch-size",
        str(args.batch_size),
        "--max-len",
        "1024",
        "--seed",
        str(seed),
        "--max-steps",
        str(max_steps),
        "--epochs",
        str(epochs),
        "--save-seconds",
        "600",
        "--eval-every",
        str(eval_every),
        "--patience",
        str(args.patience),
        "--salesvoice-dll",
        args.salesvoice_dll,
        "--design",
        args.design,
        "--publish-repo",
        args.publish_repo,
        "--publish-tag",
        publish_tag,
        "--publish-branch",
        args.publish_branch,
        "--publish-prefix",
        publish_prefix,
    ]
    if not early_stop:
        cmd.append("--no-early-stop")
    subprocess.run(cmd, check=True)
    mark_stage_done(done_path, f"train_{run_id}", inputs, outputs)


def run_sweep(args, out_root):
    repo = Path(args.repo_root)
    done_path = out_root / "done" / "sweep.done.json"
    summary_json = out_root / "scores" / "sweep-summary.json"
    sweep_md = repo / "needle-training" / "results" / "rebuild-sweep.md"

    grid = [(lr, r) for lr in (1e-5, 3e-5, 1e-4, 2e-4) for r in (8, 16)]
    part_a = []
    for lr, r in grid:
        lr_tag = f"{lr:.0e}".replace("e-0", "e-")
        run_id = f"sweep-w4-{lr_tag}-r{r}-s0"
        run_single_train(
            args,
            out_root,
            run_id=run_id,
            mode="w4",
            lr=lr,
            rank=r,
            seed=0,
            max_steps=args.sweep_steps,
            epochs=1,
            eval_every=args.sweep_steps,
            early_stop=False,
            publish_tag="needle-rebuild-sweep-v1",
            publish_prefix=f"{run_id}-",
        )
        part_a.append(summarize_run(out_root / "runs" / run_id, "w4", lr, r, float(r * 2), 0))

    part_a_best = max(part_a, key=lambda x: tuple(x["rank_key"]))
    win_lr = part_a_best["lr"]
    win_rank = part_a_best["rank"]
    win_lr_tag = f"{win_lr:.0e}".replace("e-0", "e-")

    part_b = []
    for mode in ("w4", "2bit"):
        for seed in (0, 1, 2):
            run_id = f"sweep-{mode}-{win_lr_tag}-r{win_rank}-s{seed}"
            run_single_train(
                args,
                out_root,
                run_id=run_id,
                mode=mode,
                lr=win_lr,
                rank=win_rank,
                seed=seed,
                max_steps=args.sweep_steps,
                epochs=1,
                eval_every=args.sweep_steps,
                early_stop=False,
                publish_tag="needle-rebuild-sweep-v1",
                publish_prefix=f"{run_id}-",
            )
            part_b.append(summarize_run(out_root / "runs" / run_id, mode, win_lr, win_rank, float(win_rank * 2), seed))

    mode_stats = {}
    for mode in ("w4", "2bit"):
        rows = [r for r in part_b if r["mode"] == mode]
        gate_passes = sum(1 for r in rows if r["meets_gate"])
        mean_corr = sum(r["c1r_correct"] for r in rows) / len(rows)
        mean_wrong = sum(r["c1r_wrong"] for r in rows) / len(rows)
        mean_saf = sum(r["c1r_safety"] for r in rows) / len(rows)
        mean_c1 = sum(r["c1_correct"] for r in rows) / len(rows)
        mean_viol = sum(max(0.0, 0.906 - r["c1r_safety"]) + max(0.0, r["c1r_wrong"] - 0.030) for r in rows) / len(rows)
        mode_stats[mode] = {
            "gate_passes": gate_passes,
            "mean_correct": round(mean_corr, 6),
            "mean_wrong": round(mean_wrong, 6),
            "mean_safety": round(mean_saf, 6),
            "mean_c1_correct": round(mean_c1, 6),
            "mean_violation": round(mean_viol, 6),
            "mean_sec_per_step": round(sum(r["sec_per_step"] for r in rows) / len(rows), 3),
        }

    w4s, b2s = mode_stats["w4"], mode_stats["2bit"]
    w4_key = (w4s["gate_passes"], w4s["mean_correct"] if w4s["gate_passes"] else -w4s["mean_violation"], w4s["mean_c1_correct"])
    b2_key = (b2s["gate_passes"], b2s["mean_correct"] if b2s["gate_passes"] else -b2s["mean_violation"], b2s["mean_c1_correct"])
    win_mode = "w4" if w4_key >= b2_key else "2bit"
    reason = (
        f"Part B {win_mode} scored gate_passes={mode_stats[win_mode]['gate_passes']}/3, "
        f"mean C1+r@0.4 correct={100*mode_stats[win_mode]['mean_correct']:.2f}%, "
        f"wrong={100*mode_stats[win_mode]['mean_wrong']:.2f}%, "
        f"C1@0.4 correct={100*mode_stats[win_mode]['mean_c1_correct']:.2f}%"
    )

    with open(out_root / "data" / "needle-train-clean.jsonl", encoding="utf-8") as f:
        clean_rows = sum(1 for _ in f)
    rec_steps = -(-clean_rows // args.batch_size)
    mean_dt = mode_stats[win_mode]["mean_sec_per_step"]
    est_hours = (rec_steps * mean_dt) / 3600.0
    with open(out_root / "data" / "rows-dev.jsonl", encoding="utf-8") as f:
        dev_rows = sum(1 for _ in f)

    summary = {
        "sweep_steps": args.sweep_steps,
        "batch_size": args.batch_size,
        "dev_lines": dev_rows,
        "part_a": part_a,
        "part_a_winner": {"lr": win_lr, "rank": win_rank, "alpha": float(win_rank * 2)},
        "part_b": part_b,
        "mode_stats": mode_stats,
        "long_config": {
            "mode": win_mode,
            "lr": win_lr,
            "rank": win_rank,
            "alpha": float(win_rank * 2),
            "reason": reason,
        },
        "recommended_long_steps": rec_steps,
        "mean_sec_per_step": mean_dt,
        "estimated_long_hours": round(est_hours, 2),
    }
    write_json_atomic(summary_json, summary)

    md_lines = [
        "# Needle Rebuild Sweep Results",
        "",
        f"Budget: {args.sweep_steps} steps per run, batch {args.batch_size}, scored on exported quantized `.cact` against `rows-dev.jsonl` ({dev_rows} lines).",
        "",
        "## Part A: W4 Learning Rate x LoRA Rank (seed 0)",
        "",
        "| Run | LR | Rank/Alpha | Loss | `C1+r@0.4` Correct | Wrong | Safety | Gate | `C1@0.4` Correct | Best Floor | sec/step | Model SHA-256 |",
        "|---|---|---|---|---|---|---|---|---|---|---|---|",
    ]
    for r in part_a:
        bf = r.get("best_dev_floor")
        bf_s = f"@{bf['floor']}: {100*bf['correct']:.1f}%/{100*bf['wrong']:.1f}%" if bf else "-"
        md_lines.append(
            f"| `{r['run_id']}` | {r['lr']} | r{r['rank']}/a{int(r['alpha'])} | {r['final_loss']:.4f} | {100*r['c1r_correct']:.1f}% | {100*r['c1r_wrong']:.1f}% | {100*r['c1r_safety']:.1f}% | {'Pass' if r['meets_gate'] else 'Fail'} | {100*r['c1_correct']:.1f}% | {bf_s} | {r['sec_per_step']:.2f} | `{r['cact_sha256'][:12]}` |"
        )
    md_lines += [
        "",
        f"Part A Winner: `lr={win_lr}`, `rank={win_rank}`.",
        "",
        "## Part B: 2-bit vs W4 across Seeds 0, 1, 2",
        "",
        "| Run | Mode | Seed | Loss | `C1+r@0.4` Correct | Wrong | Safety | Gate | `C1@0.4` Correct | Best Floor | sec/step | Model SHA-256 |",
        "|---|---|---|---|---|---|---|---|---|---|---|---|",
    ]
    for r in part_b:
        bf = r.get("best_dev_floor")
        bf_s = f"@{bf['floor']}: {100*bf['correct']:.1f}%/{100*bf['wrong']:.1f}%" if bf else "-"
        md_lines.append(
            f"| `{r['run_id']}` | {r['mode']} | {r['seed']} | {r['final_loss']:.4f} | {100*r['c1r_correct']:.1f}% | {100*r['c1r_wrong']:.1f}% | {100*r['c1r_safety']:.1f}% | {'Pass' if r['meets_gate'] else 'Fail'} | {100*r['c1_correct']:.1f}% | {bf_s} | {r['sec_per_step']:.2f} | `{r['cact_sha256'][:12]}` |"
        )
    md_lines += [
        "",
        f"Long-run selection: `{win_mode}`, `lr={win_lr}`, `rank={win_rank}` ({reason}).",
        f"Long-run budget: {rec_steps:,} steps (~{est_hours:.2f} hours at {mean_dt:.2f} s/step).",
        "",
    ]
    sweep_md.parent.mkdir(parents=True, exist_ok=True)
    sweep_md.write_text("\n".join(md_lines), encoding="utf-8")
    sweep_summary_repo = repo / "needle-training" / "results" / "rebuild-sweep-summary.json"
    write_json_atomic(sweep_summary_repo, summary)
    mark_stage_done(
        done_path,
        "sweep",
        {"sweep_steps": args.sweep_steps, "part_b_count": len(part_b)},
        [summary_json, sweep_summary_repo, sweep_md],
    )
    return summary


def run_long(args, out_root, sweep_summary):
    repo = Path(args.repo_root)
    lc = sweep_summary["long_config"]
    mode = args.long_mode or lc["mode"]
    lr = args.long_lr if args.long_lr is not None else lc["lr"]
    rank = args.long_rank if args.long_rank is not None else lc["rank"]
    max_steps = args.long_steps if args.long_steps is not None else 0

    run_single_train(
        args,
        out_root,
        run_id="long",
        mode=mode,
        lr=lr,
        rank=rank,
        seed=args.long_seed,
        max_steps=max_steps,
        epochs=1,
        eval_every=500,
        early_stop=True,
        publish_tag="needle-rebuild-long-v1",
        publish_prefix="",
    )

    run_dir = out_root / "runs" / "long"
    best_lora = run_dir / "best-lora.safetensors"
    final_lora = run_dir / "final-lora.safetensors"
    best_cact = run_dir / "best-model.cact"
    run_summary = json.loads((run_dir / "run_summary.json").read_text(encoding="utf-8"))
    best_eval = run_summary.get("best_eval") or {}
    best_dev_floor = (best_eval.get("best_dev_floor") or {}).get("floor")
    floors_test = "0.4" if (not best_dev_floor or str(best_dev_floor) == "0.4") else f"0.4,{best_dev_floor}"

    test_done = out_root / "done" / "long_score_test.done.json"
    test_ds = repo / "needle-training" / "data" / "rows-test.jsonl"
    sim_ds = repo / "needle-training" / "data" / "test-sim-experiment.jsonl"
    out_test_json = out_root / "scores" / "long-test.json"
    out_test_md = repo / "needle-training" / "results" / "rebuild-long-test.md"
    out_test_jsonl = out_root / "scores" / "long-test.jsonl"
    out_sim_json = out_root / "scores" / "long-sim.json"
    out_sim_md = repo / "needle-training" / "results" / "rebuild-long-sim.md"
    out_sim_jsonl = out_root / "scores" / "long-sim.jsonl"

    test_inputs = {
        "eval_script": sha256_file(HERE / "eval_checkpoint.py"),
        "best_lora": sha256_file(best_lora),
        "mode": mode,
        "test_ds": sha256_file(test_ds),
        "sim_ds": sha256_file(sim_ds),
        "floors": floors_test,
    }
    test_outputs = [best_cact, out_test_json, out_test_md, out_sim_json, out_sim_md]
    if not is_stage_done(test_done, test_inputs, test_outputs):
        env = dict(os.environ)
        env["JAX_PLATFORMS"] = "cpu"
        env["CUDA_VISIBLE_DEVICES"] = ""
        env["NEEDLE_TELEMETRY"] = "0"
        env["DO_NOT_TRACK"] = "1"
        subprocess.run(
            [
                sys.executable,
                str(HERE / "eval_checkpoint.py"),
                "--repo-root",
                str(repo),
                "--base",
                args.base,
                "--adapter",
                str(best_lora),
                "--shipped-cact",
                args.shipped_cact,
                "--mode",
                mode,
                "--dataset",
                str(test_ds),
                "--out-cact",
                str(best_cact),
                "--out-json",
                str(out_test_json),
                "--out-md",
                str(out_test_md),
                "--out-jsonl",
                str(out_test_jsonl),
                "--salesvoice-dll",
                args.salesvoice_dll,
                "--design",
                args.design,
                "--floors",
                floors_test,
            ],
            env=env,
            check=True,
        )
        subprocess.run(
            [
                sys.executable,
                str(HERE / "eval_checkpoint.py"),
                "--repo-root",
                str(repo),
                "--base",
                args.base,
                "--adapter",
                str(best_cact),
                "--shipped-cact",
                args.shipped_cact,
                "--mode",
                mode,
                "--dataset",
                str(sim_ds),
                "--out-cact",
                str(best_cact),
                "--out-json",
                str(out_sim_json),
                "--out-md",
                str(out_sim_md),
                "--out-jsonl",
                str(out_sim_jsonl),
                "--salesvoice-dll",
                args.salesvoice_dll,
                "--design",
                args.design,
                "--floors",
                floors_test,
            ],
            env=env,
            check=True,
        )
        sys.path.insert(0, str(HERE))
        import publish_release

        publish_release.ensure_release(
            args.publish_repo,
            "needle-rebuild-long-v1",
            args.publish_branch,
            "needle-rebuild-long-v1",
            "Long run checkpoints, best adapter, final adapter, and exported model",
        )
        publish_release.upload_assets(
            args.publish_repo,
            "needle-rebuild-long-v1",
            [
                best_cact,
                Path(str(best_cact) + ".sha256"),
                best_lora,
                Path(str(best_lora) + ".sha256"),
                final_lora,
                Path(str(final_lora) + ".sha256"),
                out_test_md,
                out_sim_md,
            ],
        )
        mark_stage_done(test_done, "long_score_test", test_inputs, test_outputs)
    else:
        print("SKIP long_score_test (done marker verified)", flush=True)


def run_report(args, out_root):
    subprocess.run(
        [
            sys.executable,
            str(HERE / "write_report.py"),
            "--repo-root",
            args.repo_root,
            "--out-root",
            str(out_root),
            "--publish-repo",
            args.publish_repo,
        ],
        check=True,
    )


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--stage", choices=["prepare", "baseline", "sweep", "long", "report", "all"], default="all")
    ap.add_argument("--repo-root", default="/home/os/train/needle-rebuild")
    ap.add_argument("--out-root", default="/home/os/train/needle-rebuild-out")
    ap.add_argument("--base", default="/home/os/train/needle/checkpoints/needle3-from-cact.safetensors")
    ap.add_argument("--shipped-cact", default="/home/os/GitHub/needle-cs/ref/hf/needle3.cact")
    ap.add_argument("--salesvoice-dll", default="/home/os/train/needle-rebuild/voice/bin/Release/net10.0/SalesVoice.dll")
    ap.add_argument("--design", default="/home/os/train/needle-rebuild/voice/Experiment/designs/v10.json")
    ap.add_argument("--publish-repo", default="IAFahim/needle-sales-demo")
    ap.add_argument("--publish-branch", default="claude/needle-rebuild")
    ap.add_argument("--batch-size", type=int, default=8)
    ap.add_argument("--patience", type=int, default=4)
    ap.add_argument("--sweep-steps", type=int, default=200)
    ap.add_argument("--long-mode", default="")
    ap.add_argument("--long-lr", type=float, default=None)
    ap.add_argument("--long-rank", type=int, default=None)
    ap.add_argument("--long-steps", type=int, default=None)
    ap.add_argument("--long-seed", type=int, default=0)
    args = ap.parse_args()

    out_root = Path(args.out_root)
    out_root.mkdir(parents=True, exist_ok=True)

    if args.stage == "report":
        run_report(args, out_root)
        return

    run_prepare(args, out_root)
    if args.stage == "prepare":
        return

    run_baseline_dev(args, out_root)
    if args.stage == "baseline":
        return

    sweep_summary = run_sweep(args, out_root)
    if args.stage == "sweep":
        run_report(args, out_root)
        return

    if args.stage in ("long", "all"):
        run_long(args, out_root, sweep_summary)
        run_report(args, out_root)
        return


if __name__ == "__main__":
    main()
