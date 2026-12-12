import hashlib
import json
import re
import unicodedata
from functools import cache
from pathlib import Path


QA = Path(__file__).resolve().parent


def check_files(root):
    for path in sorted(root.rglob("*.cs")):
        relative = path.relative_to(root)
        if {"bin", "obj"} & set(relative.parts):
            continue
        if relative.parts[0] == "checks" or path.stem.endswith("Checks"):
            yield path


def utterance_key(text):
    text = unicodedata.normalize("NFKC", text.casefold())
    text = re.sub(r"(?<=\w)['’‘ʼ](?=\w)", "", text)
    return " ".join("".join(" " if unicodedata.category(c).startswith("P") else c for c in text).split())


def fingerprint(key):
    return hashlib.sha256(key.encode("utf-8")).hexdigest()


@cache
def exclusion_hashes(name):
    return frozenset((QA / name).read_text(encoding="utf-8").splitlines())


def needle_test_keys(rows):
    return {fingerprint(key) for row in rows if (key := utterance_key(row["text"]))}


def outside_needle_test(rows):
    excluded = exclusion_hashes("needle-test.sha256")
    return [row for row in rows if fingerprint(utterance_key(row["text"])) not in excluded]


def write_rows(path, rows):
    rows = outside_needle_test(rows)
    with open(path, "w", encoding="utf-8", newline="\n") as out:
        for row in rows:
            out.write(json.dumps(row, ensure_ascii=False) + "\n")
    return rows
