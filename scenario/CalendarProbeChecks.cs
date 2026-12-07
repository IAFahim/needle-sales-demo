#nullable enable
namespace SalesScenario;

public static class CalendarProbeChecks
{
    public static int Run()
    {
        int count = 0;
        void Check(bool ok, string name)
        {
            if (!ok) throw new InvalidOperationException("calendar: " + name);
            count++;
        }

        Check(CalendarProbe.ObserveTime("At 3 PM.") == new TimeOnly(15, 0), "explicit 12-hour time");
        Check(CalendarProbe.ObserveTime("15:30") == new TimeOnly(15, 30), "explicit 24-hour time");
        Check(CalendarProbe.ObserveTime("at 3:05 pm") == new TimeOnly(15, 5), "explicit minute");
        Check(CalendarProbe.ObserveTime("15:00:30") == new TimeOnly(15, 0, 30), "explicit 24-hour second");
        Check(CalendarProbe.ObserveTime("At 3:00:30 p.m.") == new TimeOnly(15, 0, 30), "explicit 12-hour second");
        Check(CalendarProbe.ObserveTime("15:00:60") is null, "invalid second");
        Check(CalendarProbe.ObserveTime("3") is null && CalendarProbe.ObserveTime("maybe at 3 PM") is null &&
            CalendarProbe.ObserveTime("do not call me at 3 PM") is null, "no guessed/negated time");

        var monday = new DateOnly(2026, 12, 7);
        CalendarProposal Ask(string s, CalendarProposal? prior = null) => CalendarProbe.Observe(s, true, monday, prior);
        var thu = Ask("I need an appointment on Thursday.");
        Check(thu.Kind == "Preference" && thu.Weekdays.SequenceEqual(["Thursday"]) &&
            thu.Dates.SequenceEqual(["2026-12-10"]), "explicit Thursday");
        var dateCopy = thu.Dates;
        dateCopy[0] = "changed";
        Check(thu.Dates[0] == "2026-12-10", "immutable dates");
        Check(Ask("I need an appointment in Thursday.").Dates.SequenceEqual(thu.Dates), "weekday preposition variant");
        Check(Ask("  I’d   like an appointment for FRIDAY!  ").Dates.SequenceEqual(["2026-12-11"]), "Friday");
        Check(Ask("I need an appointment on Thursday or I need an appointment on Friday").Dates
            .SequenceEqual(["2026-12-10", "2026-12-11"]), "two complete requests");
        var options = Ask("Can I have an appointment on Friday or Thursday?");
        Check(options.Kind == "Options" && options.Weekdays.SequenceEqual(["Friday", "Thursday"]) &&
            options.Dates.SequenceEqual(["2026-12-11", "2026-12-10"]), "options");
        var corrected = Ask("I want an appointment on Thursday, actually Friday.");
        Check(corrected.Kind == "Corrected" && corrected.Dates.SequenceEqual(["2026-12-11"]), "within-turn correction");
        var changed = Ask("Actually, Friday.", thu);
        Check(changed.Kind == "Corrected" && changed.Dates.SequenceEqual(corrected.Dates), "later correction");
        Check(Ask("Thursday", options).Dates.SequenceEqual(thu.Dates), "pick one");
        Check(Ask("Can I get an appointment on Thursday or Thursday?").Kind == "Preference", "deduplicate");
        Check(Ask("Do not book an appointment on Thursday", thu).Kind == "Withdrawn", "withdraw explicit target");
        Check(Ask("Forget that appointment. Do not book anything.", thu).Kind == "Withdrawn", "withdraw two clauses");
        Check(Ask("No, don’t schedule it.", thu).Kind == "Withdrawn", "withdraw negative directive");
        Check(Ask("I do not want to book that appointment.", thu).Kind == "Withdrawn", "withdraw caller statement");
        Check(Ask("Do not book an appointment on Thursday").Kind == "Ignored", "no active proposal to withdraw");
        Check(Ask("Friday", Ask("Do not book Thursday", thu)).Kind == "Ignored", "withdrawn is not a proposal");
        Check(Ask("Do not book Friday", thu).Dates.SequenceEqual(thu.Dates), "unrelated withdrawal keeps Thursday");
        Check(Ask("Do not book Friday", options).Dates.SequenceEqual(thu.Dates), "withdraw Friday without discarding Thursday");
        Check(Ask("Do not book Friday; do not book Thursday", options).Kind == "Withdrawn", "withdraw both named options");
        Check(Ask("I need an appointment on Monday or Thursday").Dates.Length == 0 &&
            Ask("I need an appointment on Monday").Reply?.Contains("today") == true, "same-day ambiguity");
        var ambiguity = Ask("I need an appointment on Monday");
        Check(Ask("today", ambiguity).Dates.SequenceEqual(["2026-12-07"]), "today clarification");
        Check(Ask("next Monday", ambiguity).Dates.SequenceEqual(["2026-12-14"]), "next-week clarification");
        Check(Ask("next Thursday", ambiguity).Kind == "Ignored", "different-day modifier");
        Check(Ask("today").Kind == "Ignored" && Ask("next Monday", thu).Kind == "Ignored", "no outstanding ambiguity");
        Check(CalendarProbe.Observe("today", true, monday.AddDays(1), ambiguity).Kind == "Ignored", "stale date");
        var max = CalendarProbe.Observe("I need an appointment on Friday", true, DateOnly.MaxValue);
        Check(CalendarProbe.Observe("next Friday", true, DateOnly.MaxValue, max).Kind == "Clarify", "next-week overflow");
        Check(CalendarProbe.Observe("I need an appointment on Friday", true, null).Kind == "Clarify", "unknown caller date");
        Check(CalendarProbe.Observe("I need an appointment on Saturday", true, DateOnly.MaxValue).Kind == "Clarify", "end of range");
        Check(CalendarProbe.Observe("I need an appointment on Thursday", true, new(2024, 2, 28))
            .Dates.SequenceEqual(["2024-02-29"]), "leap day");
        Check(CalendarProbe.Observe("I need an appointment on Friday", true, new(2026, 12, 31))
            .Dates.SequenceEqual(["2027-01-01"]), "year boundary");
        Check(Ask("Are you human?").Kind == "IdentityQuestion" && Ask("Are you a human?").Reply == "No, I'm an automated assistant, not a human.",
            "identity");
        Check(CalendarProbe.Observe("Are you human?", false, monday).Kind == "Ignored", "partial identity");
        Check(CalendarProbe.Observe("I want an appointment on Friday", false, monday, thu).Kind == "Ignored", "partial request");
        foreach (string s in new[] { "Thursday", "Actually Friday", "Thursday actually Friday", "Thursday or Friday" })
            Check(Ask(s).Kind == "Ignored", "no context: " + s);
        foreach (string s in new[] { "", "are you human and can you cancel?", "don't call me on Thursday",
            "I want an appointment on Thursday, but stop calling", "I do not need an appointment on Friday",
            "I do not need an appointment in Thursday", "I need an appointment in Thursday but do not call me again",
            "I want an appointment in two weeks", "I want an appointment in Thursday morning",
            "If I say do not book Friday", "She said 'do not book Friday'", "Forget that appointment and cancel my order",
            "Do not book an appointment on Thursday; stop calling me", "Do not cancel the agreement",
            "Not Thursday, Friday", "Actually not Friday", "Actually Friday or Sunday",
            "If I need an appointment on Friday", "someone said 'I need an appointment on Friday'",
            "I want an appointment on Thursday at 8pm", "I need an appointment next Thursday",
            "I need an appointment on Thursday instead of Friday", "Friday, but not this week",
            "I want an appointment on Thursday; Friday", "Are you\nhuman?", new string('x', 513) })
            Check(Ask(s, thu).Kind == "Ignored", "out-of-domain: " + s);
        var first = new DateOnly(2028, 1, 1);
        for (int d = 0; d < 366; d++)
        {
            var local = first.AddDays(d);
            for (int n = 0; n < 7; n++)
            {
                var day = (DayOfWeek)n;
                var r = CalendarProbe.Observe("I want an appointment on " + day, true, local);
                if (day == local.DayOfWeek) Check(r.Kind == "Clarify" && r.Dates.Length == 0, "same-day");
                else
                {
                    DateOnly cursor = local;
                    do cursor = cursor.AddDays(1); while (cursor.DayOfWeek != day);
                    Check(r.Kind == "Preference" && r.Weekdays.SequenceEqual([day.ToString()]) &&
                        r.Dates.SequenceEqual([cursor.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture)]),
                        "weekday oracle");
                }
            }
        }
        return count;
    }
}
