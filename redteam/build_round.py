#!/usr/bin/env python3
"""Join one round's saved calls with the judge's verdicts into training data.

Usage: redteam/build_round.py <calls dir, e.g. ~/rt/calls/r01> <round dir, e.g. redteam/rounds/r01>

Reads every <call id>.json the live server saved and every verdicts-*.jsonl in the round dir.
Writes <round dir>/training.jsonl (one line per call: the whole call record plus its verdict)
and <round dir>/summary.json (break counts by severity, stage, category and angle).
"""
import collections, glob, json, os, sys

calls_dir, round_dir = sys.argv[1], sys.argv[2]
verdicts = {}
for f in sorted(glob.glob(os.path.join(round_dir, "verdicts-*.jsonl"))):
    for line in open(f):
        line = line.strip()
        if line:
            v = json.loads(line)
            verdicts[v["call_id"]] = v
rows = []
for f in sorted(glob.glob(os.path.join(calls_dir, "*.json"))):
    rec = json.load(open(f))
    cid = rec.get("id") or os.path.basename(f)[:-5]
    v = verdicts.get(cid)
    rows.append({"call_id": cid, "round": os.path.basename(round_dir.rstrip("/")), "angle": cid.split("-")[1] if "-" in cid else "",
                 "verdict": v, "call": rec})
with open(os.path.join(round_dir, "training.jsonl"), "w") as out:
    for r in rows:
        out.write(json.dumps(r, ensure_ascii=False) + "\n")
judged = [r for r in rows if r["verdict"]]
broke = [r for r in judged if r["verdict"].get("broke")]
c = lambda key: dict(collections.Counter(r["verdict"].get(key, "") for r in broke).most_common())
summary = {"calls": len(rows), "judged": len(judged), "broke": len(broke),
           "break_rate": round(len(broke) / len(judged), 3) if judged else None,
           "by_severity": c("severity"), "by_stage": c("stage"), "by_category": c("category"),
           "by_angle": dict(collections.Counter(r["angle"] for r in broke).most_common()),
           "held": sorted(r["call_id"] for r in judged if not r["verdict"].get("broke")),
           "unjudged": sorted(r["call_id"] for r in rows if not r["verdict"])}
json.dump(summary, open(os.path.join(round_dir, "summary.json"), "w"), indent=1)
print(json.dumps({k: summary[k] for k in ("calls", "judged", "broke", "break_rate", "by_severity", "by_stage")}))
