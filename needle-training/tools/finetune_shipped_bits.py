"""`needle finetune` with the shipped archive's weight widths instead of W4 throughout.

needle3.cact ships its projections and engram tables as 2-bit CQ (embedding and mHC at 4-bit). The local fine-tune
trains under W4 numerics and exports W4, and a W4 file does not run correctly in the C# runtime (needle-cs) used by
the voice harness. Training against the 2-bit numerics the file will actually ship with lets the adapter survive the
2-bit export (tools/build_cact.py --match-bits); under W4 training almost all of it rounds away at 2-bit.

usage: same arguments as `needle finetune`, e.g.
  python3 finetune_shipped_bits.py train.jsonl --checkpoint base.safetensors --epochs 1 ...
"""
import sys

FOUR_BIT = ("embedding/embedding", "stack/mhc_phi_pre", "stack/mhc_phi_post", "stack/mhc_phi_res")


def patch():
    import jax
    import jax.numpy as jnp
    from needle.model import quantize as qz

    def cq_ste_params(params, bits, group_size=qz.CQ_GROUP_SIZE):
        ab = qz._ab_of(params)

        def q(path, leaf):
            if not qz._is_quant_leaf(path, leaf):
                return leaf
            name = qz.leaf_name(path)
            width = 4 if name in FOUR_BIT else 2
            s = ab.get(name) if ab else None

            def apply(w):
                out = qz.cq_ste(w * s["b"] if s else w, width, group_size)
                return out * s["a"] if s else out

            if qz._reduces_second_last(path):
                return jnp.swapaxes(apply(jnp.swapaxes(leaf, -1, -2)), -1, -2)
            return apply(leaf)

        return jax.tree_util.tree_map_with_path(q, params)

    qz.cq_ste_params = cq_ste_params


if __name__ == "__main__":
    patch()
    from needle.cli import main
    sys.argv = ["needle", "finetune", *sys.argv[1:]]
    sys.exit(main())
