"""Transcribe a split with base or tuned Whistle and score word error rate.

Uses Cactus's own JAX model at the export numerics (4-bit weights, 8-bit activations) with greedy decoding, the same
path `needle whistle finetune` uses for its test score, for base and tuned alike, so the two are compared fairly.
The pinned C# runtime is a different engine; rerun the test set through it before swapping a tuned .cact in.

usage: python3 score.py BASE.safetensors SPLIT.jsonl OUT.jsonl [--lora adapter.safetensors] [--batch 16]
"""
import argparse
import json
import os
import sys
import time

import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import short_window  # noqa: E402


def main():
    p = argparse.ArgumentParser()
    p.add_argument("base")
    p.add_argument("split")
    p.add_argument("out")
    p.add_argument("--lora")
    p.add_argument("--batch", type=int, default=16)
    p.add_argument("--seconds", type=int, default=10)
    p.add_argument("--limit", type=int, default=0)
    a = p.parse_args()
    wf = short_window.apply(a.seconds)
    import jax
    import jax.numpy as jnp
    from dataclasses import replace
    from needle.model.checkpoints import read_adapter
    from needle.model.quantize import WEIGHT_BITS, configure_deploy, cq_ste_params
    from needle.model.whistle import Whistle

    params, cfg = wf.load_base(a.base)
    params = jax.tree.map(lambda x: np.asarray(x).astype(np.float32), params)
    lora, scale, rows, tokenizer = None, 1.0, None, wf.WhistleTokenizer()
    if a.lora:
        ad = read_adapter(a.lora)
        tokenizer = wf.WhistleTokenizer(ad.get("pieces") or (), ad.get("languages") or cfg.languages)
        lora = {tuple(k.split("/")): {"A": jnp.asarray(v["A"]), "B": jnp.asarray(v["B"])} for k, v in ad["lora"].items()}
        scale, rows = ad["scale"], ad.get("rows")
    tuned = replace(cfg, text=tokenizer.text, languages=tokenizer.languages, flash=False, remat=False)
    configure_deploy(act_bits=8, kv_bits=8)
    model = Whistle(tuned)
    merged = cq_ste_params(wf.tuned_params(params, cfg, tokenizer, lora, scale, rows), WEIGHT_BITS)
    clips, skipped = wf.read_clips(a.split)
    meta = [json.loads(l) for l in open(a.split, encoding="utf-8") if l.strip()]
    if a.limit:
        clips, meta = clips[:a.limit], meta[:a.limit]
    encode = jax.jit(lambda p, wav, lengths: model.apply({"params": p}, wav, lengths, True, method=Whistle.encode))
    step = jax.jit(lambda p, tokens, enc, frames: model.apply({"params": p}, tokens, enc, frames, True,
                                                              method=Whistle.logits))
    tags = np.arange(tuned.vocab) >= tuned.text
    en = tuned.tag("en")
    out, edits, units, exact = [], 0, 0, 0
    t0 = time.time()
    for start in range(0, len(clips), a.batch):
        part = clips[start:start + a.batch]
        n = len(part)
        padded = part + [part[-1]] * (a.batch - n)
        items = [(s, [cfg.bos, en]) for s, _, _ in padded]
        wav, lengths, _ = wf._arrays(items, range(len(items)), tuned)
        enc, frames = encode(merged, wav, lengths)
        tokens = np.full((a.batch, tuned.max_tokens), tuned.pad, np.int32)
        tokens[:, 0] = tuned.bos
        done = np.zeros(a.batch, bool)
        for pos in range(tuned.max_tokens - 1):
            size = min(tuned.max_tokens, (pos // 64 + 1) * 64)
            logits = np.array(step(merged, tokens[:, :size], enc, frames)[:, pos])
            logits[:, tags != (pos == 0)] = -np.inf
            pick = logits.argmax(-1)
            tokens[:, pos + 1] = np.where(done, tuned.pad, pick)
            done |= pick == tuned.eos
            if done.all():
                break
        for k in range(n):
            ids = tokens[k].tolist()
            ids = ids[2:ids.index(tuned.eos)] if tuned.eos in ids else ids[2:]
            hyp = tokenizer.sp.decode([i for i in ids if i != tuned.pad and i < tuned.text])
            ref = part[k][1]
            e, u = wf.errors(ref, hyp, "en")
            edits, units, exact = edits + e, units + u, exact + (e == 0)
            out.append(dict(id=meta[start + k].get("id"), ref=ref, hyp=hyp, edits=e, words=u))
        print(f"  {start + n}/{len(clips)}  wer {edits / max(units, 1):.2%}  {time.time() - t0:.0f}s", flush=True)
    with open(a.out, "w", encoding="utf-8") as h:
        for r in out:
            h.write(json.dumps(r, ensure_ascii=False) + "\n")
    summary = dict(split=os.path.basename(a.split), model=a.lora or "base", clips=len(out), wer=edits / max(units, 1),
                   edits=edits, words=units, exact_clips=exact, skipped=skipped)
    print(json.dumps(summary))


if __name__ == "__main__":
    main()
