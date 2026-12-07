using System.Globalization;
using System.Text;
using System.Text.Json;
using SalesScenario;

var catalog = PlanCatalog.Parse(Encoding.UTF8.GetBytes(
    """{"version":1,"revision":"fuzz","callerTimeZone":"UTC","slots":[{"id":"s","purpose":"battery_inspection","startsAt":"2026-12-11T15:00:00Z"}]}"""));
var options = new JsonSerializerOptions { WriteIndented = false };
var output = new StringBuilder();
foreach (string line in File.ReadLines(args[0]))
{
    using var doc = JsonDocument.Parse(line);
    var root = doc.RootElement;
    string id = root.GetProperty("id").GetString()!;
    string text = root.GetProperty("text").GetString()!;
    var local = DateOnly.ParseExact(root.GetProperty("callerDate").GetString()!, "yyyy-MM-dd", CultureInfo.InvariantCulture);
    bool planning = root.GetProperty("context").GetString() == "question";
    CalendarProposal? prior = null;
    if (planning)
    {
        var binding = new QuestionBinding();
        binding.ApplyCatalog(catalog);
        binding.Open("q", PlanPurpose.BatteryInspection);
        prior = binding.Prior();
    }
    var inquiry = InquiryProbe.Observe(text, final: true);
    string kind = "None";
    string[] dates = [], weekdays = [];
    string? time = null;
    if (!inquiry.Urgent)
    {
        var proposal = CalendarProbe.Observe(text, true, local, prior);
        if (proposal.Kind == "Ignored" && planning && prior != null && inquiry.Facts.Count > 0 &&
            text.IndexOfAny(['.', '?', ';']) is int split && split > 0 &&
            InquiryProbe.Observe(text[(split + 1)..], final: true).Facts.Count > 0)
        {
            var first = CalendarProbe.Observe(text[..split], true, local, prior);
            if (first.Kind is "Clarify" or "Options" or "Preference" or "Corrected") proposal = first;
        }
        kind = proposal.Kind;
        if (kind is "Clarify" or "Options" or "Preference" or "Corrected")
            (dates, weekdays) = (proposal.Dates, proposal.Weekdays);
        else if (kind is not ("CallbackRequest" or "Withdrawn") && planning && CalendarProbe.ObserveTime(text) is TimeOnly t)
            time = t.ToString("HH:mm", CultureInfo.InvariantCulture);
    }
    output.AppendLine(JsonSerializer.Serialize(new
    {
        id, kind, dates, weekdays, time, urgent = inquiry.Urgent,
        facts = inquiry.Facts.Select(f => new { topic = f.Topic.ToString(), count = f.Count, conflicting = f.Conflicting })
    }, options));
}
Console.Write(output.ToString());
