#nullable enable
namespace SalesScenario;

public static class InquiryProbeChecks
{
    static InquiryReport Read(string text) => InquiryProbe.Observe(text, true);

    public static int Safety()
    {
        int count = 0;
        foreach (string phrase in new[]
        {
            "My garage is on fire.", "There is a fire in the garage.", "There’s smoke coming out of my inverter.",
            "I smell smoke.", "I see flames at the battery.", "Our panels are burning.",
            "The smoke alarm is going off.", "Could you tell me about solar? My battery is smoking.",
            "I have two EVs. The house is on fire.", "The charger is smoking.",
            "There is smoke in my garage, when can someone come?", "I see smoke and when can someone come?",
            "There is smoke in my garage when can someone come?",
            "That says \"smoke here.\" I see smoke now.",
            "He said ‘there was smoke.’ My garage is on fire now."
        })
        {
            var report = Read(phrase);
            Check(report.Urgent && report.NeedsSpecialist && !report.NeedsVerification &&
                report.Facts[0].Topic == InquiryTopic.ActiveHazard, phrase);
            count++;
        }

        foreach (string phrase in new[]
        {
            "Could a battery cause a fire?", "Will my house burn down?", "What happens if there is a fire?", "What if my battery is on fire?",
            "Tell me what to do when there is a fire.", "Could you check whether there is smoke?",
            "If I see smoke, is that different?", "Suppose I smell smoke.", "I am worried that there is smoke.",
            "I see smoke in the video.", "I see smoke on the screen.", "I don't smell smoke.",
            "There is no smoke in the garage.", "My garage is not on fire.",
            "She said there is smoke in the garage.", "Example: my house is on fire.",
            "When there is smoke in my garage, when should I call?",
            "I see smoke in the video, when can someone come?",
            "There is smoke when I run the test, when can someone review it?",
            "\"There is smoke in the garage.\"", "‘My garage is on fire.’",
            "What are the fire safety requirements for my solar panels?"
        })
        {
            var report = Read(phrase);
            Check(!report.Urgent && report.NeedsSpecialist && report.NeedsVerification &&
                report.Facts.Any(x => x.Topic == InquiryTopic.FireSafety), phrase);
            count++;
        }
        Check(InquiryProbe.Observe("I see smoke.", false).Facts.Count == 0, "partial fire must not dispatch");
        Check(Read("No input about any of this.").Facts.Count == 0, "ordinary turn");
        Check(InquiryProbe.Observe(null, true).Facts.Count == 0, "null turn");
        Check(Read("I see smoke. " + new string('a', 512)).Facts.Count == 0, "overlength rejected");
        return count + 4;
    }

    public static int Numbers()
    {
        int count = 0;
        int? Get(string s, InquiryTopic t, bool conflict = false)
        {
            var fact = Read(s).Facts.Single(f => f.Topic == t);
            Check(fact.Conflicting == conflict && s.Contains(fact.Evidence, StringComparison.Ordinal), s);
            count++;
            return fact.Count;
        }

        var all = Read("Can solar cause a fire? I have two EVs and five rooms. What about our second garage?");
        Check(all.Facts.Select(f => f.Topic).SequenceEqual(
            [InquiryTopic.FireSafety, InquiryTopic.ElectricVehicles, InquiryTopic.Rooms, InquiryTopic.SecondGarage]) &&
            all.Facts.Select(f => f.Count).SequenceEqual([null, 2, 5, null]) && all.NeedsVerification, "all topics retained");
        Check(((IList<InquiryFact>)all.Facts).IsReadOnly, "facts cannot change after return");
        count += 2;
        var exact = Read("Will my house burn down? I have five, I have two EVs. I have five rooms and a second garage.");
        Check(exact.Facts.Select(f => (f.Topic, f.Count)).SequenceEqual(
            [(InquiryTopic.FireSafety, null), (InquiryTopic.ElectricVehicles, 2), (InquiryTopic.Rooms, 5),
            (InquiryTopic.SecondGarage, null)]) && !exact.Urgent, "user compound");
        count++;
        foreach (var (text, topic, expected) in new (string, InquiryTopic, int?)[]
        {
            ("I have five, I have two EVs", InquiryTopic.ElectricVehicles, 2),
            ("I have five, I have two EVs. We have three rooms.", InquiryTopic.Rooms, 3),
            ("My home has five rooms", InquiryTopic.Rooms, 5),
            ("Do you need information about my two EVs?", InquiryTopic.ElectricVehicles, 2),
            ("WE HAVE 12 ROOMS, AND TWO EVS.", InquiryTopic.ElectricVehicles, 2),
            ("I have two garages", InquiryTopic.SecondGarage, 2),
            ("The second garage only.", InquiryTopic.SecondGarage, null),
            ("I have 0 EVs", InquiryTopic.ElectricVehicles, 0),
            ("I don't have two EVs", InquiryTopic.ElectricVehicles, null),
            ("We do not own five rooms", InquiryTopic.Rooms, null),
            ("We may need five rooms", InquiryTopic.Rooms, null),
            ("They have three EVs", InquiryTopic.ElectricVehicles, null),
            ("If I had three EVs", InquiryTopic.ElectricVehicles, null),
            ("Suppose I have three EVs", InquiryTopic.ElectricVehicles, null),
            ("\"I have two EVs\"", InquiryTopic.ElectricVehicles, null),
            ("'I have two EVs, don't I?' We have three EVs.", InquiryTopic.ElectricVehicles, 3),
            ("\"I have 2 EVs. I also have 5 rooms", InquiryTopic.Rooms, null),
            ("I have two EV chargers", InquiryTopic.ElectricVehicles, null),
            ("I have three EVs on order", InquiryTopic.ElectricVehicles, null),
            ("I have two EVs but not anymore", InquiryTopic.ElectricVehicles, null),
            ("My two EVs were both sold last year", InquiryTopic.ElectricVehicles, null),
            ("I sold my two EVs last year", InquiryTopic.ElectricVehicles, null),
            ("My two EVs have both been traded in", InquiryTopic.ElectricVehicles, null),
            ("My two EVs were both serviced last year", InquiryTopic.ElectricVehicles, 2),
            ("we have 2.5 EVs", InquiryTopic.ElectricVehicles, null),
            ("we have -2 EVs", InquiryTopic.ElectricVehicles, null),
            ("we have two EVs; we own two EVs", InquiryTopic.ElectricVehicles, 2),
            ("we have two EVs; actually, we own three EVs", InquiryTopic.ElectricVehicles, 3),
            ("we have two EVs; actually, three EVs", InquiryTopic.ElectricVehicles, 3),
            ("we have two EVs, actually three EVs", InquiryTopic.ElectricVehicles, 3),
            ("actually three EVs", InquiryTopic.ElectricVehicles, null),
            ("we have two EVs, actually three rooms", InquiryTopic.Rooms, null),
            ("we have two EVs and five", InquiryTopic.ElectricVehicles, 2),
        })
            Check(Get(text, topic) == expected, text);

        foreach (string text in new[]
        {
            "I have 2–3 EVs", "I have two or three EVs", "I have two to three EVs", "I have five, two EVs",
            "I have two EVs or three", "we have three EVs, two EVs",
            "we have two EVs; we own three EVs", "we have two EVs and I have three EVs",
            "we have two EVs; actually we own three EVs and we own four EVs",
            "we have two EVs; actually we own three or four EVs"
        })
            Check(Get(text, InquiryTopic.ElectricVehicles, conflict: true) is null, text);

        foreach (string amount in new[] { "0", "1", "5", "12", "20", "100", "999" })
        {
            foreach (var (noun, topic) in new[] { ("EVs", InquiryTopic.ElectricVehicles), ("rooms", InquiryTopic.Rooms) })
            {
                var turn = $"I have five, WE OWN {amount} {noun}";
                Check(Get(turn, topic) == int.Parse(amount, System.Globalization.CultureInfo.InvariantCulture), turn);
            }
        }
        return count;
    }

    public static int Run() => Safety() + Numbers();

    static void Check(bool value, string name)
    {
        if (!value) throw new InvalidOperationException("inquiry probe: " + name);
    }
}
