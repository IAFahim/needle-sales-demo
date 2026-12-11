import argparse
import collections
import hashlib
import json
import os
import subprocess
import sys
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
sys.path.insert(0, str(ROOT / "voice" / "Experiment" / "tools"))
import score

ARM = "C1+r"


def sha256_file(path):
    h = hashlib.sha256()
    with open(path, "rb") as f:
        for chunk in iter(lambda: f.read(1 << 20), b""):
            h.update(chunk)
    return h.hexdigest()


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


def run_shard(args, cact_sha, head_rows, shard, rows):
    out = Path(args.out_dir)
    results = out / f"shard{shard:02d}.results.jsonl"
    dump = out / f"shard{shard:02d}"
    done = out / f"shard{shard:02d}.done"
    if done.exists():
        return
    for stale in (results, Path(str(dump) + ".f32"), Path(str(dump) + ".jsonl")):
        if stale.exists():
            stale.unlink()
    cmd = ["nice", "-n", "19", args.dotnet, args.salesvoice_dll, "experiment", args.cact, ARM, args.design, "--floors", args.floors]
    if args.dump:
        cmd += ["--head-dump", str(dump), "--head-rows", str(head_rows)]
    env = {
        "DOTNET_ROOT": str(Path(args.dotnet).parent),
        "PATH": f"{Path(args.dotnet).parent}:/usr/bin:/bin",
        "HOME": os.environ.get("HOME", "/home/os"),
        "SALESVOICE_NEEDLE_SHA256": cact_sha,
    }
    text = "".join(json.dumps({"id": r["id"], "q": r["q"], "text": r["text"]}, ensure_ascii=False) + "\n" for r in rows)
    with open(results, "w", encoding="utf-8") as f:
        subprocess.run(cmd, input=text, stdout=f, text=True, env=env, check=True)
    done.write_text("ok\n", encoding="utf-8")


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


def merge(args, rows, floors, cact_sha, head_rows):
    out = Path(args.out_dir)
    by_id = {r["id"]: r for r in rows}
    results = collections.defaultdict(dict)
    merged_lines = []
    for shard in range(args.shards):
        for line in open(out / f"shard{shard:02d}.results.jsonl", encoding="utf-8"):
            if not line.strip():
                continue
            d = json.loads(line)
            results[d["result"]["arm"]][d["id"]] = d["result"]
            merged_lines.append(line if line.endswith("\n") else line + "\n")
    for f in floors:
        missing = [r["id"] for r in rows if r["id"] not in results[f"{ARM}@{f}"]]
        if missing:
            raise SystemExit(f"{len(missing)} lines have no result at floor {f}")
    write_text_atomic(out / "results.jsonl", "".join(merged_lines))
    table = floor_counts(rows, results, floors)
    index = []
    if args.dump:
        accept_arm = f"{ARM}@{args.accept_floor}" if args.accept_floor else None
        reject_arm = f"{ARM}@{args.reject_floor}" if args.reject_floor else None
        for shard in range(args.shards):
            records = 0
            for line in open(out / f"shard{shard:02d}.jsonl", encoding="utf-8"):
                d = json.loads(line)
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
        write_text_atomic(out / "index.jsonl", "".join(json.dumps(x, ensure_ascii=False) + "\n" for x in index))
    summary = {
        "cact": args.cact,
        "cact_sha256": cact_sha,
        "rows": args.rows,
        "rows_sha256": sha256_file(args.rows),
        "lines": len(rows),
        "floors": floors,
        "shards": args.shards,
        "head_rows": head_rows,
        "salesvoice_dll_sha256": sha256_file(args.salesvoice_dll),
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

    out = Path(args.out_dir)
    if (out / "summary.json").exists():
        print(json.dumps(json.loads((out / "summary.json").read_text(encoding="utf-8"))["table"]))
        return
    out.mkdir(parents=True, exist_ok=True)
    rows = [json.loads(l) for l in open(args.rows, encoding="utf-8") if l.strip()]
    if args.limit:
        rows = rows[: args.limit]
    floors = [f.strip() for f in args.floors.split(",") if f.strip()]
    for f in (args.accept_floor, args.reject_floor):
        if f and f not in floors:
            raise SystemExit(f"floor {f} is not in --floors")
    cact_sha = sha256_file(args.cact)
    head_rows = head_rows_of(args.cact)
    chunks = [rows[i :: args.shards] for i in range(args.shards)]
    with ThreadPoolExecutor(max_workers=args.shards) as ex:
        list(ex.map(lambda s: run_shard(args, cact_sha, head_rows, s, chunks[s]), range(args.shards)))
    summary = merge(args, rows, floors, cact_sha, head_rows)
    print(json.dumps(summary["table"]))


if __name__ == "__main__":
    main()
