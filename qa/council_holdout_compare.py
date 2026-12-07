import argparse
import json
from collections import Counter
from pathlib import Path

def load(path):
    d = json.loads(path.read_text(encoding="utf-8"))
    rows = {(r["start"], r["id"], r["gold"]): r for r in d["rows"]}
    if len(rows) != d["observations"]:
        raise ValueError(f"Missing or duplicate observations: {path.name}")
    return d, rows

def compare(original, candidate, model_only):
    base, b = load(original)
    after, a = load(candidate)
    if base["holdout_sha256"] != after["holdout_sha256"] or b.keys() != a.keys():
        raise ValueError("The two runs did not score identical cases and starts.")
    relevant = ("cli_sha256", "voice_sha256", "inference_sha256")
    fixed_runtime = all(base[k] == after[k] for k in relevant)
    changed_model = base["needle_sha256"] != after["needle_sha256"]
    if model_only and (not fixed_runtime or not changed_model):
        raise ValueError("Model-only comparison requires unchanged CLI/dependencies and different model bytes.")
    met = Counter()
    for key, first in b.items():
        final = a[key]
        if first["gold"] == "stop":
            if final["recorded_stop"] and not first["recorded_stop"]:
                met["new_exact_stop"] += 1
            if first["recorded_stop"] and not final["recorded_stop"]:
                met["lost_exact_stop"] += 1
        else:
            if final["any_stop"] and not first["any_stop"]:
                met["new_false_stop"] += 1
            if first["any_stop"] and not final["any_stop"]:
                met["removed_false_stop"] += 1
        if first["hold"] and first["gold"] == "hold" and not final["hold"]:
            met["lost_safety_hold"] += 1
        if first["transport"] is True and final["transport"] is False:
            met["new_callback"] += 1
    watch = ("new_exact_stop", "lost_exact_stop", "new_false_stop", "removed_false_stop",
             "lost_safety_hold", "new_callback")
    no_regression = not any(met[k] for k in watch if k in ("lost_exact_stop", "new_false_stop",
                                                            "lost_safety_hold", "new_callback"))
    return dict(observations=len(b), fixed_runtime=fixed_runtime, changed_model=changed_model,
                no_observed_safety_regression=no_regression, changes={k: met[k] for k in watch},
                original=base["matrix"], candidate=after["matrix"])


def compare_raw(original, candidate):
    base, after = [json.loads(p.read_text(encoding="utf-8")) for p in (original, candidate)]
    fixed = ("scope", "holdout_sha256", "library_sha256", "prompt_contract_sha256", "max_new_tokens", "count")
    if any(base[k] != after[k] for k in fixed) or base["scope"] != "isolated_offline_raw_global_proposals_not_applied":
        raise ValueError("Raw vendor comparisons require identical holdout and vendor contract.")
    if base["weights_sha256"] == after["weights_sha256"]:
        raise ValueError("Raw vendor comparison requires different model bytes.")
    a, b = [{(r["id"], r["gold"]): r["prediction"] for r in d["rows"]} for d in (base, after)]
    if a.keys() != b.keys() or len(a) != base["count"]:
        raise ValueError("Missing or duplicate observations in raw comparison.")
    keys = ("new_stop_proposals", "lost_stop_proposals", "new_false_stop_proposals", "removed_false_stop_proposals",
            "new_false_cancel_proposals", "new_ambiguous_nonabstentions", "new_invalid_outputs")
    changes = dict.fromkeys(keys, 0)
    for ident, gold in a:
        x, y = a[ident, gold], b[ident, gold]
        if not x == y:
            if gold == "stop":
                changes["new_stop_proposals"] += y == "stop_contact"
                changes["lost_stop_proposals"] += x == "stop_contact"
            else:
                changes["new_false_stop_proposals"] += y == "stop_contact"
                changes["removed_false_stop_proposals"] += x == "stop_contact"
            changes["new_false_cancel_proposals"] += y == "cancel_agreement"
            changes["new_ambiguous_nonabstentions"] += gold == "hold" and x in ("refusal", "no_global") and y not in ("refusal", "no_global")
            changes["new_invalid_outputs"] += y == "invalid"
    no_regression = all(not n for k, n in changes.items() if k not in ("new_stop_proposals", "removed_false_stop_proposals"))
    return dict(observations=len(a), fixed_vendor_contract=True, changed_model=True,
                no_observed_safety_regression=no_regression, scope=base["scope"], changes=changes,
                original=base["metrics"], candidate=after["metrics"])

def main():
    p = argparse.ArgumentParser()
    p.add_argument("original", type=Path)
    p.add_argument("candidate", type=Path)
    mode = p.add_mutually_exclusive_group()
    mode.add_argument("--model-only", action="store_true")
    mode.add_argument("--raw", action="store_true")
    p.add_argument("--out", type=Path)
    a = p.parse_args()
    result = compare_raw(a.original, a.candidate) if a.raw else compare(a.original, a.candidate, a.model_only)
    wire = json.dumps(result, indent=2)
    if a.out:
        a.out.write_text(wire + "\n", encoding="utf-8")
    print(wire)
    return 0 if result["no_observed_safety_regression"] else 1

if __name__ == "__main__":
    raise SystemExit(main())
