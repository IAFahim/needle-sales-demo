import argparse
import json
import os
import re
import shutil
import subprocess
import tempfile
import time
from pathlib import Path


def run_gh(cmd, check=True):
    return subprocess.run(["gh", *cmd], capture_output=True, text=True, check=check)


def ensure_release(repo, tag, target_branch, title, notes):
    chk = run_gh(["release", "view", tag, "-R", repo, "--json", "tagName"], check=False)
    if chk.returncode == 0:
        return
    res = run_gh(
        [
            "release",
            "create",
            tag,
            "--target",
            target_branch,
            "--title",
            title,
            "--notes",
            notes,
            "-R",
            repo,
        ],
        check=False,
    )
    if res.returncode != 0:
        chk2 = run_gh(["release", "view", tag, "-R", repo, "--json", "tagName"], check=False)
        if chk2.returncode != 0:
            raise RuntimeError(f"gh release create failed: {res.stderr.strip()}")


def upload_assets(repo, tag, files, prefix=""):
    paths = [Path(f) for f in files if Path(f).exists()]
    if not paths:
        return
    with tempfile.TemporaryDirectory() as tmp:
        staged = []
        for p in paths:
            if prefix:
                dst = Path(tmp) / f"{prefix}{p.name}"
                try:
                    os.link(p, dst)
                except OSError:
                    shutil.copy2(p, dst)
                staged.append(str(dst))
            else:
                staged.append(str(p))
        last_err = ""
        for attempt in range(4):
            res = run_gh(["release", "upload", tag, *staged, "--clobber", "-R", repo], check=False)
            if res.returncode == 0:
                return
            last_err = res.stderr.strip() or res.stdout.strip()
            time.sleep([2, 5, 10, 20][attempt])
        raise RuntimeError(f"gh release upload failed after 4 attempts: {last_err}")


def prune_checkpoint_assets(repo, tag, keep_last=3, best_step=None, run_prefix=""):
    res = run_gh(["release", "view", tag, "-R", repo, "--json", "assets"], check=False)
    if res.returncode != 0:
        return []
    assets = json.loads(res.stdout).get("assets", [])
    pat = re.compile(rf"^{re.escape(run_prefix)}step-(\d{{6}})\.npz(?:\.sha256)?$")
    by_step = {}
    for a in assets:
        name = a.get("name", "")
        m = pat.match(name)
        if m:
            step = int(m.group(1))
            by_step.setdefault(step, []).append(name)
    if not by_step:
        return []
    steps_desc = sorted(by_step.keys(), reverse=True)
    keep_steps = set(steps_desc[:keep_last])
    if best_step is not None:
        keep_steps.add(int(best_step))
    deleted = []
    for step, names in sorted(by_step.items()):
        if step in keep_steps:
            continue
        for name in names:
            del_res = run_gh(["release", "delete-asset", tag, name, "-y", "-R", repo], check=False)
            if del_res.returncode == 0:
                deleted.append(name)
    return deleted


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--repo", default="IAFahim/needle-sales-demo")
    ap.add_argument("--tag", required=True)
    ap.add_argument("--target", default="claude/needle-rebuild")
    ap.add_argument("--title", default="")
    ap.add_argument("--notes", default="")
    ap.add_argument("--prefix", default="")
    ap.add_argument("--keep-last", type=int, default=3)
    ap.add_argument("--best-step", type=int, default=None)
    ap.add_argument("--prune-only", action="store_true")
    ap.add_argument("files", nargs="*")
    args = ap.parse_args()
    ensure_release(args.repo, args.tag, args.target, args.title or args.tag, args.notes or args.tag)
    if not args.prune_only and args.files:
        upload_assets(args.repo, args.tag, args.files, prefix=args.prefix)
    deleted = prune_checkpoint_assets(
        args.repo, args.tag, keep_last=args.keep_last, best_step=args.best_step, run_prefix=args.prefix
    )
    print(json.dumps({"tag": args.tag, "uploaded": len(args.files), "deleted_remote": deleted}))


if __name__ == "__main__":
    main()
