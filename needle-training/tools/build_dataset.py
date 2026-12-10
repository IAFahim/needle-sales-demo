"""Gather every generated caller line into one deduplicated Needle training set.

Sources (all made-up lines, no real callers):
  pr11  voice/Experiment/data/*.jsonl      per-question lines from the PR 11 experiment
  cand  data/candidate/*.jsonl              question-free intent lines from the earlier candidate work
  sim   qa/homeowner-sim/lines.jsonl and qa/breakers/<area>-r<N>.jsonl from the role-play thread
        (read from --sim-root; split "fix" trains, split "held" is a test set)
  fuzz  any extra jsonl passed with --fuzz  (same row shape as pr11: q, text, expect)

Test sets never enter training:
  pr11 split heldout and fresh (4,412 lines), candidate holdout-v1..v4, sim split held.
A training line whose normalized text equals any test line is dropped too.

Writes:
  data/rows-train.jsonl   one flat row per training example (q, text, outcome, src, id)
  data/rows-test.jsonl    the held-out and fresh rows, unchanged, for scoring
  data/manifest.json      counts, drops and hashes

render.py turns rows into the Needle finetune format (system, query, tools, answers, reasoning).
"""
import argparse
import glob
import hashlib
import json
import random
import re
from collections import Counter
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
EXP = ROOT / "voice" / "Experiment"
OUT = Path(__file__).resolve().parents[1] / "data"
DESIGN = json.loads((EXP / "designs" / "v10.json").read_text())
QUESTIONS = list(DESIGN["merged"].keys())

# candidate intent label -> merged outcome; question-free, so paired with a random question.
# unclear, acknowledge and active_hazard depend on the question or have no tool, so they are left out.
CAND = {
    "stop_contact": "stop", "cancel_agreement": "cancel", "request_person": "human",
    "sensitive_event": "sensitive", "unlawful_request": "unlawful", "dnc_policy": "dnc",
    "service_issue": "service", "caller_identity": "purpose", "repeat": "repeat",
    "callback_request": "callback", "decline": "decline",
}


# role-play thread: question -> design question, expected -> outcome
SIM_Q = {"identity": "name", "homeowner": "homeowner", "utility": "utility", "solar": "solar",
         "ownership": "ownership", "roof_condition": "roof_condition", "shade": "shade",
         "bills_current": "bills_current", "credit": "credit", "roof_type": "roof_type", "bill": "bill"}
SIM_E = {"Yes": "yes", "No": "no", "Renter": "renter", "Stop": "stop", "Human": "human", "Decline": "decline",
         "CallBack": "callback", "Repeat": "repeat", "Purpose": "purpose", "IdentityQuestion": "purpose",
         "Unclear": "unclear"}
# outcomes that do not depend on the question; lines asked at a question with no label set keep these only
FREE = {"stop", "human", "decline", "callback", "repeat", "purpose", "sensitive"}
SENSITIVE_KINDS = ("medical", "grief", "passing", "death")


def sim_outcome(r):
    """(question, outcome) for a role-play line, or a drop reason string."""
    e = r["expected"]
    if e == "Review":
        if not any(k in r.get("kind", "") for k in SENSITIVE_KINDS):
            return "sim_review_other"
        out = "sensitive"
    elif e in SIM_E:
        out = SIM_E[e]
    else:
        return "sim_expected_" + e.split(":")[0]
    q = SIM_Q.get(r["question"])
    if q is None or (q in ("roof_type", "bill") and out in ("yes", "no", "renter", "unclear")):
        # no label set for this question, or a yes/no the design reads another way: keep only question-free outcomes
        return (None, out) if out in FREE else "sim_question_" + r["question"]
    if q == "homeowner" and out == "renter":
        out = "no"  # the homeowner set reads a renter as no
    return (q, out)


def norm(text):
    text = text.lower().replace("’", "'")
    text = re.sub(r"[^a-z0-9' ]+", " ", text)
    return re.sub(r"\s+", " ", text).strip()


def sha(path):
    return hashlib.sha256(Path(path).read_bytes()).hexdigest()


def outcomes(q):
    return set(DESIGN["merged"][q]["map"].values())


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--fuzz", nargs="*", default=[], help="extra jsonl files with q/text/expect rows")
    ap.add_argument("--sim-root", default=None, help="checkout holding qa/homeowner-sim and qa/breakers")
    ap.add_argument("--seed", type=int, default=20261210)
    args = ap.parse_args()
    rng = random.Random(args.seed)

    test, train, drops, sources = [], [], Counter(), {}
    for f in sorted(glob.glob(str(EXP / "data" / "*.jsonl"))):
        sources[str(Path(f).relative_to(ROOT))] = sha(f)
        for line in open(f):
            r = json.loads(line)
            if r["split"] != "dev":
                test.append(r)
                continue
            train.append({"q": r["q"], "text": r["text"], "outcome": r["expect"], "src": "pr11:" + Path(f).stem,
                          "id": r["id"], "family": r.get("seed", r["id"])})
    for f in sorted(glob.glob(str(ROOT / "data" / "candidate" / "*.jsonl"))):
        name = Path(f).stem
        if name.startswith("holdout") or name == "python-predictions":
            continue
        sources[str(Path(f).relative_to(ROOT))] = sha(f)
        for line in open(f):
            r = json.loads(line)
            if r["label"] not in CAND:
                drops["cand_label_" + r["label"]] += 1
                continue
            train.append({"q": rng.choice(QUESTIONS), "text": r["text"], "outcome": CAND[r["label"]],
                          "src": "cand:" + name, "id": r["id"], "family": r.get("family", r["id"])})
    sim_test = []
    if args.sim_root:
        sim_files = [Path(args.sim_root) / "qa" / "homeowner-sim" / "lines.jsonl"]
        sim_files += sorted((Path(args.sim_root) / "qa" / "breakers").glob("*-r*.jsonl"))
        for f in sim_files:
            if not f.exists():
                continue
            sources["sim:" + str(f.relative_to(args.sim_root))] = sha(f)
            for line in open(f):
                r = json.loads(line)
                if r["split"] != "fix":
                    sim_test.append({**r, "src": "sim:" + f.stem})
                    continue
                got = sim_outcome(r)
                if isinstance(got, str):
                    drops[got] += 1
                    continue
                q, out = got
                train.append({"q": q or rng.choice(QUESTIONS), "text": r["text"], "outcome": out,
                              "src": "sim:" + f.stem, "id": r["id"], "family": r.get("kind", "")})
    for f in args.fuzz:
        sources[f] = sha(f)
        for i, line in enumerate(open(f)):
            r = json.loads(line)
            q, text, out = r.get("q"), r.get("text"), r.get("expect", r.get("outcome"))
            if not (q and text and out):
                drops["fuzz_missing_field"] += 1
                continue
            if r.get("split") in ("heldout", "fresh", "test"):
                drops["fuzz_marked_test"] += 1
                continue
            train.append({"q": q, "text": text, "outcome": out, "src": "fuzz:" + Path(f).stem,
                          "id": r.get("id", f"{Path(f).stem}-{i}"), "family": r.get("seed", r.get("id", ""))})

    test_texts = {norm(r["text"]) for r in test}
    for f in sorted(glob.glob(str(ROOT / "data" / "candidate" / "holdout-v*.jsonl"))):
        test_texts |= {norm(json.loads(l)["text"]) for l in open(f)}
    test_texts |= {norm(r["text"]) for r in sim_test}

    kept, seen = [], set()
    for r in train:
        if r["q"] not in DESIGN["merged"]:
            drops["unknown_question"] += 1
            continue
        if r["outcome"] not in outcomes(r["q"]):
            drops[f"no_tool_for_{r['outcome']}"] += 1
            continue
        n = norm(r["text"])
        if not n:
            drops["empty"] += 1
            continue
        if n in test_texts:
            drops["same_text_as_test"] += 1
            continue
        key = (r["q"], n)
        if key in seen:
            drops["duplicate"] += 1
            continue
        seen.add(key)
        kept.append(r)

    # a text that appears under two questions with different outcomes is fine; the same (q, text) twice is not.
    OUT.mkdir(parents=True, exist_ok=True)
    with open(OUT / "rows-train.jsonl", "w") as h:
        for r in kept:
            h.write(json.dumps(r, ensure_ascii=False) + "\n")
    with open(OUT / "rows-test.jsonl", "w") as h:
        for r in test:
            h.write(json.dumps(r, ensure_ascii=False) + "\n")
    with open(OUT / "rows-test-sim.jsonl", "w") as h:
        for r in sim_test:
            h.write(json.dumps(r, ensure_ascii=False) + "\n")
    # the same held lines in the experiment's test format (q, text, expect), where they map to a design question
    sim_exp = 0
    with open(OUT / "test-sim-experiment.jsonl", "w") as h:
        for r in sim_test:
            got = sim_outcome(r)
            if isinstance(got, str) or got[0] is None:
                continue
            q, out = got
            h.write(json.dumps({"q": q, "text": r["text"], "expect": out, "accept": [], "also": [], "tag": r.get("kind", ""),
                                "src": r["src"], "id": r["id"], "split": "simheld"}, ensure_ascii=False) + "\n")
            sim_exp += 1
    manifest = {
        "seed": args.seed,
        "sources": sources,
        "train_rows": len(kept),
        "test_rows": len(test),
        "test_sim_rows": len(sim_test),
        "test_sim_experiment_rows": sim_exp,
        "train_by_source": dict(Counter(r["src"] for r in kept)),
        "train_by_outcome": dict(Counter(r["outcome"] for r in kept).most_common()),
        "drops": dict(drops),
        "rows_train_sha256": sha(OUT / "rows-train.jsonl"),
        "rows_test_sha256": sha(OUT / "rows-test.jsonl"),
    }
    (OUT / "manifest.json").write_text(json.dumps(manifest, indent=1) + "\n")
    print(json.dumps(manifest, indent=1))


if __name__ == "__main__":
    main()
