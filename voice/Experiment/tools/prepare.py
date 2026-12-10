"""Build the shared test set: seeds -> ids, a held-out split by seed, and speech-to-text style variants.

python3 prepare.py OUTDIR seed1.jsonl seed2.jsonl ...
Writes OUTDIR/seeds.jsonl (every seed with id and split) and OUTDIR/variants.jsonl (noisy copies, same split as their seed).
The held-out split (about 20% of seeds per question and expected outcome) is never used to tune any arm.
"""
import json, random, re, sys, hashlib, collections

out, files = sys.argv[1], sys.argv[2:]
rows = []
for f in files:
    for line in open(f, encoding="utf-8"):
        line = line.strip()
        if line:
            rows.append(json.loads(line))
# stable ids and a stable split: hash of the text decides, within each (q, expect) group
groups = collections.defaultdict(list)
for r in rows:
    r["id"] = "s" + hashlib.sha1((r["q"] + "|" + r["text"]).encode()).hexdigest()[:10]
    groups[(r["q"], r["expect"])].append(r)
for key, items in groups.items():
    items.sort(key=lambda r: r["id"])
    rng = random.Random(key[0] + key[1])
    rng.shuffle(items)
    n = max(1, round(len(items) * 0.2)) if len(items) >= 3 else 0
    for i, r in enumerate(items):
        r["split"] = "heldout" if i < n else "dev"

FILLERS = ["uh", "um", "uh", "like", "you know", "i mean", "uhh"]
LEADS = ["oh", "well", "so", "uh", "um", "oh uh", "well uh", "hmm"]
SUBS = [  # (pattern, replacement) sound-alike slips that keep the meaning
    (r"\bleased\b", "least"), (r"\blease\b", "lease"), (r"\bpg&e\b", "pg and e"), (r"\bpg&e\b", "pge"), (r"\bpg&e\b", "p g and e"),
    (r"\bsolar\b", "soler"), (r"\bshingles?\b", "single"), (r"\byeah\b", "yeah yeah"), (r"\byes\b", "yes yes"),
    (r"\bthey're\b", "there"), (r"\byou're\b", "your"), (r"\bit's\b", "its"), (r"\bdon't\b", "dont"), (r"\bi'm\b", "im"),
    (r"\bgoing to\b", "gonna"), (r"\bwant to\b", "wanna"), (r"\bbecause\b", "cause"),
]

def words(t): return t.split()

def variant(text, rng):
    t = text
    ops = rng.sample(["lower", "fill", "lead", "sub", "stutter", "tail", "cut_punct"], k=rng.randint(1, 3))
    for op in ops:
        if op == "lower":
            t = t.lower()
        elif op == "cut_punct":
            t = re.sub(r"[.,!?;]+", "", t)
        elif op == "fill":
            w = words(t)
            if len(w) >= 2:
                i = rng.randint(1, len(w) - 1)
                w.insert(i, rng.choice(FILLERS))
                t = " ".join(w)
        elif op == "lead":
            t = rng.choice(LEADS) + " " + t[0].lower() + t[1:] if t else t
        elif op == "sub":
            cands = [(p, s) for p, s in SUBS if re.search(p, t, re.I)]
            if cands:
                p, s = rng.choice(cands)
                t = re.sub(p, s, t, count=1, flags=re.I)
        elif op == "stutter":
            w = words(t)
            if w:
                i = rng.randrange(len(w))
                if w[i].isalpha() and len(w[i]) <= 6:
                    w.insert(i, w[i])
                    t = " ".join(w)
        elif op == "tail":
            if not re.search(r"\?\s*$", t):
                t = t.rstrip(" .") + rng.choice([" you know", " so", " yeah", "..."])
    return t

variants = []
for r in rows:
    rng = random.Random(r["id"])
    seen = {r["text"].lower()}
    tries = 0
    while len(seen) < 4 and tries < 20:
        tries += 1
        v = variant(r["text"], rng)
        # a tail of "yeah" on a no, or a filler inside a short stop, could change the meaning: keep tails off non-answers and negatives
        if v.endswith(" yeah") and r["expect"] not in ("yes",):
            continue
        if v.lower() in seen:
            continue
        seen.add(v.lower())
        d = dict(r)
        d["text"] = v
        d["id"] = r["id"] + "v" + str(len(seen) - 1)
        d["seed"] = r["id"]
        d["tag"] = (r.get("tag") or "") + "+noise"
        variants.append(d)

with open(out + "/seeds.jsonl", "w") as f:
    for r in rows: f.write(json.dumps(r) + "\n")
with open(out + "/variants.jsonl", "w") as f:
    for r in variants: f.write(json.dumps(r) + "\n")
c = collections.Counter((r["split"]) for r in rows)
print(len(rows), "seeds", dict(c), len(variants), "variants")
