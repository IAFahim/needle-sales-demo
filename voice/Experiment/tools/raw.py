"""Raw Needle picks, ignoring the confidence floor and every word check: how often is the model's own label right?
python3 raw.py TESTSET RESULTS [--split dev] — for A (global pick, or the answer pick after no_global), C1 (merged pick), C2 (safety pick if not none, else local pick)."""
import json, sys, collections, argparse
sys.path.insert(0, __file__.rsplit("/",1)[0])
from score import acceptable, SAFETY
GLOBAL = {"stop_contact":"stop","cancel_agreement":"cancel","request_person":"human","sensitive_event":"sensitive","unlawful_request":"unlawful",
          "caller_identity":"purpose","dnc_policy":"dnc","service_issue":"service","no_global":"none"}
ANSWER = {"yes":"yes","no":"no","repeat":"repeat","decline":"decline","unclear":"unclear","acknowledge":"unclear"}
C = {"unsure":"unsure","call_back_later":"callback","asks_purpose":"purpose","repeat":"repeat","not_interested":"decline","renter":"renter","none":"unclear",
     "stop_contact":"stop","cancel_agreement":"cancel","request_person":"human","sensitive_event":"sensitive","unlawful_request":"unlawful","dnc_policy":"dnc","service_issue":"service",
     "no_safety_issue":"none"}
ANS = {"is_sam":"yes","not_sam":"no","owns_home":"yes","does_not_own_home":"no","with_pge":"yes","not_with_pge":"no","has_solar":"yes","no_solar":"no",
       "owns_panels":"yes","leased_panels":"no","bill_high":"yes","bill_low":"no","shingle_roof":"shingle","tile_roof":"tile","other_roof":"other_roof",
       "roof_good":"yes","roof_bad":"no","roof_shaded":"yes","roof_sunny":"no","bills_current":"yes","bills_behind":"no","credit_ok":"yes","credit_low":"no"}
C.update(ANS)
def pick(arm, raw):
    if not raw: return None, None
    if arm in ("A","A0","B"):
        g = raw[0]; o = GLOBAL.get(g["name"] or "", "unclear")
        if o == "none":
            if len(raw) > 1: return ANSWER.get(raw[1]["name"] or "", "unclear"), raw[1]["conf"]
            return "unclear", g["conf"]
        return o, g["conf"]
    if arm.startswith("C2"):
        s = raw[0]
        if s["pass"] == "safety" and C.get(s["name"] or "") not in (None, "none") and len(raw) == 1: return C[s["name"]], s["conf"]
        q = raw[-1]; return C.get(q["name"] or "", "unclear"), q["conf"]
    q = raw[-1]; return C.get(q["name"] or "", "unclear"), q["conf"]
ap = argparse.ArgumentParser(); ap.add_argument("testset"); ap.add_argument("results"); ap.add_argument("--split", default="all"); a = ap.parse_args()
rows = {json.loads(l)["id"]: json.loads(l) for l in open(a.testset)}
res = collections.defaultdict(dict)
for l in open(a.results):
    d = json.loads(l); res[d["result"]["arm"]][d["id"]] = d["result"]
common = [i for i in res["C1"] if rows[i].get("split") == a.split or a.split == "all"]
common = [i for i in common if res["C1"][i]["passes"] > 0]
print(f"lines that reach Needle (same guards for all arms): {len(common)}")
for arm in ["A", "C1", "C2"]:
    ok = 0; by = collections.Counter(); tot = collections.Counter(); conf_ok=[]; conf_bad=[]
    for i in common:
        r = rows[i]; o, c = pick(arm, res[arm][i]["raw"])
        acc = acceptable(r); good = o in acc or (o == "unclear" and r["expect"] == "unclear")
        if r["q"] == "bill" and r["expect"] == "number": good = good or (o == "yes" and r.get("value",0) >= 150) or (o == "no" and r.get("value",0) < 150)
        ok += good; tot[r["expect"]] += 1; by[r["expect"]] += good
        (conf_ok if good else conf_bad).append(c or 0)
    print(f"{arm}: raw pick right {100*ok/len(common):.1f}%   mean conf right {sum(conf_ok)/max(1,len(conf_ok)):.2f} wrong {sum(conf_bad)/max(1,len(conf_bad)):.2f}")
    print("   " + ", ".join(f"{e} {100*by[e]/tot[e]:.0f}%" for e in sorted(tot)))
