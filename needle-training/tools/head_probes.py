import argparse
import json
import os
import sys
from pathlib import Path

import numpy as np

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))
import head_cact

THINK_END = 7
TOOLS_END = 9
TOOL_CALL = 10
TOOL_CALL_END = 11
IM_END = 5
TARGETS = ("tool_call", "call", "think_end", "utterance")
PROBE_STEPS = 400
PROBE_LR = 0.05
PROBE_PENALTY = 1e-3


def design_example(render, row, name, args):
    arguments = json.loads(args) if args else {}
    value = arguments.get("answer")
    reasoning = f"The caller answers the question: {value.replace('_', ' ')}." if value else render.DESC[name]
    return {
        "system": render.DESIGN["system"].replace("{question}", render.LINES[row["q"]]),
        "query": render.DESIGN["query"].replace("{question}", render.LINES[row["q"]]).replace("{text}", row["text"]),
        "tools": render.DESIGN["merged"][row["q"]]["tools"],
        "answers": [{"name": name, "arguments": arguments}],
        "reasoning": reasoning,
    }


def target_masks(ids):
    masks = {name: np.zeros(len(ids), dtype=bool) for name in TARGETS}
    ids = list(ids)
    tools_end = ids.index(TOOLS_END)
    user_end = ids.index(IM_END, tools_end)
    masks["utterance"][tools_end + 1:user_end] = True
    call = ids.index(TOOL_CALL)
    masks["tool_call"][call] = True
    masks["call"][call + 1:ids.index(TOOL_CALL_END, call)] = True
    masks["think_end"][ids.index(THINK_END)] = True
    return masks


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--base", default="/home/os/train/needle/checkpoints/needle3-from-cact.safetensors")
    ap.add_argument("--adapter", required=True)
    ap.add_argument("--features", required=True)
    ap.add_argument("--cact", required=True)
    ap.add_argument("--out-cact", required=True)
    ap.add_argument("--sample", type=int, default=384)
    ap.add_argument("--batch", type=int, default=16)
    ap.add_argument("--seed", type=int, default=0)
    ap.add_argument("--calibration", type=int, default=96)
    args = ap.parse_args()

    import jax
    import jax.numpy as jnp
    import render
    from needle.model import quantize as qz
    from needle.model.architecture import SimpleAttentionNetwork
    from needle.model.checkpoints import read_adapter
    from needle.model.finetune import BOS_ID, EOS_ID, get_tokenizer, merge_lora, render_example
    from needle.model.run import load_checkpoint
    from needle.model.tokenizer import PAD_ID

    train_dir = Path(args.features) / "train"
    summary = json.loads((train_dir / "summary.json").read_text(encoding="utf-8"))
    rows = {}
    for line in open(summary["rows"], encoding="utf-8"):
        r = json.loads(line)
        rows[r["id"]] = r
    calls = {}
    for shard in range(summary["shards"]):
        for line in open(train_dir / f"shard{shard:02d}.jsonl", encoding="utf-8"):
            d = json.loads(line)
            calls[(shard, d["record"])] = (d["id"], d["name"], d["args"])
    index = [json.loads(l) for l in open(train_dir / "index.jsonl", encoding="utf-8")]
    rng = np.random.default_rng(args.seed)
    chosen = rng.choice(len(index), size=min(args.sample, len(index)), replace=False)

    tokenizer = get_tokenizer(8192)
    sequences = []
    for i in chosen:
        item = index[i]
        line_id, name, call_args = calls[(item["shard"], item["record"])]
        prompt, target = render_example(design_example(render, rows[line_id], name, call_args))
        ids = [BOS_ID] + tokenizer.encode(prompt) + tokenizer.encode(target) + [EOS_ID]
        sequences.append((np.asarray(ids, dtype=np.int32), target_masks(ids)))

    params, config = load_checkpoint(args.base)
    adapter = read_adapter(args.adapter)
    lora = {tuple(k.split("/")): {"A": jnp.asarray(v["A"]), "B": jnp.asarray(v["B"])} for k, v in adapter["lora"].items()}
    params = merge_lora(params, lora, adapter["scale"])
    qz.configure_deploy(act_bits=getattr(config, "act_bits", 8), kv_bits=getattr(config, "kv_bits", 8))
    merged = qz.cq_ste_params(params, qz.WEIGHT_BITS)
    model = SimpleAttentionNetwork(config)

    @jax.jit
    def cells_of(tokens):
        return model.apply({"params": merged}, tokens, quant=True, method=SimpleAttentionNetwork.hidden_cells)

    layer_rows = None
    dim = None
    total = None
    count = 0
    target_sum = {}
    target_count = {name: 0 for name in TARGETS}
    kept = []
    for start in range(0, len(sequences), args.batch):
        batch = sequences[start:start + args.batch]
        width = max(len(ids) for ids, _ in batch)
        width = (width + 63) // 64 * 64
        tokens = np.full((len(batch), width), PAD_ID, dtype=np.int32)
        for b, (ids, _) in enumerate(batch):
            tokens[b, :len(ids)] = ids
        cells = np.asarray(cells_of(jnp.asarray(tokens)), dtype=np.float32)
        if total is None:
            layer_rows, dim = cells.shape[2], cells.shape[3]
            total = np.zeros((layer_rows, dim), dtype=np.float64)
            target_sum = {name: np.zeros((layer_rows, dim), dtype=np.float64) for name in TARGETS}
        for b, (ids, masks) in enumerate(batch):
            c = cells[b, :len(ids)]
            total += c.sum(0)
            count += len(ids)
            for name in TARGETS:
                target_sum[name] += c[masks[name]].sum(0)
                target_count[name] += int(masks[name].sum())
            if len(kept) < args.calibration:
                kept.append((c.copy(), masks))
        print(f"cells {min(start + args.batch, len(sequences))}/{len(sequences)}", flush=True)

    mean_all = total / count
    directions = {}
    for name in TARGETS:
        diff = target_sum[name] / target_count[name] - mean_all
        directions[name] = diff / np.linalg.norm(diff, axis=-1, keepdims=True)

    import optax

    width = max(len(c) for c, _ in kept)
    valid = np.zeros((len(kept), width), dtype=bool)
    for k, (c, _) in enumerate(kept):
        valid[k, :len(c)] = True
    valid_j = jnp.asarray(valid)

    def share_loss(q, x, target):
        scores = jnp.einsum("ktd,d->kt", x, q) / np.sqrt(dim)
        every = jax.nn.logsumexp(jnp.where(valid_j, scores, -jnp.inf), axis=-1)
        hit = jax.nn.logsumexp(jnp.where(target, scores, -jnp.inf), axis=-1)
        return jnp.mean(every - hit) + PROBE_PENALTY * jnp.sum(q * q) / dim

    optimizer = optax.adam(PROBE_LR)

    @jax.jit
    def fit_probe(q, x, target):
        state = optimizer.init(q)

        def body(carry, _):
            q, state = carry
            loss, grad = jax.value_and_grad(share_loss)(q, x, target)
            updates, state = optimizer.update(grad, state, q)
            return (optax.apply_updates(q, updates), state), loss

        (q, _), losses = jax.lax.scan(body, (q, state), None, length=PROBE_STEPS)
        scores = jnp.einsum("ktd,d->kt", x, q) / np.sqrt(dim)
        weights = jax.nn.softmax(jnp.where(valid_j, scores, -jnp.inf), axis=-1)
        return q, jnp.sum(jnp.where(target, weights, 0.0), axis=-1), losses[-1]

    design = {}
    new_probes = np.zeros((layer_rows, len(TARGETS), dim), dtype=np.float32)
    for layer in range(layer_rows):
        x = np.zeros((len(kept), width, dim), dtype=np.float32)
        for k, (c, _) in enumerate(kept):
            x[k, :len(c)] = c[:, layer]
        scale = float(np.median(np.sqrt(np.mean(x[valid] ** 2, axis=-1))))
        x_j = jnp.asarray(x / scale)
        for j, name in enumerate(TARGETS):
            target = np.zeros((len(kept), width), dtype=bool)
            for k, (_, masks) in enumerate(kept):
                target[k, :len(masks[name])] = masks[name]
            q0 = jnp.asarray(directions[name][layer] * np.sqrt(dim), dtype=jnp.float32)
            q, shares, loss = fit_probe(q0, x_j, jnp.asarray(target))
            new_probes[layer, j] = np.asarray(q, dtype=np.float32) / scale
            design[f"{name}/{layer}"] = {"median_share": round(float(np.median(np.asarray(shares))), 4),
                                         "min_share": round(float(np.min(np.asarray(shares))), 4),
                                         "loss": round(float(loss), 4), "norm": round(float(np.linalg.norm(new_probes[layer, j])), 4)}
        print(f"probes row {layer}: " + ", ".join(f"{n}={design[f'{n}/{layer}']['median_share']}" for n in TARGETS), flush=True)

    shipped, _, _ = head_cact.read_head(args.cact)
    old_k = shipped["probes"].shape[0] // layer_rows
    k = old_k + len(TARGETS)
    probes = np.concatenate([shipped["probes"].reshape(layer_rows, old_k, dim), new_probes], axis=1).reshape(layer_rows * k, dim)
    gain = np.concatenate([shipped["gain"].reshape(layer_rows, old_k), np.ones((layer_rows, len(TARGETS)), dtype=np.float32)], axis=1)
    queries = shipped["query"].shape[0]
    row_bias = np.concatenate([shipped["row_bias"].reshape(queries, layer_rows, old_k),
                               np.zeros((queries, layer_rows, len(TARGETS)), dtype=np.float32)], axis=2)
    digest = head_cact.write_head(args.cact, args.out_cact, {"probes": probes, "gain": gain, "row_bias": row_bias})
    report = {
        "cact": args.cact,
        "adapter": args.adapter,
        "out_cact": args.out_cact,
        "out_cact_sha256": digest,
        "sample": len(sequences),
        "tokens": count,
        "target_tokens": target_count,
        "probes_per_row": k,
        "design": design,
    }
    Path(str(args.out_cact) + ".design.json").write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
    print(json.dumps({k2: v for k2, v in report.items() if k2 != "design"}))


if __name__ == "__main__":
    main()
