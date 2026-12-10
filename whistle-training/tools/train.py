"""Run Cactus's Whistle LoRA trainer (`needle whistle finetune`) with the shorter CPU padding from short_window.py.

Same arguments as `needle whistle finetune`, plus --seconds and --max-tokens for the padding.
usage: python3 train.py train.jsonl validation.jsonl test.jsonl --checkpoint whistle.safetensors --out adapter.safetensors
"""
import argparse
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import short_window  # noqa: E402


def main():
    p = argparse.ArgumentParser()
    p.add_argument("train")
    p.add_argument("validation")
    p.add_argument("test")
    p.add_argument("--checkpoint", default=None)
    p.add_argument("--checkpoint-dir", default="checkpoints")
    p.add_argument("--out", default=None)
    p.add_argument("--epochs", type=int, default=3)
    p.add_argument("--batch-size", type=int, default=16)
    p.add_argument("--lr", type=float, default=1e-4)
    p.add_argument("--lora-rank", type=int, default=16)
    p.add_argument("--lora-alpha", type=float, default=32.0)
    p.add_argument("--seed", type=int, default=0)
    p.add_argument("--tokens", default=None)
    p.add_argument("--language", default=None)
    p.add_argument("--seconds", type=int, default=10)
    p.add_argument("--max-tokens", type=int, default=96)
    a = p.parse_args()
    wf = short_window.apply(a.seconds, a.max_tokens)
    wf.finetune_main(a)


if __name__ == "__main__":
    main()
