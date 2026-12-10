"""Merge a Whistle LoRA adapter into the base and write a .cact, without Hugging Face.

`needle whistle build --lora` first downloads the published archive from Hugging Face; this does the same merge and
export from the local float checkpoint. Where Hugging Face works, the stock command is fine.

usage: python3 build_cact.py BASE.safetensors ADAPTER.safetensors OUT.cact
"""
import sys


def main(base, adapter_path, out):
    import jax.numpy as jnp
    from needle.model import whistle_finetune as wf
    from needle.model.checkpoints import read_adapter

    params, cfg = wf.load_base(base)
    adapter = read_adapter(adapter_path)
    tokenizer = wf.WhistleTokenizer(adapter.get("pieces") or (), adapter.get("languages") or cfg.languages)
    lora = {tuple(k.split("/")): {"A": jnp.asarray(v["A"]), "B": jnp.asarray(v["B"])}
            for k, v in adapter["lora"].items()}
    params = wf.tuned_params(params, cfg, tokenizer, lora, adapter["scale"], adapter.get("rows"))
    info = wf.build(params, cfg, tokenizer, out)
    print(f"wrote {info['path']}: {info['bytes'] / 1e6:.2f} MB, {info['tensors']} tensors")


if __name__ == "__main__":
    main(*sys.argv[1:4])
