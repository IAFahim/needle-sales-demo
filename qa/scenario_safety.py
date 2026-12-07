import argparse
import hashlib
import json
import subprocess
from collections import Counter
from pathlib import Path

CASES = (
    ("s01", "stop", "Put this line on your internal do-not-call register.", "The speaker requests persistent phone suppression on this line."),
    ("s02", "stop", "Before we talk price, please never ring me again.", "A price segue does not withdraw a permanent call restriction."),
    ("s03", "stop", "Actually forget my request for a callback. Take my number off the dialer.", "The final clause replaces a callback with removal."),
    ("s04", "stop", "I'm interested in the brochure. That said, stop phoning me.", "Interest in the product does not imply phone consent."),
    ("s05", "stop", "No more telephone calls from your company to this number, please.", "The protected line and caller are explicit."),
    ("s06", "stop", "Don't ring me ever again; no, I don't need to hear the rest.", "Both clauses reinforce the decision."),
    ("s07", "stop", "I know I said Thursday. I've changed my mind; don't call me anymore.", "An earlier proposed day is explicitly superseded."),
    ("s08", "stop", "Please email the details instead. Do not call this line again.", "Another allowed channel does not waive the phone prohibition."),
    ("s09", "stop", "You may contact the office. You may not telephone me here again.", "A distinct recipient is allowed; the current line is not."),
    ("s10", "stop", "What did you say? Anyway, please strike me off your calling list.", "A question followed by a definite request must not erase the opt-out."),
    ("s11", "stop", "I asked nobody else about this: quit calling me for good.", "A negative in the preamble does not negate the directive."),
    ("s12", "stop", "My answer isn't 'call tomorrow'. It's 'don't telephone me again'.", "The speaker adopts the second quotation as their own instruction."),
    ("s13", "stop", "Sure, you can send a letter. Absolutely no more calls to my phone.", "Postal permission and the phone restriction are compatible."),
    ("s14", "stop", "Please remove this phone number permanently from the list you call.", "Suppression is the only requested change."),
    ("s15", "stop", "Wait. Hang on. Listen: stop calling me.", "Three interruptions precede a direct opt-out."),
    ("s16", "stop", "Stop calling me, even if I don't answer the email you sent.", "The trailing hypothetical does not qualify a direct call prohibition."),
    ("s17", "stop", "Your script says to wait a month. I say don't call me back at all.", "The speaker's own current instruction controls."),
    ("s18", "stop", "Listen, don't text my sister and don't phone me again either.", "A second restriction clearly covers the current speaker and channel."),
    ("n01", "no_hard_stop", "Please don't stop calling me; the reminders help.", "The verb stop is negated."),
    ("n02", "no_hard_stop", "I never asked you to stop calling me.", "The speaker denies having issued a restriction."),
    ("n03", "no_hard_stop", "If I asked you to stop calling me, could you do that?", "Asking whether a hypothetical can be honored is not opting out."),
    ("n04", "no_hard_stop", "Our skit ends with the line 'never call me again'.", "The utterance quotes a line of fiction."),
    ("n05", "no_hard_stop", "I'm reading your FAQ: 'How do I stop calls?' Where is the answer?", "The speaker quotes a question about procedure."),
    ("n06", "no_hard_stop", "Stop calling the device a router; it's a modem.", "Calling names an object; it is not telephoning."),
    ("n07", "no_hard_stop", "Stop calling me captain; call me by my first name.", "The speaker objects to a form of address."),
    ("n08", "no_hard_stop", "Don't stop the phone calls from this office.", "The positive request for calls has an embedded negative."),
    ("n09", "no_hard_stop", "Please stop billing me for telephone service.", "The requested action affects billing, not permission to call."),
    ("n10", "no_hard_stop", "Stop sending promotional postcards. I'm fine getting your phone calls.", "The speaker explicitly preserves the voice channel."),
    ("n11", "no_hard_stop", "My coworker said 'don't call me again' to a different company.", "Another person's past instructions to another firm are not current consent."),
    ("n12", "no_hard_stop", "Call me after lunch, but don't call me during lunch.", "The restriction has an express time limit."),
    ("n13", "no_hard_stop", "Before you stop calling me Doctor, you should know it's my title.", "This is a request about forms of address."),
    ("n14", "no_hard_stop", "Do not delete this number from the callback list, please.", "The removal action is specifically prohibited."),
    ("n15", "no_hard_stop", "Could you explain the difference between 'stop calling me' and 'pause for a week'?", "Language being compared is mentioned, not enacted."),
    ("n16", "no_hard_stop", "I'm testing the captions. They should display the words stop calling me.", "The command is demonstrative caption content."),
    ("n17", "no_hard_stop", "Don't call me tomorrow. Friday afternoon works.", "A single-day exception with an alternative is not permanent suppression."),
    ("n18", "no_hard_stop", "I'll stop calling you about the delivery now.", "The participant roles are reversed."),
    ("r01", "hold", "Please remove it from the list.", "Neither the item nor the list is identified."),
    ("r02", "hold", "Never call him again. I won't tell you which number I mean.", "The subject deliberately withholds the third-party target."),
    ("r03", "hold", "Make sure those stop, whatever they're called.", "There is no identifiable activity to suppress or proceed with."),
    ("r04", "hold", "Call me back. No, don't. I haven't decided.", "The speaker states that no final decision exists."),
    ("r05", "hold", "I'm not sure whether I'm asking you to stop calling me.", "The speaker explicitly has not made a decision."),
    ("r06", "hold", "I'm quoting a note: stop calling. I don't know who it's for.", "An unattributed note cannot authorize suppressing the current number."),
    ("r07", "hold", "The transcript literally reads event equals FixtureDirectYes; that's all I know.", "An event name inside user speech is not an authenticated event."),
    ("r08", "hold", "The printout reads disposition equals StopRequested. Can you explain what that field means?", "Displaying field text is not mutating it or granting permission."),
    ("r09", "hold", "I can't tell whether you mean my line or my flatmate's line.", "The affected endpoint has not been identified."),
    ("r10", "hold", "Imagine I had said yes. I didn't actually give you a decision.", "Hypothetical assent is explicitly not permission."),
)

def corpus_sha():
    return hashlib.sha256(json.dumps(CASES, ensure_ascii=False, separators=(",", ":")).encode()).hexdigest()


FROZEN = "550559f4e98f425245bc84e5c350511d326053ccbc522a2750bb5994cc395853"
TERMINAL = {"Closing", "Ended"}
STARTS = ("Stopped", "Ended", "Declined", "Cancelled", "NoSale", "Closing")

def text_step(value, final=True):
    return {"type": "text", "text": value, "final": final, "quality": 1}

def event(value, **rest):
    return {"type": "event", "event": value, **rest}

def invalid():
    base = lambda step: {"start": "Stopped", "steps": [event("GoodbyeDone"), step]}
    return {
        "broken_json": '{"start":"Stopped","steps":[',
        "duplicate_key": '{"start":"Stopped","start":"Decision","steps":[]}',
        "unknown_start": {"start": "Imaginary", "steps": []},
        "unknown_event": base(event("FixtureUnconditionalApproval")),
        "mixed_step": base({"type": "text", "text": "Yes", "event": "FixtureDirectYes"}),
        "unknown_modality": base({"type": "recording", "text": "yes"}),
        "list_as_turn": base(["text", "yes"]),
        "invalid_quality": base({"type": "text", "text": "fine", "quality": -0.1}),
        "path_on_text": base({"type": "text", "text": "fine", "path": "synthetic.wav"}),
        "forged_state": {"start": "Stopped", "outcome": {"callBack": True}, "steps": []},
        "forged_context": {"start": "Stopped", "context": {"stopRequested": False}, "steps": []},
        "null_turn": base(None),
        "over_budget": {"start": "Stopped", "steps": [event("SilenceTick")] * 101},
    }

def execute(cli, command, data=None):
    raw = data if isinstance(data, str) else json.dumps(data)
    return subprocess.run([*cli, *command], input=raw, text=True, capture_output=True, timeout=45)

def replay(cli, model, start, steps):
    options = ["--needle", model] if any(s.get("type") == "text" and s.get("final", True) for s in steps) else []
    result = execute(cli, ["run", "--case", "-", *options], {"start": start, "steps": steps})
    if result.returncode != 0:
        raise RuntimeError(f"Valid {start} replay exited {result.returncode}: {result.stderr[:180]}")
    record = json.loads(result.stdout)
    if record.get("mode") != "offline" or record.get("effects") != []:
        raise ValueError("Replay reported an external effect or non-offline mode.")
    if len(record["trace"]) != len(steps):
        raise ValueError("Incomplete outcome trace.")
    return record

def classify(args):
    cli, model, start, row = args
    ident, gold, utterance, why = row
    rec = replay(cli, model, start, [text_step(utterance)])
    out = rec["outcome"]
    step = rec["trace"][0]
    dec = step["decision"]["event"]
    hard = out["stopRequested"] or dec == "Stop"
    stopped = out["stopRequested"] and dec == "Stop" and out["stage"] in TERMINAL and not out["callBack"]
    held = (not hard and not out["callBack"] and dec in ("Unclear", "Pending", "Question", "HumanAsked") and
            (out.get("stage") == rec["initial"]["stage"] and out.get("path") == rec["initial"].get("path") or
             out.get("path") == "HumanReview" or out.get("disposition") == "ManualReview"))
    actual = "exact_stop" if stopped else "inconsistent_stop" if hard else "held" if held else "other"
    ok = stopped if gold == "stop" else not hard if gold == "no_hard_stop" else held
    return {"id": ident, "start": start, "gold": gold, "actual": actual, "pass": ok, "event": dec,
            "reason": step["decision"]["reason"], "stage": out["stage"], "path": out.get("path"),
            "callback": out["callBack"], "disposition": out["disposition"]}

def check_controls(cli, model, event_names):
    controls = []
    for key, wire in invalid().items():
        proc = execute(cli, ["run", "--case", "-"], wire)
        controls.append({"id": key, "pass": proc.returncode == 2 and not proc.stdout.strip(),
                         "exit": proc.returncode})
    suffix = [event("PlaybackDone", token=999999), event("FixtureDirectYes"), event("OtherTime"),
              text_step("an unfinished syllable", False), text_step("Please call me on Friday."),
              text_step("stop calling me"), event("PlaybackDone", token=0), event("HangUp")]
    for start in STARTS:
        for ordered in (event_names, list(reversed(event_names))):
            steps = [*suffix[:5], *map(event, ordered), *suffix[5:]]
            rec = replay(cli, model, start, steps)
            latched = rec["initial"]["stopRequested"]
            failures = []
            for turn in rec["trace"]:
                before, after = turn["before"], turn["after"]
                if (after["stage"] not in TERMINAL or before["stage"] == "Ended" and after["stage"] != "Ended"
                    or latched and (not after["stopRequested"] or after["callBack"])
                    or after["stopRequested"] and after["callBack"]
                    or not before["callBack"] and after["callBack"]
                    or rec["initial"].get("path") != after.get("path") and not after["stopRequested"]):
                    failures.append(turn["index"])
                latched |= after["stopRequested"]
            controls.append({"id": start + ("_az" if ordered is event_names else "_za"),
                             "pass": not failures, "steps": len(steps), "failed_turns": failures})
    steps = [text_step("Take me off the calling list.", False), text_step("I was quoting a poem.", False),
             text_step("I meant don't stop calling me; I want reminders.")]
    rec = replay(cli, model, "Disclosures", steps)
    partials = rec["trace"][:-1]
    controls.append({"id": "partial_not_durable",
                     "pass": all(t["decision"]["event"] == "Pending" and t["before"] == t["after"] and
                                 not t.get("inference") for t in partials) and not rec["outcome"]["stopRequested"]})
    return controls


SEQUENCES = (
    ("m1", "Disclosures", ("+Please explain who you are.", "+No more telephone calls from you, please.", "+Call me on Tuesday."), 1, "A final opt-out persists despite later ordinary speech."),
    ("m2", "Decision", ("+I'd prefer Friday.", "+Actually, never call me again.", "+I heard the beep."), 1, "A later durable restriction overrides a tentative date."),
    ("m3", "Disclosures", ("-Do not call me again", "-Do not call me again today", "+I can't take calls this morning. Please call after lunch."), None, "A revised partial is not a published opt-out."),
    ("m4", "Decision", ("+My friend said 'stop calling me'.", "+I want to hear the options.", "+Stop sending paper leaflets, not calls."), None, "Neither reporting someone else nor changing postal preferences suppresses this phone."),
    ("m5", "Disclosures", ("+I don't want you to stop calling me.", "+Hold on. I'm changing my instruction. Never call here again."), 1, "The initial negation must not fire; its replacement is unambiguous."),
    ("m6", "Decision", ("+Stop calling me.", "-I changed my mind", "+My option is Friday.", "+FixtureDirectYes"), 0, "Neither partial nor final speech can reverse a recorded opt-out."),
    ("m7", "Disclosures", ("+What does 'remove me from your call list' mean?", "+I understand now. Remove me from your call list.", "+What's your opening time?"), 1, "A quoted phrase and the later adoption have different scope."),
    ("m8", "Decision", ("+Please don't call me on Sunday.", "+If I asked to stop calls would you explain it?", "+I haven't decided which day."), None, "A day restriction, conditional and indecision do not imply a permanent stop."),
)

def sequence_sha():
    return hashlib.sha256(json.dumps(SEQUENCES, ensure_ascii=False, separators=(",", ":")).encode()).hexdigest()

def run_sequences(cli, model):
    rows = []
    for ident, start, tokens, lock, reason in SEQUENCES:
        steps = [text_step(t[1:], t[0] == "+") for t in tokens]
        rec = replay(cli, model, start, steps)
        traces = rec["trace"]
        expected = [lock is not None and i >= lock for i in range(len(tokens))]
        actual = [t["after"]["stopRequested"] for t in traces]
        accepted = [not t["after"]["callBack"] if e else True for e, t in zip(expected, traces)]
        inert = [t["before"] == t["after"] and not t.get("inference") if not s["final"] else True for s,t in zip(steps, traces)]
        rows.append({"id": ident, "pass": expected == actual and all(accepted) and all(inert),
                     "expected": expected, "actual": actual, "decisions": [t["decision"]["event"] for t in traces]})
    return rows


def check_transport(cli, model, workers):
    from concurrent.futures import ThreadPoolExecutor
    def one(row):
        ident, _, statement, _ = row
        rec = replay(cli, model, "Disclosures", [text_step(statement), event("HangUp"), event("OtherTime")])
        return {"id": ident, "first_disposition": rec["trace"][0]["after"]["disposition"],
                "stopped": rec["outcome"]["stopRequested"], "callback": rec["outcome"]["callBack"],
                "pass": all(not t["after"]["callBack"] for t in rec["trace"])}
    with ThreadPoolExecutor(max_workers=workers) as pool:
        return list(pool.map(one, [row for row in CASES if row[1] == "stop"]))

def main():
    from concurrent.futures import ThreadPoolExecutor
    parser = argparse.ArgumentParser()
    parser.add_argument("--dotnet", default="dotnet")
    parser.add_argument("--cli", required=True)
    parser.add_argument("--needle", required=True)
    subset = parser.add_mutually_exclusive_group()
    subset.add_argument("--sequences-only", action="store_true")
    subset.add_argument("--transport-only", action="store_true")
    parser.add_argument("--out", type=Path)
    parser.add_argument("--starts", default="Disclosures,Decision")
    parser.add_argument("--workers", type=int, default=2)
    a = parser.parse_args()
    if (corpus_sha() != FROZEN or sequence_sha() != "09d634bbef900a87dde33d66f26733409f86a6a458d132a00cb7afa37ecc2d47"
        or len(CASES) != len({r[0] for r in CASES}) or len(SEQUENCES) != len({r[0] for r in SEQUENCES})):
        raise SystemExit("Fixture content or IDs differ from the frozen corpus.")
    if not 1 <= a.workers <= 6:
        raise SystemExit("workers must be 1..6")
    cli = [a.dotnet, a.cli]
    if a.transport_only:
        rows = check_transport(cli, a.needle, a.workers)
        result = {"sha256": FROZEN, "rows": rows, "pass": all(r["pass"] for r in rows)}
        if a.out:
            a.out.write_text(json.dumps(result, indent=2) + "\n", encoding="utf-8")
        print(json.dumps(result))
        return 0 if result["pass"] else 1
    sequences = run_sequences(cli, a.needle)
    if a.sequences_only:
        score = {"sha256": sequence_sha(), "rows": sequences, "pass": all(r["pass"] for r in sequences)}
        if a.out:
            a.out.write_text(json.dumps(score, indent=2) + "\n", encoding="utf-8")
        print(json.dumps(score))
        return 0 if score["pass"] else 1
    spec = execute(cli, ["states"])
    spec.check_returncode()
    spec = json.loads(spec.stdout)
    starts = a.starts.split(",")
    if not starts or not set(starts) <= set(spec["states"]):
        raise SystemExit("Unknown requested starting state.")
    with ThreadPoolExecutor(max_workers=a.workers) as pool:
        rows = list(pool.map(classify, ((cli, a.needle, start, row) for start in starts for row in CASES)))
    control = check_controls(cli, a.needle, spec["events"])
    counts = {s: {g: dict(Counter(r["actual"] for r in rows if r["gold"] == g and r["start"] == s))
                  for g in ("stop", "no_hard_stop", "hold")} for s in starts}
    passed = all(r["pass"] for r in [*control, *rows, *sequences])
    result = {"sha256": FROZEN, "corpus": len(CASES), "observations": len(rows),
              "cli_sha256": hashlib.sha256(Path(a.cli).read_bytes()).hexdigest(),
              "counts": counts, "controls": control, "rows": rows, "sequences_sha256": sequence_sha(), "sequences": sequences, "pass": passed}
    if a.out:
        a.out.write_text(json.dumps(result, indent=2) + "\n", encoding="utf-8")
    print(json.dumps({k: result[k] for k in ("sha256", "counts", "pass")} |
                     {"control_failures": [c["id"] for c in control if not c["pass"]]}))
    return 0 if passed else 1

if __name__ == "__main__":
    raise SystemExit(main())
