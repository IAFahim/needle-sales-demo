import argparse
import hashlib
import os
import signal
import subprocess
import sys
from pathlib import Path

import numpy as np
from safetensors import safe_open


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


def compare_adapters(left, right):
    with safe_open(str(left), framework="np") as a, safe_open(str(right), framework="np") as b:
        if a.metadata() != b.metadata() or a.keys() != b.keys():
            raise RuntimeError("adapter metadata or tensor names differ")
        mismatches = [key for key in a.keys() if not np.array_equal(a.get_tensor(key), b.get_tensor(key))]
        if mismatches:
            raise RuntimeError(f"adapter tensor mismatch: {mismatches}")
    return digest(left), digest(right)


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
    step24 = interrupted / "adapters" / "adapter-step-000024.safetensors"
    receipt = step24.with_suffix(".safetensors.sha256")
    if not step24.is_file() or not receipt.is_file() or receipt.read_text().split()[:1] != [digest(step24)]:
        raise RuntimeError("interrupted checkpoint was published without its verified adapter")

    subprocess.run([*common, "--run-dir", str(interrupted)], env=env, check=True)
    subprocess.run([*common, "--run-dir", str(reference)], env=env, check=True)
    for name in ("step-000024.npz", "step-000048.npz"):
        compare(interrupted / "ckpt" / name, reference / "ckpt" / name)
    for name in ("adapter-step-000024.safetensors", "adapter-step-000048.safetensors"):
        compare_adapters(interrupted / "adapters" / name, reference / "adapters" / name)
    left, right = compare_adapters(interrupted / "final-lora.safetensors", reference / "final-lora.safetensors")
    print("matched 2 checkpoint states and all adapter tensors and metadata after SIGKILL at step 24", flush=True)
    print(f"adapter sha256: resumed={left} uninterrupted={right}", flush=True)


if __name__ == "__main__":
    main()
