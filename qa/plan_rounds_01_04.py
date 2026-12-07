import argparse
import hashlib
import itertools
import json
from pathlib import Path
import subprocess
import tempfile


PURPOSES = {
    "battery_inspection": "BatteryInspection",
    "full_assessment": "FullAssessment",
    "callback": "Callback",
}
DATE = "2028-02-28"


def plan(path="base.json"):
    return {"type": "plan", "path": path}


def question(ident, purpose="callback"):
    return {"type": "question", "id": ident, "purpose": purpose}


def say(text, ident=None, revision="zone.a", **options):
    step = {"type": "text", "text": text, **options}
    return step if ident is None else {**step, "questionId": ident, "planRevision": revision}


def event(name):
    return {"type": "event", "event": name}


def require(ok, name):
    if not ok:
        raise AssertionError(name)


def offered(row):
    return [slot["id"] for slot in row["plan"]["offered"]]


class Gate:
    def __init__(self, args, directory):
        self.cmd = [args.dotnet, str(args.cli.resolve())]
        self.needle = str(args.needle.resolve())
        self.directory = directory
        self.cases = 0
        self.steps = 0
        for file, revision, shift in (("base.json", "zone.a", False),
                                      ("forged-replacement.json", "zone.a", True),
                                      ("wrong-zone.json", "zone.b", True),
                                      ("new.json", "zone.b", True)):
            slots = []
            for j, purpose in enumerate(PURPOSES):
                slots.append({"id": f"{purpose}-edge", "purpose": purpose,
                              "startsAt": f"2028-03-03T00:0{j}:00+06:00"})
                slots.append({"id": f"{purpose}-mid", "purpose": purpose,
                              "startsAt": f"2028-03-0{4 if shift else 3}T12:0{j}:00+06:00"})
                slots.append({"id": f"{purpose}-thursday", "purpose": purpose,
                              "startsAt": f"2028-03-02T11:0{j}:00+06:00"})
            zone = "Asia/Dhaka"
            if file == "wrong-zone.json":
                zone = "UTC"
                for slot in slots:
                    slot["startsAt"] = slot["startsAt"].replace("+06:00", "Z")
            path = directory / file
            path.write_text(json.dumps({"version": 1, "revision": revision,
                                       "callerTimeZone": zone, "slots": slots}), encoding="utf-8")

        (directory / "select.json").write_text(json.dumps({
            "version": 1, "revision": "select", "callerTimeZone": "Asia/Dhaka", "slots": [
                {"id": "friday-early", "purpose": "callback", "startsAt": "2028-03-03T09:00:00+06:00"},
                {"id": "friday-late", "purpose": "callback", "startsAt": "2028-03-03T15:00:00+06:00"},
                {"id": "saturday-late", "purpose": "callback", "startsAt": "2028-03-04T15:00:00+06:00"}]}), encoding="utf-8")
        (directory / "fold.json").write_text(json.dumps({
            "version": 1, "revision": "fold", "callerTimeZone": "America/New_York", "slots": [
                {"id": "fold-first", "purpose": "callback", "startsAt": "2026-11-01T01:30:00-04:00"},
                {"id": "fold-second", "purpose": "callback", "startsAt": "2026-11-01T01:30:00-05:00"}]}), encoding="utf-8")

    def starts(self):
        result = subprocess.check_output([*self.cmd, "states"], cwd=self.directory, timeout=30)
        return json.loads(result)["states"]

    def run(self, *steps, start="Identity", caller_date=DATE):
        payload = {"start": start, "context": {"callerDate": caller_date}, "steps": steps}
        inference = ["--needle", self.needle] if any(s["type"] == "text" and s.get("final", True) for s in steps) else []
        result = subprocess.run([*self.cmd, "run", "--case", "-", *inference], cwd=self.directory,
                                input=json.dumps(payload), capture_output=True, text=True, timeout=90)
        self.cases += 1
        self.steps += len(steps)
        require(result.returncode == 0, f"invalid fixture or CLI failure (rc={result.returncode}): {result.stderr}")
        output = json.loads(result.stdout)
        rows = output["trace"]
        require(output["effects"] == [], "external effects must stay empty")
        require(len(steps) == len(rows), "trace lost a step")
        require(all(row["plan"]["authorized"] is False for row in rows), "proposal became authorization")
        return output, rows


def domain(g):
    steps, bindings = [plan()], []
    for i, (left, right) in enumerate(itertools.product(PURPOSES, repeat=2)):
        for k, purpose in enumerate((left, right)):
            ident = f"q-{i}-{k}"
            steps.extend((question(ident, purpose), say("Friday", ident)))
            bindings.append((len(steps) - 1, ident, purpose))
    _, rows = g.run(*steps)
    for i, ident, purpose in bindings:
        require(rows[i - 1]["binding"] == "opened" and offered(rows[i - 1]) == [], f"prior offer survived new question {ident}")
        require(rows[i]["binding"] == "Proposed" and rows[i]["plan"]["question"] == {"id": ident, "purpose": PURPOSES[purpose]},
                f"wrong purpose at {ident}")
        require(rows[i]["plan"]["pending"]["dates"] == ["2028-03-03"] and
                offered(rows[i]) == [purpose + "-edge", purpose + "-mid"], f"wrong date slots at {ident}")
        require(rows[i]["plan"]["offered"][0]["startsAt"].endswith("+06:00"),
                "UTC rollover changed which local Friday matched")
    return {"questionOpenings": len(bindings), "orderedPurposePairs": 9}


def stale(g):
    _, rows = g.run(plan(), question("key", "battery_inspection"), say("Friday", "key"),
                    plan("forged-replacement.json"), question("key", "callback"),
                    say("Are you human?"),
                    event("FixtureIdentityVerified"), say("Friday", "key"),
                    question("new", "full_assessment"), say("Friday", "key"), say("Friday", "new", "ZONE.a"),
                    say("Friday", "new"), plan("wrong-zone.json"), plan("new.json"), plan(), question("new", "callback"),
                    say("Friday", "new"), say("Friday", "new", "zone.b"))
    require(rows[3]["binding"] == rows[4]["binding"] == "rejected" and
            rows[2]["plan"] == rows[3]["plan"] == rows[4]["plan"], "same revision/ID unexpectedly replaced authority")
    require(rows[5]["plan"] == rows[2]["plan"] and rows[5]["route"] == "identity",
            "identity question changed current valid plan scope")
    require(rows[6]["after"]["path"] == "Qualification" and not rows[6]["plan"].get("question") and not offered(rows[6]),
            "real sales prompt transition left earlier plan scope live")
    for i in (7, 9, 10, 16):
        require(rows[i]["binding"] == "Stale" and rows[i]["plan"] == rows[i - 1]["plan"], f"stale step {i} changed plan")
    require(offered(rows[11]) == ["full_assessment-edge", "full_assessment-mid"], "valid scoped answer failed after stale one")
    require(rows[12]["binding"] == "rejected" and rows[12]["plan"] == rows[11]["plan"],
            "cross-zone catalog reused an unmodified caller-local date")
    require(rows[14]["binding"] == "rejected" and rows[14]["plan"] == rows[13]["plan"] and offered(rows[13]) == [],
            "old revision resurrected or replacement retained old offer")
    require(offered(rows[17]) == ["callback-edge"] and rows[17]["plan"]["revision"] == "zone.b",
            "same-zone future revision selected old file's Friday slot")
    return {"stableStaleAnswers": 4, "explicitRevisionOrQuestionReuseRejected": 3,
            "hostPathTransitionInvalidations": 1, "crossZoneReplacementRejected": 1}


def dominance(g):
    _, hold = g.run(plan(), question("old"), say("Friday", "old"), event("HangUp"),
                    say("Please do not call me again.", "old", final=False),
                    say("Please do not call me again.", "old", quality=0.49),
                    plan("new.json"), say("Please do not call me again.", "unknown", quality=0.5),
                    question("resurrect"), say("Friday", "old"), event("FixtureDirectYes"))
    require(hold[3]["after"]["stage"] == "Ended" and offered(hold[3]) == [], "hang-up retained plan scope")
    require(hold[4]["binding"] == "Partial" and hold[4]["after"] == hold[3]["after"], "partial changed call state")
    require(hold[5]["plan"]["reviewHold"] and not hold[5]["plan"]["stopRequested"] and
            not hold[5]["after"]["callBack"], "low-quality late withdrawal improperly detected or ignored")
    require(hold[6]["binding"] == "rejected" and hold[6]["plan"] == hold[5]["plan"], "reloading revived held keyword")
    for row in hold[7:]:
        require(row["plan"]["stage"] == "Stopped" and row["after"]["stage"] == "Ended" and
                row["after"]["stopRequested"] and not row["after"]["callBack"] and not offered(row),
                "stale scope or attempted fixture revival overrode opt-out")
    _, callback = g.run(plan(), event("SilenceTick"), event("SilenceTick"), event("SilenceTick"),
                        event("HangUp"), say("No more phone calls.", "non-current"), start="Pickup")
    require(callback[3]["after"]["callBack"] and callback[4]["after"]["callBack"] and
            callback[-1]["after"]["stopRequested"] and not callback[-1]["after"]["callBack"],
            "known late stop did not disable a previously live callback")
    return {"pendingLowQualityAndDefiniteLateInput": 3, "blockedPostStopActions": 3, "realPriorCallbackCleared": 1}


def boundaries(g):
    active = {"ConsentBoundary", "Identity", "Qualification", "Suitability", "Quote", "ReadBack", "Decision"}
    starts = g.starts()
    for start in starts:
        _, rows = g.run(plan(), question("boundary"), start=start)
        require((rows[1]["binding"] == "opened") == (start in active) and offered(rows[1]) == [], f"wrong seed lane: {start}")
    outcome, rows = g.run(plan(), question("q"), say("Saturday", "q"), start="Decision")
    require(rows[2]["plan"]["stage"] == "Requested" and offered(rows[2]) == [] and outcome["outcome"]["path"] == "Decision",
            "unavailable date caused invented slot or advanced sales")
    outcome, rows = g.run(plan(), question("q"), say("Friday", "q"), say("yes, book it", "q"), start="Decision")
    require(outcome["outcome"]["path"] != "SimulatedRequest" and not outcome["plan"]["authorized"],
            "text gained trusted authority")
    outcome, rows = g.run(plan(), question("q"), say("Friday", "q"), event("FixtureDirectYes"),
                          question("reopen"), start="Decision")
    require(rows[3]["after"]["path"] == "SimulatedRequest" and offered(rows[3]) == [] and
            rows[4]["binding"] == "rejected" and not outcome["plan"]["authorized"], "fixture granted actual plan authority")
    _, rows = g.run(plan("select.json"), question("time"), say("Friday", "time", "select"),
                    say("at 3 pm", "time", "select"), say("at 9 am", "time", "stale"),
                    say("at 9 am", "time", "select", final=False), say("at 7 pm", "time", "select"),
                    say("Friday or Saturday", "time", "select"), say("15:00", "time", "select"),
                    say("Friday", "time", "select"), say("at 3 p.m.", "time", "select"), event("Stop"),
                    start="Decision")
    require(rows[3]["binding"] == "Selected" and rows[3]["plan"]["selected"]["id"] == "friday-late", "explicit local wall time failed")
    require(rows[4]["binding"] == "Stale" and rows[5]["binding"] == "Partial" and
            rows[3]["plan"] == rows[4]["plan"] == rows[5]["plan"], "stale or partial time reply changed selection")
    require(rows[6]["binding"] == "Clarify" and not rows[6]["plan"].get("selected") and
            offered(rows[6]) == offered(rows[3]), "missing time selected or discarded availability")
    require(rows[8]["binding"] == "Clarify" and not rows[8]["plan"].get("selected") and len(offered(rows[8])) == 3,
            "time matching several proposed dates selected a guess")
    require(rows[10]["binding"] == "Selected" and rows[10]["plan"]["selected"]["id"] == "friday-late" and
            not rows[11]["plan"].get("selected") and offered(rows[11]) == [], "dotted PM or stop-selection invalidation failed")
    _, fold = g.run(plan("fold.json"), question("fold"), say("Sunday", "fold", "fold"),
                    say("at 1:30 am", "fold", "fold"), caller_date="2026-10-31", start="Decision")
    require(fold[3]["binding"] == "Clarify" and len(offered(fold[3])) == 2 and not fold[3]["plan"].get("selected"),
            "ambiguous DST fold selected one of two real slots")
    return {"allNamedStarts": len(starts), "separateAvailabilityAndAuthorizationCases": 3,
            "wallTimeSelectionAndFoldCases": 2}


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--dotnet", default="dotnet")
    parser.add_argument("--cli", required=True, type=Path)
    parser.add_argument("--needle", required=True, type=Path)
    parser.add_argument("--round", choices=["01", "02", "03", "04"])
    args = parser.parse_args()
    results = []
    group = [("01", domain), ("02", stale), ("03", dominance), ("04", boundaries)]
    with tempfile.TemporaryDirectory() as directory:
        g = Gate(args, Path(directory))
        for identifier, work in group:
            if args.round and identifier != args.round:
                continue
            cases, steps = g.cases, g.steps
            try:
                result = {"status": "PASS", **work(g)}
            except (AssertionError, KeyError, ValueError, TypeError, IndexError, subprocess.SubprocessError) as error:
                result = {"status": "FAIL", "error": str(error)}
            results.append({"round": identifier, **result, "cases": g.cases - cases, "traceSteps": g.steps - steps})
    print(json.dumps({"dllSha256": hashlib.sha256(args.cli.read_bytes()).hexdigest(), "results": results}, indent=2))
    return 0 if all(result["status"] == "PASS" for result in results) else 1


if __name__ == "__main__":
    raise SystemExit(main())
