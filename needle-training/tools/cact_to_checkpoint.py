"""Rebuild a float Needle 3 training checkpoint from the shipped needle3.cact.

Only needed where Hugging Face (and so `needle download needle3.safetensors`) is out of reach. The shipped archive holds
2-bit CQ projections (4-bit embedding and mHC); dequantizing them gives exactly the weights the runtime computes with,
so a LoRA trained on top of them adapts the model that ships. Norms, Hadamard-MLP diagonals and gates are FP16 in the
archive and come back unchanged. The confidence head is left out: `needle build --lora` drops it anyway.

Where the real needle3.safetensors is available (Fahim's machine), use that instead; it is the full-precision base.

usage: python3 cact_to_checkpoint.py needle3.cact out.safetensors
needs: cactus-needle[train] (its architecture and export modules define the tensor order).
"""
import sys

import numpy as np


def main(src, dst):
    import jax
    import jax.numpy as jnp
    from flax.traverse_util import flatten_dict, unflatten_dict
    from needle.model.architecture import SimpleAttentionNetwork, TransformerConfig, _hada_perms
    from needle.model.checkpoints import write_checkpoint
    from needle.model.export import read_export
    from needle.model.run import CHECKPOINT_FORMAT_VERSION

    meta, tensors = read_export(src)
    tables = meta["num_engram_tables"]
    orders = meta["engram_orders"]
    cfg = TransformerConfig(
        vocab_size=meta["vocab_size"], out_vocab=meta["out_vocab"], d_model=meta["d_model"],
        num_heads=meta["num_heads"], num_kv_heads=meta["num_kv_heads"], num_layers=meta["num_layers"],
        qk_head_dim=meta["qk_head_dim"], v_head_dim=meta["v_head_dim"], max_seq_len=meta["max_seq_len"],
        mhc_lanes=meta["mhc_lanes"], sliding_window=meta["sliding_window"], global_layers=meta["global_layers"],
        qkv_conv_taps=meta["qkv_conv_taps"], engram_slots=meta["engram_slots"],
        engram_heads=tables // len(orders), engram_seed_heads=meta["engram_seed_heads"],
        engram_orders=orders, engram_layers=meta["engram_layers"], rope_theta=meta["rope_theta"],
        kv_window=meta["kv_window"], kv_bits=meta["kv_bits"])
    model = SimpleAttentionNetwork(cfg)
    shapes = jax.eval_shape(lambda: model.init(jax.random.PRNGKey(0), jnp.zeros((1, 8), jnp.int32)))["params"]
    flat_shapes = flatten_dict(jax.tree_util.tree_map(lambda s: s.shape, shapes, is_leaf=lambda x: hasattr(x, "shape")))

    it = iter(tensors)
    flat = {}

    def put(path, value, stacked_index=None):
        value = np.asarray(value, np.float32)
        if stacked_index is None:
            flat[path] = value.reshape(flat_shapes[path])
        else:
            if path not in flat:
                flat[path] = np.zeros(flat_shapes[path], np.float32)
            flat[path][stacked_index] = value.reshape(flat_shapes[path][1:])

    put(("embedding", "embedding"), next(it))
    B = ("stack", "layers", "block")
    SA, HA = B + ("self_attn",), B + ("hadamard_mlp",)
    for i in range(cfg.num_layers):
        put(B + ("ZCRMSNorm_0", "scale"), next(it), i)
        for p in ("q_proj", "k_proj", "v_proj"):
            put(SA + (p, "kernel"), next(it).T, i)
        if cfg.qkv_conv_taps:
            for p in ("q_taps", "k_taps", "v_taps"):
                put(SA + (p,), next(it), i)
        put(SA + ("q_norm", "scale"), next(it), i)
        put(SA + ("k_norm", "scale"), next(it), i)
        put(SA + ("gate_proj", "kernel"), next(it).T, i)
        put(SA + ("out_proj", "kernel"), next(it).T, i)
        put(B + ("post_attn_norm", "scale"), next(it), i)
        put(B + ("attn_gate",), next(it), i)
        put(B + ("pre_hada_norm", "scale"), next(it), i)
        for p in ("d1", "d2", "b2", "d3", "d4", "w1a", "w1b", "w2a", "w2b", "w3a", "w3b", "cond_v", "cond_u"):
            put(HA + (p,), next(it), i)
    for name in ("mhc_a_pre", "mhc_a_post", "mhc_a_res", "mhc_b_pre", "mhc_b_post", "mhc_b_res"):
        put(("stack", name), next(it))
    for name in ("mhc_phi_pre", "mhc_phi_post", "mhc_phi_res"):
        L, nC, lanes = flat_shapes[("stack", name)]
        put(("stack", name), next(it).reshape(L, lanes, nC).transpose(0, 2, 1))
    hada_n = 1 << (cfg.d_model - 1).bit_length()
    p1, p2 = _hada_perms(hada_n, False)
    got1, got2 = next(it), next(it)
    assert np.array_equal(np.asarray(got1), np.asarray(p1, np.float32)), "hadamard permutation differs"
    assert np.array_equal(np.asarray(got2), np.asarray(p2, np.float32)), "hadamard permutation differs"
    for s in range(len(cfg.engram_layers)):
        put((f"engrams_{s}", "embedding"), next(it))
        put((f"engrams_{s}", "key_proj", "kernel"), next(it).T)
        put((f"engrams_{s}", "value_proj", "kernel"), next(it).T)
        put((f"engrams_{s}", "taps"), next(it))
    put(("stack", "final_norm", "scale"), next(it))

    missing = [p for p in flat_shapes if p not in flat and not p[0].endswith("_head")]
    if missing:
        raise SystemExit(f"tensors with no source in the archive: {missing[:8]}")
    params = unflatten_dict({k: v for k, v in flat.items()})
    config = {k: getattr(cfg, k) for k in cfg.__dataclass_fields__}
    write_checkpoint(dst, {"format_version": CHECKPOINT_FORMAT_VERSION, "config": config, "params": params,
                           "run": {"source": "dequantized from " + src}})
    print(f"wrote {dst}: {sum(v.size for v in flat.values()) / 1e6:.1f}M weights")


if __name__ == "__main__":
    main(sys.argv[1], sys.argv[2])
