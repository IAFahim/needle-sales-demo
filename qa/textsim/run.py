import argparse
import concurrent.futures
import json
import os
import re
import subprocess
import sys
import time
from pathlib import Path

import simlib

CLI = simlib.ROOT / "scenario" / "bin" / "Release" / "net10.0" / "ScenarioCli.dll"
NEEDLE = "/home/claude/needle-cs/ref/hf/needle3.cact"


def mind_flags(mind, needle):
    if mind == "needle":
        return ["--mind", "needle", "--needle", needle]
    if mind == "extractors" or mind.startswith("candidate:"):
        return ["--mind", mind]
    raise SystemExit(f"unknown mind {mind}; use needle, extractors or candidate:<file>")


def run_case(args, flags, row):
    case = json.dumps(simlib.to_case(row)).encode("utf-8")
    cmd = [args.dotnet, str(Path(args.cli).resolve()), "run", "--case", "-", "--show-input"] + flags
    try:
        p = subprocess.run(cmd, input=case, capture_output=True, cwd=simlib.ROOT, timeout=args.timeout)
    except subprocess.TimeoutExpired:
        return {"error": "timeout"}
    if p.returncode != 0:
        return {"error": p.stderr.decode("utf-8", "replace").strip()[:300] or f"exit {p.returncode}"}
    try:
        return json.loads(p.stdout)
    except ValueError:
        return {"error": "output was not JSON"}


def scored_run(row, report):
    problem = simlib.trace_error(report, row)
    if problem:
        return row, {"error": problem}, []
    return row, report, simlib.observe(report, row)


def select(rows, manifest, holdout):
    frozen = set(manifest.get("holdoutFamilies", [])) if manifest else set()
    out, moved = [], 0
    for row in rows:
        split = "holdout" if row["family"] in frozen else row["split"]
        moved += split != row["split"]
        if split == ("holdout" if holdout else "dev"):
            out.append(row)
    return out, moved


def fail_rows(row, report, results):
    if report is None or "error" in report:
        yield {"id": row["id"], "family": row["family"], "split": row["split"], "where": row["_where"],
               "turn": None, "failures": ["run_failed"], "error": (report or {}).get("error")}
        return
    for r in results:
        if not r["failures"]:
            continue
        turn = row["turns"][r["turn"]]
        yield {"id": row["id"], "family": row["family"], "split": row["split"], "where": row["_where"], "start": row["start"],
               "turn": r["turn"], "text": turn["text"], "expect": r["label"], "observed": r["observed"],
               "failures": r["failures"], "decision": r.get("decision"), "route": r.get("route"), "floor": r.get("floor"),
               "after": r.get("after"), "masked": r.get("masked"), "facts": turn.get("facts"), "stated": r.get("stated"),
               "wrongFacts": r.get("wrongFacts")}


def main(argv=None):
    p = argparse.ArgumentParser(description="Run the text simulation corpus through the scenario CLI and score it.")
    p.add_argument("paths", nargs="*", help="corpus .jsonl files or folders (default qa/textsim/corpus)")
    p.add_argument("--mind", default="extractors", help="needle, extractors or candidate:<file>")
    p.add_argument("--needle", default=NEEDLE, help="Needle 3 archive for --mind needle")
    p.add_argument("--cli", default=str(CLI), help="ScenarioCli.dll")
    p.add_argument("--dotnet", default="dotnet")
    p.add_argument("--jobs", type=int, default=os.cpu_count() or 4)
    p.add_argument("--timeout", type=int, default=300)
    p.add_argument("--holdout", action="store_true", help="score the holdout split instead of dev (needs a passing manifest)")
    p.add_argument("--manifest", default=str(simlib.MANIFEST))
    p.add_argument("--family", help="only families matching this regular expression")
    p.add_argument("--limit", type=int, help="only the first N conversations after dedupe and split")
    p.add_argument("--out", help="write the JSON report here")
    p.add_argument("--md", help="write the Markdown table here")
    p.add_argument("--fail-list", help="write one JSON line per failing turn here")
    p.add_argument("--traces", help="write one JSON line per conversation with the raw CLI report here")
    p.add_argument("--rescore", help="score the raw reports from an earlier --traces file instead of running the CLI")
    p.add_argument("--strict", action="store_true", help="exit 1 when any row is refused")
    p.add_argument("--validate-only", action="store_true", help="load, validate and dedupe, then stop")
    args = p.parse_args(argv)

    files = simlib.corpus_files(args.paths)
    rows, refused = simlib.load(files)
    for r in refused:
        print(f"refused {r['where']}: {r['error']}", file=sys.stderr)
    kept, dropped = simlib.dedupe(rows)
    conflicts = simlib.label_conflicts(kept)
    for c in conflicts[:20]:
        print(f"label conflict: {c['id']} {c['expect']} is near {c['similarTo']} {c['theirExpect']}", file=sys.stderr)
    sizes = simlib.family_sizes(kept)
    big = {f: n for f, n in sizes.items() if n > simlib.FAMILY_LIMIT}
    for family, n in sorted(big.items()):
        print(f"warning: family {family} has {n} rows (limit {simlib.FAMILY_LIMIT})", file=sys.stderr)
    manifest = simlib.read_manifest(args.manifest)
    if manifest is None:
        status = "absent"
    else:
        problems = simlib.check_manifest(manifest, files)
        status = "ok" if not problems else "mismatch: " + "; ".join(problems[:5])
    if args.holdout and status != "ok":
        print(f"holdout results need a frozen corpus; manifest {status}. Run freeze.py first.", file=sys.stderr)
        return 2
    selected, moved = select(kept, manifest, args.holdout)
    if args.family:
        pattern = re.compile(args.family)
        selected = [r for r in selected if pattern.search(r["family"])]
    if args.limit:
        selected = selected[:args.limit]
    split = "holdout" if args.holdout else "dev"
    summary = {"files": [str(f) for f in files], "loaded": len(rows) + len(refused), "refused": len(refused),
               "duplicatesDropped": len(dropped), "afterDedupe": len(kept), "labelConflicts": len(conflicts),
               "families": len({r["family"] for r in kept}), "familiesOverLimit": len(big),
               "movedToHoldoutByManifest": moved, "selected": len(selected), "split": split}
    print(json.dumps(summary), file=sys.stderr)
    if args.validate_only:
        return 1 if args.strict and refused else 0

    started = time.time()
    runs = [None] * len(selected)
    if args.rescore:
        saved = {}
        with open(args.rescore, encoding="utf-8") as handle:
            for line in handle:
                item = json.loads(line)
                saved[item["id"]] = item
        if saved and next(iter(saved.values())).get("mind") != args.mind:
            print(f"--rescore file was run with another mind; pass --mind {next(iter(saved.values())).get('mind')}", file=sys.stderr)
            return 2
        for i, row in enumerate(selected):
            report = saved.get(row["id"], {}).get("report") or {"error": "not in the traces file"}
            if saved.get(row["id"], {}).get("turns") != [t["text"] for t in row["turns"]]:
                report = {"error": "traces file holds other text for this id"}
            runs[i] = scored_run(row, report)
    else:
        flags = mind_flags(args.mind, args.needle)
        with concurrent.futures.ThreadPoolExecutor(max_workers=max(1, args.jobs)) as pool:
            futures = {pool.submit(run_case, args, flags, row): i for i, row in enumerate(selected)}
            done = 0
            for future in concurrent.futures.as_completed(futures):
                i = futures[future]
                runs[i] = scored_run(selected[i], future.result())
                done += 1
                if done % 200 == 0:
                    print(f"{done}/{len(selected)} in {time.time() - started:.0f}s", file=sys.stderr)
    if args.traces and not args.rescore:
        with open(args.traces, "w", encoding="utf-8") as handle:
            for row, rep, _ in runs:
                handle.write(json.dumps({"id": row["id"], "mind": args.mind, "split": split,
                                         "turns": [t["text"] for t in row["turns"]], "report": rep}, ensure_ascii=False) + "\n")
    scored = simlib.score(runs)
    report = {"schema": "textsim.report.v1", "mind": args.mind, "split": split, "manifest": status,
              "rows": {"loaded": summary["loaded"], "refused": len(refused), "duplicatesDropped": len(dropped),
                       "afterDedupe": len(kept), "labelConflicts": len(conflicts), "run": len(selected),
                       "movedToHoldoutByManifest": moved},
              "refusedRows": refused, "labelConflicts": conflicts[:200], "duplicates": dropped[:200], "seconds": round(time.time() - started, 1),
              "score": scored}
    if args.out:
        Path(args.out).write_text(json.dumps(report, indent=1) + "\n", encoding="utf-8")
    md = simlib.markdown(report)
    if args.md:
        Path(args.md).write_text(md, encoding="utf-8")
    if args.fail_list:
        with open(args.fail_list, "w", encoding="utf-8") as handle:
            for row, rep, results in runs:
                for item in fail_rows(row, rep, results):
                    handle.write(json.dumps(item, ensure_ascii=False) + "\n")
    print(md)
    if scored["failedRuns"]:
        return 1
    return 1 if args.strict and refused else 0


if __name__ == "__main__":
    sys.exit(main())
