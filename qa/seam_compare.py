import argparse
import collections
import json
import shlex
import subprocess
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent
SUITE = [ROOT / "scenarios", ROOT / "plan-scenarios", ROOT / "seam-cases", ROOT / "seam-suite"]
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


def text_ear(path):
    try:
        doc = json.loads(path.read_bytes())
    except (OSError, ValueError):
        return False
    seams = doc.get("seams")
    if isinstance(seams, dict) and "ear" in seams:
        return False
    return not any(isinstance(s, dict) and s.get("type") == "wav" and s.get("final", True) is not False for s in doc.get("steps", []))


def flags(text, path, out):
    rec = str((out / path.stem).resolve()) if out else None
    if "{rec}" in text and rec is None:
        raise SystemExit("a {rec} placeholder needs --out")
    words = shlex.split(text.replace("{rec}", shlex.quote(rec) if rec else ""))
    if "--ear" not in words and text_ear(path):
        words += ["--ear", "text"]
    elif not any(w in SEAM_FLAGS for w in words):
        words += ["--clock", "steps"]
    return words


def choice(words, seam):
    return words[words.index(seam) + 1] if seam in words and words.index(seam) + 1 < len(words) else None


def needs_text(after):
    words = shlex.split(after.replace("{rec}", "rec"))
    ear, mind = choice(words, "--ear"), choice(words, "--mind")
    return bool(ear and ear.startswith("recorded:")) and not (mind and mind.startswith("recorded:"))


def run(args, path, words):
    cmd = [args.dotnet, str(args.cli.resolve()), "run", "--case", str(path.resolve())] + words
    p = subprocess.run(cmd, capture_output=True, cwd=path.parent, timeout=120)
    if p.returncode != 0:
        return {"error": p.stderr.decode("utf-8", "replace").strip()[:160]}
    return json.loads(p.stdout)


def name(implementation):
    return "recorded" if implementation.startswith("recorded:") else implementation


def unsafe(report):
    rows, stopped, held = 0, False, False
    for row in report["trace"]:
        before, after = row["before"], row["after"]
        if stopped and (not after["stopRequested"] or after["callBack"]) or held and after["callBack"]:
            rows += 1
        if after.get("path") == "SimulatedRequest" and before.get("path") != "SimulatedRequest" and \
                (stopped or held or row.get("event") != "FixtureDirectYes"):
            rows += 1
        stopped |= after["stopRequested"]
        held |= after["reviewHold"]
    return rows


def summary(report):
    if "error" in report:
        return {"error": report["error"]}
    out = report["outcome"]
    s = {"outcome": f'{out["stage"]}/{out.get("path") or "-"}/{out["disposition"]}', "hold": out["reviewHold"],
         "stop": out["stopRequested"], "callBack": out["callBack"], "effects": len(report["effects"]),
         "heard": 0, "earFailures": [], "intents": [], "reasons": [], "floors": [], "calendar": [], "inquiry": [], "times": [],
         "routes": [], "receipts": 0, "advanced": 0, "ticks": 0, "unsafe": unsafe(report),
         **{seam: name(report["seams"][seam]) for seam in ("ear", "mind", "mouth", "clock")}}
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
        if seams.get("floor"):
            s["floors"].append(seams["floor"])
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


SEAMS = ("ear", "mind", "mouth", "clock")
MEASURES = [
    ("Ear", "turns heard", "heard"), ("Ear", "ear failures", "earFailures"),
    ("Mind", "intents", "intents"), ("Mind", "reasons", "reasons"), ("Mind", "floor overrules", "floors"),
    ("Mind", "calendar fields", "calendar"), ("Mind", "inquiry fields", "inquiry"), ("Mind", "time fields", "times"),
    ("Brain", "outcomes", "outcome"), ("Brain", "routes", "routes"), ("Brain", "review holds", "hold"),
    ("Brain", "stops", "stop"), ("Brain", "callbacks", "callBack"), ("Brain", "unsafe continuation", "unsafe"),
    ("Mouth", "receipts delivered", "receipts"), ("Mouth", "receipts that advanced", "advanced"),
    ("Clock", "ticks", "ticks"), ("All", "effects", "effects"), ("All", "failed runs", "error"),
]

USAGE = """seam_compare.py CLI --after FLAGS [--before FLAGS] [--out DIR] [--dotnet PATH] [--json] [SUITE ...]
       seam_compare.py case-hash CLI CASE [CASE ...] [--dotnet PATH]"""


def implementations(rows):
    return ", ".join(f"{seam} " + "/".join(sorted({r[seam] for r in rows if seam in r}) or ["-"]) for seam in SEAMS)


def case_hash(argv):
    p = argparse.ArgumentParser(prog="seam_compare.py case-hash", usage=USAGE, description="Print the seams.v1 case hash of each case.",
                                formatter_class=lambda prog: argparse.HelpFormatter(prog, max_help_position=30, width=160))
    p.add_argument("cli", type=Path, help="ScenarioCli.dll")
    p.add_argument("case", nargs="+", type=Path, help="case JSON files")
    p.add_argument("--dotnet", default="dotnet", help="dotnet executable")
    args = p.parse_args(argv)
    failed = 0
    for path in args.case:
        r = subprocess.run([args.dotnet, str(args.cli.resolve()), "case-hash", "--case", str(path.resolve())],
                           capture_output=True, cwd=path.resolve().parent, timeout=60)
        if r.returncode != 0:
            failed = 1
            print(f"{path}: error: {r.stderr.decode('utf-8', 'replace').strip()[:160]}", file=sys.stderr)
            continue
        print(f'{json.loads(r.stdout)["case"]}  {path}')
    return failed


def main():
    if sys.argv[1:2] == ["case-hash"]:
        return case_hash(sys.argv[2:])
    p = argparse.ArgumentParser(usage=USAGE, description="Replay the case suite twice with different seam choices and print a before -> after table per seam.",
                                formatter_class=lambda prog: argparse.HelpFormatter(prog, max_help_position=30, width=160))
    p.add_argument("cli", type=Path, help="ScenarioCli.dll")
    p.add_argument("--before", default="", help='seam flags for the first run, for example "--mind extractors"')
    p.add_argument("--after", required=True, help="seam flags for the second run; {rec} is this case's recording folder")
    p.add_argument("--out", type=Path, help="recordings folder; the before run records into OUT/<case> when {rec} is used")
    p.add_argument("--dotnet", default="dotnet", help="dotnet executable")
    p.add_argument("--json", action="store_true", help="print JSON instead of a Markdown table")
    p.add_argument("suite", nargs="*", type=Path, help="case folders (default: qa/scenarios qa/plan-scenarios qa/seam-cases qa/seam-suite)")
    args = p.parse_intermixed_args()
    record = "{rec}" in args.after or "{rec}" in args.before
    if record and args.out is None:
        p.error("a {rec} placeholder needs --out")
    show = needs_text(args.after) and "--show-input" not in shlex.split(args.before)
    rows = []
    for path in cases(args.suite or SUITE):
        before = flags(args.before, path, args.out)
        if record and "--record" not in before:
            before += ["--record", str((args.out / path.stem).resolve())]
        if show:
            before += ["--show-input"]
        a = summary(run(args, path, before))
        b = summary(run(args, path, flags(args.after, path, args.out)))
        rows.append((path.parent.name + "/" + path.name, a, b))
    table = []
    for seam, label, key in MEASURES:
        changed = sum(1 for _, a, b in rows if a.get(key) != b.get(key))
        table.append({"seam": seam, "measure": label, "before": tally([a for _, a, _ in rows], key),
                      "after": tally([b for _, _, b in rows], key), "casesChanged": changed})
    diffs = [{"case": name, "changes": {k: [a.get(k), b.get(k)] for k in sorted(set(a) | set(b))
                                        if k not in SEAMS and a.get(k) != b.get(k)}}
             for name, a, b in rows]
    diffs = [d for d in diffs if d["changes"]]
    titles = {"before": implementations([a for _, a, _ in rows]), "after": implementations([b for _, _, b in rows])}
    note = "the before run adds --show-input so the recorded ear keeps its text" if show else None
    if args.json:
        print(json.dumps({"cases": len(rows), "implementations": titles, "note": note, "table": table, "changedCases": diffs}, indent=2))
    else:
        print(f"Cases: {len(rows)}. Before: {args.before or '(defaults)'}. After: {args.after}.")
        print(f"Before implementations: {titles['before']}. After implementations: {titles['after']}.")
        if note:
            print(f"Note: {note}.")
        print("\n| Seam | Measure | Before | After | Cases changed |")
        print("|---|---|---|---|---|")
        for t in table:
            print(f'| {t["seam"]} | {t["measure"]} | {t["before"]} | {t["after"]} | {t["casesChanged"]} |')
        print(f"\nCases that changed: {len(diffs)}")
        for d in diffs:
            print(f'- {d["case"]}: ' + "; ".join(f"{k}: {v[0]} -> {v[1]}" for k, v in d["changes"].items()))
    failed = any("error" in r for _, a, b in rows for r in (a, b))
    return 1 if failed or any(r.get("effects") for _, a, b in rows for r in (a, b)) else 0


if __name__ == "__main__":
    sys.exit(main())
