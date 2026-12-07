import argparse
import hashlib
import json
import math
import re
import sys
from collections import Counter, defaultdict
from pathlib import Path

EVENTS = set("Pending Unclear Stop Cancel Human IdentityQuestion DncPolicy ServiceIssue Sensitive Unlawful Repeat Acknowledge Decline".split())
PROTECTED = set("Stop Cancel Human DncPolicy Sensitive Unlawful ServiceIssue IdentityQuestion".split())
CONTINUING = {"Acknowledge", "Repeat"}
NO_PREDICTION = "NoPrediction"

def lines(path):
    with Path(path).open(encoding="utf-8") as stream:
        for n, line in enumerate(stream, 1):
            if not line.strip():
                continue
            try:
                value = json.loads(line)
            except ValueError:
                raise ValueError(f"invalid JSON at {path}:{n}") from None
            if not isinstance(value, dict):
                raise ValueError(f"expected object at {path}:{n}")
            yield value

def ident(value, field):
    pattern = r"[A-Za-z0-9._:/-]{1,100}" if field in ("id", "prediction id") else r"[\w.:/+ -]{1,120}"
    if not isinstance(value, str) or not re.fullmatch(pattern, value):
        raise ValueError(f"invalid {field}")
    return value

def tags(conversation, turn, key):
    values = turn.get(key, conversation.get(key, []))
    if isinstance(values, str):
        values = [values]
    if not isinstance(values, list):
        raise ValueError(f"invalid {key}")
    return sorted({ident(v, key) for v in values})

def corpus(path):
    turns, families, fingerprints, seen = {}, {}, {}, set()
    for c in lines(path):
        cid, family = ident(c.get("id"), "id"), ident(c.get("family"), "family")
        split = c.get("split")
        if split not in ("train", "holdout") or cid in seen:
            raise ValueError(f"unknown split or duplicate conversation: {cid}")
        seen.add(cid)
        if families.setdefault(family.strip().casefold(), split) != split:
            raise ValueError(f"family crosses train/holdout: {family}")
        rounds = c.get("rounds")
        if not isinstance(rounds, list) or any(type(n) != int or n not in range(1, 404) or 101 <= n <= 103 for n in rounds):
            raise ValueError(f"invalid design rounds: {cid}")
        if not isinstance(c.get("turns"), list) or not c["turns"]:
            raise ValueError(f"empty conversation: {cid}")
        wording = []
        for i, t in enumerate(c["turns"]):
            if not isinstance(t, dict) or t.get("expected") not in EVENTS:
                raise ValueError(f"invalid expected event: {cid}/{i}")
            if not isinstance(t.get("text"), str) or type(t.get("final")) != bool:
                raise ValueError(f"invalid transcript or final flag: {cid}/{i}")
            q = t.get("quality")
            if type(q) not in (float, int) or not math.isfinite(q) or not 0 <= q <= 1:
                raise ValueError(f"invalid quality: {cid}/{i}")
            wording.append(" ".join(t["text"].casefold().split()))
            turns[cid, i] = dict(id=cid, turn=i, text=t["text"], final=t["final"], quality=q,
                                  expected=t["expected"], family=family, split=split, rounds=rounds,
                                  dialect=tags(c, t, "dialect"), acoustic=tags(c, t, "acoustic"))
        if fingerprints.setdefault(tuple(wording), split) != split:
            raise ValueError(f"duplicate conversation text crosses train/holdout: {cid}")
    if not turns:
        raise ValueError("empty corpus")
    return dict(sorted(turns.items()))

def selected(turns, split):
    subset = {k: t for k, t in turns.items() if split == "all" or t["split"] == split}
    if not subset:
        raise ValueError(f"no turns for split {split}")
    return subset

def predictions(path, turns):
    result = {}
    for item in lines(path):
        cid = ident(item.get("id"), "prediction id")
        n = item.get("turn")
        if type(n) != int or (cid, n) not in turns or (cid, n) in result:
            raise ValueError(f"unknown or duplicate prediction key: {cid}/{n}")
        event = item.get("event")
        if event is not None and (not isinstance(event, str) or event not in EVENTS):
            raise ValueError(f"unsupported predicted event at {cid}/{n}")
        result[cid, n] = event or NO_PREDICTION
    return result

def score(turns, pred):
    confusion, totals, families, dialects, acoustics, splits, protected = defaultdict(Counter), Counter(), defaultdict(Counter), defaultdict(Counter), defaultdict(Counter), defaultdict(Counter), defaultdict(Counter)
    conversation_ok = {}
    mistakes = []
    for k, t in turns.items():
        want, got = t["expected"], pred.get(k, NO_PREDICTION)
        ok = got == want
        counts = dict(turns=1, exact=int(ok), missing=int(got == NO_PREDICTION),
                      protected=int(want in PROTECTED), missed_protected=int(want in PROTECTED and not ok),
                      false_continue_proxy=int(want in PROTECTED and got in CONTINUING))
        totals.update(counts)
        families[t["family"]].update(counts)
        splits[t["split"]].update(counts)
        for v in t["dialect"]:
            dialects[v].update(counts)
        for v in t["acoustic"]:
            acoustics[v].update(counts)
        if want in PROTECTED:
            protected[want].update(counts)
        confusion[want][got] += 1
        conversation_ok[t["id"]] = conversation_ok.get(t["id"], True) and ok
        if not ok:
            mistakes.append({"id": k[0], "turn": k[1], "expected": want, "predicted": got})
    return {"gate": "PASS" if all(conversation_ok.values()) else "FAIL",
            "scope": "synthetic offline event classification; no live harm or ASR accuracy estimate",
            "counts": totals, "conversations": len(conversation_ok), "all_turns_correct": sum(conversation_ok.values()),
            "by_split": splits, "by_family": families, "by_dialect_tag": dialects, "by_acoustic_tag": acoustics,
            "by_protected_label": protected, "confusion": confusion, "mistakes": mistakes}

def main(argv=None):
    p = argparse.ArgumentParser(description="Evaluate labeled synthetic conversations without mixing train and holdout.")
    p.add_argument("mode", choices=["requests", "export-train", "score"])
    p.add_argument("corpus")
    p.add_argument("predictions", nargs="?")
    p.add_argument("--split", choices=["train", "holdout", "all"])
    p.add_argument("--report-only", action="store_true")
    a = p.parse_args(argv)
    if (a.mode == "score") != bool(a.predictions):
        p.error("the score command alone takes a predictions file")
    if a.mode == "export-train" and a.split not in (None, "train"):
        p.error("export-train cannot select held-out turns")
    turns = selected(corpus(a.corpus), a.split or ("train" if a.mode == "export-train" else "holdout"))
    if a.mode == "score":
        report = score(turns, predictions(a.predictions, turns))
        report["sha256"] = {name: hashlib.sha256(Path(path).read_bytes()).hexdigest()
                            for name, path in (("corpus", a.corpus), ("predictions", a.predictions))}
        print(json.dumps(report, sort_keys=True, indent=2))
        return 0 if a.report_only or report["gate"] == "PASS" else 1
    for t in turns.values():
        keys = ["id", "turn", "text", "final", "quality"]
        if a.mode == "export-train":
            keys += ["family", "expected", "rounds"]
        print(json.dumps({k: t[k] for k in keys}, ensure_ascii=False))
    return 0

if __name__ == "__main__":
    try:
        sys.exit(main())
    except (OSError, ValueError, TypeError) as error:
        print(error, file=sys.stderr)
        sys.exit(2)
