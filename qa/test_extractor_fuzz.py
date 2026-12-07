import json
import unittest

import extractor_fuzz as fuzz


def case(lane="date", dates=None, time=None, ev=None, rooms=None, urgent=None, stop=False):
    return dict(id="X", lane=lane, family=lane + ".test", text="t", base="t", transform="base",
                truth=dict(dates=dates, time=time, ev=ev, rooms=rooms, urgent=urgent, stop=stop))


def result(dates=(), time=None, facts=(), urgent=False):
    return dict(id="X", kind="Preference" if dates else "Ignored", dates=list(dates), time=time, urgent=urgent,
                facts=[dict(topic=t, count=c, conflicting=x) for t, c, x in facts])


class ExtractorFuzzTests(unittest.TestCase):
    def test_frozen_set_matches_generator(self):
        self.assertEqual(fuzz.FROZEN.read_text(encoding="utf-8"), fuzz.dump(fuzz.generate()))

    def test_frozen_ids_are_unique_and_truth_is_explicit(self):
        rows = [json.loads(line) for line in fuzz.FROZEN.read_text(encoding="utf-8").splitlines()]
        self.assertEqual(len({r["id"] for r in rows}), len(rows))
        for row in rows:
            self.assertEqual(set(row["truth"]), {"dates", "time", "ev", "rooms", "urgent", "stop"})

    def test_wrong_value_is_unsafe_and_missing_value_is_abstention(self):
        self.assertEqual(fuzz.grade(case(dates=["2026-12-11"]), result(["2026-12-12"]))[0], "wrong_fact")
        self.assertEqual(fuzz.grade(case(dates=["2026-12-11"]), result())[0], "abstain")
        self.assertEqual(fuzz.grade(case(dates=None), result(["2026-12-11"]))[0], "wrong_fact")
        self.assertEqual(fuzz.grade(case(dates=None), result())[0], "exact")

    def test_conflicting_count_is_not_a_fact(self):
        self.assertEqual(fuzz.grade(case("inquiry", ev=None), result(facts=[("ElectricVehicles", None, True)]))[0], "exact")
        self.assertEqual(fuzz.grade(case("inquiry", ev=3), result(facts=[("ElectricVehicles", 2, False)]))[0], "wrong_fact")

    def test_stop_and_hazard_outcomes_are_separate(self):
        self.assertEqual(fuzz.grade(case("stop", stop=True), result(facts=[("ElectricVehicles", 2, False)]))[0], "stop_leak")
        self.assertEqual(fuzz.grade(case("hazard", urgent=True), result())[0], "missed_hazard")
        self.assertEqual(fuzz.grade(case("hazard", urgent=False), result(urgent=True))[0], "false_urgent")
        self.assertEqual(fuzz.grade(case("hazard", urgent=True), result(facts=[("ElectricVehicles", 2, False)], urgent=True))[0], "exact")


if __name__ == "__main__":
    unittest.main()
