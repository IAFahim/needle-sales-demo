"""Rebuild a float Whistle training checkpoint from the shipped whistle.cact.

`needle whistle finetune` wants checkpoints/whistle.safetensors and downloads it from Hugging Face. Where Hugging Face
is out of reach, this rebuilds it from the published archive (the same file the C# runtime pins, sha256 b6e02f04...).
Quantized projections are dequantized, so the LoRA adapts exactly the weights the runtime computes with; FP16 norms,
gates and Hadamard diagonals come back unchanged.

How the tensor order is found: every parameter is filled with its own element indices (float64), the package's own
exporter is run on that with quantization switched off, and each exported tensor then says which parameter elements
it came from, transposes and reshapes included. The archive's tensors are scattered back through those indices, so no
hand-written layout can drift from the exporter.

usage: python3 cact_to_whistle_checkpoint.py whistle.cact out.safetensors
needs: cactus-needle[train]
"""
import sys

import numpy as np


def main(src, dst):
    import jax
    import jax.numpy as jnp
    from flax.traverse_util import flatten_dict, unflatten_dict
    from needle.model import export
    from needle.model.checkpoints import write_checkpoint
    from needle.model.run import CHECKPOINT_FORMAT_VERSION
    from needle.model.whistle import Whistle, WhistleConfig

    meta, tensors = export.read_export(src)
    cfg = WhistleConfig()
    if meta["vocab_size"] != cfg.vocab or meta["num_layers"] != cfg.dec_layers or meta["d_model"] != cfg.dim:
        raise SystemExit(f"{src} geometry differs from the default WhistleConfig: {meta}")
    model = Whistle(replace_cfg(cfg))
    wav = jnp.zeros((1, 16000), jnp.float32)
    shapes = jax.eval_shape(lambda: model.init(jax.random.PRNGKey(0), wav, jnp.array([16000]),
                                               jnp.zeros((1, 8), jnp.int32)))["params"]
    flat_shapes = flatten_dict(jax.tree_util.tree_map(lambda s: tuple(s.shape), shapes,
                                                      is_leaf=lambda x: hasattr(x, "shape")))
    keys = list(flat_shapes)
    offsets, total = {}, 0
    index_flat = {}
    for k in keys:
        n = int(np.prod(flat_shapes[k], dtype=np.int64))
        index_flat[k] = np.arange(total, total + n, dtype=np.float64).reshape(flat_shapes[k])
        offsets[k] = (total, n)
        total += n
    index_params = unflatten_dict(index_flat)

    recorded = []

    class Rec:
        def __init__(self, name, arr):
            self.name, self.arr = name, arr

    orig_q, orig_fp16, orig_tensor = export._q, export._fp16, export._Tensor
    export._q = lambda name, mat, bits, group: Rec(name, np.asarray(mat, np.float64))
    export._fp16 = lambda name, arr: Rec(name, np.asarray(arr, np.float64))
    try:
        order = export._tensors(index_params, cfg.needle(), 4, 128, audio=cfg)
    finally:
        export._q, export._fp16, export._Tensor = orig_q, orig_fp16, orig_tensor

    values = np.full(total, np.nan, np.float32)
    if len(order) != len([t for t in tensors if not isinstance(t, (bytes, bytearray))]):
        raise SystemExit(f"tensor count differs: exporter {len(order)}, archive {len(tensors)}")
    for rec, real in zip(order, tensors):
        if not isinstance(rec, Rec):
            continue  # constants: audio manifest, Hadamard permutations, mel matrix
        real = np.asarray(real, np.float32)
        if rec.arr.shape != real.shape:
            raise SystemExit(f"{rec.name}: exporter shape {rec.arr.shape}, archive {real.shape}")
        values[rec.arr.ravel().astype(np.int64)] = real.ravel()
    flat = {}
    missing = []
    for k in keys:
        start, n = offsets[k]
        v = values[start:start + n]
        if np.isnan(v).any():
            missing.append("/".join(k))
        flat[k] = v.reshape(flat_shapes[k])
    if missing:
        raise SystemExit(f"parameters with no source in the archive: {missing[:8]}")
    config = {k: getattr(cfg, k) for k in cfg.__dataclass_fields__}
    write_checkpoint(dst, {"format_version": CHECKPOINT_FORMAT_VERSION, "config": config,
                           "params": unflatten_dict(flat), "run": {"source": "dequantized from " + src}})
    print(f"wrote {dst}: {total / 1e6:.1f}M weights from {len(order)} archive tensors")


def replace_cfg(cfg):
    from dataclasses import replace
    return replace(cfg, flash=False, remat=False)


if __name__ == "__main__":
    main(sys.argv[1], sys.argv[2])
