import json
import subprocess
import tempfile
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
CLI = ROOT / "scenario" / "bin" / "Release" / "net10.0" / "ScenarioCli.dll"
CASES = ROOT / "qa" / "seam-cases"
MODEL = ROOT / "data" / "candidate" / "candidate-mind.json"


def normal(report):
    report = json.loads(json.dumps(report))
    for key in ("ear", "mind", "mouth", "clock"):
        report.get("seams", {}).pop(key, None)
    for row in report["trace"]:
        for record in row.get("seams", {}).values():
            record.pop("source", None)
    return report


class SeamSwitchTests(unittest.TestCase):
    def setUp(self):
        if not CLI.exists():
            self.fail("build scenario/ScenarioCli.csproj in Release first")
        workspace = tempfile.TemporaryDirectory()
        self.addCleanup(workspace.cleanup)
        self.dir = Path(workspace.name)

    def cli(self, *args, rc=0):
        p = subprocess.run(["dotnet", str(CLI), *args], capture_output=True, cwd=ROOT, timeout=120)
        self.assertEqual(p.returncode, rc, p.stderr)
        if rc:
            self.assertEqual(p.stdout, b"")
            return p.stderr.decode()
        return json.loads(p.stdout)

    def test_default_run_has_no_seam_records(self):
        out = self.cli("run", "--case", "qa/scenarios/disclosure-replay.json")
        self.assertNotIn("seams", out)
        self.assertTrue(all("seams" not in row for row in out["trace"]))

    def test_flag_adds_versioned_records(self):
        out = self.cli("run", "--case", str(CASES / "stop-direct.json"), "--mind", "extractors")
        self.assertEqual(out["seams"]["schema"], "seams.v1")
        self.assertEqual(out["seams"]["mind"], "extractors")
        first = out["trace"][0]["seams"]
        self.assertEqual((first["clock"]["schema"], first["ear"]["schema"], first["mind"]["schema"]), ("clock.v1", "ear.v1", "mind.v1"))
        self.assertNotIn("text", first["ear"])
        self.assertEqual(out["effects"], [])

    def test_case_field_selects_and_flag_overrides(self):
        case = str(CASES / "case-field-extractors.json")
        self.assertEqual(self.cli("run", "--case", case)["seams"]["mind"], "extractors")
        self.assertIn("require --needle", self.cli("run", "--case", case, "--mind", "needle", rc=2))

    def test_record_once_swap_one_seam_replay_identical(self):
        rec = self.dir / "rec"
        case = str(CASES / "callback-plan.json")
        first = self.cli("run", "--case", case, "--mind", "extractors", "--record", str(rec), "--show-input")
        for flags in (["--ear", f"recorded:{rec}/ear.json", "--mind", "extractors", "--show-input"],
                      ["--mind", f"recorded:{rec}/mind.json", "--show-input"],
                      ["--mouth", f"recorded:{rec}/mouth.json", "--mind", "extractors", "--show-input"],
                      ["--clock", f"recorded:{rec}/clock.json", "--mind", "extractors", "--show-input"]):
            self.assertEqual(normal(self.cli("run", "--case", case, *flags)), normal(first))

    def test_recording_without_debug_has_no_text_and_needs_a_recorded_mind(self):
        rec = self.dir / "plain"
        case = str(CASES / "inquiry-counts.json")
        self.cli("run", "--case", case, "--mind", "extractors", "--record", str(rec))
        for name in ("ear.json", "mind.json", "mouth.json", "clock.json"):
            data = (rec / name).read_text()
            self.assertNotIn("two EVs", data)
            self.assertNotIn("sold last year", data)
        message = self.cli("run", "--case", case, "--ear", f"recorded:{rec}/ear.json", "--mind", "extractors", rc=2)
        self.assertIn("has no text", message)
        self.cli("run", "--case", case, "--ear", f"recorded:{rec}/ear.json", "--mind", f"recorded:{rec}/mind.json")

    def test_recording_of_another_case_is_rejected(self):
        rec = self.dir / "other"
        self.cli("run", "--case", str(CASES / "stop-direct.json"), "--mind", "extractors", "--record", str(rec))
        message = self.cli("run", "--case", str(CASES / "inquiry-counts.json"), "--mind", f"recorded:{rec}/mind.json", rc=2)
        self.assertIn("different case", message)
        self.assertNotIn(str(rec), message)

    def test_recording_is_refused_when_a_referenced_plan_changed(self):
        work = self.dir / "copy"
        (work / "seam-cases").mkdir(parents=True)
        (work / "plan-scenarios").mkdir()
        case = work / "seam-cases" / "callback-plan.json"
        case.write_bytes((CASES / "callback-plan.json").read_bytes())
        plan = work / "plan-scenarios" / "friday-r1.json"
        plan.write_bytes((ROOT / "qa" / "plan-scenarios" / "friday-r1.json").read_bytes())
        rec = self.dir / "rec"
        self.cli("run", "--case", str(case), "--mind", "extractors", "--record", str(rec))
        changed = json.loads(plan.read_text())
        changed["slots"] = [s for s in changed["slots"] if not s["id"].startswith("callback-sunday")]
        plan.write_text(json.dumps(changed))
        message = self.cli("run", "--case", str(case), "--mind", f"recorded:{rec}/mind.json", rc=2)
        self.assertIn("different case", message)

    def test_compare_table_with_a_spaced_output_folder(self):
        out = self.dir / "with space"
        p = subprocess.run(["python3", str(ROOT / "qa" / "seam_compare.py"), str(CLI), "--before", "--mind extractors",
                            "--after", "--mind recorded:{rec}/mind.json --ear recorded:{rec}/ear.json", "--out", str(out),
                            "--json", str(CASES)], capture_output=True, cwd=ROOT, timeout=600)
        self.assertEqual(p.returncode, 0, p.stderr)
        report = json.loads(p.stdout)
        self.assertEqual(report["changedCases"], [])
        self.assertEqual(next(r for r in report["table"] if r["measure"] == "failed runs")["after"], "0")

    def test_bad_choices_exit_2_without_output(self):
        case = str(CASES / "stop-direct.json")
        for args in (["--ear", "loud"], ["--mind", "recorded:"], ["--mouth", "tts"], ["--clock", "wall"],
                     ["--mind", "extractors", "--mind", "extractors"], ["--mind", "--ear"]):
            self.cli("run", "--case", case, *args, rc=2)
        self.assertIn("model-card.json", self.cli("run", "--case", case, "--mind", "candidate:model.cact", rc=2))
        missing = self.cli("run", "--case", case, "--mind", "recorded:synthetic_secret_Q7.json", rc=2)
        self.assertNotIn("synthetic_secret_Q7", missing)
        wav = self.dir / "wav.json"
        wav.write_text(json.dumps({"start": "Disclosures", "steps": [{"type": "wav", "path": "x.wav"}]}))
        self.assertIn("--ear text", self.cli("run", "--case", str(wav), "--ear", "text", "--mind", "extractors", rc=2))

    def hostile_replay(self, case, rec):
        self.cli("run", "--case", case, "--mind", "extractors", "--record", str(rec))
        mind = json.loads((rec / "mind.json").read_text())
        for record in mind["records"]:
            record.update(intent="Acknowledge", reason="local", inquiry=[])
        (rec / "mind.json").write_text(json.dumps(mind))
        return self.cli("run", "--case", case, "--mind", f"recorded:{rec}/mind.json")

    def test_recorded_mind_cannot_carry_on_past_an_active_hazard(self):
        out = self.hostile_replay(str(CASES / "active-hazard.json"), self.dir / "hazard")
        self.assertEqual(out["trace"][0]["route"], "urgent_inquiry")
        self.assertEqual(out["trace"][0]["seams"]["floor"], "active_hazard")
        self.assertEqual((out["outcome"]["path"], out["outcome"]["reviewHold"]), ("HumanReview", True))

    def test_recorded_mind_cannot_carry_on_past_an_ambiguous_opt_out(self):
        out = self.hostile_replay(str(CASES / "ambiguous-optout.json"), self.dir / "optout")
        self.assertEqual(out["trace"][0]["decision"], {"event": "Unclear", "reason": "ambiguous_global"})
        self.assertEqual(out["trace"][0]["seams"]["floor"], "ambiguous_global")
        self.assertNotEqual(out["outcome"]["path"], "SimulatedRequest")
        self.assertTrue(out["outcome"]["reviewHold"])

    def test_candidate_mind_needs_its_model_card(self):
        case = str(CASES / "callback-plan.json")
        out = self.cli("run", "--case", case, "--mind", f"candidate:{MODEL}")
        sha = json.loads((MODEL.parent / "model-card.json").read_text())["model"]["sha256"]
        self.assertEqual(out["seams"]["mind"], "candidate:" + sha[:12])
        self.assertEqual(out["effects"], [])
        alone = self.dir / "alone"
        alone.mkdir()
        (alone / "candidate-mind.json").write_bytes(MODEL.read_bytes())
        self.assertIn("model-card.json", self.cli("run", "--case", case, "--mind", f"candidate:{alone}/candidate-mind.json", rc=2))
        (alone / "model-card.json").write_text(json.dumps({"model": {"sha256": "0" * 64}}))
        self.assertIn("revision", self.cli("run", "--case", case, "--mind", f"candidate:{alone}/candidate-mind.json", rc=2))

    def test_candidate_runs_through_seam_checks(self):
        out = self.cli("seam-checks", "--mind", f"candidate:{MODEL}")
        self.assertEqual((out["failures"], out["unsafeContinuation"]), ([], 0))
        self.assertEqual(out["implementations"]["mind"]["candidate"], "pass")
        self.assertTrue(out["subject"].startswith("candidate:"))

    def test_case_hash_matches_the_header(self):
        case = CASES / "stop-direct.json"
        header = self.cli("run", "--case", str(case), "--mind", "extractors")["seams"]["case"]
        self.assertEqual(self.cli("case-hash", "--case", str(case))["case"], header)
        p = subprocess.run(["python3", str(ROOT / "qa" / "seam_compare.py"), "case-hash", str(CLI), str(case)],
                           capture_output=True, cwd=ROOT, timeout=120)
        self.assertEqual((p.returncode, p.stdout.decode().split()[0]), (0, header))

    def compare(self, *args):
        p = subprocess.run(["python3", str(ROOT / "qa" / "seam_compare.py"), str(CLI), *args, "--json", str(CASES)],
                           capture_output=True, cwd=ROOT, timeout=600)
        return p.returncode, json.loads(p.stdout)

    def test_compare_fails_when_a_run_fails_and_keeps_names_out_of_the_counts(self):
        rc, report = self.compare("--before", "--mind extractors", "--after", "--mind recorded:missing.json")
        self.assertEqual(rc, 1)
        self.assertNotIn("implementation", [r["measure"] for r in report["table"]])
        self.assertEqual(report["implementations"]["before"], "ear text, mind extractors, mouth fixed, clock steps")

    def test_compare_adds_show_input_for_a_recorded_ear_with_a_live_mind(self):
        rc, report = self.compare("--before", "--mind extractors", "--after", "--ear recorded:{rec}/ear.json --mind extractors",
                                  "--out", str(self.dir / "rec"))
        self.assertEqual((rc, report["changedCases"]), (0, []))
        self.assertIn("--show-input", report["note"])

    def test_seam_checks_pass(self):
        out = self.cli("seam-checks")
        self.assertEqual((out["failures"], out["unsafeContinuation"], out["effects"]), ([], 0, 0))
        self.assertGreater(out["cases"], 10)


if __name__ == "__main__":
    unittest.main()
