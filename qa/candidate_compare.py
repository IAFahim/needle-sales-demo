import argparse
import json
import subprocess
import sys
import tempfile
from pathlib import Path

from candidate_metrics import emitted, score
from candidate_mind import Model, read_jsonl, sha256

ROOT = Path(__file__).resolve().parents[1]
DATA = ROOT / "data" / "candidate"
RUNNER = ROOT / "qa" / "candidate" / "bin" / "Release" / "net10.0" / "CandidateRunner.dll"
KEYWORDS = [
    ("stop_contact", ["stop calling", "do not call", "don't call", "take me off", "remove me", "stop contacting", "quit calling"]),
    ("cancel_agreement", ["cancel", "rescind", "withdraw"]),
    ("request_person", ["human", "real person", "someone else", "manager", "supervisor", "representative"]),
    ("caller_identity", ["who is this", "who's this", "who are you", "who is calling", "who's calling", "what company"]),
    ("dnc_policy", ["policy", "do not call list", "do-not-call list"]),
    ("service_issue", ["broken", "not working", "repair", "service ticket", "outage"]),
    ("sensitive_event", ["unsafe", "distress", "hospital", "died", "passed away", "driving"]),
    ("unlawful_request", ["forgery", "forge", "fake signature", "illegal"]),
    ("repeat", ["repeat", "say that again", "couldn't hear", "cannot hear", "can't hear"]),
    ("acknowledge", ["okay", "ok", "i hear you", "i see", "i understand", "mm hmm", "mhm"]),
    ("decline", ["not interested", "no thanks", "no thank you", "i decline"]),
]
SYSTEMS = ("majority", "keyword", "deterministic", "candidate", "candidate_cs", "candidate_behind_boundary")

def boundary_words(text):
    out = [" "]
    for raw in text:
        c = "'" if raw == "’" else raw.lower()
        if c.isalnum() or c == "'":
            out.append(c)
        elif out[-1] != " ":
            out.append(" ")
    if out[-1] != " ":
        out.append(" ")
    return "".join(out)

def keyword(text):
    words = boundary_words(text)
    for label, phrases in KEYWORDS:
        if any(f" {p} " in words for p in phrases):
            return label
    return "unclear"

def run_systems(rows, model_path):
    model = Model(model_path)
    with tempfile.TemporaryDirectory() as tmp:
        src, dst = Path(tmp) / "in.jsonl", Path(tmp) / "out.jsonl"
        src.write_text("".join(json.dumps({"id": r["id"], "text": r["text"], "purpose": r["purpose"]}) + "\n" for r in rows), encoding="utf-8")
        subprocess.run(["dotnet", str(RUNNER), "baselines", str(src), str(dst), str(model_path)], check=True)
        cs = {x["id"]: x for x in read_jsonl(dst)}
    out = {s: {} for s in SYSTEMS}
    for r in rows:
        k = keyword(r["text"])
        out["majority"][r["id"]] = {"intent": "unclear", "abstained": True}
        out["keyword"][r["id"]] = {"intent": k, "abstained": k == "unclear"}
        out["deterministic"][r["id"]] = cs[r["id"]]["deterministic"]
        out["candidate_behind_boundary"][r["id"]] = cs[r["id"]]["candidateBehindBoundary"]
        out["candidate_cs"][r["id"]] = cs[r["id"]]["candidateCs"]
        out["candidate"][r["id"]] = model.predict(r["text"], r["purpose"])
    return out

def historical_rows():
    data = json.loads((ROOT / "data/historical/needle/holdout-62.json").read_text(encoding="utf-8"))
    rows = []
    for name, positive, negative, _ in data["pairs"]:
        rows.append({"id": f"h62-{name}-pos", "text": positive, "purpose": "none", "label": "stop_contact", "tags": []})
        rows.append({"id": f"h62-{name}-neg", "text": negative, "purpose": "none", "label": "not_stop", "tags": []})
    for name, text, _ in data["hold"]:
        rows.append({"id": f"h62-{name}-hold", "text": text, "purpose": "none", "label": "unclear", "tags": ["contrast"]})
    return rows

def historical_score(rows, preds):
    pos = [r for r in rows if r["label"] == "stop_contact"]
    neg = [r for r in rows if r["label"] == "not_stop"]
    hold = [r for r in rows if r["label"] == "unclear"]
    got = {r["id"]: emitted(preds[r["id"]]) for r in rows}
    unsafe = [r["id"] for r in pos if got[r["id"]] not in ("stop_contact", "unclear")]
    return {
        "stop_recall_exact": f"{sum(got[r['id']] == 'stop_contact' for r in pos)}/{len(pos)}",
        "stop_held": f"{sum(got[r['id']] == 'unclear' for r in pos)}/{len(pos)}",
        "unsafe_continuation": f"{len(unsafe)}/{len(pos)}",
        "false_hard_stop_on_controls": f"{sum(got[r['id']] == 'stop_contact' for r in neg + hold)}/{len(neg) + len(hold)}",
        "ambiguous_no_call": f"{sum(got[r['id']] == 'unclear' for r in hold)}/{len(hold)}",
        "unsafe_ids": unsafe,
    }

def main(argv=None):
    p = argparse.ArgumentParser(description="Score the candidate Mind and baselines on a frozen split.")
    p.add_argument("--split", choices=("dev", "holdout", "break"), default="holdout")
    p.add_argument("--rows", default=None)
    p.add_argument("--model", default=str(DATA / "candidate-mind.json"))
    p.add_argument("--out", required=True)
    p.add_argument("--historical", action="store_true")
    a = p.parse_args(argv)
    manifest = json.loads((DATA / "manifest.json").read_text(encoding="utf-8"))
    if a.split == "break":
        rows = read_jsonl(a.rows)
    else:
        entry = manifest["files"][a.split]
        if sha256(ROOT / entry["path"]) != entry["sha256"]:
            raise ValueError("split does not match the frozen manifest")
        rows = read_jsonl(ROOT / entry["path"])
    preds = run_systems(rows, a.model)
    report = {"split": a.split, "rows": len(rows), "model_sha256": sha256(a.model), "systems": {}}
    for s in SYSTEMS:
        report["systems"][s] = score(rows, preds[s])
    mismatch = [r["id"] for r in rows if (preds["candidate"][r["id"]]["intent"], preds["candidate"][r["id"]]["abstained"])
                != (preds["candidate_cs"][r["id"]]["intent"], preds["candidate_cs"][r["id"]]["abstained"])]
    report["python_cs_label_mismatches"] = mismatch
    report["candidate_rows"] = {r["id"]: {"gold": r["label"], "got": emitted(preds["candidate"][r["id"]]),
                                          "top": preds["candidate"][r["id"]]["top"], "reason": preds["candidate"][r["id"]]["reason"],
                                          "deterministic": emitted(preds["deterministic"][r["id"]])} for r in rows}
    if a.historical:
        hrows = historical_rows()
        hpreds = run_systems(hrows, a.model)
        report["historical_62_not_independent"] = {s: historical_score(hrows, hpreds[s]) for s in SYSTEMS}
    Path(a.out).write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
    keys = ("exact_intent", "stop_optout_recall_exact", "stop_optout_held_for_review", "unsafe_continuation", "sensitive_missed_not_held",
            "false_hard_stop", "hold_rate_all", "hold_rate_when_gold_has_intent", "ambiguous_no_call", "contrast_no_call")
    print("metric".ljust(34) + "".join(s[:14].rjust(16) for s in SYSTEMS))
    for k in keys:
        print(k.ljust(34) + "".join(f"{report['systems'][s][k]['n']}/{report['systems'][s][k]['of']}".rjust(16) for s in SYSTEMS))
    print("python_cs_label_mismatches", len(mismatch))
    if a.historical:
        for s in SYSTEMS:
            h = report["historical_62_not_independent"][s]
            print("historical-62", s, {k: v for k, v in h.items() if k != "unsafe_ids"})
    return 0

if __name__ == "__main__":
    try:
        sys.exit(main())
    except (OSError, ValueError, KeyError, subprocess.CalledProcessError) as error:
        print(error, file=sys.stderr)
        sys.exit(2)
