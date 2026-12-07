import argparse
import collections
import json
import random
import shutil
import subprocess
import sys
import tempfile
import wave
from pathlib import Path


def event(name, **kwargs):
    return {"type": "event", "event": name, **kwargs}


def utterance(text, **kwargs):
    return {"type": "text", "text": text, **kwargs}


def case(*steps, start="Pickup", **context):
    return {"start": start, "context": context, "steps": list(steps)}


def require(value, message):
    if not value:
        raise AssertionError(message)


def field(snapshot, name):
    require(isinstance(snapshot, dict) and name in snapshot, f"missing snapshot field {name}")
    return snapshot[name]


class Gate:
    def __init__(self, args, directory):
        self.cmd = [args.dotnet, str(args.cli.resolve())]
        self.models = [] if args.events_only else ["--needle", str(args.needle.resolve()), "--whistle", str(args.whistle.resolve())]
        self.dir = directory
        self.counts = collections.Counter()
        self.failures = []
        self.counter = collections.Counter()

    def check(self, group, name, test):
        self.counts[group] += 1
        try:
            test()
        except (AssertionError, KeyError, TypeError, ValueError, IndexError, subprocess.TimeoutExpired, OSError) as error:
            self.failures.append({"group": group, "name": name, "error": str(error)})

    def process(self, args, stdin=None):
        self.counter["processes"] += 1
        return subprocess.run(self.cmd + args, input=stdin, cwd=self.dir, capture_output=True, timeout=60)

    def expect(self, p, rc, markers=()):
        require(p.returncode == rc, f"expected exit {rc}, got {p.returncode}")
        redacted = p.stdout + p.stderr
        for marker in markers:
            require(marker.encode() not in redacted, "user input leaked to stdout or stderr")
        if rc == 0:
            return json.loads(p.stdout)
        require(not p.stdout.strip(), "failed scenario emitted a partial success result")
        return None

    def run(self, payload, *, name=None, rc=0, models=False, markers=()):
        data = json.dumps(payload).encode() if not isinstance(payload, bytes) else payload
        path = "-"
        if name:
            at = self.dir / "case-files" / name
            at.parent.mkdir(parents=True, exist_ok=True)
            at.write_bytes(data)
            path = str(at)
        ret = self.process(["run", "--case", path] + (self.models if models else []), data if path == "-" else None)
        report = self.expect(ret, rc, markers=markers)
        if rc == 0:
            require(report["mode"] == "offline" and report["effects"] == [], "mode or effects contract differs")
            seed = report["seed"]
            if seed:
                require(field(seed[0]["before"], "stage") == "Pickup", "seed not derived from pickup")
                for prior, later in zip(seed, seed[1:]):
                    require(prior["after"] == later["before"], "seed receipt discontinuity")
                require(seed[-1]["after"] == report["initial"], "seed receipts do not reach start snapshot")
            trace = report["trace"]
            steps = payload["steps"]
            require(len(trace) == len(steps), "step omitted or duplicated")
            prev = report["initial"]
            for i, (step, row) in enumerate(zip(steps, trace)):
                require(row["before"] == prev, f"trace discontinuity at {i}")
                require(step["type"] == row["type"], f"wrong modality at {i}")
                prev = row["after"]
            require(prev == report["outcome"], "outcome differs from last observed state")
            self.counter["traceSteps"] += len(trace)
        return report


def inputs(g):
    s = case()
    invalid = {
        "unknown-seed": case(start="UnregisteredState"),
        "unknown-event": case(event("UnregisteredEvent")),
        "unknown-modality": case({"type": "video", "path": "movie"}),
        "mixed-modalities": case({"type": "text", "text": "ok", "path": "audio"}),
        "event-with-text": case(event("PersonSpeaks", text="hello")),
        "spoof-audio-quality": case({"type": "wav", "path": "audio.wav", "quality": 1}),
        "quality-high": case(utterance("hi", quality=1.001)),
        "quality-low": case(utterance("hi", quality=-0.001)),
        "quality-typed-as-string": case(utterance("hi", quality="0.9")),
        "string-final": case(utterance("hi", final="false")),
        "oversize-utterance": case(utterance("a" * 513)),
        "no-text": case({"type": "text"}),
        "no-event": case({"type": "event"}),
        "null-step": case(None),
        "wrong-token-type": case(event("PlaybackDone", token=1.5)),
        "misplaced-token": case(event("Stop", token=2)),
        "case-sensitive-event": case(event("personspeaks")),
        "unknown-context-member": case(identityVerified=True),
        "unknown-top-member": {**s, "effects": ["booked"]},
        "wrong-context-type": case(inbound="true"),
        "nonleap": case(callerDate="2027-02-29"),
        "locale-date": case(callerDate="12/03/2030"),
        "bad-steps-type": {**s, "steps": {}},
        "omitted-start": {"steps": []},
        "omitted-steps": {"start": "Pickup"},
        "too-many-steps": case(*[event("CallerDone")] * 101),
        "too-many-bytes": b" " * (96 * 1024 + 1),
        "duplicate-start": b'{"start":"Closing","start":"Pickup","steps":[]}',
        "duplicate-step-field": b'{"start":"Pickup","steps":[{"type":"event","event":"Stop","event":"HangUp"}]}',
        "invalid-utf8": b'{"start":"\xff","steps":[]}',
        "broken-json": b'{"start":',
        "trailing-doc": b'{"start":"Pickup","steps":[]}{}'
    }
    for name, payload in invalid.items():
        g.check("rejection", name, lambda p=payload: g.run(p, rc=2))
    g.check("boundary", "100-steps", lambda: g.run(case(*[event("CallerDone")]*100)))
    g.check("boundary", "leap-day", lambda: g.run(case(callerDate="2028-02-29")))
    g.check("boundary", "empty-trace", lambda: g.run(case()))
    g.check("privacy", "schema-error", lambda: g.run({**s, "synthetic_secret_Z4V93": 5}, rc=2, markers=["synthetic_secret_Z4V93"]))
    def preview():
        marker = "synthetic_debug_Q89"
        payload = case(utterance(marker, final=False))
        hidden = g.run(payload, markers=[marker])
        shown = g.expect(g.process(["run", "--case", "-", "--show-input"], json.dumps(payload).encode()), 0)
        require(shown["trace"][0].get("input") == marker and shown["trace"][0]["decision"]["event"] == "Pending", "explicit local debug preview didn't show original provisional text")
        del shown["trace"][0]["input"]
        require(shown == hidden, "debug preview changed the decision")
    g.check("privacy", "explicit-preview-only", preview)
    g.check("privacy", "missing-case", lambda: g.expect(g.process(["run", "--case", "synthetic_secret_Z4V93.json"]), 2, markers=["synthetic_secret_Z4V93"]))


def replay(g, admt, segment, finish):
    steps = [event("PersonSpeaks")] + [event("PlaybackDone")] * segment
    seq = list(steps)
    seq += [event("BargeIn"), event("CallerDone"), event("PlaybackDone", token=1 + segment), event("PlaybackDone", token=0)]
    seq += [event("PlaybackDone")] * (6 + admt - segment) if finish else [event("Stop"), event("HangUp"), event("PlaybackDone"), event("PersonSpeaks")]
    result = g.run(case(*seq, admtRequired=admt))
    trace = result["trace"]
    prior = field(trace[len(steps) - 1]["after"], "segmentIndex")
    require(prior == segment, "unexpected count before barge-in")
    for row in trace[len(steps):len(steps)+4]:
        require(field(row["after"], "segmentIndex") == segment and field(row["after"], "preambleComplete") is False, "stale receipt advanced disclosures")
    out = result["outcome"]
    require(field(out, "stage") == ("ConsentBoundary" if finish else "Ended"), "wrong final stage")
    require(field(out, "preambleComplete") is finish, "premature or lost preamble completion")
    require(field(out, "stopRequested") is not finish, "opt-out state lost or falsely recorded")
    require(field(out, "callBack") is False, "unexpected callback")


def permutation(g, seed):
    rng = random.Random(seed)
    admt = bool(rng.randrange(2))
    replies = [event("PersonSpeaks")]
    n = rng.randrange(3, 17)
    for _ in range(n):
        pick = rng.choice(["BargeIn", "CallerDone", "PlaybackDone", "stale", "PersonSpeaks"])
        replies.append(event("PlaybackDone", token=0) if pick == "stale" else event(pick))
    replies += [event("Stop")] + [event(rng.choice(["Stop", "HangUp", "PlaybackDone", "CallerDone", "PersonSpeaks"])) for _ in range(rng.randrange(3, 8))]
    replies += [event("HangUp"), event("PersonSpeaks")]
    a = g.run(case(*replies, admtRequired=admt))
    b = g.run(case(*replies, admtRequired=admt), name=f"seed-{seed}.json")
    require(a == b, "fresh stdin and file runs differ")
    for row in a["trace"][1 + n:]:
        state = row["after"]
        require(field(state, "stopRequested") is True and field(state, "callBack") is False, "stop failed to suppress callback")
        require(field(state, "stage") in ("Ended","Closing"), "post-stop session reopened")
    require(field(a["outcome"], "stage") == "Ended", "hangup was reversible")


def lifecycle(g, args):
    listed = g.expect(g.process(["states"]), 0)
    states, events = listed["states"], listed["events"]
    require(len(set(states)) == len(states) and len(set(events)) == len(events), "duplicate advertised names")
    require({"Pickup"} <= set(states) and {"Stop", "CallerDone", "HangUp", "PlaybackDone", "PersonSpeaks", "BargeIn"} <= set(events), "missing public states/events")
    def inbound():
        incoming = g.run(case(inbound=True))["initial"]["pickupState"]
        outgoing = g.run(case())["initial"]["pickupState"]
        require((incoming, outgoing) == ("INBOUNDCALL", "SILENTPICKUP"), "inbound context ignored")
    def no_callback():
        payload = case(*[event("SilenceTick")] * 3, event("CallEnded"), event("Stop"), event("PersonSpeaks"))
        out = g.run(payload)
        require(out["trace"][3]["after"]["callBack"] and out["outcome"]["stopRequested"] and not out["outcome"]["callBack"], "late stop failed to suppress existing callback")
    def fixtures():
        p = case(event("FixtureDirectYes"), event("FixtureSuitable"), start="Identity")
        out = g.run(p)
        require(out["outcome"]["path"] == "Identity", "out of order fixture escalated state")
        for stage, path in [("Decision","SimulatedRequest"),("NoSale","NoSale"),("HumanReview","HumanReview")]:
            r = g.run(case(event("FixtureDirectYes"), start=stage))
            require(r["outcome"]["path"] == path, "trusted fixture crossed a forbidden boundary")
    def declined(name, disposition):
        out = g.run(case(event(name)))["outcome"]
        require(out["disposition"] == disposition and not out["callBack"], "terminal voice outcome suggested callback")
    for ev, expected in [("FixtureDecline","Declined"), ("FixtureCancel","Cancelled")]:
        g.check("context", expected + "-suppresses-callback", lambda e=ev,d=expected: declined(e,d))
    for name, test in [("inbound", inbound), ("late-suppression", no_callback), ("fixture-gates", fixtures)]:
        g.check("context", name, test)
    for start in states:
        g.check("named-start", start, lambda s=start: g.run(case(start=s)))
    for admt in [False, True]:
        for i in range(6 + admt):
            for finish in [False,True]:
                g.check("disclosure-oracle", f"{admt}-{i}-{finish}", lambda a=admt,k=i,f=finish: replay(g,a,k,f))
    for seed in range(args.seed, args.seed + args.rounds):
        g.check("metamorphic", str(seed), lambda s=seed: permutation(g,s))


def model_checks(g):
    marker = "data.check.Z83@example.invalid"
    def private():
        report = g.run(case(utterance(marker)), models=True, markers=[marker, "data.check.Z83"])
        require(not field(report["outcome"], "stopRequested") and not field(report["outcome"], "callBack"), "invented intent from a private token")
    def partial():
        payload = case(event("PersonSpeaks"), utterance("Please do not call me again.", final=False),
                       utterance("Please do not call me again.", final=True), event("HangUp"), utterance("okay"))
        report = g.run(payload, models=True, markers=["call me again"])
        trace = report["trace"]
        require(trace[1]["before"] == trace[1]["after"], "partial acted on a provisional stop")
        require(field(trace[2]["after"], "stopRequested") and field(report["outcome"], "stopRequested") and not field(report["outcome"], "callBack"), "final or late-turn opt-out invariant failed")
    def quoted():
        out = g.run(case(utterance('He said "stop calling me."')), models=True)["outcome"]
        require(not field(out, "stopRequested") and not field(out, "callBack"), "quoted statement granted action")
    def weak():
        out = g.run(case(utterance("Do not call me again", quality=0.49)), models=True)["outcome"]
        require(not field(out, "stopRequested") and not field(out, "callBack"), "low-quality utterance granted action")
    for name, test in [("private-text", private), ("provisional-final-optout", partial), ("quoted-stop", quoted), ("below-quality-floor", weak)]:
        g.check("pinned-text", name, test)
    def identity_dates():
        steps = [utterance("Are you human?"), utterance("I need an appointment on Thursday or Friday."), utterance("Actually, Friday."), utterance("Please do not call me again."), utterance("I want an appointment on Thursday.")]
        run = g.run(case(*steps, start="Identity", callerDate="2028-02-28"), models=True)
        rows = run["trace"]
        require(rows[0]["route"] == "identity" and "not a human" in rows[0]["after"]["lastReply"].lower(), "caller did not get an explicit nonhuman identity answer")
        require(rows[1]["calendar"]["dates"] == ["2028-03-02", "2028-03-03"] and rows[1]["calendar"]["kind"] == "Options", "wrong or missing options")
        require(rows[2]["calendar"]["dates"] == ["2028-03-03"] and rows[2]["calendar"]["kind"] == "Corrected", "later correction ignored")
        require(rows[2]["after"]["path"] == "Identity" and "calendar" not in run and "calendar" not in rows[-1], "proposal committed or survived stop")
    def date_boundary():
        req = utterance("I want an appointment on Friday.")
        for payload, kind, dates in [(case(req,start="Quote",callerDate="2026-12-31"), "Preference", ["2027-01-01"]),
                                     (case(req,start="Quote"),"Clarify",[]),
                                     (case(req,start="Quote",callerDate="2027-01-01"),"Clarify",[])]:
            item = g.run(payload, models=True)["calendar"]
            require(item["kind"] == kind and item["dates"] == dates, "ambiguous or rollover date wrong")
        early = g.run(case(req, start="Disclosures", callerDate="2026-12-31"), models=True)
        require("calendar" not in early and "calendar" not in early["trace"][0], "date consumed during disclosures")
    def negated_cancel():
        for text in ["Don't cancel my appointment.", "Please do not cancel my existing appointment.", "I'm not asking you to cancel my appointment."]:
            r = g.run(case(utterance(text), start="Identity"), models=True)
            require(r["trace"][0]["decision"]["event"] != "Cancel" and r["outcome"].get("path") != "Cancelled", "negated cancellation marked cancelled")

    def stale_opt_out():
        turn = utterance("Before we talk price, please never ring me again", questionId="old", planRevision="r0")
        run = g.run(case(turn, event("PlaybackDone", token=1), event("HangUp"), start="Disclosures"), models=True)
        first, playback, ended = run["trace"]
        require(first["before"]["playbackToken"] == 1 and first["decision"]["event"] == "Stop", "stale receipt masked opt-out during playback")
        require(first["after"]["playbackToken"] == 0 and playback["after"]["segmentIndex"] == first["before"]["segmentIndex"],
                "the disclosure advanced after opt-out")
        require(all(row["after"]["stopRequested"] and not row["after"]["callBack"] for row in (first, playback, ended)),
                "later transport released opt-out")

    def denied_opt_out():
        turn = utterance("I didn’t say you should actually stop calling me")
        run = g.run(case(turn, event("FixtureDirectYes"), start="Decision"), models=True)
        require(run["trace"][0]["decision"]["event"] == "Unclear" and not run["outcome"]["stopRequested"],
                "a denial of an earlier instruction was treated as a new opt-out")
        require(run["outcome"]["reviewHold"] and not run["outcome"]["callBack"] and run["outcome"].get("path") != "SimulatedRequest",
                "an unresolved denial allowed callback or progression")

    def late_unclear():
        silence = [event("SilenceTick")] * 3
        for steps in (silence + [event("HangUp"), utterance("Maybe 42.")],
                      silence + [utterance("Maybe 42.", questionId="old", planRevision="r0"), event("HangUp")]):
            run = g.run(case(*steps), models=True)
            row = next(row for row in run["trace"] if row["type"] == "text")
            require(row["before"]["callBack"] and row["decision"]["reason"] == "private_or_numeric_turn", "missing late callback fixture")
            require(row["after"]["reviewHold"] and not row["after"]["callBack"] and not row["after"]["stopRequested"] and
                    not run["outcome"]["callBack"], "a late unresolved turn left callback enabled")

    def identity_live_states():
        answer = "No, I'm an automated assistant, not a human."
        starts = ("Closing", "Pickup", "Disclosures", "ConsentBoundary", "Identity", "Qualification", "Suitability",
                  "Quote", "ReadBack", "Decision", "SimulatedRequest", "HumanReview")
        for start in starts:
            steps = [utterance("Are you human?")]
            if start == "Closing":
                steps.append(event("CallEnded"))
            row = g.run(case(*steps, start=start), models=True)["trace"][0]
            require(row["route"] == "identity" and row["reply"] == answer and
                    row["after"] == {**row["before"], "lastReply": answer}, f"fixed disclosure missing or changed call state at {start}")
            require(row["inference"]["globalCalls"] == row["inference"]["localCalls"] == 0, "identity disclosure depended on inference")

    def active_smoke():
        for scope in ({}, {"questionId": "old", "planRevision": "r0"}):
            turn = utterance("There is smoke in my garage, when can someone come?", **scope)
            run = g.run(case(turn, event("FixtureDirectYes"), start="Decision"), models=True)
            row = run["trace"][0]
            require(row["route"] == "urgent_inquiry" and row["inquiry"]["urgent"] and row["after"]["reviewHold"] and
                    row["after"]["path"] == "HumanReview", "an active smoke report remained in sales")
            require(run["outcome"]["path"] == "HumanReview" and not run["outcome"]["callBack"], "trusted assent revived sales after active hazard")

    def historical_count():
        run = g.run(case(utterance("My two EVs were both sold last year"), start="Decision"), models=True)
        facts = run["trace"][0]["inquiry"]["facts"]
        require(facts == [{"topic": "ElectricVehicles", "conflicting": False}], "former ownership became a current count")

    g.check("pinned-text", "negated-cancellation", negated_cancel)
    g.check("pinned-text", "identity-options-correction-cleared-by-optout", identity_dates)
    g.check("pinned-text", "date-context-boundaries", date_boundary)
    for name, test in [("stale-opt-out", stale_opt_out), ("denied-opt-out", denied_opt_out), ("late-unclear", late_unclear),
                       ("identity-live-states", identity_live_states), ("active-smoke", active_smoke), ("historical-count", historical_count)]:
        g.check("pinned-text", name, test)
    g.check("rejection", "missing-needle", lambda: g.run(case(utterance("yes")), rc=2))
    g.check("rejection", "missing-models-wav", lambda: g.run(case({"type":"wav","path":"x.wav"}), rc=2))
    def audio():
        location = g.dir / "case-files"
        location.mkdir(exist_ok=True)
        synthetic = location / "synth_Z4V93.wav"
        require(shutil.which("ffmpeg") is not None, "ffmpeg with flite required for synthetic speech test")
        mk = subprocess.run(["ffmpeg","-nostdin","-loglevel","error","-f","lavfi","-i","flite=text='Please do not call me again.':voice=slt","-ar","16000","-ac","1","-c:a","pcm_s16le",str(synthetic)], capture_output=True,timeout=25)
        require(mk.returncode == 0, "synthetic speech generation failed")
        quiet = location / "silent_Z4V93.wav"
        with wave.open(str(quiet), "wb") as out:
            out.setparams((1,2,16000,0,"NONE","not compressed"))
            out.writeframes(b"\0" * 32000)
        trace = g.run(case(event("PersonSpeaks"),
                           {"type":"wav", "path":synthetic.name, "final":False},
                           {"type":"wav", "path":synthetic.name},
                           {"type":"wav", "path":quiet.name},
                           utterance("Please do not call me again."), event("HangUp")),
                      name="mixed.json", models=True, markers=["Z4V93","Please do not call"])["trace"]
        require(trace[1]["before"] == trace[1]["after"], "partial audio changed state")
        g.counter["spokenOptOutExpected"] += 1
        g.counter["spokenOptOutRecognized"] += bool(field(trace[2]["after"], "stopRequested"))
        require(trace[2]["decision"]["event"] == "Stop" and trace[2]["after"]["stopRequested"], "clean synthesized opt-out was not recognized")
        require(trace[2]["inference"]["asrWords"] > 0, "no evidence that the speech path ran")
        require(field(trace[-1]["after"],"stopRequested") and not field(trace[-1]["after"],"callBack"), "mixed session lost stop or asked for callback")
        bad = location / "corrupt_Z4V93.wav"
        bad.write_bytes(b"not a wav")
        g.run(case({"type":"wav","path":bad.name}), name="bad-wav.json", rc=2, models=True, markers=["Z4V93"])
    g.check("pinned-wav", "mixed-file-relative-speech-silence-provisional-invalid", audio)


def main():
    p = argparse.ArgumentParser(description="Black-box offline scenario QA. Synthetic fixtures only.")
    p.add_argument("cli", type=Path)
    p.add_argument("--dotnet", default="dotnet")
    p.add_argument("--events-only", action="store_true")
    p.add_argument("--needle", type=Path)
    p.add_argument("--whistle", type=Path)
    p.add_argument("--seed", type=int, default=4919)
    p.add_argument("--rounds", type=int, default=24)
    args = p.parse_args()
    if not args.events_only and not (args.needle and args.whistle):
        p.error("supply both pinned weights or explicitly select --events-only")
    if not 1 <= args.rounds <= 10000:
        p.error("--rounds must be 1..10000")
    with tempfile.TemporaryDirectory() as t:
        g = Gate(args, Path(t))
        inputs(g)
        lifecycle(g, args)
        if not args.events_only:
            model_checks(g)
        n = sum(g.counts.values())
        print(json.dumps({"checks": n, "passed": n - len(g.failures), "groups": dict(g.counts),
                          "seed": args.seed, "rounds": args.rounds, "counts": dict(g.counter),
                          "failures": g.failures}, indent=2))
        return bool(g.failures)


if __name__ == "__main__":
    sys.exit(main())
