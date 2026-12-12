#!/usr/bin/env python3
"""List the Needle test rows whose words this branch has already seen, so a score of these rules on them can leave them out.

A test row counts as seen when its text, ignoring case, spacing and punctuation, equals a `fix` row of any set here
(`qa/homeowner-sim/lines.jsonl`, `qa/breakers/*.jsonl`) or a quoted line in the checks. The question is not compared: a rule
tuned on the words at one question has still seen them.

    python3 qa/needle_test_overlap.py --rows path/to/needle-training/data/rows-test.jsonl --out qa/needle-test-overlap.jsonl
    python3 qa/needle_test_overlap.py --rows ... --check qa/needle-test-overlap.jsonl   # fails if the saved list is out of date
"""
import argparse, glob, json, re, sys, unicodedata
from pathlib import Path

QA = Path(__file__).resolve().parent
CHECKS = sorted((QA.parent / "checks").glob("*.cs")) + [QA.parent / "voice/Checks.cs"]


def norm(text):
    text = "".join(" " if unicodedata.category(c).startswith("P") else c for c in text.casefold())
    return " ".join(text.split())


def seen():
    out = {}
    for path in [QA / "homeowner-sim/lines.jsonl", *sorted((QA / "breakers").glob("*.jsonl"))]:
        with open(path, encoding="utf-8") as f:
            for line in f:
                row = json.loads(line)
                if row["split"] == "fix":
                    out.setdefault(norm(row["text"]), f"{path.relative_to(QA.parent)}:{row['id']}")
    for path in CHECKS:
        # string literals, one source line at a time, so a stray quote mark cannot pair strings across lines
        for line_no, source in enumerate(path.read_text(encoding="utf-8").splitlines(), 1):
            for m in re.finditer(r'"((?:[^"\\]|\\.)+)"', source.replace("'\"'", "")):
                raw = m.group(1)
                if "\\u" in raw:
                    raw = raw.encode().decode("unicode_escape")
                out.setdefault(norm(raw), f"{path.relative_to(QA.parent)}:{line_no}")
    out.pop("", None)
    return out


def overlap(rows_path):
    known = seen()
    rows = []
    with open(rows_path, encoding="utf-8") as f:
        for line in f:
            row = json.loads(line)
            hit = known.get(norm(row["text"]))
            if hit:
                rows.append({"id": row["id"], "split": row.get("split"), "text": row["text"], "seen_in": hit})
    return rows


if __name__ == "__main__":
    a = argparse.ArgumentParser()
    a.add_argument("--rows", required=True)
    a.add_argument("--out")
    a.add_argument("--check")
    o = a.parse_args()
    rows = overlap(o.rows)
    text = "".join(json.dumps(r, ensure_ascii=False) + "\n" for r in rows)
    if o.check:
        same = Path(o.check).read_text(encoding="utf-8") == text
        print(f"{len(rows)} test rows seen here; saved list {'up to date' if same else 'OUT OF DATE'}")
        sys.exit(0 if same else 1)
    if o.out:
        Path(o.out).write_text(text, encoding="utf-8")
    print(f"{len(rows)} of the test rows were seen here")
