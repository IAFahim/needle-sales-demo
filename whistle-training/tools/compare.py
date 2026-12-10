"""Compare base and tuned transcripts of the same split.

Reports word error rate (Whisper English normalizer, as Cactus scores it), clips transcribed exactly, and how often
the words the call acts on survive: stop words, requests for a person, yes and no, and money amounts.

usage: python3 compare.py base.jsonl tuned.jsonl [--md]
"""
import json
import re
import sys
from collections import Counter

KEYS = {
    "stop": {"stop", "quit", "remove", "list", "call", "calling"},
    "person": {"human", "person", "agent", "manager", "supervisor", "someone", "real"},
    "yes/no": {"yes", "yeah", "yep", "yup", "no", "nope", "not", "dont", "don't"},
    "numbers": set(),
}


def words(text):
    from whisper_normalizer.english import EnglishTextNormalizer
    return EnglishTextNormalizer()(text).split()


def kept(ref, hyp):
    out = Counter()
    have = Counter(hyp)
    for group, vocab in KEYS.items():
        for w in ref:
            if (group == "numbers" and w.isdigit()) or w in vocab:
                out[group + "_total"] += 1
                if have[w] > 0:
                    have[w] -= 1
                    out[group + "_kept"] += 1
    return out


def summary(path):
    rows = [json.loads(l) for l in open(path, encoding="utf-8")]
    edits = sum(r["edits"] for r in rows)
    units = sum(r["words"] for r in rows)
    c = Counter()
    for r in rows:
        c += kept(words(r["ref"]), words(r["hyp"]))
    s = dict(clips=len(rows), wer=edits / max(units, 1), exact=sum(r["edits"] == 0 for r in rows) / len(rows))
    for g in KEYS:
        if c[g + "_total"]:
            s[g] = c[g + "_kept"] / c[g + "_total"]
            s[g + "_n"] = c[g + "_total"]
    return s, {r["id"]: r for r in rows}


def main():
    base, tuned = summary(sys.argv[1]), summary(sys.argv[2])
    md = "--md" in sys.argv
    keys = ["wer", "exact"] + [g for g in KEYS if g in base[0]]
    if md:
        print("| measure | current Whistle | tuned | n |\n|---|---|---|---|")
    for k in keys:
        n = base[0].get(k + "_n", base[0]["clips"])
        label = {"wer": "word error rate", "exact": "clips exactly right"}.get(k, f"{k} words kept")
        if md:
            print(f"| {label} | {base[0][k]:.1%} | {tuned[0][k]:.1%} | {n} |")
        else:
            print(f"{label:<22} {base[0][k]:7.1%} {tuned[0][k]:7.1%}  n={n}")
    better = sum(tuned[1][i]["edits"] < r["edits"] for i, r in base[1].items() if i in tuned[1])
    worse = sum(tuned[1][i]["edits"] > r["edits"] for i, r in base[1].items() if i in tuned[1])
    print(("\n" if md else "") + f"clips better {better}, worse {worse}, same {len(base[1]) - better - worse}")


if __name__ == "__main__":
    main()
