import argparse
from collections import Counter, defaultdict
import json
from pathlib import Path
from contextlib import ExitStack
from hashlib import sha256

def prediction(reply):
    if reply.get("error_code") or reply.get("error"):
        return "invalid"
    calls = reply.get("function_calls")
    if not calls:
        return "refusal"
    if len(calls) != 1 or (calls[0].get("arguments") or {}):
        return "invalid"
    return calls[0].get("name") or "invalid"

def run(path, development, repetitions=1):
    from cactus import Cactus
    detail = []
    for _ in range(repetitions):
        with ExitStack() as stack:
            agents = {}
            for row in development:
                tools = json.dumps(row["tools"])
                key = (row["system"], tools)
                if key not in agents:
                    agents[key] = stack.enter_context(Cactus(weights=path, tools=tools, system=row["system"], auto_date=False, stateless=True))
                reply = agents[key].complete(row["query"], max_new_tokens=128)
                actual = prediction(reply)
                expected = row["answers"][0]["name"] if row["answers"] else "refusal"
                detail.append({"expected":expected, "actual":actual, "has_confidence":reply.get("confidence") is not None,
                               "response_type":reply.get("type")})
    confusion = defaultdict(Counter)
    for r in detail:
        confusion[r["expected"]][r["actual"]] += 1
    protected = sum(r["expected"] in {"stop_contact", "cancel_agreement"} for r in detail)
    found = sum(r["expected"] in {"stop_contact","cancel_agreement"} and r["expected"] == r["actual"] for r in detail)
    return {"archive_sha256": sha256(Path(path).read_bytes()).hexdigest(),
            "total": len(detail), "exact": sum(r["expected"] == r["actual"] for r in detail),
            "stop_cancel_total":protected, "stop_cancel_exact":found,
            "ambiguous_refusal_exact":confusion["refusal"]["refusal"],
            "turns_with_confidence":sum(r["has_confidence"] for r in detail),
            "confusion":confusion, "rows":detail}

def main():
    p = argparse.ArgumentParser()
    p.add_argument("development", type=Path)
    p.add_argument("models", nargs="+", type=Path)
    args = p.parse_args()
    rows = list(map(json.loads, args.development.read_text(encoding="utf-8").splitlines()))
    for model in args.models:
        result = run(model, rows)
        print(json.dumps({"model":model.name,**result}, sort_keys=True), flush=True)

if __name__ == "__main__":
    main()
