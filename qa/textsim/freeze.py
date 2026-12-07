import argparse
import json
import sys
from pathlib import Path

import simlib


def main(argv=None):
    p = argparse.ArgumentParser(description="Freeze the text simulation corpus: file hashes and holdout families.")
    p.add_argument("paths", nargs="*", help="corpus .jsonl files or folders (default qa/textsim/corpus)")
    p.add_argument("--manifest", default=str(simlib.MANIFEST))
    p.add_argument("--check", action="store_true", help="verify the corpus against the manifest instead of writing it")
    args = p.parse_args(argv)
    files = simlib.corpus_files(args.paths)
    rows, refused = simlib.load(files)
    if args.check:
        manifest = simlib.read_manifest(args.manifest)
        if manifest is None:
            print(f"no manifest at {args.manifest}", file=sys.stderr)
            return 1
        problems = simlib.check_manifest(manifest, files)
        frozen = set(manifest.get("holdoutFamilies", []))
        current = {r["family"] for r in rows if r["split"] == "holdout"}
        leaked = sorted({r["family"] for r in rows if r["split"] == "dev" and r["family"] in frozen})
        problems += [f"holdout family now marked dev: {f}" for f in leaked]
        problems += [f"holdout family not in manifest: {f}" for f in sorted(current - frozen)]
        for line in problems:
            print(line, file=sys.stderr)
        print(f"manifest {'ok' if not problems else 'FAILED'}: {len(manifest.get('files', {}))} files, "
              f"{len(frozen)} holdout families, {len(problems)} problems")
        return 1 if problems else 0
    if refused:
        for r in refused:
            print(f"refused {r['where']}: {r['error']}", file=sys.stderr)
        print(f"not frozen: {len(refused)} refused rows", file=sys.stderr)
        return 1
    manifest = simlib.manifest_for(files, rows)
    Path(args.manifest).write_text(json.dumps(manifest, indent=1, sort_keys=True) + "\n", encoding="utf-8")
    print(f"froze {len(files)} files, {len(rows)} rows, {len(manifest['holdoutFamilies'])} holdout families -> {args.manifest}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
