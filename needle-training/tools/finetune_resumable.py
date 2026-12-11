"""`needle finetune` that saves a resumable checkpoint every few hundred steps and can pick up from the last one.

The training loop is the library's `finetune_local` (cactus-needle 3.2.10) with three additions: every `--save-every`
steps, and after the last step, it writes `step-NNNNNN.npz` (LoRA, full optimizer state, step, run settings) into
`--checkpoint-dir`; `--resume` continues from the newest of those, rebuilding the data order from the seed; and the
adapter is written before the held-out scoring, so a runtime lost while scoring keeps it. `--shipped-bits` trains at
the shipped 2-bit widths (finetune_shipped_bits.py); without it the run trains W4 like plain `needle finetune`.

usage: same arguments as `needle finetune`, plus --save-every N, --resume, --shipped-bits, --stop-after N
  python3 finetune_resumable.py train.jsonl --checkpoint base.safetensors --checkpoint-dir ckpt --resume ...
"""
import argparse
import glob
import hashlib
import json
import os
import sys

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
OPTIONS = argparse.Namespace(save_every=400, resume=False, stop_after=0, mode="w4", skip_val=False)


def sha256_of(path):
    h = hashlib.sha256()
    with open(path, "rb") as f:
        for chunk in iter(lambda: f.read(1 << 20), b""):
            h.update(chunk)
    return h.hexdigest()


def latest_checkpoint(folder):
    found = sorted(glob.glob(os.path.join(folder, "step-*.npz")))
    return found[-1] if found else None


def save_checkpoint(folder, step, lora, opt_state, meta):
    import jax
    os.makedirs(folder, exist_ok=True)
    arrays = {}
    for prefix, tree in (("l", lora), ("o", opt_state)):
        for i, leaf in enumerate(jax.tree_util.tree_leaves(tree)):
            arrays[f"{prefix}{i}"] = np.asarray(leaf)
    arrays["meta"] = np.asarray(json.dumps(dict(meta, step=step)))
    final = os.path.join(folder, f"step-{step:06d}.npz")
    tmp = os.path.join(folder, f".step-{step:06d}.npz.tmp")
    with open(tmp, "wb") as f:
        np.savez(f, **arrays)
        f.flush()
        os.fsync(f.fileno())
    os.replace(tmp, final)
    return final


def load_state(path, lora, opt_state, meta):
    import jax
    import jax.numpy as jnp
    data = np.load(path)
    saved = json.loads(str(data["meta"]))
    for key, value in meta.items():
        if saved.get(key) != value:
            raise SystemExit(f"{path} is from another run: {key} is {saved.get(key)!r}, this run has {value!r}")
    trees = []
    for prefix, tree in (("l", lora), ("o", opt_state)):
        leaves, treedef = jax.tree_util.tree_flatten(tree)
        keys = sorted((k for k in data.files if k[0] == prefix and k[1:].isdigit()), key=lambda k: int(k[1:]))
        if len(keys) != len(leaves):
            raise SystemExit(f"{path} holds {len(keys)} '{prefix}' arrays, this run has {len(leaves)}")
        restored = []
        for k, leaf in zip(keys, leaves):
            a = data[k]
            if a.shape != leaf.shape or a.dtype != leaf.dtype:
                raise SystemExit(f"{path}: {k} is {a.shape} {a.dtype}, this run has {leaf.shape} {leaf.dtype}")
            restored.append(jnp.asarray(a))
        trees.append(jax.tree_util.tree_unflatten(treedef, restored))
    return trees[0], trees[1], int(saved["step"])


def finetune_resumable(args, progress=None):
    import jax
    import jax.numpy as jnp
    import optax
    from needle.model.run import load_checkpoint
    from needle.model.architecture import SimpleAttentionNetwork
    from needle.model.quantize import configure_deploy, cq_ste_params, WEIGHT_BITS
    from needle.model.finetune import (DEFAULT_BASE, augment_jsonl, get_tokenizer, fit_max_len, load_jsonl,
                                       lora_target_paths, _training_rng, init_lora, merge_lora, _score_quantised,
                                       write_adapter)

    def emit(msg):
        print(msg, flush=True)
        if progress:
            progress(msg)

    base_path = args.checkpoint or DEFAULT_BASE
    data_path = args.jsonl_path
    if getattr(args, "generate", 0):
        data_path = augment_jsonl(data_path, args.generate, model=getattr(args, "model", None),
                                  workers=getattr(args, "workers", 8))

    params, config = load_checkpoint(base_path)
    config.dtype = "float32"
    params = jax.tree.map(lambda a: np.asarray(a).astype(np.float32), params)
    backend = jax.default_backend().lower()
    if backend == "metal":
        config.flash = False
        config.remat = False
        config.scan_unroll = config.num_layers
    params = jax.device_put(params)
    emit(f"  {'backend':<9} {backend}  float32")
    emit(f"  {'depth':<9} {config.num_layers} layers")
    tokenizer = get_tokenizer(config.vocab_size)
    max_len = fit_max_len(data_path, tokenizer, args.max_len)
    seqs, masks = load_jsonl(data_path, tokenizer, max_len)
    if len(seqs) == 0:
        raise SystemExit("no usable examples in " + data_path)
    emit(f"  {'data':<9} {len(seqs)} examples  seq_len {max_len}  cap {args.max_len}")

    model = SimpleAttentionNetwork(config)
    configure_deploy(act_bits=getattr(config, "act_bits", 8),
                     kv_bits=getattr(config, "kv_bits", 8))
    emit(f"  {'numerics':<9} CQ W{WEIGHT_BITS} STE + A8 (matches export)")
    paths = lora_target_paths(params)
    scale = args.lora_alpha / args.lora_rank
    seed = int(getattr(args, "seed", 0))
    rng = _training_rng(seed)
    lora = init_lora(params, paths, args.lora_rank, jax.random.PRNGKey(seed))
    emit(f"  {'lora':<9} rank {args.lora_rank}  alpha {args.lora_alpha:g}  {len(paths)} weight groups")

    n_val = min(int(len(seqs) * getattr(args, "val_split", 0.1)), len(seqs) - 1)
    if n_val > 0:
        order = rng.permutation(len(seqs))
        seqs, masks = seqs[order], masks[order]
        val_seqs, val_masks = seqs[:n_val], masks[:n_val]
        seqs, masks = seqs[n_val:], masks[n_val:]
        emit(f"  {'holdout':<9} {n_val} examples for validation")

    batch, count = args.batch_size, len(seqs)
    steps_per_epoch = -(-count // batch)
    total_steps = args.epochs * steps_per_epoch
    warmup = min(max(1, total_steps // 20), total_steps - 1)
    schedule = optax.warmup_cosine_decay_schedule(
        init_value=0.0, peak_value=args.lr,
        warmup_steps=warmup, decay_steps=total_steps)
    optimizer = optax.chain(optax.clip_by_global_norm(1.0), optax.adamw(schedule))
    opt_state = optimizer.init(lora)
    emit(f"  {'schedule':<9} {total_steps} steps  warmup {warmup}  cosine decay  clip 1.0  (compiling...)")

    meta = {"mode": OPTIONS.mode, "data": sha256_of(data_path), "base": sha256_of(base_path),
            "rank": args.lora_rank, "alpha": float(args.lora_alpha), "lr": float(args.lr), "batch": batch,
            "epochs": args.epochs, "seed": seed, "max_len": int(max_len), "count": int(count),
            "n_val": int(n_val), "total_steps": total_steps}
    resumed = 0
    if OPTIONS.resume:
        found = latest_checkpoint(args.checkpoint_dir)
        if found:
            lora, opt_state, resumed = load_state(found, lora, opt_state, meta)
            emit(f"  {'resume':<9} {os.path.basename(found)}  step {resumed}/{total_steps}")

    def loss_fn(lora, ids, mask):
        merged = cq_ste_params(merge_lora(params, lora, scale), WEIGHT_BITS)
        logits = model.apply({"params": merged}, ids, quant=True)
        logits, targets, mask = logits[:, :-1], ids[:, 1:], mask[:, 1:]
        ce = optax.softmax_cross_entropy_with_integer_labels(logits, targets)
        return (ce * mask).sum() / jnp.maximum(mask.sum(), 1.0)

    @jax.jit
    def train_step(lora, opt_state, ids, mask):
        loss, grads = jax.value_and_grad(loss_fn)(lora, ids, mask)
        updates, opt_state = optimizer.update(grads, opt_state, lora)
        return optax.apply_updates(lora, updates), opt_state, loss

    eval_step = jax.jit(loss_fn)

    every = max(1, total_steps // 50)
    step_i = 0
    for epoch in range(args.epochs):
        order = rng.permutation(count)
        last = 0.0
        if (epoch + 1) * steps_per_epoch < resumed:
            step_i += steps_per_epoch
            continue
        for start in range(0, count, batch):
            if step_i < resumed:
                step_i += 1
                last = float("nan")
                continue
            idx = order[start:start + batch]
            lora, opt_state, loss = train_step(lora, opt_state,
                                               jnp.asarray(seqs[idx]), jnp.asarray(masks[idx]))
            last = float(loss)
            step_i += 1
            if step_i % every == 0:
                emit(f"  {'step':<9} {step_i}/{total_steps}  loss {last:.4f}")
            if step_i % OPTIONS.save_every == 0 or step_i == total_steps or step_i == OPTIONS.stop_after:
                saved = save_checkpoint(args.checkpoint_dir, step_i, lora, opt_state, meta)
                emit(f"  {'saved':<9} {saved}")
            if step_i == OPTIONS.stop_after:
                emit(f"  {'stopped':<9} after step {step_i}; --resume continues from here")
                return
        if epoch == args.epochs - 1:
            os.makedirs(args.checkpoint_dir, exist_ok=True)
            out = args.out or os.path.join(args.checkpoint_dir, "needle_lora.safetensors")
            write_adapter(out, {
                "lora": {"/".join(p): {"A": np.asarray(v["A"]), "B": np.asarray(v["B"])}
                         for p, v in lora.items()},
                "scale": float(scale),
                "base": base_path,
                "rank": args.lora_rank,
                "seed": seed,
            })
            emit(f"  {'wrote':<9} {out}")
        if n_val > 0 and not OPTIONS.skip_val:
            val = np.mean([float(eval_step(lora, jnp.asarray(val_seqs[i:i + batch]),
                                           jnp.asarray(val_masks[i:i + batch])))
                           for i in range(0, n_val, batch)])
            emit(f"  {'epoch':<9} {epoch + 1}/{args.epochs}  loss {last:.4f}  val {val:.4f}")
        else:
            emit(f"  {'epoch':<9} {epoch + 1}/{args.epochs}  loss {last:.4f}")

    if n_val > 0 and not OPTIONS.skip_val and getattr(args, "score", True):
        correct, total = _score_quantised(model, params, lora, scale, tokenizer,
                                          data_path, n_val, rng_seed=seed)
        if total:
            emit(f"  {'accuracy':<9} {correct}/{total} held-out calls exact, scored on the "
                 f"W{WEIGHT_BITS} weights the archive ships")

    print(f"  {'adapter':<9} {out}")
    print(f"  {'next':<9} needle build {base_path} --lora {out}")
    print(f"  {'note':<9} local tuning leaves the confidence head untrained; needle build drops it and confidence reports None")


def main():
    ap = argparse.ArgumentParser(add_help=False, allow_abbrev=False)
    ap.add_argument("--save-every", type=int, default=400)
    ap.add_argument("--resume", action="store_true")
    ap.add_argument("--stop-after", type=int, default=0)
    ap.add_argument("--shipped-bits", action="store_true")
    ap.add_argument("--skip-val", action="store_true")
    known, rest = ap.parse_known_args()
    OPTIONS.save_every, OPTIONS.resume, OPTIONS.stop_after = known.save_every, known.resume, known.stop_after
    OPTIONS.skip_val = known.skip_val
    OPTIONS.mode = "2bit" if known.shipped_bits else "w4"
    if known.shipped_bits:
        sys.path.insert(0, HERE)
        import finetune_shipped_bits
        finetune_shipped_bits.patch()
    from needle.model import finetune
    finetune.finetune_local = finetune_resumable
    from needle.cli import main as needle_main
    sys.argv = ["needle", "finetune", *rest]
    sys.exit(needle_main())


if __name__ == "__main__":
    main()
