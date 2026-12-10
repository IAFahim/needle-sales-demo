"""Merge a LoRA adapter into a base checkpoint and write a .cact, without any download.

`needle build --lora` does the same but first fetches the published archive from Hugging Face for its tokenizer.
This takes the tokenizer and KV window from a local needle3.cact instead (the pinned one, sha256 c9d915ec...).

usage: python3 build_cact.py BASE.safetensors ADAPTER.safetensors needle3.cact OUT.cact
"""
import sys


def main(base, adapter_path, archive, out):
    import jax.numpy as jnp
    from needle.model.architecture import ConfidenceHead
    from needle.model.checkpoints import read_adapter
    from needle.model.export import read_export, read_tokenizer_blob, write_export
    from needle.model.finetune import merge_lora
    from needle.model.quantize import WEIGHT_BITS
    from needle.model.run import load_checkpoint

    params, config = load_checkpoint(base)
    adapter = read_adapter(adapter_path)
    lora = {tuple(k.split("/")): {"A": jnp.asarray(v["A"]), "B": jnp.asarray(v["B"])} for k, v in adapter["lora"].items()}
    params = merge_lora(params, lora, adapter["scale"])
    params = {k: v for k, v in params.items() if k != ConfidenceHead.key}
    meta, _ = read_export(archive)
    info = write_export(params, config, out, bits=WEIGHT_BITS, tokenizer=read_tokenizer_blob(archive),
                        kv_window=meta["kv_window"])
    print(f"wrote {info['path']}: {info['bytes'] / 1e6:.2f} MB, {info['tensors']} tensors, W{WEIGHT_BITS}A8, "
          f"{len(lora)} LoRA groups merged")


if __name__ == "__main__":
    main(*sys.argv[1:5])
