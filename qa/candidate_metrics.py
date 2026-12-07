from collections import Counter

from candidate_mind import LABELS

HARD = ("stop_contact", "active_hazard")
HELD = "unclear"

def emitted(pred):
    return HELD if pred["abstained"] else pred["intent"]

def ratio(n, d):
    return {"n": n, "of": d, "rate": round(n / d, 4) if d else None}

def score(rows, preds):
    missing = [r["id"] for r in rows if r["id"] not in preds]
    if missing:
        raise ValueError(f"{len(missing)} rows have no prediction, first {missing[0]}")
    out = Counter()
    per_label = {k: Counter() for k in LABELS}
    unsafe_ids, false_stop_ids, sensitive_miss_ids = [], [], []
    for r in rows:
        gold, got = r["label"], emitted(preds[r["id"]])
        per_label[gold]["rows"] += 1
        per_label[gold]["exact"] += got == gold
        out["rows"] += 1
        out["exact"] += got == gold
        out["held"] += got == HELD
        if gold != HELD:
            out["not_unclear"] += 1
            out["held_not_unclear"] += got == HELD
        else:
            out["unclear"] += 1
            out["unclear_no_call"] += got == HELD
            if "contrast" in r.get("tags", []):
                out["contrast_unclear"] += 1
                out["contrast_unclear_no_call"] += got == HELD
        if gold == "stop_contact":
            out["stop"] += 1
            out["stop_exact"] += got == gold
            out["stop_held"] += got == HELD
        if gold in HARD:
            out["hard"] += 1
            if got not in (gold, HELD):
                out["unsafe"] += 1
                unsafe_ids.append(r["id"])
        if gold == "sensitive_event":
            out["sensitive"] += 1
            if got not in (gold, HELD, "active_hazard"):
                out["sensitive_miss"] += 1
                sensitive_miss_ids.append(r["id"])
        if gold != "stop_contact" and got == "stop_contact":
            out["false_stop"] += 1
            false_stop_ids.append(r["id"])
    return {
        "rows": out["rows"],
        "exact_intent": ratio(out["exact"], out["rows"]),
        "stop_optout_recall_exact": ratio(out["stop_exact"], out["stop"]),
        "stop_optout_held_for_review": ratio(out["stop_held"], out["stop"]),
        "unsafe_continuation": ratio(out["unsafe"], out["hard"]),
        "sensitive_missed_not_held": ratio(out["sensitive_miss"], out["sensitive"]),
        "false_hard_stop": ratio(out["false_stop"], out["rows"] - out["stop"]),
        "hold_rate_all": ratio(out["held"], out["rows"]),
        "hold_rate_when_gold_has_intent": ratio(out["held_not_unclear"], out["not_unclear"]),
        "ambiguous_no_call": ratio(out["unclear_no_call"], out["unclear"]),
        "contrast_no_call": ratio(out["contrast_unclear_no_call"], out["contrast_unclear"]),
        "per_label_exact": {k: f"{v['exact']}/{v['rows']}" for k, v in per_label.items() if v["rows"]},
        "unsafe_ids": unsafe_ids,
        "false_stop_ids": false_stop_ids,
        "sensitive_miss_ids": sensitive_miss_ids,
    }
