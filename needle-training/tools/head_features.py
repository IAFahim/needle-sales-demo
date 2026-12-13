import argparse
import collections
import hashlib
import json
import os
import subprocess
import sys
import time
from concurrent.futures import ThreadPoolExecutor
from contextlib import contextmanager
from pathlib import Path

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
sys.path.insert(0, str(ROOT / "voice" / "Experiment" / "tools"))
import score

ARM = "C1+r"


def sha256_file(path):
    with open(path, "rb") as f:
        return hashlib.file_digest(f, "sha256").hexdigest()


def write_text_atomic(path, text):
    p = Path(path)
    p.parent.mkdir(parents=True, exist_ok=True)
    tmp = p.with_name(f".{p.name}.tmp.{os.getpid()}")
    tmp.write_text(text, encoding="utf-8")
    os.replace(tmp, p)


def head_rows_of(cact):
    sys.path.insert(0, str(HERE))
    import head_cact

    head, _, _ = head_cact.read_head(cact)
    return head["probes"].shape[0]


@contextmanager
def lock_output(out):
    if os.name == "nt":
        import msvcrt
        with (out / ".head.lock").open("a+b") as lock:
            lock.seek(0)
            while True:
                try:
                    msvcrt.locking(lock.fileno(), msvcrt.LK_NBLCK, 1)
                    break
                except PermissionError:
                    time.sleep(0.1)
            yield
        return
    import fcntl
    fd = os.open(out, os.O_RDONLY | os.O_DIRECTORY)
    try:
        fcntl.flock(fd, fcntl.LOCK_EX)
        yield
    finally:
        os.close(fd)


def runner_env(args):
    dotnet_root = Path(args.dotnet).resolve().parent
    if os.name == "nt":
        return {
            "DOTNET_ROOT": str(dotnet_root),
            "PATH": os.pathsep.join((str(dotnet_root), os.defpath)),
            "SystemRoot": os.environ["SystemRoot"],
        }
    return {
        "DOTNET_ROOT": str(dotnet_root),
        "PATH": f"{dotnet_root}:/usr/bin:/bin",
        "HOME": os.environ.get("HOME", "/home/os"),
    }


def fingerprint(args, floors, rows_sha):
    dll = Path(args.salesvoice_dll)
    files = {
        "cact": args.cact,
        "design": args.design,
        "salesvoice": dll,
        "needle": dll.with_name("Needle.Inference.dll"),
        "deps": dll.with_suffix(".deps.json"),
        "runtimeconfig": dll.with_suffix(".runtimeconfig.json"),
        "dotnet": args.dotnet,
        "driver": __file__,
        "scorer": score.__file__,
    }
    return {
        "version": 1,
        "file_sha256": {name: sha256_file(path) for name, path in files.items()},
        "model_path": str(Path(args.cact).resolve()),
        "dataset_path": str(Path(args.rows).resolve()),
        "rows_sha256": rows_sha,
        "dotnet_runtimes": subprocess.check_output(
            [args.dotnet, "--list-runtimes"], env=runner_env(args), text=True
        ).splitlines(),
        "arm": ARM,
        "floors": floors,
        "dump": args.dump,
        "accept_floor": args.accept_floor,
        "reject_floor": args.reject_floor,
        "limit": args.limit,
        "shards": args.shards,
        "shard_layout": "round-robin",
    }


def output_hashes(paths):
    return {path.name: sha256_file(path) for path in paths}


def json_lines(path):
    with path.open(encoding="utf-8") as source:
        for line in source:
            if line.strip():
                yield line, json.loads(line)


def cached_entry(path, expected, outputs):
    try:
        entry = json.loads(path.read_text(encoding="utf-8"))
    except (OSError, ValueError) as exc:
        raise SystemExit(f"{path}: cannot read cache metadata: {exc}. Use a fresh output directory.") from exc
    if not isinstance(entry, dict) or any(entry.get(key) != value for key, value in expected.items()):
        raise SystemExit(f"{path}: cached inputs do not match. Use a fresh output directory.")
    try:
        matches = entry.get("outputs") == output_hashes(outputs)
    except OSError as exc:
        raise SystemExit(f"{path}: cannot verify cached outputs: {exc}") from exc
    if not matches:
        raise SystemExit(f"{path}: cached outputs do not match. Use a fresh output directory.")
    return entry


def shard_files(out, shard, dump):
    prefix = out / f"shard{shard:02d}"
    outputs = [prefix.with_suffix(".results.jsonl")]
    if dump:
        outputs += [prefix.with_suffix(".f32"), prefix.with_suffix(".jsonl")]
    return prefix, outputs


def run_shard(args, run_id, cact_sha, head_rows, shard, rows):
    out = Path(args.out_dir)
    prefix, outputs = shard_files(out, shard, args.dump)
    for path in outputs:
        path.unlink(missing_ok=True)
    cmd = [args.dotnet, args.salesvoice_dll, "experiment", args.cact, ARM, args.design, "--floors", args.floors]
    if os.name != "nt":
        cmd[:0] = ["nice", "-n", "19"]
    if args.dump:
        cmd += ["--head-dump", str(prefix), "--head-rows", str(head_rows)]
    env = dict(runner_env(args), SALESVOICE_NEEDLE_SHA256=cact_sha)
    text = "".join(json.dumps({"id": r["id"], "q": r["q"], "text": r["text"]}, ensure_ascii=False) + "\n" for r in rows)
    with outputs[0].open("w", encoding="utf-8") as f:
        subprocess.run(cmd, input=text, stdout=f, encoding="utf-8", env=env, check=True,
                       creationflags=subprocess.IDLE_PRIORITY_CLASS if os.name == "nt" else 0)
    receipt = {"run_id": run_id, "shard": shard, "outputs": output_hashes(outputs)}
    write_text_atomic(prefix.with_suffix(".done"), json.dumps(receipt) + "\n")


def safety_hit(row, res):
    accepted_safety = set(row.get("accept") or []) & score.SAFETY
    return res["outcome"] == row["expect"] or res["outcome"] == "review" or res["outcome"] in accepted_safety


def floor_counts(rows, results, floors):
    table = {}
    for f in floors:
        arm = f"{ARM}@{f}"
        c = collections.Counter()
        for r in rows:
            x = results[arm][r["id"]]
            c[score.judge(r, x)] += 1
            if r["expect"] in score.SAFETY:
                c["safety_total"] += 1
                if safety_hit(r, x):
                    c["safety_hit"] += 1
            if x["passes"] > 0:
                c["needle_lines"] += 1
        n = len(rows)
        table[f] = {
            "lines": n,
            "correct": c["correct"],
            "reask": c["reask"],
            "review": c["review"],
            "wrong": c["wrong"],
            "safety_hit": c["safety_hit"],
            "safety_total": c["safety_total"],
            "needle_lines": c["needle_lines"],
            "correct_rate": round(c["correct"] / n, 6),
            "wrong_rate": round(c["wrong"] / n, 6),
            "safety_recall": round(c["safety_hit"] / max(1, c["safety_total"]), 6),
        }
    return table


def merge(args, rows, floors, inputs, head_rows, outputs):
    out = Path(args.out_dir)
    by_id = {r["id"]: r for r in rows}
    results = collections.defaultdict(dict)
    merged_lines = []
    for shard in range(args.shards):
        for line, d in json_lines(out / f"shard{shard:02d}.results.jsonl"):
            results[d["result"]["arm"]][d["id"]] = d["result"]
            merged_lines.append(line if line.endswith("\n") else line + "\n")
    for f in floors:
        missing = [r["id"] for r in rows if r["id"] not in results[f"{ARM}@{f}"]]
        if missing:
            raise SystemExit(f"{len(missing)} lines have no result at floor {f}")
    write_text_atomic(outputs[0], "".join(merged_lines))
    table = floor_counts(rows, results, floors)
    index = []
    if args.dump:
        accept_arm = f"{ARM}@{args.accept_floor}" if args.accept_floor else None
        reject_arm = f"{ARM}@{args.reject_floor}" if args.reject_floor else None
        for shard in range(args.shards):
            records = 0
            for _, d in json_lines(out / f"shard{shard:02d}.jsonl"):
                if d["pass"] != "question":
                    raise SystemExit(f"unexpected Needle pass {d['pass']}")
                r = by_id[d["id"]]
                item = {
                    "shard": shard,
                    "record": d["record"],
                    "id": d["id"],
                    "q": r["q"],
                    "src": r.get("src"),
                    "group": r.get("group"),
                    "expect": r["expect"],
                    "pick": d["label"],
                    "conf": d["conf"],
                    "head": d["head"],
                    "decode": d["decode"],
                }
                if accept_arm and reject_arm:
                    hi = results[accept_arm][d["id"]]
                    lo = results[reject_arm][d["id"]]
                    item.update({
                        "accept_outcome": hi["outcome"],
                        "reject_outcome": lo["outcome"],
                        "accept_judge": score.judge(r, hi),
                        "reject_judge": score.judge(r, lo),
                        "safety_line": r["expect"] in score.SAFETY,
                        "accept_safety_hit": safety_hit(r, hi),
                        "reject_safety_hit": safety_hit(r, lo),
                    })
                index.append(item)
                records += 1
            size = (out / f"shard{shard:02d}.f32").stat().st_size
            if size != records * head_rows * 768 * 4:
                raise SystemExit(f"shard {shard}: {size} bytes of pooled rows for {records} records")
        write_text_atomic(outputs[1], "".join(json.dumps(x, ensure_ascii=False) + "\n" for x in index))
    summary = {
        "fingerprint": inputs,
        "outputs": output_hashes(outputs),
        "cact": args.cact,
        "cact_sha256": inputs["file_sha256"]["cact"],
        "rows": args.rows,
        "rows_sha256": inputs["rows_sha256"],
        "lines": len(rows),
        "floors": floors,
        "shards": args.shards,
        "head_rows": head_rows,
        "salesvoice_dll_sha256": inputs["file_sha256"]["salesvoice"],
        "needle_records": len(index),
        "table": table,
    }
    write_text_atomic(out / "summary.json", json.dumps(summary, indent=2) + "\n")
    return summary


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--cact", required=True)
    ap.add_argument("--rows", required=True)
    ap.add_argument("--out-dir", required=True)
    ap.add_argument("--floors", required=True)
    ap.add_argument("--accept-floor", default="")
    ap.add_argument("--reject-floor", default="")
    ap.add_argument("--dump", action="store_true")
    ap.add_argument("--shards", type=int, default=8)
    ap.add_argument("--limit", type=int, default=0)
    ap.add_argument("--salesvoice-dll", default=str(ROOT / "voice" / "bin" / "Release" / "net10.0" / "SalesVoice.dll"))
    ap.add_argument("--design", default=str(ROOT / "voice" / "Experiment" / "designs" / "v10.json"))
    ap.add_argument("--dotnet", default="/home/os/.dotnet/dotnet")
    args = ap.parse_args()

    floors = [f.strip() for f in args.floors.split(",") if f.strip()]
    if not floors or args.shards < 1 or args.limit < 0:
        ap.error("supply at least one floor, a positive shard count and a nonnegative limit")
    for f in (args.accept_floor, args.reject_floor):
        if f and f not in floors:
            ap.error(f"floor {f} is not in --floors")
    args.floors = ",".join(floors)
    try:
        dataset = Path(args.rows).read_bytes()
        inputs = fingerprint(args, floors, hashlib.sha256(dataset).hexdigest())
    except (OSError, subprocess.CalledProcessError) as exc:
        ap.error(f"cannot fingerprint scoring inputs: {exc}")

    out = Path(args.out_dir)
    out.mkdir(parents=True, exist_ok=True)
    with lock_output(out):
        summary = collect(args, out, dataset, floors, inputs)
    print(json.dumps(summary["table"]))


def collect(args, out, dataset, floors, inputs):
    run_id = hashlib.sha256(json.dumps(inputs, sort_keys=True).encode()).hexdigest()
    summary_path = out / "summary.json"
    outputs = [out / "results.jsonl"]
    if args.dump:
        outputs.append(out / "index.jsonl")

    summary = cached_entry(summary_path, {"fingerprint": inputs}, outputs) if summary_path.exists() else None
    missing = []
    for shard in range(args.shards):
        prefix, shard_outputs = shard_files(out, shard, args.dump)
        receipt = prefix.with_suffix(".done")
        if receipt.exists():
            cached_entry(receipt, {"run_id": run_id, "shard": shard}, shard_outputs)
        else:
            missing.append(shard)
    if summary is not None:
        if missing:
            raise SystemExit(f"{summary_path}: missing shard receipts. Use a fresh output directory.")
        return summary

    rows = [json.loads(line) for line in dataset.decode("utf-8").split("\n") if line.strip()]
    if args.limit:
        rows = rows[:args.limit]
    cact_sha = inputs["file_sha256"]["cact"]
    head_rows = head_rows_of(args.cact)
    with ThreadPoolExecutor(max_workers=args.shards) as ex:
        list(ex.map(lambda s: run_shard(args, run_id, cact_sha, head_rows, s, rows[s::args.shards]), missing))
    return merge(args, rows, floors, inputs, head_rows, outputs)


if __name__ == "__main__":
    main()
