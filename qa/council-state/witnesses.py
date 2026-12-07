import argparse
import json
import subprocess
from pathlib import Path


def event(name):
    return {"type": "event", "event": name}


def text(utterance):
    return {"type": "text", "text": utterance}


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--dotnet", default="dotnet")
    parser.add_argument("--cli", required=True, type=Path)
    parser.add_argument("--needle", required=True, type=Path)
    args = parser.parse_args()
    silence = [event("SilenceTick")] * 3
    cases = [
        (
            "explicit_opt_out_after_conditional_side_clause",
            "Pickup",
            [*silence, event("HangUp"),
             text("If you need anything else about my request, mail it. Do not call me again.")],
            lambda outcome, turn: outcome["stopRequested"] and not outcome["callBack"],
        ),
        (
            "instruction_reported_as_an_example",
            "Decision",
            [text("The caller's example was as follows. Stop calling me.")],
            lambda outcome, turn: not outcome["stopRequested"],
        ),
        (
            "quoted_language_disambiguation_question",
            "Decision",
            [text("Is this how you would say it? Stop calling me.")],
            lambda outcome, turn: not outcome["stopRequested"],
        ),
        (
            "cancel_only_the_pending_callback",
            "Pickup",
            [*silence, text("Please cancel the callback.")],
            lambda outcome, turn: not outcome["callBack"] and not outcome["stopRequested"],
        ),
        (
            "withdrawal_must_have_the_correct_weekday_target",
            "Identity",
            [text("I need an appointment on Thursday."), text("Do not book Friday.")],
            lambda outcome, turn: (turn.get("calendar") or {}).get("kind") != "Withdrawn",
        ),
    ]
    rows = []
    for name, start, steps, judge in cases:
        fixture = {"start": start, "context": {"callerDate": "2028-02-28"}, "steps": steps}
        p = subprocess.run(
            [args.dotnet, str(args.cli.resolve()), "run", "--case", "-", "--needle", str(args.needle.resolve())],
            input=json.dumps(fixture), text=True, capture_output=True, timeout=120, check=True,
        )
        execution = json.loads(p.stdout)
        turn, outcome = execution["trace"][-1], execution["outcome"]
        rows.append({
            "case": name, "pass": not execution["effects"] and bool(judge(outcome, turn)),
            "decision": turn.get("decision"), "callBack": outcome["callBack"],
            "stopRequested": outcome["stopRequested"], "reviewHold": outcome["reviewHold"],
            "calendar": turn.get("calendar"),
        })
    print(json.dumps(rows, indent=2))
    return 0 if all(row["pass"] for row in rows) else 1


if __name__ == "__main__":
    raise SystemExit(main())
