"""Merge a LoRA adapter into a base checkpoint and write a .cact, without any download.

`needle build --lora` does the same but first fetches the published archive from Hugging Face for its tokenizer.
This takes the tokenizer and KV window from a local needle3.cact instead (the pinned one, sha256 c9d915ec...).

usage: python3 build_cact.py BASE.safetensors ADAPTER.safetensors needle3.cact OUT.cact [--match-bits]

--match-bits packs each matrix at the bit width the shipped needle3.cact uses for it (2-bit projections, 4-bit
embedding and mHC) instead of W4 throughout, so the file has the shipped layout. Without the confidence head, run
tools/splice_head.py afterwards to copy it from needle3.cact.
"""
import sys


def shipped_cq_bits(archive):
    """Bit width of each CQ record in the shipped archive, in file order."""
    import struct
    raw = open(archive, "rb").read()
    hdr = struct.unpack_from("<48If", raw, 0)
    off = struct.calcsize("<48If") + hdr[2] * 4
    bits = []
    for _ in range(hdr[1]):
        r = struct.unpack_from("<BBHIIIIQQII", raw, off); off += struct.calcsize("<BBHIIIIQQII")
        if r[10] in (2, 4) and r[9]:
            bits.append(r[10])
    return bits


def match_bits(archive, force=None):
    """Make the exporter pack the n-th matrix at the n-th shipped width (its packer only does W4)."""
    import numpy as np
    from needle.model import export
    from needle.model.quantize import _cq_codebook_np, _cq_hadamard_np
    widths = iter(shipped_cq_bits(archive))

    def q(name, mat, bits, group):
        bits = force or next(widths)
        w = np.asarray(mat, np.float32)
        cb = _cq_codebook_np(bits, group)
        H = _cq_hadamard_np(group)
        out, D = w.shape
        pad = (-D) % group
        wp = np.pad(w, ((0, 0), (0, pad))) if pad else w
        g = wp.reshape(out, -1, group) @ H
        norm = np.sqrt((g ** 2).sum(-1, keepdims=True))
        idx = export._nearest_idx(g / np.maximum(norm, 1e-12), cb)
        # Least-squares group scale instead of the group's L2 norm: the same codes, a closer fit, and an exact round
        # trip for weights already on the grid (the L2 norm would scale every shipped group by |codebook vector|).
        c = cb[idx]
        scale = (g * c).sum(-1) / np.maximum((c * c).sum(-1), 1e-30)
        blob = export._pack_lsb(idx.reshape(out, -1), bits).tobytes() + scale.astype(np.float16).tobytes()
        return export._Tensor(name, export.CQ, mat.shape, blob, group, bits)

    export._q = q


def main(base, adapter_path, archive, out, *flags):
    if "--match-bits" in flags:
        match_bits(archive)
    elif "--w4-ls" in flags:
        match_bits(archive, force=4)
    import jax.numpy as jnp
    from needle.model.architecture import ConfidenceHead
    from needle.model.checkpoints import read_adapter
    from needle.model.export import read_export, read_tokenizer_blob, write_export
    from needle.model.finetune import merge_lora
    from needle.model.quantize import WEIGHT_BITS
    from needle.model.run import load_checkpoint

    params, config = load_checkpoint(base)
    lora = {}
    if adapter_path != "none":  # "none" re-exports the base alone, to check the export path
        adapter = read_adapter(adapter_path)
        lora = {tuple(k.split("/")): {"A": jnp.asarray(v["A"]), "B": jnp.asarray(v["B"])} for k, v in adapter["lora"].items()}
        params = merge_lora(params, lora, adapter["scale"])
    params = {k: v for k, v in params.items() if k != ConfidenceHead.key}
    meta, _ = read_export(archive)
    info = write_export(params, config, out, bits=WEIGHT_BITS, tokenizer=read_tokenizer_blob(archive),
                        kv_window=meta["kv_window"])
    print(f"wrote {info['path']}: {info['bytes'] / 1e6:.2f} MB, {info['tensors']} tensors, "
          f"{len(lora)} LoRA groups merged")


if __name__ == "__main__":
    main(*sys.argv[1:])
