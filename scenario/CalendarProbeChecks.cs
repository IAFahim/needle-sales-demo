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
        foreach (string text in new[] { "Can you call me back later?", "Could you call me later?", "Would you please call me back later?",
                     "I am in a meeting, could you call me later?", "Can you give me a call later instead?",
                     "Please, could you call me later?", "No, no, I'm busy. Can you call me later?" })
        {
            var requested = Ask(text);
            Check(requested.Kind == "CallbackRequest" && requested.Weekdays.Length == 0 && requested.Dates.Length == 0 &&
                  requested.Reply == "What day works for a callback?", "callback request only: " + text);
        }
        foreach (string text in new[] { "\"Could you call me later?", "“Could you call me later?”",
                     "My brother said could you call me later", "Could you call him later?", "If I decide, could you call me later?",
                     "Could you call me later at 3 PM?", "Do not call me later.", "Could you call me later? Stop calling me.",
                     "Cancel my appointment. Could you call me later?" })
            Check(Ask(text).Kind != "CallbackRequest", "not a direct callback request: " + text);
        Check(CalendarProbe.Observe("Could you call me later?", false, monday).Kind == "Ignored", "partial callback request");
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
        return count + SpokenRounds() + BreakRoundTwo() + WavRounds();
    }

    public static int BreakRoundTwo()
    {
        int count = 0;
        var monday = new DateOnly(2026, 12, 7);
        var asked = new CalendarProposal("Clarify", [], [], null);
        foreach (string text in new[]
        {
            "friday, no wait", "friday... actually", "friday, sorry", "friday, i mean", "friday or rather", "friday, actually no",
            "december 11th, no wait", "thursday, no, friday, wait"
        })
        {
            var r = CalendarProbe.Observe(text, true, monday, asked);
            if (r.Dates.Length != 0) throw new InvalidOperationException("calendar round two retraction: " + text + " -> " + r.Kind);
            count++;
        }
        foreach (string text in new[] { "3 pm, no wait", "3pm, actually", "3 pm, i mean", "3 pm, no, 4 pm, sorry" })
        {
            if (CalendarProbe.ObserveTime(text) is not null) throw new InvalidOperationException("calendar round two time retraction: " + text);
            count++;
        }
        foreach (var (text, date) in new[] { ("friday, no, saturday", "2026-12-12"), ("actually, friday", "2026-12-11") })
        {
            if (!CalendarProbe.Observe(text, true, monday, asked).Dates.SequenceEqual([date]))
                throw new InvalidOperationException("calendar round two kept: " + text);
            count++;
        }
        return count;
    }

    public static int WavRounds()
    {
        int count = 0;
        var monday = new DateOnly(2026, 12, 7);
        var asked = new CalendarProposal("Clarify", [], [], null);
        foreach (var (text, date) in new[]
        {
            ("I need any appointment on Friday.", "2026-12-11"), ("I'm Friday works for me.", "2026-12-11"),
            ("I'm Friday Works for Me.", "2026-12-11"), ("\"Um, Friday works for me.", "2026-12-11"),
            ("December 24th, please.", "2026-12-24"), ("December 24, please.", "2026-12-24")
        })
        {
            var r = CalendarProbe.Observe(text, true, monday, asked);
            if (!r.Dates.SequenceEqual([date])) throw new InvalidOperationException("calendar wav kept: " + text + " -> " + r.Kind);
            count++;
        }
        foreach (string text in new[]
        {
            "The eleven works for me.", "The 11 works for me.", "The eleven's works for me.", "FRIDE.", "December 24th Plays.",
            "Friday, no weight, Saturday.", "Friday, no white Saturday.", "I'm busy Friday.", "I'm off Friday.", "I'm Friday.",
            "I am Friday works for me.", "\"Friday,\" she said.", "\"Friday works for me,\" my wife says.", "Call me back Friday at 3 p.m.",
            "I'm Friday, no wait.", "I need any appointment.", "I don't need any appointment on Friday.", "\"\"Friday works for me."
        })
        {
            var r = CalendarProbe.Observe(text, true, monday, asked);
            if (r.Dates.Length != 0) throw new InvalidOperationException("calendar wav abstain: " + text + " -> " + r.Kind);
            count++;
        }
        return count;
    }

    public static int SpokenRounds()
    {
        int count = 0;
        void Check(bool ok, string name)
        {
            if (!ok) throw new InvalidOperationException("calendar spoken: " + name);
            count++;
        }
        var monday = new DateOnly(2026, 12, 7);
        var asked = new CalendarProposal("Clarify", [], [], null);
        CalendarProposal Ask(string s) => CalendarProbe.Observe(s, true, monday, asked);
        foreach (var (text, kind, dates) in new (string, string, string[])[]
        {
            ("um, friday", "Preference", ["2026-12-11"]), ("uh friday", "Preference", ["2026-12-11"]),
            ("friday, please", "Preference", ["2026-12-11"]), ("on friday", "Preference", ["2026-12-11"]),
            ("Friday works.", "Preference", ["2026-12-11"]), ("friday works for me", "Preference", ["2026-12-11"]),
            ("friday's good", "Preference", ["2026-12-11"]), ("friday is fine", "Preference", ["2026-12-11"]),
            ("how about friday", "Preference", ["2026-12-11"]), ("let's do friday", "Preference", ["2026-12-11"]),
            ("lets do friday", "Preference", ["2026-12-11"]), ("i'd prefer friday", "Preference", ["2026-12-11"]),
            ("this coming friday", "Preference", ["2026-12-11"]), ("yeah friday", "Preference", ["2026-12-11"]),
            ("yes, friday", "Preference", ["2026-12-11"]), ("okay, friday", "Preference", ["2026-12-11"]),
            ("friday friday", "Preference", ["2026-12-11"]), ("friday, friday", "Preference", ["2026-12-11"]),
            ("FRI.", "Preference", ["2026-12-11"]), ("thurs", "Preference", ["2026-12-10"]),
            ("tomorrow", "Preference", ["2026-12-08"]), ("the day after tomorrow", "Preference", ["2026-12-09"]),
            ("friday, no, saturday", "Corrected", ["2026-12-12"]), ("friday, i mean saturday", "Corrected", ["2026-12-12"]),
            ("friday... actually, saturday", "Corrected", ["2026-12-12"]), ("friday no wait saturday", "Corrected", ["2026-12-12"]),
            ("thursday, sorry, friday", "Corrected", ["2026-12-11"]), ("friday. no. saturday", "Corrected", ["2026-12-12"]),
            ("make that saturday", "Preference", ["2026-12-12"]), ("friday, no, saturday, no, friday", "Corrected", ["2026-12-11"]),
            ("either thursday or friday", "Options", ["2026-12-10", "2026-12-11"]),
            ("thursday or friday works", "Options", ["2026-12-10", "2026-12-11"]),
            ("12/24", "Preference", ["2026-12-24"]), ("12/24/2026", "Preference", ["2026-12-24"]),
            ("december twenty fourth", "Preference", ["2026-12-24"]), ("December 24th.", "Preference", ["2026-12-24"]),
            ("Dec. 24th", "Preference", ["2026-12-24"]), ("december twenty-fourth", "Preference", ["2026-12-24"]),
            ("december twenty four", "Preference", ["2026-12-24"]), ("the twenty-fourth", "Preference", ["2026-12-24"]),
            ("the 24th", "Preference", ["2026-12-24"]), ("december the 24th", "Preference", ["2026-12-24"]),
            ("the 24th of december", "Preference", ["2026-12-24"]), ("24th of december", "Preference", ["2026-12-24"]),
            ("january fifth", "Preference", ["2027-01-05"]), ("1/5", "Preference", ["2027-01-05"]),
            ("the fifth", "Preference", ["2027-01-05"]), ("friday the 11th", "Preference", ["2026-12-11"]),
            ("friday, december 11th", "Preference", ["2026-12-11"]), ("december 7th", "Preference", ["2026-12-07"]),
            ("um, december eleventh please", "Preference", ["2026-12-11"]),
            ("december 11th, no, december 12th", "Corrected", ["2026-12-12"]),
        })
        {
            var r = Ask(text);
            Check(r.Kind == kind && r.Dates.SequenceEqual(dates), text + " -> " + r.Kind + " " + string.Join(',', r.Dates));
        }
        foreach (string text in new[]
        {
            "um, monday", "next friday", "friday next week", "the following friday", "not friday", "friday doesn't work",
            "friday's bad", "i can't do friday", "anything but friday", "maybe friday", "friday i guess", "would friday work",
            "friday no saturday", "friday saturday", "friday, saturday", "friday or maybe saturday", "i'm busy friday",
            "fridays are bad", "friday or whenever", "actually friday or sunday", "12 24", "twelve twenty four", "12-24",
            "12.24", "december 3rd", "november 30th", "february 30th", "13/24", "0/5", "december 32nd", "friday the 12th",
            "wednesday the 24th", "call me back friday", "friday at 3pm", "friday, but don't call me again",
            "friday. stop calling me", "not this friday, the next one", "friday is no good", "is friday open", "sat or sun or mon",
            "not thursday, friday", "friday, no saturday", "the eleven", "eleventh"
        })
        {
            var r = Ask(text);
            Check(r.Dates.Length == 0 && r.Kind is "Ignored" or "Clarify", "no date: " + text + " -> " + r.Kind);
        }
        CalendarProposal Cold(string s) => CalendarProbe.Observe(s, true, monday);
        Check(Cold("um, i need an appointment on friday").Dates.SequenceEqual(["2026-12-11"]), "lead with filler");
        Check(Cold("I need an appointment on friday, no, saturday") is { Kind: "Corrected" } c &&
            c.Dates.SequenceEqual(["2026-12-12"]), "lead with correction");
        Check(Cold("i need an appointment on december 11th").Dates.SequenceEqual(["2026-12-11"]), "lead with date");
        Check(Cold("okay so I'd like an appointment on Thursday").Dates.SequenceEqual(["2026-12-10"]), "lead after acknowledgement");
        Check(Cold("friday").Kind == "Ignored" && Cold("december 11th").Kind == "Ignored" && Cold("um, friday").Kind == "Ignored",
            "no context no answer");
        Check(CalendarProbe.Observe("december 31st", true, new DateOnly(2026, 12, 31), asked).Dates.SequenceEqual(["2026-12-31"]) &&
            CalendarProbe.Observe("the 2nd", true, new DateOnly(2026, 12, 31), asked).Dates.SequenceEqual(["2027-01-02"]) &&
            CalendarProbe.Observe("december 30th", true, new DateOnly(2026, 12, 31), asked).Dates.Length == 0, "year boundary");
        Check(CalendarProbe.Observe("december 11th", true, null, asked).Dates.Length == 0, "explicit date without caller date");
        Check(CalendarProbe.Observe("friday", true, new DateOnly(2026, 12, 11), asked).Dates.Length == 0 &&
            CalendarProbe.Observe("this friday", true, new DateOnly(2026, 12, 11), asked).Dates.Length == 0, "same-day weekday");
        Check(CalendarProbe.Observe("january 1st", true, DateOnly.MaxValue, asked).Dates.Length == 0 &&
            CalendarProbe.Observe("tomorrow", true, DateOnly.MaxValue, asked).Dates.Length == 0, "end of range");
        foreach (var (text, time) in new (string, TimeOnly)[]
        {
            ("3pm", new(15, 0)), ("3 pm", new(15, 0)), ("3:00pm", new(15, 0)), ("3p.m.", new(15, 0)), ("at 3pm", new(15, 0)),
            ("three pm", new(15, 0)), ("three p.m.", new(15, 0)), ("Three thirty P.M.", new(15, 30)), ("nine thirty am", new(9, 30)),
            ("four forty five pm", new(16, 45)), ("ten in the morning", new(10, 0)), ("three in the afternoon", new(15, 0)),
            ("noon", new(12, 0)), ("twelve noon", new(12, 0)), ("at noon", new(12, 0)), ("um, 3 pm", new(15, 0)),
            ("3 pm works", new(15, 0)), ("how about 3 pm", new(15, 0)), ("yeah, 3 pm", new(15, 0)), ("3 pm, 3 pm", new(15, 0)),
            ("3pm, no, 4pm", new(16, 0)), ("3 pm, i mean 4 pm", new(16, 0)), ("3 pm no wait 4 pm", new(16, 0)),
            ("12 am", new(0, 0)), ("10 am works for me", new(10, 0))
        })
            Check(CalendarProbe.ObserveTime(text) == time, "time: " + text);
        foreach (string text in new[]
        {
            "three o'clock", "at three", "three", "half past three", "around 3pm", "3 or 4 pm", "3pm or 4pm", "not 3pm",
            "maybe 3pm", "after 3pm", "before 3 pm", "3pm no 4pm", "3:00", "3pm doesn't work", "call me back at 3pm",
            "3 pm, but stop calling", "three fifteen", "quarter to four", "3pm-ish", "13 pm", "three sixty pm", "between 3 and 4 pm",
            "in the afternoon", "3 pm 4 pm", "thirteen pm"
        })
            Check(CalendarProbe.ObserveTime(text) is null, "no time: " + text);
        return count;
    }
}
