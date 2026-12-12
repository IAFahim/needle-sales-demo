import argparse
import json
import os
import subprocess
import sys
from pathlib import Path

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
STEPS = (500, 1000, 1500, 2000, 2500)
FLOORS = "0.1,0.2,0.3,0.35,0.4,0.45,0.5,0.55,0.6,0.65,0.7,0.75,0.8,0.85,0.88,0.9,0.92,0.94,0.95,0.96,0.97,0.98,0.99"
ACCEPT = "0"
REJECT = "1.01"
HEADS = ("frozen", "decode", "proj", "post", "probe")


def run(cmd, env=None):
    print("RUN " + " ".join(str(c) for c in cmd), flush=True)
    subprocess.run([str(c) for c in cmd], check=True, env=env)


def cact_of(args, step, head):
    if head == "frozen":
        return Path(args.rebuild_out) / "runs" / "long" / "cact" / f"step-{step:06d}.cact"
    return Path(args.out_root) / "cact" / f"step-{step:06d}-{head}.cact"


def stage_data(args):
    out = Path(args.out_root) / "data" / "train-unseen.jsonl"
    if out.exists():
        return
    run([sys.executable, HERE / "head_data.py",
         "--rows-train", Path(args.rebuild_out) / "data" / "rows-train-clean.jsonl",
         "--rendered-train", Path(args.rebuild_out) / "data" / "needle-train-clean.jsonl",
         "--checkpoint", Path(args.rebuild_out) / "runs" / "long" / "ckpt" / "step-002500.npz",
         "--out", out,
         "--summary", Path(args.out_root) / "data" / "train-unseen.summary.json"])


def stage_features(args):
    dev = Path(args.rebuild_out) / "data" / "rows-dev.jsonl"
    train = Path(args.out_root) / "data" / "train-unseen.jsonl"
    for step in args.steps:
        cact = cact_of(args, step, "frozen")
        run([sys.executable, HERE / "head_features.py", "--cact", cact, "--rows", dev,
             "--out-dir", Path(args.out_root) / "features" / f"step-{step:06d}" / "dev",
             "--floors", f"{ACCEPT},{FLOORS},{REJECT}", "--accept-floor", ACCEPT, "--reject-floor", REJECT,
             "--dump", "--shards", str(args.shards)])
        run([sys.executable, HERE / "head_features.py", "--cact", cact, "--rows", train,
             "--out-dir", Path(args.out_root) / "features" / f"step-{step:06d}" / "train",
             "--floors", f"{ACCEPT},{REJECT}", "--accept-floor", ACCEPT, "--reject-floor", REJECT,
             "--dump", "--shards", str(args.shards)])


def stage_fit(args):
    env = dict(os.environ)
    env["XLA_PYTHON_CLIENT_PREALLOCATE"] = "false"
    for step in args.steps:
        for head in ("proj", "post"):
            run([sys.executable, HERE / "head_fit.py",
                 "--features", Path(args.out_root) / "features" / f"step-{step:06d}",
                 "--cact", cact_of(args, step, "frozen"),
                 "--variant", head,
                 "--out-dir", Path(args.out_root) / "fits" / f"step-{step:06d}-{head}",
                 "--resume"], env=env)


def stage_build(args):
    for step in args.steps:
        for head in ("decode", "proj", "post"):
            out = cact_of(args, step, head)
            if out.exists() and Path(str(out) + ".sha256").exists():
                continue
            npz = Path(args.out_root) / "fits" / f"step-{step:06d}-{head}" / "head.npz"
            if head == "decode":
                run([sys.executable, HERE / "head_fit.py", "--cact", cact_of(args, step, "frozen"),
                     "--variant", "decode", "--out-dir", npz.parent])
            run([sys.executable, HERE / "head_cact.py", "write", cact_of(args, step, "frozen"), npz, out])


def stage_score(args):
    dev = Path(args.rebuild_out) / "data" / "rows-dev.jsonl"
    for step in args.steps:
        for head in ("decode", "proj", "post"):
            run([sys.executable, HERE / "head_features.py", "--cact", cact_of(args, step, head), "--rows", dev,
                 "--out-dir", Path(args.out_root) / "scores" / f"step-{step:06d}-{head}" / "dev",
                 "--floors", f"{ACCEPT},{FLOORS},{REJECT}", "--accept-floor", ACCEPT, "--reject-floor", REJECT,
                 "--dump", "--shards", str(args.shards)])


def stage_probe(args):
    env = dict(os.environ)
    env["XLA_PYTHON_CLIENT_PREALLOCATE"] = "false"
    dev = Path(args.rebuild_out) / "data" / "rows-dev.jsonl"
    train = Path(args.out_root) / "data" / "train-unseen.jsonl"
    for step in args.steps:
        probes_cact = Path(args.out_root) / "cact" / f"step-{step:06d}-probes.cact"
        features = Path(args.out_root) / "features" / f"step-{step:06d}-probes"
        if not Path(str(probes_cact) + ".design.json").exists():
            run([sys.executable, HERE / "head_probes.py",
                 "--adapter", Path(args.rebuild_out) / "runs" / "long" / "adapters" / f"adapter-step-{step:06d}.safetensors",
                 "--features", Path(args.out_root) / "features" / f"step-{step:06d}",
                 "--cact", cact_of(args, step, "frozen"),
                 "--out-cact", probes_cact], env=env)
        run([sys.executable, HERE / "head_features.py", "--cact", probes_cact, "--rows", dev,
             "--out-dir", features / "dev",
             "--floors", f"{ACCEPT},{FLOORS},{REJECT}", "--accept-floor", ACCEPT, "--reject-floor", REJECT,
             "--dump", "--shards", str(args.shards)])
        run([sys.executable, HERE / "head_features.py", "--cact", probes_cact, "--rows", train,
             "--out-dir", features / "train",
             "--floors", f"{ACCEPT},{REJECT}", "--accept-floor", ACCEPT, "--reject-floor", REJECT,
             "--dump", "--shards", str(args.shards)])
        fit_dir = Path(args.out_root) / "fits" / f"step-{step:06d}-probe"
        run([sys.executable, HERE / "head_fit.py", "--features", features, "--cact", probes_cact,
             "--variant", "post", "--out-dir", fit_dir, "--resume"], env=env)
        out = cact_of(args, step, "probe")
        if not (out.exists() and Path(str(out) + ".sha256").exists()):
            run([sys.executable, HERE / "head_cact.py", "write", probes_cact, fit_dir / "head.npz", out])
        run([sys.executable, HERE / "head_features.py", "--cact", out, "--rows", dev,
             "--out-dir", Path(args.out_root) / "scores" / f"step-{step:06d}-probe" / "dev",
             "--floors", f"{ACCEPT},{FLOORS},{REJECT}", "--accept-floor", ACCEPT, "--reject-floor", REJECT,
             "--dump", "--shards", str(args.shards)])


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--stage", choices=["data", "features", "fit", "build", "score", "probe", "all"], default="all")
    ap.add_argument("--rebuild-out", default="/home/os/train/needle-rebuild-out")
    ap.add_argument("--out-root", default="/home/os/train/needle-head-out")
    ap.add_argument("--steps", default=",".join(str(s) for s in STEPS))
    ap.add_argument("--shards", type=int, default=10)
    args = ap.parse_args()
    args.steps = [int(s) for s in args.steps.split(",") if s]
    stages = ["data", "features", "fit", "build", "score"] if args.stage == "all" else [args.stage]
    for stage in stages:
        print(f"STAGE {stage}", flush=True)
        globals()[f"stage_{stage}"](args)
        print(f"DONE {stage}", flush=True)


if __name__ == "__main__":
    main()
