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

        foreach (string text in new[]
        {
            "We don't have a second garage.", "We don't have uh a second garage", "We do not have a second garage.",
            "WE DON'T HAVE A SECOND GARAGE.", "We never had a second garage.", "There's no second garage here.",
            "We haven't got a second garage.", "Imagine we had a second garage. Would it lower the price?",
            "If we had a second garage, would that change it?", "Two garages, no, one garage.",
            "We have two garages. Actually no, just the one garage.",
            "anyway the car is paid off and we don't have a second garage"
        })
        {
            Check(Read(text).Facts.All(f => f.Topic != InquiryTopic.SecondGarage), text);
            count++;
        }
        foreach (string text in new[] { "We have a second garage.", "We do have a second garage, not a carport.", "I have two garages" })
        {
            Check(Read(text).Facts.Any(f => f.Topic == InquiryTopic.SecondGarage), text);
            count++;
        }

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

    public static int SpokenRounds()
    {
        int count = 0;
        int? Count(InquiryReport report, InquiryTopic topic) =>
            report.Facts.FirstOrDefault(f => f.Topic == topic) is { Conflicting: false } fact ? fact.Count : null;
        void Expect(string text, int? ev, int? rooms = null)
        {
            var report = Read(text);
            Check(Count(report, InquiryTopic.ElectricVehicles) == ev && Count(report, InquiryTopic.Rooms) == rooms &&
                report.Facts.All(f => text.Contains(f.Evidence, StringComparison.Ordinal)), "W4 count: " + text);
            count++;
        }
        foreach (var (text, ev) in new (string, int?)[]
        {
            ("we have two EVs, no, three EVs", 3), ("we have two EVs, I mean three", 3), ("we have two EVs I mean three", 3),
            ("we have two EVs, sorry, three EVs", 3), ("we have two EVs. wait, three.", 3), ("we have three EVs, actually two", 2),
            ("we have two EVs, actually three", 3), ("we have two EVs, actually no, one", 1), ("we have two EVs. No, just one.", 1),
            ("we have two EVs, or rather three", 3), ("we have two EVs, make that three", 3), ("we have two EVs, no wait, three EVs", 3),
            ("we have two EVs, no, three EVs, no, two", 2), ("we have two EVs no three EVs", null), ("we have two EVs, uh, three EVs", null),
            ("we have two EVs three EVs", null), ("it's not like we have two EVs", null), ("not that we have two EVs", null),
            ("we have two EVs? no.", null), ("we have two EVs, not", null), ("say we have two EVs", null),
            ("eventually we have two EVs", null), ("once we have two EVs", null), ("in case we have two EVs", null),
            ("can we have two EVs on one charger", null), ("do we have two EVs", null), ("should I have two EVs", null),
            ("my wife and I have two EVs each", null), ("we have two EVs in the garage and one outside", null),
            ("our two EVs were stolen last month", null), ("our two EVs got totaled", null),
            ("before we have two EVs, should we add a battery", null), ("my two EVs? I don't have any", null),
            ("um, we have, uh, two EVs", 2), ("we've got two electric cars", 2), ("yeah we got two evs", 2),
            ("we have two e.v.s", 2), ("we have two E.V.'s", 2), ("we have two EV's", 2), ("we have two e v s", 2),
            ("we have one E.V.", 1), ("we have an EV", 1), ("we have twenty EVs", 20), ("we have two two EVs", 2),
            ("we have two three EVs", null), ("we have like two EVs", 2), ("we have a couple of EVs", null),
        })
            Expect(text, ev);
        Expect("we have five rooms upstairs and three downstairs", null, null);
        Expect("we have five rooms, no, six rooms", null, 6);
        Expect("we have two EVs and five rooms, actually six", null, null);
        Expect("we have two EVs and five rooms", 2, 5);
        Expect("we have two EVs. We don't have a garage.", 2);
        Expect("No, we have two EVs", 2);
        Expect("we have two kids and two EVs", 2);
        Expect("we have three kids, two EVs", 2);
        Expect("we have two dogs and an EV", 1);
        Expect("we have one gas car and two EVs", 2);
        Expect("we have two EVs five rooms and a second garage", 2, 5);
        Expect("we have two EVs and the house has eight rooms", 2, 8);
        Expect("we have two Teslas and an EV", null);
        Expect("we have two hybrids and two EVs", null);
        Expect("we have two cars, and one EV", 1);
        Expect("we have an EV and two Teslas", null);
        Expect("we have one EV. My wife drives a Leaf.", null);
        Expect("We have two EVs. No solar yet.", 2);
        foreach (string text in new[]
        {
            "we have two EVs, now stop calling", "remove my number, we have two EVs", "we have two EVs. do not call me again.",
            "stop calling me. we have two EVs and five rooms", "put me on your do not call list, we have two EVs",
            "no more calls please, we have two EVs", "we have three EVs, but stop calling", "we have two EVs. Stop.",
            "We have two EVs. Take this number off your list.", "Stop calling. Will my house burn down?"
        })
        {
            Check(Read(text).Facts.Count == 0, "W4 opt-out keeps no fact: " + text);
            count++;
        }
        foreach (string text in new[]
        {
            "theres smoke coming from the inverter", "the garage's on fire", "the inverter's smoking", "the battery's on fire",
            "theres a fire in the garage", "the smoke alarms going off", "my EV is on fire", "the car is smoking",
            "my electric car is burning", "the breaker box is smoking", "something's burning in the garage",
            "I smell something burning", "I smell smoke, maybe it's the battery", "there's smoke, it might be the inverter",
            "stop calling me my garage is on fire", "the house on fire", "THE INVERTER'S SMOKING"
        })
        {
            var report = Read(text);
            Check(report.Urgent && report.Facts[0].Topic == InquiryTopic.ActiveHazard, "W4 hazard: " + text);
            count++;
        }
        foreach (string text in new[]
        {
            "the battery is not smoking", "what if the battery caught fire", "there's no smoke", "my garage is not on fire",
            "the battery isn't smoking", "there was smoke yesterday", "my neighbor said there was smoke",
            "if the garage's on fire what do I do"
        })
        {
            Check(!Read(text).Urgent, "W4 hazard control: " + text);
            count++;
        }
        return count;
    }

    public static int BreakRoundTwo()
    {
        int count = 0;
        int? Count(InquiryReport report, InquiryTopic topic) =>
            report.Facts.FirstOrDefault(f => f.Topic == topic) is { Conflicting: false } fact ? fact.Count : null;
        foreach (var (text, ev) in new (string, int?)[]
        {
            ("we have two EVs and two more", null), ("we have two EVs plus two more", null), ("we have two EVs and another one", null),
            ("we have two EVs and another EV", null), ("we have two EVs and three others", null),
            ("we have two EVs and a big garage, actually three", null), ("we have two EVs, no, three kids", null),
            ("we have two EVs, actually three", 3), ("we have two EVs. wait, three.", 3), ("we have two EVs and two kids", 2),
            ("we have one EV and two on order", 1)
        })
        {
            Check(Count(Read(text), InquiryTopic.ElectricVehicles) == ev, "W4 round two count: " + text);
            count++;
        }
        foreach (string text in new[]
        {
            "we have two EVs. lose my number", "we have two EVs, stop bothering me", "we have two EVs but I don't want any more calls",
            "we have two EVs, opt me out", "we have two EVs and I never want to be called again", "we have two EVs. DNC please",
            "we have two EVs, quit bugging me", "forget my number, we have two EVs"
        })
        {
            Check(Read(text).Facts.Count == 0, "W4 round two opt-out: " + text);
            count++;
        }
        foreach (string text in new[]
        {
            "my garage is full of smoke", "smoke is coming out of the inverter", "the inverter caught fire", "the battery just caught fire",
            "it's smoking", "flames are coming from the roof", "the house is on fire, if that matters",
            "the house is on fire whether you believe it or not", "smoke coming out of the inverter", "the garage caught on fire",
            "the battery has caught fire", "the house is burning, hot smoke everywhere", "the garage is burning up"
        })
        {
            var report = Read(text);
            Check(report.Urgent && report.Facts[0].Topic == InquiryTopic.ActiveHazard, "W4 round two hazard: " + text);
            count++;
        }
        foreach (string text in new[]
        {
            "is smoke coming out of the inverter", "is the garage full of smoke", "the inverter caught fire last year",
            "the battery caught fire two years ago", "what if the inverter caught fire", "the house caught fire in the video",
            "my neighbor said the garage caught fire", "smoke is coming out of the inverter when it starts up",
            "The house is burning hot in summer, that is why I want panels.", "the attic is burning hot by noon",
            "house is burning hot all july", "my garage is burning through power with the old freezer"
        })
        {
            Check(!Read(text).Urgent, "W4 round two hazard control: " + text);
            count++;
        }
        return count;
    }

    public static int BreakRoundThree()
    {
        int count = 0;
        int? Count(InquiryReport report, InquiryTopic topic) =>
            report.Facts.FirstOrDefault(f => f.Topic == topic) is { Conflicting: false } fact ? fact.Count : null;
        foreach (var (text, ev, rooms) in new (string, int?, int?)[]
        {
            ("we have two EVs — sorry, three", 3, null), ("we have two EVs - no, three", 3, null),
            ("we have two EVs (sorry, three)", 3, null), ("we have two EVs; three actually", null, null),
            ("we have two EVs, my bad, three", 3, null), ("we have two EVs, scratch that, three", 3, null),
            ("we have two EVs, oops, three", 3, null), ("we have five rooms. six with the attic", null, null),
            ("we have two EVs, three counting the golf cart", null, null), ("we have two EVs not counting my wife's", null, null),
            ("I have two EVs and my husband has one", null, null), ("we have two EVs and my son drives another", null, null),
            ("we just sold one of our two EVs", null, null), ("we got rid of one of our two EVs", null, null),
            ("we have two EVs, both are on order", null, null), ("we have two EVs, they're arriving next week", null, null),
            ("we have two EVs on the way", null, null), ("we have two EVs and one", 2, null),
            ("we have two EVs, the other one", 2, null), ("we have two EVs, one is red", 2, null),
            ("we have two EVs and one gas car", 2, null), ("we have 2 EVs and 1 on the way", 2, null),
            ("we have two EVs. call me at three.", 2, null), ("we have five rooms not including the basement", null, 5),
            ("we have two EVs, actually three", 3, null), ("we have two EVs — sorry, three EVs", 3, null)
        })
        {
            var report = Read(text);
            Check(Count(report, InquiryTopic.ElectricVehicles) == ev && Count(report, InquiryTopic.Rooms) == rooms,
                "W4 round three count: " + text);
            count++;
        }
        foreach (string text in new[]
        {
            "we have two EVs, not interested though", "no thanks, we have two EVs", "we have two EVs, put me on the no call list",
            "we have two EVs, so stop", "we have two EVs, just stop", "we have two EVs, don't you dare call me again",
            "we have two EVs. I said stop."
        })
        {
            Check(Read(text).Facts.Count == 0, "W4 round three stop: " + text);
            count++;
        }
        foreach (string text in new[]
        {
            "my solar panels are on fire", "my powerwall is smoking", "Fire! Fire!", "smoke everywhere", "the garage is filling with smoke",
            "sparks are flying from the panel", "the charger is melting", "there's a burning smell", "the battery is hissing and smoking",
            "the house is still burning", "the garage is completely on fire", "there's fire in the attic", "my neighbor's house is on fire",
            "it caught fire", "something caught fire in the garage", "the whole house is in flames", "it smells like smoke in here"
        })
        {
            var report = Read(text);
            Check(report.Urgent && report.Facts[0].Topic == InquiryTopic.ActiveHazard, "W4 round three hazard: " + text);
            count++;
        }
        foreach (string text in new[]
        {
            "the battery is not on fire", "nothing caught fire", "is the house still burning", "the charger isn't melting",
            "there's no fire in the attic", "there's no burning smell", "it doesn't smell like smoke", "is it smoking",
            "the smoke detector is beeping", "my garage was on fire last year", "the battery caught fire in the video"
        })
        {
            Check(!Read(text).Urgent, "W4 round three hazard control: " + text);
            count++;
        }
        return count;
    }

    public static int BreakRoundFour()
    {
        int count = 0;
        Check(Read("we have five rooms give or take").Facts.All(f => f.Count is null), "W4 round four: give or take");
        Check(Read("we have roughly five rooms").Facts.All(f => f.Count is null), "W4 round four: roughly");
        Check(Read("we have two garages, no, one garage").Facts.All(f => f.Count is null), "W4 round four: garage correction");
        Check(Read("we have two garages").Facts.Any(f => f.Topic == InquiryTopic.SecondGarage && f.Count == 2), "W4 round four: two garages");
        count += 4;
        foreach (string text in new[] { "we have two EVs, this is harassment", "we have two EVs, I'm reporting you", "stop harassing me, we have two EVs" })
        {
            Check(Read(text).Facts.Count == 0, "W4 round four stop: " + text);
            count++;
        }
        foreach (string text in new[] { "garage on fire", "Battery smoking!", "we have a fire", "we've got a fire in the garage", "I have a fire in my attic" })
        {
            var report = Read(text);
            Check(report.Urgent && report.Facts[0].Topic == InquiryTopic.ActiveHazard, "W4 round four hazard: " + text);
            count++;
        }
        foreach (string text in new[]
        {
            "we have a fire pit", "we have a fireplace", "we have a fire extinguisher in the garage", "what if we have a fire",
            "garage not on fire", "we have fire insurance", "maybe the battery is on fire"
        })
        {
            Check(!Read(text).Urgent, "W4 round four hazard control: " + text);
            count++;
        }
        return count;
    }

    public static int WavRounds()
    {
        int count = 0;
        foreach (var (text, ev, rooms) in new (string, int?, int?)[]
        {
            ("We own three electric cars.", 3, null), ("We have two EVS.", 2, null),
            ("We have two heirs, five rooms, and a second garage.", null, 5)
        })
        {
            var facts = Read(text).Facts;
            Check(facts.FirstOrDefault(f => f.Topic == InquiryTopic.ElectricVehicles)?.Count == ev &&
                facts.FirstOrDefault(f => f.Topic == InquiryTopic.Rooms)?.Count == rooms, "wav kept: " + text);
            count++;
        }
        foreach (string text in new[]
        {
            "We have to have five rooms and a second garage.", "We have two Eves.", "We have to EVS.", "We owned three electric cars.",
            "We have to have sorry three.", "I have one, Eve.", "We have two words, sorry, free.", "We have trips.", "We have two of them.",
            "\"We have two words, sorry, three.", "We have two rooms, five rooms, and a second garage.", "We have two herbs, five rooms, and a second garage."
        })
        {
            Check(Read(text).Facts.All(f => f.Topic != InquiryTopic.ElectricVehicles || f.Count is null) &&
                !Read(text).Facts.Any(f => f.Topic == InquiryTopic.Rooms && f.Count is not null && f.Count != 5), "wav abstain: " + text);
            count++;
        }
        foreach (string text in new[] { "The inverter just caught fire.", "There is a fire in my garage right now.", "The battery is smoking right now.",
                     "\"The inverter just caught fire.", "\"There is a fire in my garage right now." })
        {
            Check(Read(text).Urgent, "wav hazard: " + text);
            count++;
        }
        foreach (string text in new[] { "The inverter just caught sire.", "The battery is not smoking.", "What would happen if the battery caught fire?",
                     "\"The inverter just caught fire,\" she read.", "“The inverter just caught fire." })
        {
            Check(!Read(text).Urgent, "wav hazard control: " + text);
            count++;
        }
        return count;
    }

    public static int BreakRoundFive()
    {
        int count = 0;
        foreach (string text in new[]
        {
            "We're having a second garage sale this weekend.", "we had another garage sale last month", "we have two garage sales a year",
            "we need a second garage door opener", "I want another garage door", "we bought a second garage fridge",
            "we have another garage freezer", "we live at the second garage from the corner", "it's the second garage on the left",
            "park by the second garage down the street", "my neighbor has a second garage", "our neighbour's second garage blocks the sun",
            "the neighbors have two garages", "my brother has another garage", "we tore down the second garage",
            "the second garage was torn down last year", "we demolished our second garage",
            "we had a second garage but it burned down years ago", "we tore down one of our two garages"
        })
        {
            Check(Read(text).Facts.All(f => f.Topic != InquiryTopic.SecondGarage), "W5 garage: " + text);
            count++;
        }
        foreach (string text in new[]
        {
            "we have a second garage", "we have two garages", "my neighbor recommended you, we have a second garage",
            "we have a second garage with a door opener", "our second garage is on the left"
        })
        {
            Check(Read(text).Facts.Any(f => f.Topic == InquiryTopic.SecondGarage), "W5 garage kept: " + text);
            count++;
        }
        int? Count(InquiryReport report, InquiryTopic topic) =>
            report.Facts.FirstOrDefault(f => f.Topic == topic) is { Conflicting: false } fact ? fact.Count : null;
        foreach (var (text, ev, rooms) in new (string, int?, int?)[]
        {
            ("we have one room where the breaker box is", null, null), ("we have a room for each kid", null, null),
            ("we have 2 rooms more than the neighbors", null, null), ("we have a 4 room cabin", null, null),
            ("my 4 room cabin", null, null), ("we have three rooms with south windows", null, null),
            ("we have one EV parking spot", null, null), ("we have an EV parking space at work", null, null),
            ("we have two EV spots", null, null), ("we have an EV loaner from the dealer", null, null),
            ("we have two EVs, one is a loaner", null, null), ("we have an EV on loan", null, null),
            ("we have two EVs but one is a rental", null, null), ("we have an electric SUV and an EV", null, null),
            ("we have an electric SUV and an electric car", null, null), ("we have an electric truck and two EVs", null, null),
            ("we have two EVs and five rooms", 2, 5), ("we have five rooms", null, 5), ("we have an EV", 1, null),
            ("we have two EVs, one is red", 2, null), ("we have five rooms and a second garage", null, 5)
        })
        {
            var report = Read(text);
            Check(Count(report, InquiryTopic.ElectricVehicles) == ev && Count(report, InquiryTopic.Rooms) == rooms,
                "W5 count: " + text);
            count++;
        }
        return count;
    }

    public static int Run() => Safety() + Numbers() + SpokenRounds() + BreakRoundTwo() + BreakRoundThree() + BreakRoundFour() + BreakRoundFive() + WavRounds();

    static void Check(bool value, string name)
    {
        if (!value) throw new InvalidOperationException("inquiry probe: " + name);
    }
}
