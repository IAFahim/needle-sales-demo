import argparse
import hashlib
import os
import signal
import subprocess
import sys
from pathlib import Path

import numpy as np


def digest(path):
    with path.open("rb") as f:
        return hashlib.file_digest(f, "sha256").hexdigest()


def compare(left, right):
    with np.load(left, allow_pickle=False) as a, np.load(right, allow_pickle=False) as b:
        if a.files != b.files:
            raise RuntimeError(f"checkpoint field mismatch at {left.name}")
        mismatches = [key for key in a.files if not np.array_equal(a[key], b[key])]
        if mismatches:
            raise RuntimeError(f"checkpoint mismatch at {left.name}: {mismatches}")


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--trainer", type=Path, required=True)
    parser.add_argument("--data", type=Path, required=True)
    parser.add_argument("--base", type=Path, required=True)
    parser.add_argument("--out", type=Path, required=True)
    args = parser.parse_args()
    args.out.mkdir(parents=True, exist_ok=True)
    interrupted = args.out / "interrupted"
    reference = args.out / "reference"
    if interrupted.exists() or reference.exists():
        raise RuntimeError("use a new output directory for a new smoke test")

    env = dict(os.environ, JAX_PLATFORMS="cuda", XLA_FLAGS="--xla_gpu_deterministic_ops=true")
    common = [
        sys.executable, str(args.trainer), "--mode", "2bit", "--train-jsonl", str(args.data),
        "--base", str(args.base), "--run-id", "resume-smoke", "--max-steps", "48",
        "--batch-size", "8", "--lora-rank", "16", "--lora-alpha", "32", "--lr", "0.00003",
        "--save-every", "24", "--no-early-stop",
    ]
    with subprocess.Popen(
        [*common, "--run-dir", str(interrupted)], env=env, text=True,
        stdout=subprocess.PIPE, stderr=subprocess.STDOUT,
    ) as process:
        for line in process.stdout:
            print(line, end="", flush=True)
            if "step-000024.npz" in line and "saved" in line:
                process.kill()
                break
        if process.wait() != -signal.SIGKILL:
            raise RuntimeError("trainer did not reach the interruption checkpoint")

    subprocess.run([*common, "--run-dir", str(interrupted)], env=env, check=True)
    subprocess.run([*common, "--run-dir", str(reference)], env=env, check=True)
    for name in ("step-000024.npz", "step-000048.npz"):
        compare(interrupted / "ckpt" / name, reference / "ckpt" / name)
    left = digest(interrupted / "final-lora.safetensors")
    right = digest(reference / "final-lora.safetensors")
    if left != right:
        raise RuntimeError(f"final adapter digests differ: {left} and {right}")
    print(f"matched 2 checkpoint states and adapter {left} after SIGKILL at step 24", flush=True)


if __name__ == "__main__":
    main()
