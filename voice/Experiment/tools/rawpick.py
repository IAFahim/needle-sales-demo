"""Raw pick accuracy of a design's question pass, ignoring the floor and every word check.
python3 rawpick.py TESTSET RESULTS... (uses each file's C1@0 / C2@0 arm, or C1 / C2)"""
import json, sys, collections
sys.path.insert(0, __file__.rsplit("/", 1)[0])
from score import acceptable
rows = {}
for l in open(sys.argv[1]):
    r = json.loads(l); rows[r["id"]] = r
for f in sys.argv[2:]:
    res = collections.defaultdict(dict)
    for l in open(f):
        d = json.loads(l); res[d["result"]["arm"]][d["id"]] = d["result"]
    for arm in sorted(res):
        if "@" in arm and not arm.endswith("@0"): continue
        ok = n = 0; by = collections.Counter(); tot = collections.Counter(); picks = collections.Counter()
        for i, x in res[arm].items():
            if not x["raw"]: continue
            r = rows[i]
            q = [p for p in x["raw"] if p.get("pass") == "question"]
            s = [p for p in x["raw"] if p.get("pass") == "safety"]
            o = None
            if s and s[0].get("label") not in (None, "none"): o = s[0]["label"]
            elif q: o = q[0].get("label")
            o = o or "unclear"
            picks[o] += 1
            acc = acceptable(r)
            good = o in acc or (r["q"] == "bill" and r["expect"] == "number" and ((o == "yes" and r.get("value", 0) >= 150) or (o == "no" and r.get("value", 0) < 150)))
            n += 1; ok += good; tot[r["expect"]] += 1; by[r["expect"]] += good
        print(f"{f.split('/')[-1]} {arm}: raw right {100*ok/max(1,n):.1f}% of {n}")
        print("   by expect: " + ", ".join(f"{e} {100*by[e]/tot[e]:.0f}" for e in sorted(tot)))
        print("   picks: " + ", ".join(f"{k} {v}" for k, v in picks.most_common(8)))
