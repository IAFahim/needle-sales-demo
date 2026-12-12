"""Does Needle's confidence separate right picks from wrong ones? Accuracy of the question pass by confidence bin.
python3 calib.py TESTSET RESULTS ARM"""
import json, sys, collections
sys.path.insert(0, __file__.rsplit("/", 1)[0])
from score import acceptable
rows = {json.loads(l)["id"]: json.loads(l) for l in open(sys.argv[1])}
arm = sys.argv[3]
bins = collections.defaultdict(lambda: [0, 0])
for l in open(sys.argv[2]):
    d = json.loads(l); x = d["result"]
    if x["arm"] != arm: continue
    q = [p for p in x["raw"] if p.get("pass") == "question" and p.get("label")]
    if not q: continue
    r = rows[d["id"]]; o = q[0]["label"]; c = q[0]["conf"] or 0
    good = o in acceptable(r) or (o == "unclear" and r["expect"] == "unclear")
    b = min(9, int(c * 10)); bins[b][0] += good; bins[b][1] += 1
for b in sorted(bins):
    ok, n = bins[b]; print(f"conf {b/10:.1f}-{(b+1)/10:.1f}: {n:4d} picks, {100*ok/n:5.1f}% right")
