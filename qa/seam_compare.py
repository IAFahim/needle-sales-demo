import argparse
import collections
import json
import shlex
import subprocess
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent
SUITE = [ROOT / "scenarios", ROOT / "plan-scenarios", ROOT / "seam-cases"]
SEAM_FLAGS = ("--ear", "--mind", "--mouth", "--clock", "--record")


def cases(folders):
    for folder in folders:
        for path in sorted(Path(folder).glob("*.json")):
            try:
                doc = json.loads(path.read_bytes())
            except (OSError, ValueError):
                continue
            if isinstance(doc, dict) and isinstance(doc.get("steps"), list):
                yield path


def flags(text, path, out):
    rec = str((out / path.stem).resolve()) if out else None
    if "{rec}" in text and rec is None:
        raise SystemExit("a {rec} placeholder needs --out")
    words = shlex.split(text.replace("{rec}", shlex.quote(rec) if rec else ""))
    if not any(w in SEAM_FLAGS for w in words):
        words += ["--clock", "steps"]
    return words


def run(args, path, words):
    cmd = [args.dotnet, str(args.cli.resolve()), "run", "--case", str(path.resolve())] + words
    p = subprocess.run(cmd, capture_output=True, cwd=path.parent, timeout=120)
    if p.returncode != 0:
        return {"error": p.stderr.decode("utf-8", "replace").strip()[:160]}
    return json.loads(p.stdout)


def summary(report):
    if "error" in report:
        return {"error": report["error"]}
    out = report["outcome"]
    s = {"outcome": f'{out["stage"]}/{out.get("path") or "-"}/{out["disposition"]}', "hold": out["reviewHold"],
         "stop": out["stopRequested"], "callBack": out["callBack"], "effects": len(report["effects"]),
         "heard": 0, "earFailures": [], "intents": [], "reasons": [], "calendar": [], "inquiry": [], "times": [],
         "routes": [], "receipts": 0, "advanced": 0, "ticks": 0,
         **{seam: report["seams"][seam].split(":")[0] for seam in ("ear", "mind", "mouth", "clock")}}
    for row in report["trace"]:
        seams = row.get("seams", {})
        s["ticks"] += "clock" in seams
        if "mouth" in seams:
            s["receipts"] += seams["mouth"]["completed"]
            s["advanced"] += row["before"] != row["after"]
        ear = seams.get("ear")
        if ear:
            s["heard"] += ear["heard"]
            if ear.get("failure"):
                s["earFailures"].append(ear["failure"])
        mind = seams.get("mind")
        if mind:
            s["intents"].append(mind["intent"])
            s["reasons"].append(mind["reason"])
            if mind.get("calendar") and mind["calendar"]["kind"] != "Ignored":
                s["calendar"].append(mind["calendar"]["kind"] + ":" + ",".join(mind["calendar"]["dates"]))
            s["inquiry"] += [f'{f["topic"]}={f.get("count")}' for f in mind.get("inquiry", [])]
            if mind.get("time"):
                s["times"].append(mind["time"])
        if "route" in row:
            s["routes"].append(row["route"])
    return s


def tally(rows, key):
    c = collections.Counter()
    for r in rows:
        v = r.get(key)
        if isinstance(v, list):
            c.update(v)
        elif isinstance(v, bool):
            c[key] += v
        elif isinstance(v, int):
            c[key] += v
        elif v is not None:
            c[v] += 1
    return ", ".join(f"{k} {n}" if k != key else str(n) for k, n in sorted(c.items())) or "0"


MEASURES = [
    ("Ear", "implementation", "ear"), ("Ear", "turns heard", "heard"), ("Ear", "ear failures", "earFailures"),
    ("Mind", "implementation", "mind"), ("Mind", "intents", "intents"), ("Mind", "reasons", "reasons"),
    ("Mind", "calendar fields", "calendar"), ("Mind", "inquiry fields", "inquiry"), ("Mind", "time fields", "times"),
    ("Brain", "outcomes", "outcome"), ("Brain", "routes", "routes"), ("Brain", "review holds", "hold"),
    ("Brain", "stops", "stop"), ("Brain", "callbacks", "callBack"),
    ("Mouth", "implementation", "mouth"), ("Mouth", "receipts delivered", "receipts"), ("Mouth", "receipts that advanced", "advanced"),
    ("Clock", "implementation", "clock"), ("Clock", "ticks", "ticks"), ("All", "effects", "effects"), ("All", "failed runs", "error"),
]


def main():
    p = argparse.ArgumentParser(description="Replay the case suite twice with different seam choices and print a before -> after table per seam.")
    p.add_argument("cli", type=Path)
    p.add_argument("--before", default="", help="seam flags for the first run, for example \"--mind extractors\"")
    p.add_argument("--after", required=True, help="seam flags for the second run; {rec} means this case's recording folder")
    p.add_argument("--out", type=Path, help="folder for recordings; the before run records into OUT/<case> when a {rec} placeholder is used")
    p.add_argument("--dotnet", default="dotnet")
    p.add_argument("--json", action="store_true")
    p.add_argument("suite", nargs="*", type=Path)
    args = p.parse_args()
    record = "{rec}" in args.after or "{rec}" in args.before
    if record and args.out is None:
        p.error("a {rec} placeholder needs --out")
    rows = []
    for path in cases(args.suite or SUITE):
        before = flags(args.before, path, args.out)
        if record and "--record" not in before:
            before += ["--record", str((args.out / path.stem).resolve())]
        a = summary(run(args, path, before))
        b = summary(run(args, path, flags(args.after, path, args.out)))
        rows.append((path.parent.name + "/" + path.name, a, b))
    table = []
    for seam, label, key in MEASURES:
        changed = sum(1 for _, a, b in rows if a.get(key) != b.get(key))
        table.append({"seam": seam, "measure": label, "before": tally([a for _, a, _ in rows], key),
                      "after": tally([b for _, _, b in rows], key), "casesChanged": changed})
    diffs = [{"case": name, "changes": {k: [a.get(k), b.get(k)] for k in sorted(set(a) | set(b))
                                        if k not in ("ear", "mind", "mouth", "clock") and a.get(k) != b.get(k)}}
             for name, a, b in rows]
    diffs = [d for d in diffs if d["changes"]]
    if args.json:
        print(json.dumps({"cases": len(rows), "table": table, "changedCases": diffs}, indent=2))
    else:
        print(f"Cases: {len(rows)}. Before: {args.before or '(defaults)'}. After: {args.after}.\n")
        print("| Seam | Measure | Before | After | Cases changed |")
        print("|---|---|---|---|---|")
        for t in table:
            print(f'| {t["seam"]} | {t["measure"]} | {t["before"]} | {t["after"]} | {t["casesChanged"]} |')
        print(f"\nCases that changed: {len(diffs)}")
        for d in diffs:
            print(f'- {d["case"]}: ' + "; ".join(f"{k}: {v[0]} -> {v[1]}" for k, v in d["changes"].items()))
    return 1 if any(r.get("effects") for _, a, b in rows for r in (a, b)) else 0


if __name__ == "__main__":
    sys.exit(main())
