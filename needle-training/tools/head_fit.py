import argparse
import hashlib
import json
import os
import sys
import time
from pathlib import Path

import numpy as np

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
sys.path.insert(0, str(HERE))
sys.path.insert(0, str(ROOT / "voice" / "Experiment" / "tools"))
import head_cact
import score

DECODE_ONLY_BIAS = 30.0
VALIDATION_SHARE = 0.15
NEUTRAL_WEIGHTS = (0.0, 0.25, 1.0)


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


def save_npz_atomic(path, arrays):
    p = Path(path)
    p.parent.mkdir(parents=True, exist_ok=True)
    tmp = p.with_name(f".{p.name}.tmp.{os.getpid()}.npz")
    np.savez(tmp, **arrays)
    os.replace(tmp, p)
    digest = sha256_file(p)
    write_text_atomic(str(p) + ".sha256", f"{digest}  {p.name}\n")
    return digest


def accept_value(item):
    correct = (item["accept_judge"] == "correct") - (item["reject_judge"] == "correct")
    wrong = (item["accept_judge"] == "wrong") - (item["reject_judge"] == "wrong")
    safety = (int(item["accept_safety_hit"]) - int(item["reject_safety_hit"])) if item["safety_line"] else 0
    return correct - wrong + safety


def load_split(features_dir, split, shipped_gain):
    folder = Path(features_dir) / split
    index = [json.loads(l) for l in open(folder / "index.jsonl", encoding="utf-8")]
    summary = json.loads((folder / "summary.json").read_text(encoding="utf-8"))
    rows = summary["head_rows"]
    shards = {}
    unit_rows = np.empty((len(index), rows, 768), dtype=np.float32)
    for i, item in enumerate(index):
        shard = item["shard"]
        if shard not in shards:
            shards[shard] = np.memmap(folder / f"shard{shard:02d}.f32", dtype=np.float32, mode="r").reshape(-1, rows, 768)
        unit_rows[i] = shards[shard][item["record"]]
    unit_rows /= shipped_gain[None, :, None]
    return index, unit_rows, summary


def numpy_logits(head, unit_rows, chunk=512):
    dim = unit_rows.shape[-1]
    out = np.empty(len(unit_rows), dtype=np.float64)
    gain = head["gain"].astype(np.float64)
    query = head["query"].astype(np.float64)
    row_bias = head["row_bias"].astype(np.float64)
    proj = head["proj"].astype(np.float64)
    for start in range(0, len(unit_rows), chunk):
        v = unit_rows[start:start + chunk].astype(np.float64) * gain[None, :, None]
        u = np.einsum("brd,qd->bqr", v, query) / np.sqrt(dim) + row_bias[None]
        u = np.exp(u - u.max(-1, keepdims=True))
        u /= u.sum(-1, keepdims=True)
        pooled = np.einsum("bqr,brd->bqd", u, v).reshape(len(v), -1)
        out[start:start + chunk] = head["bias"][0] + pooled @ proj
    return out


def pooled_features(head, unit_rows, chunk=512):
    dim = unit_rows.shape[-1]
    out = np.empty((len(unit_rows), head["query"].shape[0] * dim), dtype=np.float32)
    for start in range(0, len(unit_rows), chunk):
        v = unit_rows[start:start + chunk] * head["gain"][None, :, None]
        u = np.einsum("brd,qd->bqr", v, head["query"]) / np.sqrt(dim) + head["row_bias"][None]
        u = np.exp(u - u.max(-1, keepdims=True))
        u /= u.sum(-1, keepdims=True)
        out[start:start + chunk] = np.einsum("bqr,brd->bqd", u, v).reshape(len(v), -1)
    return out


def auc(scores, labels):
    order = np.argsort(scores, kind="mergesort")
    ranks = np.empty(len(scores), dtype=np.float64)
    sorted_scores = scores[order]
    i = 0
    while i < len(scores):
        j = i
        while j + 1 < len(scores) and sorted_scores[j + 1] == sorted_scores[i]:
            j += 1
        ranks[order[i:j + 1]] = (i + j) / 2.0 + 1.0
        i = j + 1
    positives = labels == 1
    n_pos = positives.sum()
    n_neg = len(labels) - n_pos
    if n_pos == 0 or n_neg == 0:
        return None
    return float((ranks[positives].sum() - n_pos * (n_pos + 1) / 2.0) / (n_pos * n_neg))


def validation_groups(index):
    groups = sorted({item["group"] for item in index})
    held = set()
    for g in groups:
        if int(hashlib.sha256(g.encode("utf-8")).hexdigest()[:8], 16) / 0xFFFFFFFF < VALIDATION_SHARE:
            held.add(g)
    return held


def simulate(index, conf, summary, floors):
    reject = summary["table"][summary["floors"][-1]]
    fixed = {
        "correct": reject["correct"] - sum(item["reject_judge"] == "correct" for item in index),
        "wrong": reject["wrong"] - sum(item["reject_judge"] == "wrong" for item in index),
        "safety_hit": reject["safety_hit"] - sum(bool(item["reject_safety_hit"]) for item in index if item["safety_line"]),
    }
    table = {}
    for floor in floors:
        f = float(floor)
        c = dict(fixed)
        for item, p in zip(index, conf):
            accepted = f <= p <= 1.0
            judge = item["accept_judge"] if accepted else item["reject_judge"]
            c["correct"] += judge == "correct"
            c["wrong"] += judge == "wrong"
            if item["safety_line"]:
                c["safety_hit"] += bool(item["accept_safety_hit"] if accepted else item["reject_safety_hit"])
        table[floor] = c
    return table


def ceiling(index, summary):
    reject = summary["table"][summary["floors"][-1]]
    best = reject["correct"] - sum(item["reject_judge"] == "correct" for item in index)
    best += sum(item["accept_judge"] == "correct" or item["reject_judge"] == "correct" for item in index)
    return best


def device_rows(variant, shipped, unit_rows):
    import jax.numpy as jnp

    if variant == "proj":
        return jnp.asarray(pooled_features(shipped, unit_rows))
    return jnp.asarray(unit_rows)


def train(args, variant, shipped, rows_on_gpu, train_idx, train_y, train_w, val_idx, val_y, ckpt_dir):
    import jax
    import jax.numpy as jnp
    import optax
    from needle.model.quantize import cq_ste

    dim = 768
    if variant == "proj":
        init = {"proj": shipped["proj"].astype(np.float32), "bias": shipped["bias"].astype(np.float32)}

        def logits_fn(params, x):
            proj = cq_ste(params["proj"].reshape(1, -1), head_cact.HEAD_BITS, head_cact.GROUP).reshape(-1)
            return params["bias"][0] + x @ proj
    else:
        init = {name: shipped[name].astype(np.float32) for name in ("gain", "query", "row_bias", "proj", "bias")}

        def logits_fn(params, x):
            v = x * params["gain"][None, :, None]
            query = cq_ste(params["query"], head_cact.HEAD_BITS, head_cact.GROUP)
            u = jnp.einsum("brd,qd->bqr", v, query) / np.sqrt(dim) + params["row_bias"][None]
            w = jax.nn.softmax(u, axis=-1)
            pooled = jnp.einsum("bqr,brd->bqd", w, v).reshape(x.shape[0], -1)
            proj = cq_ste(params["proj"].reshape(1, -1), head_cact.HEAD_BITS, head_cact.GROUP).reshape(-1)
            return params["bias"][0] + pooled @ proj

    init_j = jax.tree.map(jnp.asarray, init)

    def loss_fn(params, x, y, w):
        bce = jnp.sum(optax.sigmoid_binary_cross_entropy(logits_fn(params, x), y) * w) / jnp.maximum(jnp.sum(w), 1e-6)
        drift = sum(jnp.sum((params[k] - init_j[k]) ** 2) for k in params)
        return bce + args.l2 * drift

    optimizer = optax.adam(args.lr)

    @jax.jit
    def step_fn(params, opt_state, x, y, w):
        loss, grads = jax.value_and_grad(loss_fn)(params, x, y, w)
        updates, opt_state = optimizer.update(grads, opt_state, params)
        return optax.apply_updates(params, updates), opt_state, loss

    @jax.jit
    def eval_logits(params, x):
        return logits_fn(params, x)

    def all_logits(params, idx):
        return np.concatenate([np.asarray(eval_logits(params, rows_on_gpu[jnp.asarray(idx[s:s + 1024])])) for s in range(0, len(idx), 1024)])

    def val_loss(params):
        z = all_logits(params, val_idx)
        y = val_y.astype(np.float64)
        return float(np.mean(np.maximum(z, 0) - z * y + np.log1p(np.exp(-np.abs(z))))), z

    params = init_j
    opt_state = optimizer.init(params)
    start_epoch = 0
    best = {"epoch": -1, "val_loss": float("inf"), "params": jax.tree.map(np.asarray, params)}
    stale = 0
    ckpt_dir.mkdir(parents=True, exist_ok=True)
    leaves, treedef = jax.tree_util.tree_flatten((params, opt_state))
    best_leaves, best_treedef = jax.tree_util.tree_flatten(best["params"])
    if args.resume:
        saved = sorted(ckpt_dir.glob("epoch-*.npz"))
        for path in reversed(saved):
            sha_file = Path(str(path) + ".sha256")
            if not sha_file.exists() or sha_file.read_text().split()[0] != sha256_file(path):
                continue
            data = np.load(path, allow_pickle=False)
            meta = json.loads(str(data["meta"]))
            if meta["variant"] != variant or meta["train_lines"] != len(train_y):
                continue
            params, opt_state = jax.tree_util.tree_unflatten(treedef, [jnp.asarray(data[f"s{i}"]) for i in range(len(leaves))])
            best = {"epoch": meta["best_epoch"], "val_loss": meta["best_val_loss"], "val_auc": meta.get("best_val_auc"),
                    "params": jax.tree_util.tree_unflatten(best_treedef, [np.asarray(data[f"b{i}"]) for i in range(len(best_leaves))])}
            start_epoch = meta["epoch"] + 1
            stale = meta["stale"]
            print(f"resume {path.name} epoch={meta['epoch']}", flush=True)
            break
    rng = np.random.default_rng(args.seed)
    for _ in range(start_epoch):
        rng.permutation(len(train_y))
    train_idx_dev = jnp.asarray(train_idx)
    train_y_dev = jnp.asarray(train_y.astype(np.float32))
    train_w_dev = jnp.asarray(train_w.astype(np.float32))
    history = []
    for epoch in range(start_epoch, args.epochs):
        if stale >= args.patience:
            break
        t0 = time.monotonic()
        order = rng.permutation(len(train_y))
        losses = []
        for s in range(0, len(order), args.batch):
            pos = jnp.asarray(order[s:s + args.batch])
            params, opt_state, loss = step_fn(params, opt_state, rows_on_gpu[train_idx_dev[pos]], train_y_dev[pos], train_w_dev[pos])
            losses.append(float(loss))
        vl, vz = val_loss(params)
        va = auc(vz, val_y)
        if vl < best["val_loss"] - 1e-6:
            best = {"epoch": epoch, "val_loss": vl, "val_auc": va, "params": jax.tree.map(np.asarray, params)}
            stale = 0
        else:
            stale += 1
        history.append({"epoch": epoch, "train_loss": float(np.mean(losses)), "val_loss": vl, "val_auc": va, "sec": round(time.monotonic() - t0, 2)})
        print(json.dumps(history[-1]), flush=True)
        if (epoch + 1) % args.save_every == 0 or stale >= args.patience or epoch + 1 == args.epochs:
            state_leaves = jax.tree_util.tree_leaves((params, opt_state))
            arrays = {f"s{i}": np.asarray(x) for i, x in enumerate(state_leaves)}
            arrays.update({f"b{i}": np.asarray(x) for i, x in enumerate(jax.tree_util.tree_leaves(best["params"]))})
            arrays["meta"] = np.asarray(json.dumps({"variant": variant, "epoch": epoch, "best_epoch": best["epoch"],
                                                    "best_val_loss": best["val_loss"], "best_val_auc": best.get("val_auc"),
                                                    "stale": stale, "train_lines": int(len(train_y))}))
            save_npz_atomic(ckpt_dir / f"epoch-{epoch:04d}.npz", arrays)
    fitted = {k: np.asarray(v, dtype=np.float32) for k, v in best["params"].items()}
    return fitted, best, history


def pick_is_right(features_dir, index):
    summary = json.loads((Path(features_dir) / "train" / "summary.json").read_text(encoding="utf-8"))
    rows = {}
    for line in open(summary["rows"], encoding="utf-8"):
        r = json.loads(line)
        rows[r["id"]] = r
    return np.array([item["pick"] in score.acceptable(rows[item["id"]]) for item in index])


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--features", default="")
    ap.add_argument("--cact", required=True)
    ap.add_argument("--variant", choices=["decode", "proj", "post"], required=True)
    ap.add_argument("--out-dir", required=True)
    ap.add_argument("--epochs", type=int, default=400)
    ap.add_argument("--patience", type=int, default=25)
    ap.add_argument("--batch", type=int, default=256)
    ap.add_argument("--lr", type=float, default=1e-3)
    ap.add_argument("--l2", type=float, default=1e-4)
    ap.add_argument("--seed", type=int, default=0)
    ap.add_argument("--save-every", type=int, default=5)
    ap.add_argument("--resume", action="store_true")
    args = ap.parse_args()

    out = Path(args.out_dir)
    out.mkdir(parents=True, exist_ok=True)
    shipped, levels, _ = head_cact.read_head(args.cact)
    if args.variant == "decode":
        save_npz_atomic(out / "head.npz", {"bias": np.asarray([DECODE_ONLY_BIAS], dtype=np.float32)})
        write_text_atomic(out / "fit_summary.json", json.dumps({"variant": "decode", "bias": DECODE_ONLY_BIAS}, indent=2) + "\n")
        return
    if (out / "head.npz").exists() and (out / "fit_summary.json").exists():
        print((out / "fit_summary.json").read_text(encoding="utf-8"))
        return

    index, unit_rows, _ = load_split(args.features, "train", shipped["gain"])
    values = np.array([accept_value(item) for item in index])
    pick_ok = pick_is_right(args.features, index)
    held = validation_groups(index)
    is_val = np.array([item["group"] in held for item in index])
    labelled = values != 0
    labels = np.where(labelled, values > 0, pick_ok).astype(np.int32)
    val_mask = labelled & is_val
    rows_on_gpu = device_rows(args.variant, shipped, unit_rows)
    del unit_rows
    fits = []
    for neutral_weight in NEUTRAL_WEIGHTS:
        weights = np.where(labelled, 1.0, neutral_weight)
        train_mask = ~is_val & (weights > 0)
        tag = f"neutral-{neutral_weight:g}"
        fitted, best, history = train(args, args.variant, shipped, rows_on_gpu, np.flatnonzero(train_mask), labels[train_mask],
                                      weights[train_mask], np.flatnonzero(val_mask), labels[val_mask], out / "ckpt" / tag)
        fits.append({"neutral_weight": neutral_weight, "fit_lines": int(train_mask.sum()), "best_epoch": best["epoch"],
                     "best_val_loss": best["val_loss"], "best_val_auc": best.get("val_auc"), "epochs_run": len(history),
                     "fitted": fitted, "history": history})
        save_npz_atomic(out / f"head-{tag}.npz", fitted)
    chosen = max(fits, key=lambda f: (f["best_val_auc"] or 0.0, -f["neutral_weight"]))
    del rows_on_gpu

    fitted = chosen["fitted"]
    save_npz_atomic(out / "head.npz", fitted)
    deployed = head_cact.deployed_head(shipped, fitted, levels)

    dev_index, dev_rows, dev_summary = load_split(args.features, "dev", shipped["gain"])
    shipped_logits = numpy_logits(shipped, dev_rows)
    frozen_gap = float(np.max(np.abs(1.0 / (1.0 + np.exp(-shipped_logits)) - np.array([item["head"] for item in dev_index]))))
    dev_logits = numpy_logits(deployed, dev_rows)
    dev_head = 1.0 / (1.0 + np.exp(-dev_logits))
    dev_conf = np.minimum(dev_head, np.array([item["decode"] for item in dev_index]))
    dev_values = np.array([accept_value(item) for item in dev_index])
    dev_keep = dev_values != 0
    floors = [f for f in dev_summary["floors"] if f not in ("0", "1.01")]
    summary = {
        "variant": args.variant,
        "cact": args.cact,
        "cact_sha256": sha256_file(args.cact),
        "features": args.features,
        "train_records": len(index),
        "train_labelled": int(labelled.sum()),
        "train_positive": int(labels[labelled].sum()),
        "train_neutral_pick_right": int(pick_ok[~labelled].sum()),
        "validation_lines": int(val_mask.sum()),
        "validation_groups": len(held),
        "neutral_weight_fits": [{k: v for k, v in f.items() if k not in ("fitted", "history")} for f in fits],
        "chosen_neutral_weight": chosen["neutral_weight"],
        "settings": {"lr": args.lr, "l2": args.l2, "batch": args.batch, "patience": args.patience, "seed": args.seed},
        "dev_records": len(dev_index),
        "dev_labelled": int(dev_keep.sum()),
        "dev_auc_shipped_head": auc(shipped_logits[dev_keep], (dev_values[dev_keep] > 0).astype(np.int32)),
        "dev_auc_fitted_head": auc(dev_logits[dev_keep], (dev_values[dev_keep] > 0).astype(np.int32)),
        "dev_shipped_head_max_gap_to_csharp": frozen_gap,
        "dev_ceiling_correct": ceiling(dev_index, dev_summary),
        "dev_simulated": simulate(dev_index, dev_conf, dev_summary, floors),
        "history": {f"neutral-{f['neutral_weight']:g}": f["history"] for f in fits},
    }
    np.save(out / "dev_predicted_head.npy", dev_head)
    write_text_atomic(out / "fit_summary.json", json.dumps(summary, indent=2) + "\n")
    print(json.dumps({k: v for k, v in summary.items() if k not in ("history", "dev_simulated")}))


if __name__ == "__main__":
    main()
