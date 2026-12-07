using SalesScenario;
using System.Globalization;
using System.Text;
using System.Text.Json;

static string Slot(string id, string purpose, string startsAt) =>
    JsonSerializer.Serialize(new { id, purpose, startsAt });

static string Wire(string callerTimeZone, params string[] slots) =>
    "{\"version\":1,\"revision\":\"rounds.09-12\",\"callerTimeZone\":" + JsonSerializer.Serialize(callerTimeZone) + ",\"slots\":[" + string.Join(',', slots) + "]}";

static PlanCatalog Parse(string s) => PlanCatalog.Parse(Encoding.UTF8.GetBytes(s));

static void Must(bool b, string input) { if (!b) throw new Exception(input); }
static void Bad(string s)
{
    try { _ = Parse(s); }
    catch (Exception e) when (e is InvalidDataException or JsonException) { return; }
    throw new Exception("unexpected acceptance " + s);
}

string action = args[0];
if (action == "09")
{
    int focused = PlanCatalogChecks.Run(), accepted = 0, denied = 0;
    string[] purposes = ["battery_inspection", "full_assessment", "callback"];
    for (int i = 0; i < 64; ++i)
    {
        string[] slots = Enumerable.Range(0, i % 8 + 1)
            .Select(j => Slot($"s{i}-{j}", purposes[(i + j) % 3], $"2026-12-{13+j:D2}T09:30:00+06:00")).ToArray();
        string wire = Wire("Asia/Dhaka", slots);
        Must(Parse(wire).Slots.Count == slots.Length, wire);
        ++accepted;
        foreach (var bad in new []
        {
            Wire("Asia/Dhaka", [.. slots, slots[0]]),
            wire.Replace("06:00", "05:45"),
            wire.Replace("\"revision\":", "\"revision\":\"shadow\",\"revision\":"),
            wire.Replace("\"purpose\":", "\"sendBooking\":true,\"purpose\":")
        })
        {
            Bad(bad);
            ++denied;
        }
    }
    var cap = Enumerable.Range(0, 256).Select(i => Slot($"{i}", "callback",
        new DateTimeOffset(2026, 12, 13, 1, 0, 0, TimeSpan.Zero).AddMinutes(i).ToString("yyyy-MM-dd'T'HH:mm:sszzz", CultureInfo.InvariantCulture))).ToArray();
    Must(Parse(Wire("UTC", cap)).Slots.Count == 256, "256 slot cap");
    Console.WriteLine($"09 focused={focused} generatedAccepted={accepted+1} generatedRejected={denied}");
}
else if (action == "10")
{
    int positive = 0, negative = 0;
    foreach (string row in File.ReadLines(args[1]))
    {
        using var doc = JsonDocument.Parse(row);
        var root = doc.RootElement;
        var wire = Wire(root.GetProperty("zone").GetString()!, Slot("s", "battery_inspection", root.GetProperty("stamp").GetString()!));
        if (!root.GetProperty("valid").GetBoolean())
        {
            Bad(wire);
            ++negative;
            continue;
        }
        var slot = Parse(wire).Slots.Single();
        Must(slot.LocalDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) == root.GetProperty("day").GetString(), row);
        Must(slot.StartsAt.UtcDateTime == DateTimeOffset.Parse(root.GetProperty("utc").GetString()!, CultureInfo.InvariantCulture).UtcDateTime, row);
        ++positive;
    }
    var plans = Parse(Wire("America/New_York",
        Slot("sunday-after-battery", "battery_inspection", "2026-12-13T17:00:00-05:00"),
        Slot("monday-callback", "callback", "2026-12-14T09:00:00-05:00"),
        Slot("sunday-before-battery", "battery_inspection", "2026-12-13T09:00:00-05:00"),
        Slot("sunday-assess", "full_assessment", "2026-12-13T09:00:00-05:00")));
    Must(plans.OnDate(new(2026,12,13), PlanPurpose.BatteryInspection).Select(s => s.Id)
        .SequenceEqual(["sunday-after-battery","sunday-before-battery"]), "date filter must preserve stable input order");
    Must(plans.OnDate(new(2026,12,14)).Single().Id == "monday-callback", "local Monday plan");
    Console.WriteLine($"10 calendar={CalendarProbeChecks.Run()} independentValidInstants={positive} independentInvalidInstants={negative} orderingAssertions=2");
}
else if (action == "11")
{
    int direct = 0, indirect = 0;
    foreach (string hazard in new[] { "I see smoke", "I can smell smoke", "My inverter is on fire",
        "Our roof is burning", "There is a fire", "There’s smoke", "My charger is smoking", "The smoke alarm is going off" })
    {
        foreach (string raw in new[] { hazard + ".", "Listen. " + hazard + "!", "I have two EVs. " + hazard,
            "\"Solar training.\" " + hazard })
        {
            var r = InquiryProbe.Observe(raw, true);
            Must(r.Urgent && r.Facts[0].Topic == InquiryTopic.ActiveHazard && r.Facts.All(f => raw.Contains(f.Evidence)), raw);
            ++direct;
        }
        foreach (string raw in new[] { "What if " + hazard + "?", "She said " + hazard, "\"" + hazard + "\"",
            "‘" + hazard + "’", hazard + " in a video.", "Tell me what to do when " + hazard + " happens." })
        {
            var r = InquiryProbe.Observe(raw, true);
            Must(!r.Urgent && r.Facts.Any(f => f.Topic == InquiryTopic.FireSafety) && r.NeedsSpecialist, raw);
            ++indirect;
        }
    }
    Console.WriteLine($"11 focusedSafety={InquiryProbeChecks.Safety()} directVariants={direct} nonurgentVariants={indirect}");
}
else if (action == "12")
{
    int grouped = 0, conflict = 0, correction = 0, unresolved = 0;
    static InquiryFact Fact(InquiryReport report, InquiryTopic t) => report.Facts.Single(f => f.Topic == t);
    for (int i = 1; i <= 32; ++i)
    {
        int j = i + 1;
        string combined = $"Will my house burn down? I have five, I have {i} EVs and {j} rooms. Our second garage.";
        var r = InquiryProbe.Observe(combined, true);
        Must(Fact(r, InquiryTopic.ElectricVehicles).Count == i && Fact(r, InquiryTopic.Rooms).Count == j &&
            Fact(r, InquiryTopic.SecondGarage).Count is null && !r.Urgent && r.Facts.All(f => combined.Contains(f.Evidence)), combined);
        ++grouped;
        string unbound = $"I have {i}, I have {j} EVs.";
        r = InquiryProbe.Observe(unbound, true);
        Must(Fact(r, InquiryTopic.ElectricVehicles).Count == j && !r.Facts.Any(f => f.Topic == InquiryTopic.Rooms), unbound);
        ++unresolved;
        string contested = $"I have {i} EVs, {j} EVs.";
        var f = Fact(InquiryProbe.Observe(contested, true), InquiryTopic.ElectricVehicles);
        Must(f.Conflicting && f.Count is null, contested);
        ++conflict;
        string corrected = $"I have {i} EVs and {j} rooms. Actually, {j} EVs.";
        r = InquiryProbe.Observe(corrected, true);
        Must(Fact(r, InquiryTopic.ElectricVehicles).Count == j && Fact(r, InquiryTopic.Rooms).Count == j, corrected);
        ++correction;
    }
    Console.WriteLine($"12 focusedNumbers={InquiryProbeChecks.Numbers()} multiTopicVariants={grouped} orphanNumbers={unresolved} conflicts={conflict} corrections={correction}");
}
else throw new Exception(action);
