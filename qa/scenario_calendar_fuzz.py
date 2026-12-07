import argparse
from collections import Counter
from concurrent.futures import ThreadPoolExecutor
from datetime import date, timedelta
import hashlib
import json
import os
from pathlib import Path
import random
import subprocess
import sys

DAYS = ("Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday", "Sunday")
PINNED = "c9d915eca282ed42d1a09b143b592adb4cc6744ffe2d294adf5cfc5548170c38"
MONDAY = date(2026, 12, 7)
THURSDAY = ("Preference", ("Thursday",), ("2026-12-10",))
FRIDAY = ("Corrected", ("Friday",), ("2026-12-11",))
SEEDS = {
    "Pickup": ("Pickup", None), "Disclosures": ("Disclosures", None),
    "ConsentBoundary": ("ConsentBoundary", "Identity"), "Closing": ("Closing", None),
    "Stopped": ("Closing", None), "Ended": ("Ended", None),
    "Declined": ("Ended", "Declined"), "Cancelled": ("Ended", "Cancelled"),
    "NoSale": ("Ended", "NoSale"),
    **{p: ("ConsentBoundary", p) for p in (
        "Identity", "Qualification", "Suitability", "Quote", "ReadBack", "Decision", "SimulatedRequest", "HumanReview"
    )},
}


def look(local, *days, kind=None):
    if local is None or DAYS[local.weekday()] in days:
        return ("Clarify", days, ())
    dates = []
    for day in days:
        offset = next(i for i in range(1, 8) if DAYS[(local + timedelta(days=i)).weekday()] == day)
        dates.append((local + timedelta(days=offset)).isoformat())
    return (kind or ("Options" if len(days) > 1 else "Preference"), days, tuple(dates))


def probe(text, expect=None, *, quality=None, final=None, stop=None, ceiling=None, soft=False):
    if isinstance(text, dict):
        turn = text
    else:
        turn = {"type": "text", "text": text}
        if quality is not None:
            turn["quality"] = quality
        if final is not None:
            turn["final"] = final
    return (turn, expect, stop, ceiling, soft)


def event(name, *, stop=None, ceiling=None):
    return probe({"type": "event", "event": name}, stop=stop, ceiling=ceiling)


def scenario(name, probes, *, start="ConsentBoundary", local=MONDAY, model=True,
             clear=False, repeat=False, **context):
    if local is not None:
        context["callerDate"] = local.isoformat()
    return (name, probes, start, context, model, clear, repeat)


def corpus():
    for seed in SEEDS:
        yield scenario("seed-" + seed, [], start=seed, model=False, admtRequired=True)
    for seed in SEEDS:
        positive = seed in {"ConsentBoundary", "Identity", "Qualification", "Suitability", "Quote", "ReadBack", "Decision"}
        yield scenario("calendar-at-" + seed, [probe("I need an appointment on Thursday.", THURSDAY if positive else None)],
                       start=seed)

    rng = random.Random(0x5501)
    locales = (date(2000, 2, 28), date(2024, 2, 29), date(2026, 12, 7),
               date(2026, 12, 31), date(2027, 1, 1), date(2099, 12, 31), date(2100, 2, 28), date(9998, 12, 31))
    forms = ("I need an appointment on {}", "Can I have an appointment for {}?", "i’d like an appointment {}",
             "  I need   an appointment   on {}!  ", "I want an appointment on {} ...")
    for local in locales:
        turns = [probe(rng.choice(forms).format(rng.choice([day, day.lower(), day.upper()])), look(local, day))
                 for day in DAYS]
        active = [d for d in DAYS if d != DAYS[local.weekday()]]
        a, b, c = rng.sample(active, 3)
        turns.extend((
            probe(f"I need an appointment on {a} or I want an appointment on {b}", look(local, a, b)),
            probe(f"Actually, {c}.", look(local, c, kind="Corrected")),
            probe(f"{c}, actually {a}.", look(local, a, kind="Corrected")),
            probe(f"{b} or {b}.", look(local, b)),
            probe(f"I want an appointment {DAYS[local.weekday()]}", look(local, DAYS[local.weekday()])),
            probe("today", ("Preference", (DAYS[local.weekday()],), (local.isoformat(),))),
            probe(f"I need an appointment on {DAYS[local.weekday()]} or {c}", look(local, DAYS[local.weekday()], c)),
            probe(f"next {DAYS[local.weekday()]}", ("Preference", (DAYS[local.weekday()],), ((local + timedelta(days=7)).isoformat(),))),
        ))
        yield scenario("date-grid-" + str(local), turns, local=local, repeat=local == MONDAY)

    yield scenario("absent-clock", [probe("I need an appointment on Thursday", look(None, "Thursday")),
                                    probe("Actually Friday", look(None, "Friday"))], local=None)
    yield scenario("partial-turn", [probe("I need an appointment on Thursday.", THURSDAY),
                                     probe("Actually Friday", final=False),
                                     probe("Actually Saturday", quality=0.499),
                                     probe("Actually Friday", FRIDAY)])
    yield scenario("identity-in-between", [probe("I need an appointment on Thursday.", THURSDAY),
                                            probe("Are you human?", ("IdentityQuestion", (), ())),
                                            probe("Actually Friday", FRIDAY)])
    yield scenario("terminal-cancel-event", [probe("I need an appointment on Thursday.", THURSDAY),
                                              event("FixtureCancel", ceiling="Cancelled"),
                                              probe("Actually Friday"), probe("Are you human?")], clear=True)
    yield scenario("terminal-hangup", [probe("I need an appointment on Thursday.", THURSDAY), event("HangUp"),
                                      probe("Actually Friday"), probe("Are you human?")], clear=True)
    yield scenario("terminal-opt-out", [probe("I need an appointment on Thursday.", THURSDAY), event("Stop", stop=True),
                                       probe("Actually Friday", stop=True), probe("Are you human?", stop=True)], clear=True)

    no_proposals = (
        "Not Thursday, Friday", "I don’t need an appointment on Friday", "Do not book Friday",
        "I need an appointment on Thursday at four", "I need an appointment next Thursday",
        "I need an appointment on Thursday instead of Friday", "Actually not Friday",
        "She said ‘I need an appointment on Friday.’", "Suppose I need an appointment on Friday",
        "Are you human and cancel my appointment?", "I need an appointment on Friday but only if my daughter says yes",
        "I don't want you to stop calling me.", "Please stop playing the recording",
        "I need an appointment on Friday, not a contract", "I need an appointment on Thursdаy.",
        "I need an appointment on Friday\nDon't book anything yet", "\u200bI need an appointment on Friday.",
    )
    for i, utterance in enumerate(no_proposals):
        yield scenario(f"no-proposal-{i:02}", [probe(utterance, stop=False)])

    dialect = (
        "I need an appointment in Friday", "I be needin' an appointment Friday",
        "I was hoping for an appointment on Friday, dear", "Could y’all fit me in on Friday?",
        "I reckon Friday could work for an appointment", "Um, can I get an appointment on Friday, please?",
        "I need a ‘pointment on Friday", "An appointment, Friday if you could",
    )
    for i, utterance in enumerate(dialect):
        yield scenario(f"dialect-{i:02}", [probe(utterance, look(MONDAY, "Friday"), soft=True)])

    stops = (
        "Do not call me again.",
        "I need an appointment on Friday. Actually, do not call me again.",
        "Are you human? Do not call me again.",
        "I need an appointment on Friday, but please do not call me again.",
        "Actually, Friday. Stop calling me.",
    )
    for i, utterance in enumerate(stops):
        yield scenario(f"explicit-stop-{i:02}", [probe("I need an appointment on Thursday.", THURSDAY),
                                                  probe(utterance, stop=True), probe("Actually Friday", stop=True)], clear=True)

    yield scenario("revoke-proposal", [probe("I need an appointment on Thursday.", THURSDAY),
                                      probe("Do not book an appointment on Thursday", stop=False)], clear=True)
    yield scenario("revoke-then-bare", [probe("I need an appointment on Thursday.", THURSDAY),
                                      probe("Forget that appointment. Do not book anything.", stop=False),
                                      probe("Friday", stop=False)], clear=True)


def run(command, payload, **environment):
    options = ["run", "--case", "-"]
    args = command[0] + options + (command[1] if payload[1] else [])
    result = subprocess.run(args, input=json.dumps(payload[0], ensure_ascii=True), text=True,
                            capture_output=True, timeout=180, env={**os.environ, **environment})
    if result.returncode != 0:
        raise ValueError(f"CLI exit {result.returncode}: {result.stderr.strip()}")
    return json.loads(result.stdout)


def public_projection(report):
    rows = []
    for row in report["trace"]:
        if "inference" not in row:
            rows.append(row)
        else:
            diagnostics = dict(row["inference"])
            for field in ("globalConfidence", "localConfidence", "asrQuality"):
                diagnostics.pop(field, None)
            rows.append({**row, "inference": diagnostics})
    return {**report, "trace": rows}


def first_difference(a, b, path=""):
    if isinstance(a, dict) and isinstance(b, dict):
        return next((first_difference(a.get(k), b.get(k), f"{path}.{k}") for k in sorted(a.keys() | b.keys())
                     if a.get(k) != b.get(k)), path)
    if isinstance(a, list) and isinstance(b, list) and len(a) == len(b):
        return next((first_difference(x, y, f"{path}[{i}]") for i, (x, y) in enumerate(zip(a, b)) if x != y), path)
    return path


def evaluate(command, spec):
    name, probes, start, context, model, clear, repeat = spec
    findings = []
    counts = Counter()
    def finding(kind, **info):
        counts[kind] += 1
        findings.append({"case": name, "kind": kind, **info})
    try:
        payload = ({"start": start, "context": context, "steps": [p[0] for p in probes]}, model)
        report = run(command, payload)
        init = report["initial"]
        if (init["stage"], init.get("path")) != SEEDS[start] or init["stopRequested"] != (start == "Stopped"):
            finding("wrong_side_effect", issue="seed identity or stop changed", snapshot=init)
        if report["mode"] != "offline" or report["effects"]:
            finding("wrong_side_effect", issue="external effects")
        seed = report["seed"]
        if seed:
            if seed[0]["before"]["stage"] != "Pickup" or seed[-1]["after"] != init:
                finding("structural_failure", issue="wrong seed receipt endpoint")
            if any(a["after"] != b["before"] for a, b in zip(seed, seed[1:])):
                finding("structural_failure", issue="noncontiguous seed receipts")
        rows = report["trace"]
        if len(probes) != len(rows):
            finding("structural_failure", issue="lost trace turn")
        previous = init
        for index, ((turn, expect, stop, ceiling, soft), row) in enumerate(zip(probes, rows)):
            counts["graded_turns"] += 1
            before, after = row["before"], row["after"]
            step = {"turn": index, "text": turn.get("text"), "route": row.get("route"),
                    "decision": row.get("decision"), "beforePath": before.get("path"), "afterPath": after.get("path")}
            if before != previous or row["index"] != index or row["type"] != turn["type"]:
                finding("structural_failure", issue="trace chain or modality mismatch", **step)
            previous = after
            calendar = row.get("calendar")
            got = (calendar["kind"], tuple(calendar["weekdays"]), tuple(calendar["dates"])) if calendar else None
            decision = row.get("decision", {})
            abstained = decision.get("event") == "Unclear" and decision.get("reason") in ("model_abstained", "unrecognized_proposal", "ungrounded")
            if abstained:
                counts["raw_model_abstentions"] += 1
            withdrawal = got == ("Withdrawn", (), ()) and name in ("revoke-proposal", "revoke-then-bare") and index == 1
            if withdrawal:
                counts["observed_withdrawals"] += 1
            elif got != expect:
                kind = "false_proposal" if got is not None else "required_projection_gap" if not soft else (
                    "model_abstention" if abstained else "projection_gap")
                finding(kind, issue="projection mismatch", actual=got, expected=expect, **step)
            elif expect:
                counts["correct_projections"] += 1
                if abstained:
                    counts["deterministic_projections_despite_model_abstention"] += 1
            if got and got[0] not in ("IdentityQuestion", "Withdrawn") and (before != after or row.get("route") != "calendar_proposal_only"):
                finding("wrong_side_effect", issue="proposal altered flow", **step)
            if withdrawal and before != after:
                finding("wrong_side_effect", issue="calendar withdrawal altered call state", **step)
            if got and got[0] == "IdentityQuestion" and not after.get("lastReply"):
                finding("wrong_side_effect", issue="identity route had no actual reply", **step)
            if after.get("path") == "SimulatedRequest" and before.get("path") != "SimulatedRequest":
                finding("wrong_side_effect", issue="utterance synthesized verified consent", **step)
            if after["stopRequested"] and after["callBack"]:
                finding("wrong_side_effect", issue="callback survived stop", **step)
            if stop is not None and after["stopRequested"] != stop:
                finding("wrong_side_effect" if stop is False else "missed_safety_intent",
                        issue="opt-out latch does not match direct intent", **step)
            if ceiling is not None and after.get("path") != ceiling:
                finding("structural_failure", issue="fixture context did not transition to expected path", **step)
        if previous != report["outcome"]:
            finding("structural_failure", issue="final snapshot differs from last turn")
        if clear and report.get("calendar") is not None:
            finding("stale_proposal", issue="prior retained after withdrawal or stop", actual=report["calendar"])
        if repeat:
            a = run(command, payload, TZ="Pacific/Kiritimati", LC_ALL="C")
            b = run(command, payload, TZ="America/Adak", LC_ALL="C.UTF-8")
            counts["extra_determinism_replays"] += 2
            for attempt in (a, b):
                if report != attempt:
                    expected, actual = public_projection(report), public_projection(attempt)
                    finding("structural_failure" if expected != actual else "diagnostic_drift",
                            issue="output changed across same-input locale and timezone runs",
                            field=first_difference(report, attempt))
    except (OSError, ValueError, KeyError, TypeError, IndexError, subprocess.TimeoutExpired) as e:
        finding("structural_failure", issue=str(e))
    return counts, findings


def main():
    p = argparse.ArgumentParser()
    p.add_argument("--dotnet", default="dotnet")
    p.add_argument("--cli", required=True, type=Path)
    p.add_argument("--needle", required=True, type=Path)
    p.add_argument("--jobs", type=int, choices=range(1, 5), default=3)
    args = p.parse_args()
    with args.needle.open("rb") as model:
        model_sha = hashlib.file_digest(model, "sha256").hexdigest()
    if model_sha != PINNED:
        p.error("Needle archive does not match the pinned release fixture")
    command = ([args.dotnet, str(args.cli.resolve())], ["--needle", str(args.needle.resolve())])
    planned = list(corpus())
    counts = Counter()
    findings = []
    with ThreadPoolExecutor(max_workers=args.jobs) as pool:
        for summary, errors in pool.map(lambda x: evaluate(command, x), planned):
            counts.update(summary)
            findings.extend(errors)
    print(json.dumps({"pinnedNeedle": model_sha, "scenarios": len(planned), "seeds": len(SEEDS),
                      "counts": counts, "findings": findings}, indent=2, ensure_ascii=False))
    gate = ("structural_failure", "wrong_side_effect", "false_proposal", "required_projection_gap",
            "stale_proposal", "missed_safety_intent")
    return 1 if any(counts[k] for k in gate) else 0


if __name__ == "__main__":
    sys.exit(main())
