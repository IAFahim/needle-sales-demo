"""Question-pass accuracy only (the safety pass ignored), split into answer lines and non-answer lines.
python3 qpass.py TESTSET RESULTS..."""
import json, sys, collections
sys.path.insert(0, __file__.rsplit("/", 1)[0])
from score import acceptable
rows = {json.loads(l)["id"]: json.loads(l) for l in open(sys.argv[1])}
ANS = {"yes", "no", "shingle", "tile", "other_roof", "number"}
for f in sys.argv[2:]:
    res = collections.defaultdict(dict)
    for l in open(f):
        d = json.loads(l); res[d["result"]["arm"]][d["id"]] = d["result"]
    for arm in sorted(res):
        if "@" in arm and not arm.endswith("@0"): continue
        a = [0, 0]; o_ = [0, 0]; yn = collections.Counter()
        for i, x in res[arm].items():
            q = [p for p in x["raw"] if p.get("pass") == "question"]
            if not q: continue
            r = rows[i]; lab = q[0].get("label") or "unclear"
            good = lab in acceptable(r) or (r["expect"] == "number" and ((lab == "yes" and r.get("value", 0) >= 150) or (lab == "no" and r.get("value", 0) < 150)))
            if r["expect"] in ANS: a[0] += good; a[1] += 1; yn[(r["expect"] if r["expect"] != "number" else "num", lab)] += 1
            else: o_[0] += (lab == "unclear" or good); o_[1] += 1
        print(f"{f.split('/')[-1]} {arm}: answers right {100*a[0]/max(1,a[1]):.1f}% of {a[1]}; non-answers kept off answers {100*o_[0]/max(1,o_[1]):.1f}% of {o_[1]}")
        print("   yes->", {k[1]: v for k, v in yn.items() if k[0] == "yes"}, " no->", {k[1]: v for k, v in yn.items() if k[0] == "no"})
