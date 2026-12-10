"""Render flat rows into the Needle finetune JSONL format.

Each row becomes one example for the merged per-question label set of designs/v10.json, the set the C1 arm uses:
  system    the v10 system prompt with the agent's question filled in
  query     the caller's words
  tools     the question's merged tools
  answers   the one call that maps to the row's outcome
  reasoning one short line, because the C# runtime always opens a think block before the call

usage: python3 render.py rows-train.jsonl out.jsonl [--limit N] [--seed S] [--balance]
"""
import argparse
import json
import random
import re
from collections import Counter, defaultdict
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
EXP = ROOT / "voice" / "Experiment"
DESIGN = json.loads((EXP / "designs" / "v10.json").read_text())
LINES = {}
for m in re.finditer(r'new\("(\w+)", "((?:[^"\\]|\\.)*)"', (EXP / "QuestionSets.cs").read_text()):
    LINES[m.group(1)] = m.group(2)


def calls_for(q):
    """outcome -> list of (tool, enum value or None), in design order."""
    out = defaultdict(list)
    for key, outcome in DESIGN["merged"][q]["map"].items():
        name, _, value = key.partition("=")
        out[outcome].append((name, value or None))
    return out


CALLS = {q: calls_for(q) for q in DESIGN["merged"]}
DESC = {t["name"]: t["description"] for q in DESIGN["merged"] for t in DESIGN["merged"][q]["tools"]}


def words(text):
    return set(re.findall(r"[a-z']+", text.lower().replace("’", "'")))


def pick(q, outcome, text):
    options = CALLS[q][outcome]
    said = words(text)
    for name, value in options:
        if value and set(value.replace("_", " ").replace("dont", "don't").split()) <= said:
            return name, value
    return options[0]


def render(row):
    q = row["q"]
    name, value = pick(q, row["outcome"], row["text"])
    args = {"answer": value} if value else {}
    if value:
        reasoning = f"The caller answers the question: {value.replace('_', ' ')}."
    else:
        reasoning = DESC[name]
    return {
        "system": DESIGN["system"].replace("{question}", LINES[q]),
        "query": DESIGN["query"].replace("{question}", LINES[q]).replace("{text}", row["text"]),
        "tools": DESIGN["merged"][q]["tools"],
        "answers": [{"name": name, "arguments": args}],
        "reasoning": reasoning,
    }


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("rows")
    ap.add_argument("out")
    ap.add_argument("--limit", type=int, default=0)
    ap.add_argument("--seed", type=int, default=0)
    ap.add_argument("--balance", action="store_true", help="cap each outcome at limit/outcomes before filling")
    a = ap.parse_args()
    rows = [json.loads(l) for l in open(a.rows)]
    rng = random.Random(a.seed)
    rng.shuffle(rows)
    if a.limit and a.balance:
        by = defaultdict(list)
        for r in rows:
            by[r["outcome"]].append(r)
        cap = a.limit // len(by)
        chosen = [r for v in by.values() for r in v[:cap]]
        rest = [r for v in by.values() for r in v[cap:]]
        rng.shuffle(rest)
        rows = chosen + rest[: max(0, a.limit - len(chosen))]
        rng.shuffle(rows)
    elif a.limit:
        rows = rows[: a.limit]
    with open(a.out, "w") as h:
        for r in rows:
            h.write(json.dumps(render(r), ensure_ascii=False, separators=(",", ":")) + "\n")
    print(len(rows), dict(Counter(r["outcome"] for r in rows)))


if __name__ == "__main__":
    main()
