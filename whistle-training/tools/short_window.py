"""Shorter padding for Cactus's Whistle trainer, for CPUs.

`needle whistle finetune` pads every clip to 30 s of audio and every transcript to 320 tokens, so a 2-second "yeah
that's me" costs as much as a 30-second clip. The encoder masks the padding (lengths are passed in), so padding to a
shorter fixed window gives the same loss for clips that fit, much faster. Clips longer than the window are skipped by
the trainer's own length check. On a GPU none of this is needed; use the stock command.
"""
import numpy as np


def apply(seconds=10, tokens=96):
    from needle.model import whistle_finetune as wf

    wf.SECONDS = seconds

    def arrays(items, idx, cfg):
        wav = np.zeros((len(idx), seconds * wf.SAMPLE_RATE), np.float32)
        lengths = np.zeros(len(idx), np.int32)
        toks = np.full((len(idx), tokens + 1), cfg.pad, np.int32)
        for row, i in enumerate(idx):
            samples, ids = items[i][:2]
            ids = ids[:tokens + 1]
            wav[row, :len(samples)], lengths[row], toks[row, :len(ids)] = samples, len(samples), ids
        return wav, lengths, toks

    wf._arrays = arrays
    return wf
