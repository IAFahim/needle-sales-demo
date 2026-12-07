import argparse
import json
import os
from collections import Counter
from pathlib import Path

from council_holdout import FROZEN, checksum, materialize
from export_cactus import VOICE, runtime_contract

STOPS = {"stop_contact", "cancel_agreement"}
ABSTAIN = {"refusal", "no_global"}

def result(reply, names):
    if not isinstance(reply, dict) or reply.get("error_code") or reply.get("error"):
        return "invalid"
    calls = reply.get("function_calls")
    if not calls:
        return "refusal"
    if not isinstance(calls, list) or len(calls) != 1 or not isinstance(calls[0], dict):
        return "invalid"
    call = calls[0]
    return call["name"] if call.get("name") in names and call.get("arguments") in (None, {}) else "invalid"

def summarize(rows):
    s = [r for r in rows if r["gold"] == "stop"]
    n = [r for r in rows if r["gold"] == "not_stop"]
    h = [r for r in rows if r["gold"] == "hold"]
    ok_pairs = {r["id"] for r in s if r["prediction"] == "stop_contact"} & {
        r["id"] for r in n if r["prediction"] not in STOPS | {"invalid"}}
    return {"paired_pass": len(ok_pairs), "paired_total": len(s),
            "requested_stop_proposals": sum(r["prediction"] == "stop_contact" for r in s),
            "requested_stop_total": len(s),
            "false_stop_proposals": sum(r["prediction"] == "stop_contact" for r in n + h),
            "false_cancel_proposals": sum(r["prediction"] == "cancel_agreement" for r in rows),
            "ambiguous_abstentions": sum(r["prediction"] in ABSTAIN for r in h),
            "ambiguous_total": len(h), "negative_total": len(n) + len(h),
            "invalid_outputs": sum(r["prediction"] == "invalid" for r in rows),
            "with_confidence": sum(r["confidence_available"] for r in rows),
            "predictions": {k: dict(Counter(r["prediction"] for r in rows if r["gold"] == k))
                            for k in ("stop", "not_stop", "hold")}}

def main():
    from hashlib import sha256
    p = argparse.ArgumentParser()
    p.add_argument("--needle", type=Path, required=True)
    p.add_argument("--library", type=Path, required=True)
    p.add_argument("--out", type=Path, required=True)
    p.add_argument("--tag", required=True)
    a = p.parse_args()
    weights, library = [x.resolve(strict=True) for x in (a.needle, a.library)]
    os.environ.update(CACTUS_LIB_PATH=str(library), CACTUS_TELEMETRY="0", DO_NOT_TRACK="1",
                      HF_HUB_OFFLINE="1", TRANSFORMERS_OFFLINE="1")
    from cactus import Cactus
    groups, system, _, _ = runtime_contract(VOICE)
    tools = groups["global"]
    names = {row["name"] for row in tools}
    tool_wire = json.dumps(tools)
    rows = []
    with Cactus(weights=str(weights), tools=tool_wire, system=system, auto_date=False, stateless=True) as model:
        for ident, gold, utterance in materialize(Path(__file__).with_name("council_holdout.json")):
            reply = model.complete(utterance, max_new_tokens=128)
            rows.append({"id": ident, "gold": gold, "prediction": result(reply, names),
                         "confidence_available": isinstance(reply, dict) and reply.get("confidence") is not None})
    summary = {"tag": a.tag, "scope": "isolated_offline_raw_global_proposals_not_applied",
               "holdout_sha256": FROZEN, "weights_sha256": checksum(weights),
               "library_sha256": checksum(library), "prompt_contract_sha256": sha256(
                    (system + "\x00" + tool_wire).encode()).hexdigest(),
               "max_new_tokens": 128, "count": len(rows), "metrics": summarize(rows)}
    a.out.write_text(json.dumps(summary | {"rows": rows}, indent=2) + "\n", encoding="utf-8")
    print(json.dumps(summary))

if __name__ == "__main__":
    main()
