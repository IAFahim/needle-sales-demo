import argparse
import glob
import hashlib
import json
import os
import shutil
import subprocess
import sys
import time
from datetime import datetime, timezone
from pathlib import Path

import numpy as np

HERE = Path(__file__).resolve().parent


def sha256_of(path):
    h = hashlib.sha256()
    with open(path, "rb") as f:
        for chunk in iter(lambda: f.read(1 << 20), b""):
            h.update(chunk)
    return h.hexdigest()


def write_text_atomic(path, text):
    p = Path(path)
    p.parent.mkdir(parents=True, exist_ok=True)
    tmp = p.with_name(f".{p.name}.tmp.{os.getpid()}")
    with open(tmp, "w", encoding="utf-8") as f:
        f.write(text)
        f.flush()
        os.fsync(f.fileno())
    os.replace(tmp, p)


def copy_verified(src, dst):
    src_p = Path(src)
    dst_p = Path(dst)
    dst_p.parent.mkdir(parents=True, exist_ok=True)
    tmp = dst_p.with_name(f".{dst_p.name}.tmp.{os.getpid()}")
    shutil.copy2(src_p, tmp)
    with open(tmp, "rb") as f:
        os.fsync(f.fileno())
    os.replace(tmp, dst_p)
    src_sha = sha256_of(src_p)
    dst_sha = sha256_of(dst_p)
    if src_sha != dst_sha:
        raise RuntimeError(f"copy sha256 mismatch: {src_p} ({src_sha}) != {dst_p} ({dst_sha})")
    return dst_sha


def write_adapter_verified(write_adapter_fn, path, adapter_dict):
    p = Path(path)
    p.parent.mkdir(parents=True, exist_ok=True)
    tmp = p.with_name(f".{p.name}.tmp.{os.getpid()}.safetensors")
    write_adapter_fn(str(tmp), adapter_dict)
    with open(tmp, "rb") as f:
        os.fsync(f.fileno())
    os.replace(tmp, p)
    sha = sha256_of(p)
    write_text_atomic(str(p) + ".sha256", f"{sha}  {p.name}\n")
    return sha


def save_checkpoint(folder, step, epoch, epoch_offset, epoch_order, rng, lora, opt_state, meta):
    import jax

    folder_p = Path(folder)
    folder_p.mkdir(parents=True, exist_ok=True)
    arrays = {"epoch_order": np.asarray(epoch_order, dtype=np.int64)}
    for prefix, tree in (("l", lora), ("o", opt_state)):
        for i, leaf in enumerate(jax.tree_util.tree_leaves(tree)):
            arrays[f"{prefix}{i}"] = np.asarray(leaf)
    full_meta = dict(meta)
    full_meta.update({
        "step": int(step),
        "epoch": int(epoch),
        "epoch_offset": int(epoch_offset),
        "rng_state": rng.bit_generator.state,
    })
    arrays["meta"] = np.asarray(json.dumps(full_meta))
    final = folder_p / f"step-{step:06d}.npz"
    tmp = folder_p / f".step-{step:06d}.npz.tmp.{os.getpid()}"
    with open(tmp, "wb") as f:
        np.savez(f, **arrays)
        f.flush()
        os.fsync(f.fileno())
    os.replace(tmp, final)
    sha = sha256_of(final)
    sha_file = folder_p / f"step-{step:06d}.npz.sha256"
    write_text_atomic(sha_file, f"{sha}  {final.name}\n")
    sums_path = folder_p / "SHA256SUMS"
    existing = sums_path.read_text(encoding="utf-8") if sums_path.exists() else ""
    line = f"{sha}  {final.name}\n"
    if line not in existing:
        write_text_atomic(sums_path, existing + line)
    return final, sha_file, sha


def verify_and_load_latest(folder, lora, opt_state, expected_meta):
    import jax
    import jax.numpy as jnp

    candidates = sorted(glob.glob(str(Path(folder) / "step-*.npz")), reverse=True)
    for cand in candidates:
        cand_p = Path(cand)
        sha_p = Path(str(cand_p) + ".sha256")
        if not sha_p.exists():
            print(f"  {'warn':<9} skipping {cand_p.name}: missing .sha256", flush=True)
            continue
        try:
            expected_sha = sha_p.read_text(encoding="utf-8").strip().split()[0]
            actual_sha = sha256_of(cand_p)
            if actual_sha != expected_sha:
                print(f"  {'warn':<9} skipping {cand_p.name}: sha256 mismatch", flush=True)
                continue
            with np.load(cand_p, allow_pickle=False) as data:
                saved = json.loads(str(data["meta"]))
                for k, v in expected_meta.items():
                    if saved.get(k) != v:
                        raise ValueError(f"meta {k}: {saved.get(k)!r} != {v!r}")
                trees = []
                for prefix, tree in (("l", lora), ("o", opt_state)):
                    leaves, treedef = jax.tree_util.tree_flatten(tree)
                    keys = sorted(
                        (k for k in data.files if k[0] == prefix and k[1:].isdigit()),
                        key=lambda k: int(k[1:]),
                    )
                    if len(keys) != len(leaves):
                        raise ValueError(f"{prefix} count {len(keys)} != {len(leaves)}")
                    restored = []
                    for k, leaf in zip(keys, leaves):
                        arr = data[k]
                        if arr.shape != leaf.shape or arr.dtype != leaf.dtype:
                            raise ValueError(f"{k} shape/dtype {arr.shape}/{arr.dtype} != {leaf.shape}/{leaf.dtype}")
                        restored.append(jnp.asarray(arr))
                    trees.append(jax.tree_util.tree_unflatten(treedef, restored))
                epoch_order = np.array(data["epoch_order"], dtype=np.int64)
                return {
                    "path": str(cand_p),
                    "sha256": actual_sha,
                    "lora": trees[0],
                    "opt_state": trees[1],
                    "step": int(saved["step"]),
                    "epoch": int(saved["epoch"]),
                    "epoch_offset": int(saved["epoch_offset"]),
                    "epoch_order": epoch_order,
                    "rng_state": saved["rng_state"],
                }
        except Exception as exc:
            print(f"  {'warn':<9} skipping {cand_p.name}: {exc}", flush=True)
    return None


def eval_rank_info(metrics):
    p = metrics["primary"]
    meets = bool(p["meets_gate"])
    violation = max(0.0, 0.906 - p["safety_recall"]) + max(0.0, p["wrong"] - 0.030)
    return meets, violation, p["correct"], p["wrong"], p["safety_recall"]


def is_better_eval(cand_metrics, best_metrics):
    if best_metrics is None:
        return True
    c_meets, c_viol, c_corr, c_wrong, c_saf = eval_rank_info(cand_metrics)
    b_meets, b_viol, b_corr, b_wrong, b_saf = eval_rank_info(best_metrics)
    if c_meets and not b_meets:
        return True
    if not c_meets and b_meets:
        return False
    if c_meets:
        if c_corr - b_corr > 1e-4:
            return True
        if abs(c_corr - b_corr) <= 1e-4 and b_wrong - c_wrong > 1e-4:
            return True
        return False
    if b_viol - c_viol > 1e-4:
        return True
    if abs(b_viol - c_viol) <= 1e-4 and c_corr - b_corr > 1e-4:
        return True
    return False


def format_duration(seconds):
    if seconds is None or seconds < 0:
        return "unknown"
    s = int(round(seconds))
    h, rem = divmod(s, 3600)
    m, sec = divmod(rem, 60)
    if h > 0:
        return f"{h}h {m:02d}m {sec:02d}s"
    if m > 0:
        return f"{m}m {sec:02d}s"
    return f"{sec}s"


def write_status(paths, payload):
    text = json.dumps(payload, indent=2) + "\n"
    for p in paths:
        if p:
            write_text_atomic(p, text)


def run_eval_subprocess(args, adapter_path, step, out_dir):
    eval_dir = out_dir / "evals"
    cact_dir = out_dir / "cact"
    eval_dir.mkdir(parents=True, exist_ok=True)
    cact_dir.mkdir(parents=True, exist_ok=True)
    out_json = eval_dir / f"eval-step-{step:06d}.json"
    out_md = eval_dir / f"eval-step-{step:06d}.md"
    out_jsonl = eval_dir / f"eval-step-{step:06d}.jsonl"
    out_cact = cact_dir / f"step-{step:06d}.cact"
    env = dict(os.environ)
    env["JAX_PLATFORMS"] = "cpu"
    env["CUDA_VISIBLE_DEVICES"] = ""
    env["NEEDLE_TELEMETRY"] = "0"
    env["DO_NOT_TRACK"] = "1"
    cmd = [
        sys.executable,
        str(HERE / "eval_checkpoint.py"),
        "--repo-root",
        args.repo_root,
        "--base",
        args.base,
        "--adapter",
        str(adapter_path),
        "--shipped-cact",
        args.shipped_cact,
        "--mode",
        args.mode,
        "--dataset",
        args.dev_jsonl,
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
        "--floors",
        args.eval_floors,
        "--batch-size",
        str(args.eval_batch_size),
        "--shards",
        str(args.eval_shards),
    ]
    subprocess.run(cmd, env=env, check=True)
    return json.loads(out_json.read_text(encoding="utf-8"))


def publish_files(args, files, best_step=None, prune=False):
    if not args.publish_tag:
        return
    sys.path.insert(0, str(HERE))
    import publish_release

    publish_release.ensure_release(
        args.publish_repo,
        args.publish_tag,
        args.publish_branch,
        args.publish_tag,
        f"Checkpoints and models for {args.publish_tag}",
    )
    publish_release.upload_assets(args.publish_repo, args.publish_tag, files, prefix=args.publish_prefix)
    if prune:
        publish_release.prune_checkpoint_assets(
            args.publish_repo,
            args.publish_tag,
            keep_last=3,
            best_step=best_step,
            run_prefix=args.publish_prefix,
        )


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--repo-root", default="/home/os/train/needle-rebuild")
    ap.add_argument("--train-jsonl", required=True)
    ap.add_argument("--dev-jsonl", default="")
    ap.add_argument("--base", default="/home/os/train/needle/checkpoints/needle3-from-cact.safetensors")
    ap.add_argument("--shipped-cact", default="/home/os/GitHub/needle-cs/ref/hf/needle3.cact")
    ap.add_argument("--mode", choices=["2bit", "w4"], required=True)
    ap.add_argument("--run-id", required=True)
    ap.add_argument("--run-dir", required=True)
    ap.add_argument("--status-path", default="")
    ap.add_argument("--global-status-path", default="")
    ap.add_argument("--lr", type=float, default=2e-4)
    ap.add_argument("--lora-rank", type=int, default=16)
    ap.add_argument("--lora-alpha", type=float, default=32.0)
    ap.add_argument("--batch-size", type=int, default=8)
    ap.add_argument("--max-len", type=int, default=1024)
    ap.add_argument("--seed", type=int, default=0)
    ap.add_argument("--max-steps", type=int, default=0)
    ap.add_argument("--epochs", type=int, default=1)
    ap.add_argument("--warmup-frac", type=float, default=0.05)
    ap.add_argument("--save-seconds", type=int, default=600)
    ap.add_argument("--save-every", type=int, default=0)
    ap.add_argument("--eval-every", type=int, default=500)
    ap.add_argument("--patience", type=int, default=4)
    ap.add_argument("--no-early-stop", action="store_true")
    ap.add_argument("--salesvoice-dll", default="/home/os/train/needle-rebuild/voice/bin/Release/net10.0/SalesVoice.dll")
    ap.add_argument("--design", default="/home/os/train/needle-rebuild/voice/Experiment/designs/v10.json")
    ap.add_argument("--eval-floors", default="0.4,0.5,0.6,0.7,0.8,0.9,0.95,0.97,0.98,0.99")
    ap.add_argument("--eval-batch-size", type=int, default=400)
    ap.add_argument("--eval-shards", type=int, default=4)
    ap.add_argument("--publish-repo", default="IAFahim/needle-sales-demo")
    ap.add_argument("--publish-tag", default="")
    ap.add_argument("--publish-branch", default="claude/needle-rebuild")
    ap.add_argument("--publish-prefix", default="")
    ap.add_argument("--stop-after", type=int, default=0)
    args = ap.parse_args()

    if args.mode == "2bit":
        sys.path.insert(0, str(HERE))
        import finetune_shipped_bits

        finetune_shipped_bits.patch()

    import jax
    import jax.numpy as jnp
    import optax
    from needle.model import quantize as qz
    from needle.model.architecture import SimpleAttentionNetwork
    from needle.model.finetune import (
        _training_rng,
        fit_max_len,
        get_tokenizer,
        init_lora,
        load_jsonl,
        lora_target_paths,
        merge_lora,
        write_adapter,
    )
    from needle.model.run import load_checkpoint
    from needle.model.tokenizer import PAD_ID

    run_dir = Path(args.run_dir)
    ckpt_dir = run_dir / "ckpt"
    adapters_dir = run_dir / "adapters"
    backup_dir = run_dir / "backup"
    eval_dir = run_dir / "evals"
    run_dir.mkdir(parents=True, exist_ok=True)
    ckpt_dir.mkdir(parents=True, exist_ok=True)
    adapters_dir.mkdir(parents=True, exist_ok=True)
    backup_dir.mkdir(parents=True, exist_ok=True)
    eval_dir.mkdir(parents=True, exist_ok=True)

    status_paths = [
        args.status_path or str(run_dir / "status.json"),
        args.global_status_path,
    ]

    params, config = load_checkpoint(args.base)
    config.dtype = "float32"
    params = jax.tree.map(lambda a: np.asarray(a).astype(np.float32), params)
    backend = jax.default_backend().lower()
    if backend == "metal":
        config.flash = False
        config.remat = False
        config.scan_unroll = config.num_layers
    params = jax.device_put(params)
    print(f"  {'run':<9} {args.run_id}  backend={backend}  mode={args.mode}", flush=True)

    tokenizer = get_tokenizer(config.vocab_size)
    max_len = fit_max_len(args.train_jsonl, tokenizer, args.max_len)
    seqs, masks = load_jsonl(args.train_jsonl, tokenizer, max_len)
    count = len(seqs)
    if count == 0:
        raise SystemExit("no usable examples in " + args.train_jsonl)
    print(f"  {'data':<9} {count} examples  seq_len={max_len}  cap={args.max_len}", flush=True)

    model = SimpleAttentionNetwork(config)
    qz.configure_deploy(act_bits=getattr(config, "act_bits", 8), kv_bits=getattr(config, "kv_bits", 8))
    paths = lora_target_paths(params)
    scale = args.lora_alpha / args.lora_rank
    rng = _training_rng(args.seed)
    lora = init_lora(params, paths, args.lora_rank, jax.random.PRNGKey(args.seed))
    print(f"  {'lora':<9} rank={args.lora_rank}  alpha={args.lora_alpha:g}  lr={args.lr}  groups={len(paths)}", flush=True)

    batch = args.batch_size
    steps_per_epoch = -(-count // batch)
    epoch_total_steps = args.epochs * steps_per_epoch
    total_steps = min(args.max_steps, epoch_total_steps) if args.max_steps > 0 else epoch_total_steps
    if total_steps <= 1:
        warmup = 1
        decay_steps = 2
    else:
        warmup = min(max(1, int(total_steps * args.warmup_frac)), total_steps - 1)
        decay_steps = total_steps
    schedule = optax.warmup_cosine_decay_schedule(
        init_value=0.0,
        peak_value=args.lr,
        warmup_steps=warmup,
        decay_steps=decay_steps,
    )
    optimizer = optax.chain(optax.clip_by_global_norm(1.0), optax.adamw(schedule))
    opt_state = optimizer.init(lora)

    expected_meta = {
        "mode": args.mode,
        "data": sha256_of(args.train_jsonl),
        "base": sha256_of(args.base),
        "rank": int(args.lora_rank),
        "alpha": float(args.lora_alpha),
        "lr": float(args.lr),
        "batch": int(batch),
        "epochs": int(args.epochs),
        "max_steps": int(args.max_steps),
        "seed": int(args.seed),
        "max_len": int(max_len),
        "count": int(count),
        "total_steps": int(total_steps),
    }

    restored = verify_and_load_latest(ckpt_dir, lora, opt_state, expected_meta)
    step_i = 0
    resume_epoch = 0
    resume_offset = 0
    resume_order = None
    last_ckpt_path = None
    last_ckpt_sha = None
    if restored is not None:
        lora = restored["lora"]
        opt_state = restored["opt_state"]
        step_i = restored["step"]
        resume_epoch = restored["epoch"]
        resume_offset = restored["epoch_offset"]
        resume_order = restored["epoch_order"]
        rng.bit_generator.state = restored["rng_state"]
        last_ckpt_path = restored["path"]
        last_ckpt_sha = restored["sha256"]
        print(f"  {'resume':<9} {Path(last_ckpt_path).name}  step={step_i}/{total_steps}", flush=True)

    eval_history = {}
    best_eval = None
    best_step = None
    no_improve_evals = 0
    for ep in sorted(eval_dir.glob("eval-step-*.json")):
        st = int(ep.stem.split("-")[-1])
        ev = json.loads(ep.read_text(encoding="utf-8"))
        eval_history[st] = ev
        if is_better_eval(ev, best_eval):
            best_eval = ev
            best_step = st
            no_improve_evals = 0
        else:
            no_improve_evals += 1
    if best_step is not None:
        best_step_adapter = adapters_dir / f"adapter-step-{best_step:06d}.safetensors"
        best_dst_init = run_dir / "best-lora.safetensors"
        if best_step_adapter.exists() and not best_dst_init.exists():
            bsha = copy_verified(best_step_adapter, best_dst_init)
            write_text_atomic(str(best_dst_init) + ".sha256", f"{bsha}  {best_dst_init.name}\n")
    resumed_early_stop = bool(not args.no_early_stop and eval_history and no_improve_evals >= args.patience)

    def loss_fn(lora_p, ids, mask):
        merged = qz.cq_ste_params(merge_lora(params, lora_p, scale), qz.WEIGHT_BITS)
        logits = model.apply({"params": merged}, ids, quant=True)
        logits, targets, mask = logits[:, :-1], ids[:, 1:], mask[:, 1:]
        ce = optax.softmax_cross_entropy_with_integer_labels(logits, targets)
        return (ce * mask).sum() / jnp.maximum(mask.sum(), 1.0)

    @jax.jit
    def train_step(lora_p, opt_st, ids, mask):
        loss, grads = jax.value_and_grad(loss_fn)(lora_p, ids, mask)
        updates, new_opt_st = optimizer.update(grads, opt_st, lora_p)
        return optax.apply_updates(lora_p, updates), new_opt_st, loss

    def make_adapter_dict(cur_lora):
        return {
            "lora": {
                "/".join(p): {"A": np.asarray(v["A"]), "B": np.asarray(v["B"])}
                for p, v in cur_lora.items()
            },
            "scale": float(scale),
            "base": args.base,
            "rank": int(args.lora_rank),
            "seed": int(args.seed),
        }

    def save_step_adapter(step, cur_lora):
        path = adapters_dir / f"adapter-step-{step:06d}.safetensors"
        write_adapter_verified(write_adapter, path, make_adapter_dict(cur_lora))
        return path

    if restored is not None:
        restored_adapter = adapters_dir / f"adapter-step-{step_i:06d}.safetensors"
        receipt = restored_adapter.with_suffix(".safetensors.sha256")
        if (
            not restored_adapter.is_file() or not receipt.is_file()
            or receipt.read_text(encoding="utf-8").split()[:1] != [sha256_of(restored_adapter)]
        ):
            save_step_adapter(step_i, lora)

    def build_status(stage, cur_step, loss_val, sec_per_step, elapsed, early_stopped):
        rem_steps = max(0, total_steps - cur_step)
        eta = rem_steps * sec_per_step if sec_per_step is not None else None
        best_score = None
        if best_eval is not None:
            bp = best_eval["primary"]
            best_score = {
                "step": best_step,
                "correct": bp["correct"],
                "reask": bp["reask"],
                "wrong": bp["wrong"],
                "safety_recall": bp["safety_recall"],
                "meets_gate": bp["meets_gate"],
            }
        return {
            "run_id": args.run_id,
            "stage": stage,
            "mode": args.mode,
            "lr": args.lr,
            "lora_rank": args.lora_rank,
            "seed": args.seed,
            "step": cur_step,
            "total_steps": total_steps,
            "progress": round(cur_step / max(1, total_steps), 4),
            "loss": round(loss_val, 6) if loss_val is not None else None,
            "sec_per_step": round(sec_per_step, 3) if sec_per_step is not None else None,
            "elapsed_sec": round(elapsed, 1),
            "time_left_sec": round(eta, 1) if eta is not None else None,
            "time_left": format_duration(eta),
            "last_checkpoint": last_ckpt_path,
            "last_checkpoint_sha256": last_ckpt_sha,
            "best_dev_score": best_score,
            "evals_completed": len(eval_history),
            "no_improve_evals": no_improve_evals,
            "early_stopped": early_stopped,
            "updated_at": datetime.now(timezone.utc).isoformat(),
        }

    start_wall = time.monotonic()
    last_save_wall = start_wall
    steps_since_start = 0
    step_times = []
    last_loss = None
    early_stopped = resumed_early_stop
    stopped_early_test = False
    log_every = max(1, min(50, total_steps // 10 or 1))

    write_status(status_paths, build_status("training", step_i, None, None, 0.0, False))

    for epoch in range(resume_epoch, args.epochs):
        if step_i >= total_steps or early_stopped or stopped_early_test:
            break
        if epoch == resume_epoch and resume_order is not None:
            order = resume_order
            start_offset = resume_offset
            resume_order = None
        else:
            order = rng.permutation(count)
            start_offset = 0

        for start in range(start_offset, count, batch):
            if step_i >= total_steps or early_stopped or stopped_early_test:
                break
            t0 = time.monotonic()
            idx = order[start : start + batch]
            b_seqs = seqs[idx]
            b_masks = masks[idx]
            if len(idx) < batch:
                pad_n = batch - len(idx)
                b_seqs = np.pad(b_seqs, ((0, pad_n), (0, 0)), constant_values=PAD_ID)
                b_masks = np.pad(b_masks, ((0, pad_n), (0, 0)), constant_values=0.0)
            lora, opt_state, loss_arr = train_step(lora, opt_state, jnp.asarray(b_seqs), jnp.asarray(b_masks))
            last_loss = float(loss_arr)
            dt = time.monotonic() - t0
            steps_since_start += 1
            if steps_since_start > 1:
                step_times.append(dt)
            step_i += 1
            next_offset = start + batch
            next_epoch = epoch
            if next_offset >= count:
                next_epoch = epoch + 1
                next_offset = 0

            avg_dt = float(np.mean(step_times[-50:])) if step_times else dt
            if step_i % log_every == 0 or step_i == total_steps:
                print(
                    f"  {'step':<9} {step_i}/{total_steps}  loss={last_loss:.4f}  dt={dt:.2f}s  eta={format_duration((total_steps - step_i) * avg_dt)}",
                    flush=True,
                )

            need_eval = bool(args.dev_jsonl) and args.eval_every > 0 and (step_i % args.eval_every == 0) and (step_i < total_steps)
            need_time_ckpt = (time.monotonic() - last_save_wall) >= args.save_seconds
            need_step_ckpt = args.save_every > 0 and step_i % args.save_every == 0
            need_end_ckpt = (step_i == total_steps) or (args.stop_after > 0 and step_i == args.stop_after)

            if need_eval or need_time_ckpt or need_step_ckpt or need_end_ckpt:
                step_adapter = save_step_adapter(step_i, lora)
                ckpt_p, ckpt_sha_p, ckpt_sha = save_checkpoint(
                    ckpt_dir, step_i, next_epoch, next_offset, order, rng, lora, opt_state, expected_meta
                )
                last_ckpt_path = str(ckpt_p)
                last_ckpt_sha = ckpt_sha
                last_save_wall = time.monotonic()
                print(f"  {'saved':<9} {ckpt_p.name} ({ckpt_sha[:12]})", flush=True)
                if args.publish_tag and not need_eval and step_i < total_steps:
                    try:
                        publish_files(args, [ckpt_p, ckpt_sha_p], best_step=best_step, prune=True)
                    except Exception as exc:
                        print(f"  {'pubwarn':<9} {exc}", flush=True)

            if need_eval and step_i not in eval_history:
                ev = run_eval_subprocess(args, step_adapter, step_i, run_dir)
                eval_history[step_i] = ev
                improved = is_better_eval(ev, best_eval)
                if improved:
                    best_eval = ev
                    best_step = step_i
                    no_improve_evals = 0
                    best_dst = run_dir / "best-lora.safetensors"
                    best_sha = copy_verified(step_adapter, best_dst)
                    write_text_atomic(str(best_dst) + ".sha256", f"{best_sha}  {best_dst.name}\n")
                else:
                    no_improve_evals += 1
                ep = ev["primary"]
                print(
                    f"  {'eval':<9} step={step_i}  correct={100*ep['correct']:.2f}%  wrong={100*ep['wrong']:.2f}%  safety={100*ep['safety_recall']:.2f}%  gate={ep['meets_gate']}  improved={improved}  patience={no_improve_evals}/{args.patience}",
                    flush=True,
                )
                if args.publish_tag:
                    ckpt_p = ckpt_dir / f"step-{step_i:06d}.npz"
                    ckpt_sha_p = ckpt_dir / f"step-{step_i:06d}.npz.sha256"
                    try:
                        publish_files(args, [ckpt_p, ckpt_sha_p], best_step=best_step, prune=True)
                    except Exception as exc:
                        print(f"  {'pubwarn':<9} {exc}", flush=True)
                if not args.no_early_stop and no_improve_evals >= args.patience:
                    early_stopped = True
                    print(f"  {'earlystop':<9} step={step_i} after {no_improve_evals} evals without improvement", flush=True)

            write_status(
                status_paths,
                build_status(
                    "training",
                    step_i,
                    last_loss,
                    avg_dt if step_times else None,
                    time.monotonic() - start_wall,
                    early_stopped,
                ),
            )

            if args.stop_after > 0 and step_i == args.stop_after:
                stopped_early_test = True
                print(f"  {'stopped':<9} after step {step_i}", flush=True)
                break

    if stopped_early_test:
        return

    final_ckpt = ckpt_dir / f"step-{step_i:06d}.npz"
    if not final_ckpt.exists():
        save_step_adapter(step_i, lora)
        ckpt_p, ckpt_sha_p, ckpt_sha = save_checkpoint(
            ckpt_dir, step_i, args.epochs, 0, np.arange(count, dtype=np.int64), rng, lora, opt_state, expected_meta
        )
        last_ckpt_path = str(ckpt_p)
        last_ckpt_sha = ckpt_sha

    final_adapter = run_dir / "final-lora.safetensors"
    final_sha = write_adapter_verified(write_adapter, final_adapter, make_adapter_dict(lora))
    backup_adapter = backup_dir / "final-lora.safetensors"
    copy_verified(final_adapter, backup_adapter)
    write_text_atomic(str(backup_adapter) + ".sha256", f"{final_sha}  {backup_adapter.name}\n")
    print(f"  {'wrote':<9} {final_adapter} (sha256={final_sha[:12]}, verified backup copy)", flush=True)

    if args.dev_jsonl and step_i > 0 and step_i not in eval_history:
        ev = run_eval_subprocess(args, final_adapter, step_i, run_dir)
        eval_history[step_i] = ev
        if is_better_eval(ev, best_eval):
            best_eval = ev
            best_step = step_i
            best_dst = run_dir / "best-lora.safetensors"
            best_sha = copy_verified(final_adapter, best_dst)
            write_text_atomic(str(best_dst) + ".sha256", f"{best_sha}  {best_dst.name}\n")
        ep = ev["primary"]
        print(
            f"  {'finaleval':<9} step={step_i}  correct={100*ep['correct']:.2f}%  wrong={100*ep['wrong']:.2f}%  safety={100*ep['safety_recall']:.2f}%  gate={ep['meets_gate']}",
            flush=True,
        )

    best_dst = run_dir / "best-lora.safetensors"
    if not best_dst.exists():
        best_sha = copy_verified(final_adapter, best_dst)
        write_text_atomic(str(best_dst) + ".sha256", f"{best_sha}  {best_dst.name}\n")
        best_step = step_i

    if args.publish_tag:
        to_upload = [
            Path(last_ckpt_path),
            Path(last_ckpt_path + ".sha256"),
            final_adapter,
            Path(str(final_adapter) + ".sha256"),
            best_dst,
            Path(str(best_dst) + ".sha256"),
        ]
        if best_step is not None:
            best_cact = run_dir / "cact" / f"step-{best_step:06d}.cact"
            best_cact_sha = run_dir / "cact" / f"step-{best_step:06d}.cact.sha256"
            if best_cact.exists():
                to_upload.append(best_cact)
            if best_cact_sha.exists():
                to_upload.append(best_cact_sha)
        publish_files(args, to_upload, best_step=best_step, prune=True)

    avg_dt = float(np.mean(step_times[-50:])) if step_times else None
    summary = {
        "run_id": args.run_id,
        "mode": args.mode,
        "lr": args.lr,
        "lora_rank": args.lora_rank,
        "lora_alpha": args.lora_alpha,
        "seed": args.seed,
        "steps_completed": step_i,
        "total_steps": total_steps,
        "final_loss": last_loss,
        "sec_per_step": round(avg_dt, 3) if avg_dt is not None else None,
        "elapsed_sec": round(time.monotonic() - start_wall, 1),
        "best_step": best_step,
        "best_eval": best_eval,
        "final_adapter": str(final_adapter),
        "final_adapter_sha256": final_sha,
        "best_adapter": str(best_dst),
        "best_adapter_sha256": sha256_of(best_dst),
        "early_stopped": early_stopped,
    }
    write_text_atomic(run_dir / "run_summary.json", json.dumps(summary, indent=2) + "\n")
    write_status(
        status_paths,
        build_status("done", step_i, last_loss, avg_dt, time.monotonic() - start_wall, early_stopped),
    )


if __name__ == "__main__":
    main()
