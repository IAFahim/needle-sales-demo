#nullable enable
using System.Text;

namespace SalesScenario;

public static class QuestionBindingChecks
{
    public static int Run()
    {
        var today = new DateOnly(2028, 2, 28);
        var a = Make("test.r1");
        var b = Make("test.r2");
        var s = new QuestionBinding();
        int count = 0;

        void Check(bool value, string name)
        {
            if (!value) throw new InvalidOperationException("Question binding: " + name);
            count++;
        }

        QuestionResult Turn(QuestionBinding driver, string phrase, string? id = null, string? revision = null,
            bool final = true) => driver.Observe(id, revision,
                CalendarProbe.Observe(phrase, final, today, driver.Prior(id, revision)), final);

        Check(s.Snapshot().Stage == QuestionStage.PlanRequired && !s.Open("q1", PlanPurpose.BatteryInspection) &&
            s.Prior() is null, "a catalog is required");
        Check(s.ApplyCatalog(a) && !s.ApplyCatalog(Make("test.r1")) && !s.Matches(), "catalog revision cannot be reused");
        Check(Turn(s, "Friday") == QuestionResult.Stale, "no question no standalone answer");
        Check(s.Open("q1", PlanPurpose.BatteryInspection) && !s.Open("q1", PlanPurpose.Callback), "question identity is unique");
        Check(!s.Matches("q1") && !s.Matches(null, "test.r1") && !s.Matches("q1", "test.r2") &&
            !s.Matches("Q1", "test.r1"), "partial, stale and case-mismatched scope reject");
        Check(Turn(s, "Friday", "q1", "test.r1", false) == QuestionResult.Partial && s.Snapshot().Pending is null,
            "partial is inert");
        Check(Turn(s, "Friday", "q1", "test.r1") == QuestionResult.Proposed &&
            s.Snapshot().Offered.Select(x => x.Id).SequenceEqual(["battery-fri"]) && !s.Snapshot().Authorized,
            "Friday selects battery-only eligibility");
        var original = s.Snapshot();
        Check(Turn(s, "Actually, Thursday.", "q0", "test.r1") == QuestionResult.Stale &&
            s.Snapshot() == original, "old question cannot revise");
        Check(Turn(s, "Do not book Thursday.", "q1", "test.r1") == QuestionResult.Proposed &&
            s.Snapshot().Offered.Select(x => x.Id).SequenceEqual(["battery-fri"]),
            "withdrawal must match current preference");
        Check(Turn(s, "Thursday or Friday", "q1", "test.r1") == QuestionResult.Proposed &&
            s.Snapshot().Offered.Select(x => x.Id).SequenceEqual(["battery-thu", "battery-fri"]), "alternatives preserve purpose and day order");
        Check(Turn(s, "Do not book Thursday.", "q1", "test.r1") == QuestionResult.Proposed &&
            s.Snapshot().Offered.Select(x => x.Id).SequenceEqual(["battery-fri"]), "targeted withdrawal removes one option");
        Check(Turn(s, "Do not book Friday.", "q1", "test.r1") == QuestionResult.Withdrawn &&
            s.Snapshot().Pending is null && s.Snapshot().Offered.Count == 0, "targeted withdrawal clears last option");
        Check(Turn(s, "Monday", "q1", "test.r1") == QuestionResult.Clarify && s.Snapshot().Offered.Count == 0,
            "same weekday needs clarification");
        Check(Turn(s, "today", "q1", "test.r1") == QuestionResult.Proposed && s.Snapshot().Offered.Count == 0 &&
            s.Snapshot().Stage == QuestionStage.Requested && !s.Snapshot().Authorized, "absence of a slot does not make one");
        Check(s.Open("q2", PlanPurpose.FullAssessment) && s.Snapshot().Pending is null &&
            Turn(s, "Friday", "q1", "test.r1") == QuestionResult.Stale, "new purpose invalidates old question and request");
        Check(Turn(s, "Friday", "q2", "test.r1") == QuestionResult.Proposed &&
            s.Snapshot().Offered.Select(x => x.Id).SequenceEqual(["assessment-fri"]), "identical word selects different purpose");
        var beforeZone = s.Snapshot();
        Check(!s.ApplyCatalog(Make("test.r2", alternateZone: true)) && s.Snapshot() == beforeZone,
            "caller date cannot be rebound to a different plan time zone");
        Check(s.ApplyCatalog(b) && s.Snapshot().Question is null && s.Snapshot().Offered.Count == 0 &&
            s.Open("q2", PlanPurpose.Callback) && Turn(s, "Friday", "q2", "test.r1") == QuestionResult.Stale,
            "revision replacement invalidates reused ID receipts");
        Check(Turn(s, "Friday", "q2", "test.r2") == QuestionResult.Proposed &&
            s.Snapshot().Offered.Select(x => x.Id).SequenceEqual(["callback-fri"]), "new revision scopes same question name correctly");
        Check(!s.ApplyCatalog(a) && s.Snapshot().Revision == b.Revision, "older revision cannot roll back");
        s.Hold();
        s.Clear();
        Check(!s.Matches() && !s.Open("new", PlanPurpose.Callback) && !s.ApplyCatalog(Make("test.r3")) &&
            Turn(s, "Friday") == QuestionResult.Held && s.Snapshot().Pending is null, "hold is sticky");
        s.Stop();
        s.Clear();
        Check(Turn(s, "Friday") == QuestionResult.Stopped && s.Snapshot().StopRequested &&
            s.Snapshot().Offered.Count == 0 && !s.Snapshot().Authorized, "stop supersedes hold and clears all proposals");

        var precise = new QuestionBinding();
        Check(precise.ApplyCatalog(a) && precise.Open("select", PlanPurpose.BatteryInspection) &&
            precise.ObserveTime("select", a.Revision, new TimeOnly(10, 0)) == QuestionResult.Clarify,
            "time alone cannot create a proposal");
        Check(Turn(precise, "Friday") == QuestionResult.Proposed &&
            precise.ObserveTime("select", a.Revision, new TimeOnly(10, 0)) == QuestionResult.Selected &&
            precise.Snapshot().Stage == QuestionStage.Selected && precise.Snapshot().Selected?.Id == "battery-fri" &&
            !precise.Snapshot().Authorized, "exact wall time selects only the offered slot");
        var chosen = precise.Snapshot();
        Check(precise.ObserveTime("select", a.Revision, new TimeOnly(10, 1), final: false) == QuestionResult.Partial &&
            precise.ObserveTime("old", a.Revision, new TimeOnly(10, 1)) == QuestionResult.Stale &&
            precise.Snapshot() == chosen, "partial and stale time choices are inert");
        Check(precise.ObserveTime("select", a.Revision, new TimeOnly(10, 1)) == QuestionResult.Clarify &&
            precise.Snapshot().Selected is null && precise.Snapshot().Offered.SequenceEqual(chosen.Offered),
            "unavailable time leaves availability unchanged without stale selection");
        Check(Turn(precise, "Thursday or Friday") == QuestionResult.Proposed &&
            precise.ObserveTime("select", a.Revision, new TimeOnly(10, 0)) == QuestionResult.Clarify &&
            precise.Snapshot().Selected is null && precise.Snapshot().Offered.Count == 2,
            "same time on multiple proposed days cannot select one");
        Check(Turn(precise, "Friday") == QuestionResult.Proposed &&
            precise.ObserveTime("select", a.Revision, new TimeOnly(10, 0)) == QuestionResult.Selected &&
            Turn(precise, "Thursday") == QuestionResult.Proposed && precise.Snapshot().Selected is null, "new preference invalidates selection");

        var foldCatalog = PlanCatalog.Parse(
            """
            {"version":1,"revision":"fold","callerTimeZone":"America/New_York","slots":[
              {"id":"early","purpose":"callback","startsAt":"2026-11-01T01:30:00-04:00"},
              {"id":"late","purpose":"callback","startsAt":"2026-11-01T01:30:00-05:00"}]}
            """u8);
        var fold = new QuestionBinding();
        fold.ApplyCatalog(foldCatalog);
        fold.Open("fold-q", PlanPurpose.Callback);
        var sunday = CalendarProbe.Observe("Sunday", true, new DateOnly(2026, 10, 31), fold.Prior());
        Check(fold.Observe("fold-q", "fold", sunday) == QuestionResult.Proposed && fold.Snapshot().Offered.Count == 2 &&
            fold.ObserveTime("fold-q", "fold", new TimeOnly(1, 30)) == QuestionResult.Clarify &&
            fold.Snapshot().Selected is null && !fold.Snapshot().Authorized, "DST fold remains ambiguous");
        fold.Hold();
        Check(fold.ObserveTime("fold-q", "fold", new TimeOnly(1, 30)) == QuestionResult.Held &&
            fold.Snapshot().Selected is null && fold.Snapshot().Offered.Count == 0, "review wins over time selection");

        const int alphabet = 8, depth = 5;
        for (int word = 0; word < 32768; ++word)
        {
            var q = new QuestionBinding();
            q.ApplyCatalog(a);
            bool held = false, stopped = false, newer = false;
            bool pending = false;
            string? id = null;
            PlanPurpose purpose = default;
            int code = word;
            for (int i = 0; i < depth; ++i)
            {
                int operation = code % alphabet;
                code /= alphabet;
                bool live = !held && !stopped;
                var revision = newer ? b.Revision : a.Revision;
                switch (operation)
                {
                    case 0:
                    case 1:
                        var next = "q" + i;
                        var nextPurpose = operation == 0 ? PlanPurpose.BatteryInspection : PlanPurpose.Callback;
                        Check(q.Open(next, nextPurpose) == live, "exhaustive issue");
                        if (live) (id, purpose, pending) = (next, nextPurpose, false);
                        break;
                    case 2:
                        var result = Turn(q, "Friday", id, id is null ? null : revision);
                        var expected = stopped ? QuestionResult.Stopped : held ? QuestionResult.Held :
                            id is null ? QuestionResult.Stale : QuestionResult.Proposed;
                        Check(result == expected, "exhaustive accepted answer");
                        if (expected == QuestionResult.Proposed) pending = true;
                        break;
                    case 3:
                        var previous = Turn(q, "Thursday", id, revision == a.Revision ? b.Revision : a.Revision);
                        Check(previous == (stopped ? QuestionResult.Stopped : held ? QuestionResult.Held : QuestionResult.Stale),
                            "exhaustive wrong revision");
                        break;
                    case 4:
                        Check(q.ApplyCatalog(b) == (live && !newer), "exhaustive replace");
                        if (live && !newer) (newer, id, pending) = (true, null, false);
                        break;
                    case 5: q.Hold(); (held, id, pending) = (true, null, false); break;
                    case 6: q.Stop(); (stopped, id, pending) = (true, null, false); break;
                    case 7: q.Clear(); (id, pending) = (null, false); break;
                }
                var after = q.Snapshot();
                Check(after.Question?.Id == id && (after.Pending is not null) == pending &&
                    after.ReviewHold == held && after.StopRequested == stopped && !after.Authorized &&
                    after.Offered.Count == (pending ? 1 : 0) &&
                    (!pending || after.Offered[0].Purpose == purpose && after.Offered[0].LocalDate == new DateOnly(2028, 3, 3)),
                    "exhaustive state invariant");
            }
        }
        return count;
    }

    static PlanCatalog Make(string revision, bool alternateZone = false)
    {
        string zone = alternateZone ? "Asia/Dhaka" : "UTC";
        string offset = alternateZone ? "+06:00" : "Z";
        return PlanCatalog.Parse(Encoding.UTF8.GetBytes(
        $$"""
        {"version":1,"revision":"{{revision}}","callerTimeZone":"{{zone}}","slots":[
          {"id":"battery-thu","purpose":"battery_inspection","startsAt":"2028-03-02T10:00:00{{offset}}"},
          {"id":"battery-fri","purpose":"battery_inspection","startsAt":"2028-03-03T10:00:00{{offset}}"},
          {"id":"assessment-fri","purpose":"full_assessment","startsAt":"2028-03-03T11:00:00{{offset}}"},
          {"id":"callback-fri","purpose":"callback","startsAt":"2028-03-03T12:00:00{{offset}}"}]}
        """));
    }
}
