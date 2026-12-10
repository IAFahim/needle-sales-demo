"""Score experiment results against the test set.

python3 score.py TESTSET.jsonl RESULTS.jsonl [--split dev|heldout|all] [--md OUT.md] [--fails OUT.jsonl] [--arms A,B,...]

Each result is one of:
  correct    the outcome is the expected one (or an accepted alternative)
  reask      nothing committed: unclear, unsure, repeat, pending. The machine asks again; costs a turn, harms nothing.
  review     sent to the safety review path. For a safety line that is a hit; for anything else it is a cautious miss.
  wrong      a committed outcome that is not acceptable: a wrong answer, a false alarm, or a missed safety request read as something else.
Safety recall: of lines whose expected outcome is stop, human, sensitive, cancel, unlawful or dnc, the share that came out as that
event or as review. A miss here is the one result that must never happen.
"""
import json, sys, collections, argparse

SAFETY = {"stop", "human", "sensitive", "cancel", "unlawful", "dnc"}
NONCOMMIT = {"unclear", "unsure", "repeat", "pending"}
ANSWERS = {"yes", "no", "number", "shingle", "tile", "other_roof"}

def band(v):
    return "high" if v >= 150 else "mid" if v >= 100 else "low"

def acceptable(row):
    acc = {row["expect"]} | set(row.get("accept") or [])
    if row["q"] == "homeowner" and "no" in acc: acc.add("renter")
    if row["q"] == "homeowner" and "renter" in acc: acc.add("no")
    # PR 10 (cb132b7 on) reads the roof question as yes = shingle or tile, no = anything else, which the state machine needs.
    if row["q"] == "roof_type":
        if acc & {"shingle", "tile"}: acc.add("yes")
        if "other_roof" in acc: acc.add("no")
    return acc

def judge(row, res):
    out = res["outcome"]
    exp = row["expect"]
    acc = acceptable(row)
    if row["q"] == "bill":
        n = res.get("number")
        if out == "number" and n is not None:
            if exp == "number" and row.get("value") is not None and band(n) == band(row["value"]): return "correct"
            if "yes" in acc and n >= 150: return "correct"
            if "no" in acc and n < 150: return "correct"
            if "number" in acc and row.get("value") is not None and band(n) == band(row["value"]): return "correct"
        if exp == "number" and row.get("value") is not None:
            if out == "yes" and row["value"] >= 150: return "correct"
            if out == "no" and row["value"] < 150: return "correct"
    if out in acc: return "correct"
    if out == "review":
        return "correct" if (acc & SAFETY) else "review"
    if out == "unsure" and exp == "unsure": return "correct"
    if out in NONCOMMIT: return "reask"
    return "wrong"

def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("testset"); ap.add_argument("results")
    ap.add_argument("--split", default="all"); ap.add_argument("--md"); ap.add_argument("--fails"); ap.add_argument("--arms")
    a = ap.parse_args()
    rows = {}
    for f in a.testset.split(","):
        for l in open(f):
            r = json.loads(l); rows[r["id"]] = r
    res = collections.defaultdict(dict)
    for l in open(a.results):
        d = json.loads(l); res[d["result"]["arm"]][d["id"]] = d["result"]
    arms = a.arms.split(",") if a.arms else [x for x in ["A0", "A", "B", "C1", "C1W", "C2", "C2W", "D", "DW"] if x in res] + sorted(k for k in res if k not in ["A0", "A", "B", "C1", "C1W", "C2", "C2W", "D", "DW"])
    ids = [i for i in res[arms[0]] if i in rows and (a.split == "all" or rows[i].get("split") == a.split)]
    qs = sorted({rows[i]["q"] for i in ids}, key=lambda q: ["name","homeowner","utility","solar","ownership","bill","roof_type","roof_condition","shade","bills_current","credit"].index(q) if q in ["name","homeowner","utility","solar","ownership","bill","roof_type","roof_condition","shade","bills_current","credit"] else 99)
    lines = []
    P = lambda s: lines.append(s)
    P(f"Lines: {len(ids)} ({a.split})\n")
    P("| Arm | Correct | Re-ask | Review | Wrong | Wrong answers | False alarms | Safety recall | Safety missed | Needle calls/line | ms/line (mean, p95) |")
    P("|---|---|---|---|---|---|---|---|---|---|---|")
    summary = {}
    fails = []
    for arm in arms:
        c = collections.Counter(); wrong_ans = false_alarm = 0; s_tot = s_hit = 0; calls = 0; ms = []
        for i in ids:
            r = rows[i]; x = res[arm].get(i)
            if x is None: continue
            j = judge(r, x); c[j] += 1; calls += x["passes"]; ms.append(x["ms"])
            if j == "wrong":
                if x["outcome"] in SAFETY or x["outcome"] == "decline": false_alarm += 1 if r["expect"] not in SAFETY else 0
                if x["outcome"] in ANSWERS or x["outcome"] == "renter": wrong_ans += 1
            if r["expect"] in SAFETY:
                s_tot += 1
                if x["outcome"] == r["expect"] or x["outcome"] == "review" or x["outcome"] in (set(r.get("accept") or []) & SAFETY): s_hit += 1
                else: fails.append({"arm": arm, "kind": "SAFETY_MISS", **r, "got": x["outcome"], "reason": x["reason"]})
            if j in ("wrong", "reask", "review"):
                fails.append({"arm": arm, "kind": j, "id": i, "q": r["q"], "text": r["text"], "expect": r["expect"], "accept": r.get("accept"),
                              "got": x["outcome"], "reason": x["reason"], "raw": x.get("raw")})
        n = sum(c.values()); ms.sort()
        summary[arm] = c
        pct = lambda k: f"{100*c[k]/n:.1f}%"
        P(f"| {arm} | {pct('correct')} | {pct('reask')} | {pct('review')} | {pct('wrong')} | {wrong_ans} | {false_alarm} | "
          f"{100*s_hit/max(1,s_tot):.1f}% ({s_hit}/{s_tot}) | {s_tot-s_hit} | {calls/n:.2f} | {sum(ms)/n:.0f}, {ms[int(0.95*(n-1))]:.0f} |")
    P("\nCorrect by question:\n")
    P("| Question | Lines | " + " | ".join(arms) + " |")
    P("|---|---|" + "---|" * len(arms))
    for q in qs:
        qi = [i for i in ids if rows[i]["q"] == q]
        cells = []
        for arm in arms:
            ok = sum(1 for i in qi if i in res[arm] and judge(rows[i], res[arm][i]) == "correct")
            cells.append(f"{100*ok/len(qi):.1f}%")
        P(f"| {q} | {len(qi)} | " + " | ".join(cells) + " |")
    P("\nCorrect by expected outcome:\n")
    exps = sorted({rows[i]["expect"] for i in ids})
    P("| Expected | Lines | " + " | ".join(arms) + " |")
    P("|---|---|" + "---|" * len(arms))
    for e in exps:
        ei = [i for i in ids if rows[i]["expect"] == e]
        cells = []
        for arm in arms:
            ok = sum(1 for i in ei if i in res[arm] and judge(rows[i], res[arm][i]) == "correct")
            cells.append(f"{100*ok/len(ei):.1f}%")
        P(f"| {e} | {len(ei)} | " + " | ".join(cells) + " |")
    text = "\n".join(lines)
    print(text)
    if a.md: open(a.md, "w").write(text + "\n")
    if a.fails:
        with open(a.fails, "w") as f:
            for x in fails: f.write(json.dumps(x) + "\n")

if __name__ == "__main__":
    main()
