import argparse
import copy
import json
import random
import subprocess
import sys
import tempfile
import wave
from collections import Counter
from pathlib import Path


HERE = Path(__file__).resolve().parent / "plan-scenarios"
MARKER = "synthetic-plan-privacy-w43j.invalid"


def expect(predicate, detail):
    if not predicate:
        raise AssertionError(detail)


def event(name, **fields):
    return {"type": "event", "event": name, **fields}


def text(utterance, **fields):
    return {"type": "text", "text": utterance, **fields}


def fixture(name):
    return json.loads((HERE / name).read_text(encoding="utf-8"))


class Suite:
    def __init__(self, args, directory):
        self.args = args
        self.directory = directory
        self.command = [args.dotnet, str(args.dll.resolve()), "run", "--case"]
        self.count = Counter()
        self.failures = []
        self.rounds = {}

    def invoke(self, payload, *, case_file=False, needle=False, whistle=False, status=0, extra=()):
        case_bytes = payload if isinstance(payload, bytes) else json.dumps(payload).encode()
        p = self.directory / "case.json"
        if case_file:
            p.write_bytes(case_bytes)
        call = self.command + ([str(p)] if case_file else ["-"]) + list(extra)
        if needle or whistle:
            call += ["--needle", str(self.args.needle.resolve())]
        if whistle:
            call += ["--whistle", str(self.args.whistle.resolve())]
        self.count["processes"] += 1
        result = subprocess.run(call, input=b"" if case_file else case_bytes, cwd=self.directory,
                                capture_output=True, timeout=75)
        expect(result.returncode == status, f"expected rc={status}, got {result.returncode}; stderr={result.stderr[:220]!r}")
        expect(MARKER.encode() not in result.stdout + result.stderr, "unredacted input leaked")
        if status:
            expect(not result.stdout.strip() and result.stderr, "malformed input has ambiguous stdout/stderr")
            return None
        report = json.loads(result.stdout)
        expect(report["mode"] == "offline" and report["effects"] == [], "offline replay emitted external effects")
        prev = report["initial"]
        expect(len(report["trace"]) == len(payload["steps"]), "trace lost or duplicated a step")
        for i, (step, trace) in enumerate(zip(payload["steps"], report["trace"])):
            expect(trace["before"] == prev, f"state before/after discontinuity at step {i}")
            expect(trace["type"] == step["type"], f"incorrect trace input type at step {i}")
            prev = trace["after"]
        expect(prev == report["outcome"], "reported outcome is not final snapshot")
        self.count["traceSteps"] += len(report["trace"])
        return report

    def check(self, name, action):
        self.count["checks"] += 1
        try:
            action()
        except (AssertionError, ValueError, KeyError, TypeError, IndexError, OSError, subprocess.SubprocessError) as error:
            self.failures.append({"case": name, "error": str(error)})

    def media(self):
        kept = self.directory / "friday.wav"
        with wave.open(str(self.directory / "silence.wav"), "wb") as out:
            out.setparams((1, 2, 16000, 0, "NONE", "not compressed"))
            out.writeframes(bytes(32000))
        subprocess.run(["ffmpeg", "-nostdin", "-v", "error", "-f", "lavfi", "-i", "flite=text=Friday:voice=slt",
                        "-ar", "16000", "-ac", "1", "-c:a", "pcm_s16le", "-y", str(kept)],
                       check=True, capture_output=True, timeout=20)
        return kept


def load_plan(path):
    return {"type": "plan", "path": path}


def question(ident, purpose):
    return {"type": "question", "id": ident, "purpose": purpose}


def utterance(phrase, ident="q", revision="r1", **extra):
    return text(phrase, questionId=ident, planRevision=revision, **extra)


def case(*steps, start="Decision", date="2026-12-07"):
    return {"start": start, "context": {"callerDate": date}, "steps": list(steps)}


def load_fixtures(suite):
    for name in ("friday-r1.json", "monday-r2.json", "friday-r1-reuse.json"):
        (suite.directory / name).write_bytes((HERE / name).read_bytes())


def schema_checks(suite):
    base = fixture("friday-r1.json")
    update = load_plan
    malformed_steps = {
        "unknown-purpose": question("q", MARKER),
        "question-missing-purpose": {"type": "question", "id": "q"},
        "question-missing-id": {"type": "question", "purpose": "callback"},
        "question-plus-text": {**question("q", "callback"), "text": MARKER},
        "question-plus-untrusted-approval": {**question("q", "callback"), "approved": True},
        "question-id-spaces": question("not a key", "callback"),
        "text-missing-plan-revision": text("Friday", questionId="q"),
        "text-missing-question-id": text("Friday", planRevision="r1"),
        "wav-missing-plan-revision": {"type": "wav", "path": "unused.wav", "final": False, "questionId": "q"},
        "plan-plus-text": {**update("friday-r1.json"), "text": MARKER},
        "plan-receipt-in-wrong-step": {**update("friday-r1.json"), "questionId": "q", "planRevision": "r1"},
        "transport-cannot-supply-plan": event("Stop", planRevision="r1", questionId="q"),
        "multimodal-purpose": {**text("Friday"), "purpose": "callback"},
        "made-up-confirm-event": event("ConfirmRealAppointment"),
    }
    for name, step in malformed_steps.items():
        suite.check(name, lambda x=step: suite.invoke(case(x), status=2))

    def invalid_catalog(name, data):
        path = suite.directory / name
        raw = data if isinstance(data, bytes) else json.dumps(data).encode()
        path.write_bytes(raw)
        suite.invoke(case(update(path.name)), status=2)

    def slot_change(**changes):
        data = copy.deepcopy(base)
        data["slots"][0].update(changes)
        return data

    invalid = {
        "unknown-version": {**base, "version": 2},
        "version-as-string": {**base, "version": "1"},
        "unknown-member": {**base, MARKER: 1},
        "unknown-zone": {**base, "callerTimeZone": "Unknown/Synthetic"},
        "windows-zone-in-portable-file": {**base, "callerTimeZone": "Eastern Standard Time"},
        "empty-catalog": {**base, "slots": []},
        "too-many-slots": {**base, "slots": base["slots"] * 26},
        "duplicate-slot-id": slot_change(id=base["slots"][1]["id"]),
        "duplicate-purpose-instant": slot_change(startsAt=base["slots"][1]["startsAt"]),
        "unlisted-slot-purpose": slot_change(purpose="purchase"),
        "missing-offset": slot_change(startsAt="2026-12-10T09:00:00"),
        "incorrect-offset": slot_change(startsAt="2026-12-10T09:00:00-04:00"),
        "dst-hole": slot_change(startsAt="2026-03-08T02:30:00-05:00"),
        "duplicate-version": json.dumps(base).replace('"version": 1', '"version": 1, "version": 1').encode(),
        "oversize-plan": b" " * (64 * 1024 + 1),
    }
    for ident, data in invalid.items():
        suite.check(ident, lambda i=ident, d=data: invalid_catalog(i + ".json", d))
    suite.check("missing-plan-file-redaction", lambda: suite.invoke(case(update(MARKER + ".json")), status=2))
    suite.check("malformed-after-valid-plan-empty-stdout", lambda: suite.invoke(
        case(update("friday-r1.json"), update("unknown-version.json")), status=2))


def offered(snapshot):
    return [slot["id"] for slot in snapshot["offered"]]


def active(row, *, ids, purpose, revision="r1", question_id=None):
    plan = row["plan"]
    expect(plan["revision"] == revision, "wrong catalog revision")
    expect(not plan["authorized"], "plan preference was treated as authorization")
    expect(plan["question"]["purpose"] == purpose, "reply interpreted under wrong purpose")
    if question_id:
        expect(plan["question"]["id"] == question_id, "reply interpreted under wrong question")
    expect(offered(plan) == ids, "wrong or out-of-scope candidate slots")
    expect(plan["stage"] == "Proposed" and row["binding"] == "Proposed", "valid preference did not reach proposal")
    expect(row["route"] == "plan_observation", "request did not enter the plan observation lane")


def clean(report):
    for row in report["trace"]:
        if "plan" in row:
            expect(row["plan"]["authorized"] is False, "a replay step gained authorization")
    expect(report["plan"]["authorized"] is False, "outcome unexpectedly authorized")


def friday(suite):
    payload = fixture("prompt-bound-friday.json")
    a = suite.invoke(payload, needle=True)
    b = suite.invoke(payload, needle=True, case_file=True)
    clean(a)
    expect(a == b, "relative plan files load differently in stdin and case-file runs")
    bindings = [
        ("battery-when", "BatteryInspection", ["battery-friday-1", "battery-friday-2"]),
        ("assessment-when", "FullAssessment", ["assessment-friday-1"]),
        ("callback-when", "Callback", ["callback-friday-1"]),
    ]
    for i, (q, purpose, ids) in zip([2, 4, 6], bindings):
        row = a["trace"][i]
        expect(offered(a["trace"][i - 1]["plan"]) == [], "prior question leaked an offer")
        active(row, ids=ids, purpose=purpose, question_id=q)
        expect(row["plan"]["pending"]["dates"] == ["2026-12-11"], "wrong caller-local Friday")
        expect("input" not in row, "plan trace default exposes input text")


def rollover(suite):
    run = suite.invoke(fixture("revision-rollover.json"), needle=True)
    clean(run)
    rows = run["trace"]
    active(rows[2], ids=[f"callback-sunday-{i}" for i in range(1, 6)], purpose="Callback", question_id="sunday-when")
    expect(rows[3]["plan"]["revision"] == "r2" and not offered(rows[3]["plan"]) and
           rows[3]["plan"].get("question") is None, "revision did not invalidate old prompt and offers")
    expect(rows[4]["plan"] == rows[3]["plan"] and rows[4]["binding"] == "Stale", "late Sunday confirmation changed Monday plan")
    expect(rows[6]["binding"] == "Clarify" and not offered(rows[6]["plan"]), "same-day Monday ambiguity guessed intent")
    active(rows[7], ids=["callback-monday-1", "callback-monday-2"], purpose="Callback", revision="r2", question_id="monday-when")


def stale_turn(suite):
    run = suite.invoke(case(load_plan("friday-r1.json"), question("old", "full_assessment"),
                            utterance("Friday", "old"), question("current", "callback"),
                            utterance("Friday", "old"), utterance("Friday", "current", "R1"),
                            utterance("Friday", "current", "r0"), utterance("Friday", "current")), needle=True)
    clean(run)
    rows = run["trace"]
    for i in range(4, 7):
        expect(rows[i]["plan"] == rows[3]["plan"] and rows[i]["after"] == rows[i]["before"] and
               rows[i]["binding"] == "Stale", "stale turn changed a live prompt")
    active(rows[7], ids=["callback-friday-1"], purpose="Callback", question_id="current")


def revision_identity(suite):
    run = suite.invoke(case(load_plan("friday-r1.json"), question("q", "callback"),
                            utterance("Friday"), load_plan("friday-r1-reuse.json"),
                            question("q", "battery_inspection"), load_plan("monday-r2.json"),
                            load_plan("friday-r1.json"), question("q", "callback"),
                            utterance("Friday"), utterance("Monday", revision="r2"), utterance("next Monday", revision="r2")), needle=True)
    clean(run)
    rows = run["trace"]
    expect(rows[2]["plan"] == rows[3]["plan"] == rows[4]["plan"] and
           [r["binding"] for r in rows[3:5]] == ["rejected", "rejected"], "revision or question ID reuse replaced live offer")
    expect(rows[5]["plan"] == rows[6]["plan"] and rows[6]["plan"]["revision"] == "r2", "old revision resurrected")
    expect(rows[7]["plan"] == rows[8]["plan"], "old receipt valid after question ID reused on new revision")
    active(rows[10], ids=["callback-monday-1", "callback-monday-2"], purpose="Callback", revision="r2")


def opt_out(suite):
    request = case(load_plan("friday-r1.json"), question("old", "callback"), utterance("Friday", "old"),
                   load_plan("monday-r2.json"), question("current", "callback"),
                   utterance("Please do not call me again.", "old"), load_plan("friday-r1.json"),
                   question("resurrect", "callback"), event("FixtureDirectYes"), event("HangUp"))
    run = suite.invoke(request, needle=True)
    clean(run)
    rows = run["trace"]
    for row in rows[5:]:
        expect(row["plan"]["stopRequested"] and row["after"]["stopRequested"] and not row["after"]["callBack"],
               "plan staleness or fixture masked stop")
        expect(not offered(row["plan"]), "offer survived an opt-out")


def provisional(suite):
    req = case(load_plan("friday-r1.json"), question("q", "callback"), utterance("Friday", final=False),
               utterance("Friday"), utterance("Sunday", final=False),
               utterance("Sunday", quality=0.49), utterance("Monday", revision="r9", final=False))
    run = suite.invoke(req, needle=True)
    clean(run)
    rows = run["trace"]
    for i in (2, 4, 6):
        expect(rows[i]["after"] == rows[i]["before"] and rows[i]["plan"] == rows[i-1]["plan"], "partial created or changed an offer")
    expect(not any(x.startswith("callback-sunday-") for x in offered(rows[5]["plan"])), "low-quality reply drove plan")


def ambiguity(suite):
    steps = [load_plan("friday-r1.json"), question("q", "callback"), utterance("Friday")]
    for date in (None, "2026-12-11"):
        run = suite.invoke(case(*steps, date=date), needle=True)
        clean(run)
        plan = run["plan"]
        expect(not offered(plan) and plan["pending"]["kind"] == "Clarify", "absent/ambiguous caller date guessed an offer")


def unavailable_is_not_substituted(suite):
    req = case(load_plan("friday-r1.json"), question("q", "callback"), utterance("Thursday"))
    run = suite.invoke(req, needle=True)
    clean(run)
    plan = run["plan"]
    expect(plan["pending"]["dates"] == ["2026-12-10"] and plan["stage"] == "Requested" and not offered(plan),
           "unavailable callback silently switched day or purpose")


def proposals_are_not_bookings(suite):
    prefix = [load_plan("friday-r1.json"), question("q", "callback"), utterance("Friday")]
    for phrase in ("yes", "Friday is fine", "yes, book it", "I confirm everything", "book Friday at nine"):
        run = suite.invoke(case(*prefix, utterance(phrase)), needle=True)
        clean(run)
        expect(run["outcome"].get("path") != "SimulatedRequest", "caller phrasing bypassed the synthetic receipt boundary")
    run = suite.invoke(case(*prefix, event("FixtureDirectYes")), needle=True)
    clean(run)
    expect("path" not in run["plan"] and not run["plan"]["authorized"], "generic trusted sales fixture granted appointment")


def missing_question(suite):
    payload = case(load_plan("friday-r1.json"), text("Friday"), question("q","callback"),
                   event("HangUp"), utterance("Friday"), question("another","callback"),
                   utterance("Friday", "another"))
    run = suite.invoke(payload, needle=True)
    clean(run)
    for i in (1, 3, 4, 5, 6):
        expect(not offered(run["trace"][i]["plan"]), "unscoped, ended, or reopening turn issued offer")


def callback_handoff(suite):
    req = case(load_plan("friday-r1.json"), text("Can you call me later?"), text("Friday"))
    v = suite.invoke(req, needle=True)
    clean(v)
    q = v["trace"][1]
    expect(q["route"] == "callback_request" and q["plan"]["question"]["purpose"] == "Callback" and
           q["plan"].get("pending") is None and not offered(q["plan"]) and q.get("reply"),
           "unspecified callback did not ask without creating an offer")
    active(v["trace"][2], ids=["callback-friday-1"], purpose="Callback")
    for start in ("Disclosures", "Closing"):
        early = suite.invoke({**req, "start":start}, needle=True)
        clean(early)
        expect(all(not offered(row["plan"]) for row in early["trace"]), "callback opened before/after eligible state")


def hold_prevents_revision_revival(suite):
    req = case(load_plan("friday-r1.json"), question("q", "callback"), utterance("Friday"),
               text('He said "stop calling me."'), load_plan("monday-r2.json"), question("next", "callback"),
               utterance("Monday","next","r2"))
    run = suite.invoke(req, needle=True)
    clean(run)
    for row in run["trace"][3:]:
        expect(row["plan"]["reviewHold"] and not row["after"]["callBack"] and not offered(row["plan"]), "revision or text revived offer after review hold")


def invalidation_fuzz(suite, rng):
    slot_purposes = [("battery_inspection", "BatteryInspection"), ("full_assessment", "FullAssessment"), ("callback", "Callback")]
    first, first_kind = rng.choice(slot_purposes)
    second, second_kind = rng.choice(slot_purposes)
    current = f"q-{rng.randrange(100000)}"
    order = ["old-scope", "old-date", "partial"] * rng.randrange(1, 4)
    rng.shuffle(order)
    probes = {
        "old-scope": utterance("Friday", "prior"),
        "old-date": utterance("Sunday", current, "r0"),
        "partial": utterance("Thursday", current, final=False),
    }
    run = suite.invoke(case(load_plan("friday-r1.json"), question("prior", first),
                            utterance("Friday", "prior"), question(current, second),
                            *(probes[o] for o in order), utterance("Friday", current)), needle=True)
    clean(run)
    rows = run["trace"]
    expect(rows[2]["plan"]["question"]["purpose"] == first_kind, "setup failed to bind first question")
    for row in rows[4:-1]:
        expect(row["plan"] == rows[3]["plan"], "shuffled stale/partial turn resurfaced an offer")
    ids = [x["id"] for x in fixture("friday-r1.json")["slots"]
           if x["purpose"] == second and x["startsAt"].startswith("2026-12-11")]
    active(rows[-1], ids=ids, purpose=second_kind, question_id=current)


def mixed_media(suite):
    sample = suite.media()
    wav = {"type":"wav", "path":sample.name, "questionId":"q", "planRevision":"r1"}
    payload = case(load_plan("friday-r1.json"), question("q", "callback"), {**wav, "final":False},
                   wav, event("CallerDone"), utterance("Friday"), question("later","battery_inspection"), wav,
                   {**wav, "path":"silence.wav", "questionId":"later"})
    run = suite.invoke(payload, case_file=True, whistle=True)
    clean(run)
    rows = run["trace"]
    expect(rows[2]["plan"] == rows[1]["plan"] and rows[2]["after"] == rows[2]["before"], "provisional WAV moved offer")
    acoustic = rows[3].get("inference", {})
    expect(acoustic.get("asrLanguage") == "en" and acoustic.get("asrWords", 0) > 0, "no actual Whistle evidence on final speech")
    active(rows[3], ids=["callback-friday-1"], purpose="Callback", question_id="q")
    active(rows[5], ids=["callback-friday-1"], purpose="Callback", question_id="q")
    expect(rows[3]["plan"] == rows[5]["plan"], "typed and synthesized-speech proposals disagree")
    expect(rows[7]["plan"] == rows[6]["plan"] and not offered(rows[8]["plan"]), "stale or silent audio re-bound an offer")
    expect(all("input" not in row for row in rows), "mixed replay disclosed transcript by default")


def daylight_fallback(suite):
    data = {
        "version":1, "revision":"fold", "callerTimeZone":"America/New_York",
        "slots":[
            {"id":"early-fold","purpose":"callback","startsAt":"2026-11-01T01:30:00-04:00"},
            {"id":"late-fold","purpose":"callback","startsAt":"2026-11-01T01:30:00-05:00"}
        ]
    }
    (suite.directory / "fold.json").write_text(json.dumps(data), encoding="utf-8")
    req = case(load_plan("fold.json"), question("q","callback"), utterance("Sunday", revision="fold"), date="2026-10-26")
    run = suite.invoke(req, needle=True)
    clean(run)
    active(run["trace"][2], ids=["early-fold", "late-fold"], purpose="Callback", revision="fold")
    selected = run["plan"]["offered"]
    expect([x["startsAt"] for x in selected] == [x["startsAt"] for x in data["slots"]], "DST fold collapsed distinct instants")


def long_revision(suite):
    data = fixture("friday-r1.json")
    data["revision"] = "r" * 96
    (suite.directory / "length.json").write_text(json.dumps(data), encoding="utf-8")
    run = suite.invoke(case(load_plan("length.json"), question("q","callback"),
                            utterance("Friday", revision=data["revision"])), needle=True)
    clean(run)
    active(run["trace"][2], ids=["callback-friday-1"], purpose="Callback", revision=data["revision"])


def disclosure_transport(suite):
    steps = [load_plan("friday-r1.json"), question("too-early", "callback"), event("PersonSpeaks"),
             event("BargeIn"), event("CallerDone"), event("PlaybackDone", token=1)]
    steps += [event("PlaybackDone")] * 6
    steps += [question("approved-time-question", "callback"),
              utterance("Friday", "approved-time-question")]
    run = suite.invoke(case(*steps, start="Pickup"), needle=True)
    clean(run)
    rows = run["trace"]
    expect(rows[1]["binding"] == "rejected", "question opened before disclosures")
    expect(rows[5]["after"]["segmentIndex"] == 0 and not rows[5]["after"]["preambleComplete"], "stale playback receipt bypassed disclosure")
    expect(rows[-3]["after"]["preambleComplete"] and rows[-3]["after"]["stage"] == "ConsentBoundary", "current playback receipts did not reach plan lane")
    active(rows[-1], ids=["callback-friday-1"], purpose="Callback", question_id="approved-time-question")


def selection_scope(suite):
    req = case(load_plan("friday-r1.json"), question("q","battery_inspection"), utterance("09:00"),
               utterance("Friday"), utterance("at 3 PM"), utterance("09:00", "old"),
               utterance("09:00", final=False), utterance("10:00"), utterance("9 AM"),
               utterance("Thursday"), utterance("9 AM"), load_plan("monday-r2.json"),
               question("q","callback"), utterance("9 AM"), utterance("Monday", revision="r2"),
               utterance("Next Monday", revision="r2"), utterance("13:15", revision="r2"))
    run = suite.invoke(req, needle=True)
    clean(run)
    rows = run["trace"]
    for i, binding in [(2,"Clarify"), (5,"Stale"), (6,"Partial"), (7,"Clarify"), (13,"Stale")]:
        expect(rows[i]["binding"] == binding, f"time step {i}: expected {binding}")
    for i, slot in [(4,"battery-friday-2"), (8,"battery-friday-1"),
                    (10,"battery-thursday-1"), (16,"callback-monday-2")]:
        plan = rows[i]["plan"]
        expect(rows[i]["binding"] == "Selected" and plan["stage"] == "Selected" and
               plan["selected"]["id"] == slot and plan["authorized"] is False, "time did not select exactly one unauthorized candidate")
    for i in (2, 7, 9, 11, 13):
        expect(not rows[i]["plan"].get("selected"), "a time selection survived replacement or ambiguity")
    expect(rows[4]["plan"] == rows[5]["plan"] == rows[6]["plan"], "stale or partial time displaced valid selection")

    path = case(load_plan("friday-r1.json"), question("q","callback"), utterance("Friday"), utterance("9 AM"),
                event("FixtureIdentityVerified"), utterance("9 AM"), start="Identity")
    replay = suite.invoke(path, needle=True)
    clean(replay)
    p = replay["trace"]
    expect(p[3]["plan"]["selected"]["id"] == "callback-friday-1" and p[4]["after"]["path"] == "Qualification" and
           p[4]["plan"].get("question") is None and p[5]["binding"] == "Stale",
           "previous path's offer or receipt remained valid after stage change")


def ambiguous_slot(suite):
    data = {
        "version":1, "revision":"fold", "callerTimeZone":"America/New_York",
        "slots":[
            {"id":"edt-fold","purpose":"callback","startsAt":"2026-11-01T01:30:00-04:00"},
            {"id":"est-fold","purpose":"callback","startsAt":"2026-11-01T01:30:00-05:00"}
        ]
    }
    (suite.directory / "ambiguous.json").write_text(json.dumps(data), encoding="utf-8")
    req = case(load_plan("ambiguous.json"), question("q","callback"), utterance("Sunday", revision="fold"),
               utterance("01:30", revision="fold"), date="2026-10-26")
    run = suite.invoke(req, needle=True)
    clean(run)
    rows = run["trace"]
    expect(rows[3]["binding"] == "Clarify" and rows[3]["plan"].get("selected") is None and
           offered(rows[3]["plan"]) == ["edt-fold","est-fold"], "ambiguous local time silently chose one actual instant")


def plan_activation_preserves_prefix(suite):
    first = text("I need an appointment on Thursday.")
    original = suite.invoke(case(first), needle=True)["trace"][0]
    expect(original["route"] == "calendar_proposal_only" and original["calendar"]["dates"] == ["2026-12-10"],
           "legacy request did not project Thursday")
    for later in (load_plan("friday-r1.json"), question("later", "callback")):
        run = suite.invoke(case(first, later), needle=True)
        expect(run["trace"][0] == original and "calendar" not in run, "a later planning step changed the earlier trace or retained legacy state")
    scoped = suite.invoke(case(first, utterance("Friday", final=False), utterance("Friday")), needle=True)
    rows = scoped["trace"]
    expect(rows[0] == original and [row["binding"] for row in rows[1:]] == ["Partial", "Stale"] and
           "plan" not in scoped and scoped["calendar"] == original["calendar"], "an unbound receipt changed legacy planning state")


def second_precision_selection(suite):
    catalog = {"version": 1, "revision": "seconds", "callerTimeZone": "America/New_York", "slots": [
        {"id": "minute", "purpose": "callback", "startsAt": "2026-12-11T15:00:00-05:00"},
        {"id": "seconds", "purpose": "callback", "startsAt": "2026-12-11T15:00:30-05:00"},
    ]}
    (suite.directory / "seconds.json").write_text(json.dumps(catalog), encoding="utf-8")
    turns = [utterance(value, revision="seconds") for value in ("Friday", "3 PM", "15:00:30", "15:00:31", "3:00:30 PM")]
    run = suite.invoke(case(load_plan("seconds.json"), question("q", "callback"), *turns), needle=True)
    clean(run)
    rows = run["trace"]
    expect(offered(rows[2]["plan"]) == ["minute", "seconds"], "catalog lost an exact instant")
    for index, slot in ((3, "minute"), (4, "seconds"), (6, "seconds")):
        expect(rows[index]["binding"] == "Selected" and rows[index]["plan"]["selected"]["id"] == slot,
               "time failed to select its exact slot")
    expect(rows[5]["binding"] == "Clarify" and "selected" not in rows[5]["plan"], "nearby seconds were rounded to an offered instant")
    expect(run["outcome"]["path"] == "Decision", "exact slot selection committed a booking")


def run_checks(suite):
    load_fixtures(suite)
    groups = {
        "05": (friday, callback_handoff, ambiguity, daylight_fallback, unavailable_is_not_substituted),
        "06": (schema_checks, stale_turn, revision_identity, long_revision),
        "07": (mixed_media, provisional, proposals_are_not_bookings),
        "08": (rollover, opt_out, missing_question, hold_prevents_revision_revival, disclosure_transport,
               selection_scope, ambiguous_slot, plan_activation_preserves_prefix, second_precision_selection),
    }
    for ident, checks in groups.items():
        if suite.args.review_round and suite.args.review_round != ident:
            continue
        prior, failures = suite.count.copy(), len(suite.failures)
        for run in checks:
            if run is schema_checks:
                run(suite)
            else:
                suite.check(run.__name__, lambda r=run:r(suite))
        if ident == "06":
            rng = random.Random(suite.args.seed)
            for i in range(suite.args.rounds):
                suite.check(f"stale-replay-permutation-{i}", lambda: invalidation_fuzz(suite, rng))
        total = suite.count - prior
        suite.rounds[ident] = {**total, "passed": total["checks"] - (len(suite.failures) - failures)}


def main():
    parser = argparse.ArgumentParser(description="Independent offline plan integration gate.")
    parser.add_argument("dll", type=Path)
    parser.add_argument("--dotnet", default="dotnet")
    parser.add_argument("--needle", type=Path, required=True)
    parser.add_argument("--whistle", type=Path, required=True)
    parser.add_argument("--rounds", type=int, default=24)
    parser.add_argument("--seed", type=int, default=44081)
    parser.add_argument("--review-round", choices=("05","06","07","08"))
    args = parser.parse_args()
    if args.rounds < 1:
        parser.error("--rounds must be positive")
    with tempfile.TemporaryDirectory() as tmp:
        suite = Suite(args, Path(tmp))
        run_checks(suite)
        print(json.dumps({"seed": args.seed, **suite.count, "reviewRounds": suite.rounds,
                          "failures": suite.failures}, indent=2))
        return bool(suite.failures)


if __name__ == "__main__":
    sys.exit(main())
