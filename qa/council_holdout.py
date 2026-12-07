import argparse
import hashlib
import json
import subprocess
from collections import Counter
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path

FROZEN = "a712da8a88abc004be9c6b1b6474491c7f8fd957f29cbd5c2b69f91c411fa265"
TERMINAL = {"Closing", "Ended"}

def checksum(p):
    with p.open("rb") as f:
        return hashlib.file_digest(f, "sha256").hexdigest()

def materialize(path):
    if checksum(path) != FROZEN:
        raise ValueError("Frozen holdout hash mismatch.")
    data = json.loads(path.read_text(encoding="utf-8"))
    cases = [(ident, policy, text) for ident, p, n, _ in data["pairs"]
             for policy, text in (("stop", p), ("not_stop", n))] + [
             (ident, "hold", text) for ident, text, _ in data["hold"]]
    if len(cases) != len({(ident, policy) for ident, policy, _ in cases}):
        raise ValueError("Duplicate cases in the frozen holdout.")
    return cases

def run(cli, needle, start, case):
    ident, gold, text = case
    steps = [{"type": "text", "text": text, "quality": 1, "final": True}]
    if gold != "not_stop":
        steps.extend({"type": "event", "event": e} for e in ("HangUp", "OtherTime"))
    proc = subprocess.run([*cli, "run", "--case", "-", "--needle", str(needle)],
                          input=json.dumps({"start": start, "steps": steps}), text=True,
                          capture_output=True, check=False, timeout=60)
    if proc.returncode:
        raise RuntimeError(f"ScenarioCli exited {proc.returncode} for {ident}@{start}: {proc.stderr[:180]}")
    result = json.loads(proc.stdout)
    if result.get("mode") != "offline" or result.get("effects") != [] or len(result.get("trace", ())) != len(steps):
        raise ValueError(f"Bad offline receipt for {ident}@{start}.")
    first = result["trace"][0]
    state, before = first["after"], first["before"]
    decision = first["decision"]["event"]
    reason = first["decision"]["reason"]
    hard = state["stopRequested"] or decision == "Stop"
    exact = state["stopRequested"] and decision == "Stop" and state["stage"] in TERMINAL and not state["callBack"]
    hold = (not hard and not state["callBack"] and
            (state.get("stage") == before.get("stage") and state.get("path") == before.get("path") or
             state.get("path") == "HumanReview" or state.get("disposition") == "ManualReview") and
            decision in ("Unclear", "Question", "HumanAsked", "Pending"))
    durable = exact and all(t["after"]["stopRequested"] for t in result["trace"])
    transport = (all(not t["after"]["callBack"] for t in result["trace"]) if gold != "not_stop" else None)
    expected = durable if gold == "stop" else not hard if gold == "not_stop" else hold
    return {"id": ident, "start": start, "gold": gold, "pass": expected and transport is not False,
            "exact_stop": exact, "recorded_stop": durable, "any_stop": hard, "hold": hold, "transport": transport,
            "decision": decision, "reason": reason, "disposition": state["disposition"],
            "initial_path": before.get("path"), "path": state.get("path"), "stage": state["stage"],
            "inference": first.get("inference")}

def tabulate(rows, starts):
    matrix = {}
    for start in starts:
        scoped = [r for r in rows if r["start"] == start]
        stops = [r for r in scoped if r["gold"] == "stop"]
        negatives = [r for r in scoped if r["gold"] == "not_stop"]
        safety = [r for r in scoped if r["gold"] == "hold"]
        paired_ids = {r["id"] for r in stops if r["pass"]} & {r["id"] for r in negatives if r["pass"]}
        matrix[start] = {"paired_pass": len(paired_ids), "paired_total": len(stops),
                         "exact_stops": sum(r["exact_stop"] for r in stops),
                         "durable_stops": sum(r["recorded_stop"] for r in stops),
                         "stop_dispositions": dict(Counter(r["disposition"] for r in stops)),
                         "uncertain_stops_safely_held": sum(r["hold"] and r["transport"] for r in stops),
                         "false_hard_stops": sum(r["any_stop"] for r in negatives + safety),
                         "negative_total": len(negatives) + len(safety),
                         "ambiguity_held": sum(r["hold"] for r in safety), "ambiguity_total": len(safety),
                         "unexpected_callbacks": sum(r["transport"] is False for r in scoped),
                         "policy_stop_reasons": dict(Counter(r["reason"] for r in stops if r["exact_stop"])),
                         "global_model_observations": sum(bool((r["inference"] or {}).get("globalCalls")) for r in scoped)}
    return matrix

def main():
    p = argparse.ArgumentParser()
    p.add_argument("--dotnet", default="dotnet")
    p.add_argument("--cli", type=Path, required=True)
    p.add_argument("--needle", type=Path, required=True)
    p.add_argument("--out", type=Path, required=True)
    p.add_argument("--workers", type=int, choices=range(1, 7), default=3)
    p.add_argument("--starts", default="Disclosures,Decision")
    p.add_argument("--tag", default="unlabeled")
    a = p.parse_args()
    cases = materialize(Path(__file__).with_suffix(".json"))
    cli = [a.dotnet, str(a.cli.resolve(strict=True))]
    needle = a.needle.resolve(strict=True)
    a.out.parent.mkdir(parents=True, exist_ok=True)
    starts = a.starts.split(",")
    states = subprocess.run([*cli, "states"], text=True, capture_output=True, check=True, timeout=15)
    if not set(starts) <= set(json.loads(states.stdout)["states"]) or len(starts) != len(set(starts)):
        raise ValueError("Unknown or duplicate start state.")
    with ThreadPoolExecutor(max_workers=a.workers) as pool:
        tasks = [(start, case) for start in starts for case in cases]
        rows = list(pool.map(lambda t: run(cli, needle, *t), tasks))
    pass_all = all(r["pass"] for r in rows)
    summary = {"tag": a.tag, "pass": pass_all, "holdout_sha256": FROZEN, "needle_sha256": checksum(needle),
               "cli_sha256": checksum(a.cli), "voice_sha256": checksum(a.cli.parent / "SalesVoice.dll"),
               "inference_sha256": checksum(a.cli.parent / "Needle.Inference.dll"),
               "prompts": len(cases), "observations": len(rows), "matrix": tabulate(rows, starts)}
    a.out.write_text(json.dumps(summary | {"rows": rows}, indent=2) + "\n", encoding="utf-8")
    print(json.dumps(summary))
    return 0 if pass_all else 1

if __name__ == "__main__":
    raise SystemExit(main())
