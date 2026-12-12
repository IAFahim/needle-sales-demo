import argparse
import json
import re
from pathlib import Path

from homeowner_sim import corpus_held_keys, read_rows
from utterance_split import QA, exclusion_hashes, fingerprint, needle_test_keys, utterance_key


def reader_fixtures(path):
    for n, source in enumerate(path.read_text(encoding="utf-8").splitlines(), 1):
        line = source.strip()
        if line.startswith("//"):
            continue
        if re.match(r'\("RP\d+",', line):
            strings = re.findall(r'"(?:[^"\\]|\\.)*"', line)[2:3]
        else:
            line = re.sub(r'\b(?:Answers|Needle)\("[^"\\]*"\)|, "(?:yes|no)"\)', "", line)
            strings = re.findall(r'"(?:[^"\\]|\\.)*"', line)
        for literal in strings:
            try:
                yield n, utterance_key(json.loads(literal))
            except json.JSONDecodeError:
                continue


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--rows", type=Path)
    args = parser.parse_args()
    test = exclusion_hashes("needle-test.sha256")
    if args.rows:
        rows = read_rows(args.rows)
        if len(rows) != 4412 or needle_test_keys(rows) != test:
            parser.error("the fingerprints do not match the pinned 4,412-row test set")

    bench = QA / "bench/lines.jsonl"
    corpora = [QA / "homeowner-sim/lines.jsonl", *sorted((QA / "breakers").glob("*.jsonl"))]
    held = corpus_held_keys()
    failures = 0
    for path in [*corpora, bench]:
        keys = [utterance_key(row["text"]) for row in read_rows(path)]
        overlap = sum(fingerprint(key) in test or path == bench and key in held for key in keys)
        if overlap:
            print(f"{path.relative_to(QA)}: {overlap} overlapping rows")
            failures += overlap
    for path in (QA.parent / "checks/RolePlayChecks.cs", QA.parent / "voice/Checks.cs"):
        for line, key in reader_fixtures(path):
            if fingerprint(key) in test:
                print(f"{path.relative_to(QA.parent)}:{line}: overlapping fixture")
                failures += 1
    if failures == 0:
        print(f"No overlaps across {len(corpora)} corpora, the benchmark and the answer-reader fixtures")
    return int(failures != 0)


if __name__ == "__main__":
    raise SystemExit(main())
