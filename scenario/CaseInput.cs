using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SalesScenario;

public sealed record ScenarioContext(bool AdmtRequired, bool Inbound, bool VoicemailAllowed, DateOnly? CallerDate);

public sealed record ScenarioStep(string Type, string Event, long? Token, string Text, string Path, bool Final, double Quality,
    string Id, string Purpose, string QuestionId, string PlanRevision);

public sealed record CaseSeams(string Ear, string Mind, string Mouth, string Clock);

public sealed record ScenarioCase(string Start, ScenarioContext Context, ScenarioStep[] Steps, string Directory)
{
    public CaseSeams Seams { get; init; }
}

public static class CaseInput
{
    static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        NumberHandling = JsonNumberHandling.Strict,
        MaxDepth = 10,
        AllowDuplicateProperties = false
    };

    sealed class WireCase
    {
        public string Start { get; set; }
        public WireContext Context { get; set; }
        public WireStep[] Steps { get; set; }
        public WireSeams Seams { get; set; }
    }

    sealed class WireSeams
    {
        public string Ear { get; set; }
        public string Mind { get; set; }
        public string Mouth { get; set; }
        public string Clock { get; set; }
    }

    sealed class WireContext
    {
        public bool AdmtRequired { get; set; }
        public bool Inbound { get; set; }
        public bool VoicemailAllowed { get; set; }
        public string CallerDate { get; set; }
    }

    sealed class WireStep
    {
        public string Type { get; set; }
        public string Event { get; set; }
        public long? Token { get; set; }
        public string Text { get; set; }
        public string Path { get; set; }
        public bool? Final { get; set; }
        public double? Quality { get; set; }
        public string Id { get; set; }
        public string Purpose { get; set; }
        public string QuestionId { get; set; }
        public string PlanRevision { get; set; }
    }

    public static ScenarioCase Read(string source)
    {
        const int maxBytes = 96 * 1024;
        using var stream = source == "-" ? Console.OpenStandardInput() : File.OpenRead(source);
        var buffer = new byte[maxBytes + 1];
        int size = stream.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false);
        if (size > maxBytes) throw new InvalidDataException("Scenario exceeds 96 KiB.");
        var data = JsonSerializer.Deserialize<WireCase>(buffer.AsSpan(0, size), Json);
        if (data?.Start == null || data.Steps == null || data.Steps.Length > 100)
            throw new InvalidDataException("A named start and at most 100 steps are required.");

        var c = data.Context ?? new WireContext();
        DateOnly? date = null;
        if (c.CallerDate != null)
        {
            if (!DateOnly.TryParseExact(c.CallerDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed)
                || parsed.Year is < 2000 or > 9998)
                throw new InvalidDataException("callerDate must be an ISO date between 2000 and 9998.");
            date = parsed;
        }

        var steps = data.Steps.Select(Parse).ToArray();
        var dir = source == "-" ? Environment.CurrentDirectory : Path.GetDirectoryName(Path.GetFullPath(source));
        var seams = data.Seams;
        if (seams != null && seams.Ear == null && seams.Mind == null && seams.Mouth == null && seams.Clock == null)
            throw new InvalidDataException("A seams object must choose at least one seam.");
        return new(data.Start, new(c.AdmtRequired, c.Inbound, c.VoicemailAllowed, date), steps, dir)
        {
            Seams = seams == null ? null : new(seams.Ear, seams.Mind, seams.Mouth, seams.Clock)
        };
    }

    static bool Identifier(string text, int max = 64) => text is { Length: > 0 } && text.Length <= max &&
        text.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.');

    static ScenarioStep Parse(WireStep step, int index)
    {
        bool noReceipt = step?.QuestionId == null && step?.PlanRevision == null;
        bool scopeOk = noReceipt || (Identifier(step.QuestionId) && Identifier(step.PlanRevision, 96));
        bool noQuestion = step?.Id == null && step?.Purpose == null;
        bool valid = step?.Type switch
        {
            "event" => noReceipt && noQuestion && !string.IsNullOrEmpty(step.Event) && step.Event.Length <= 64 && step.Text == null &&
                step.Path == null && !step.Final.HasValue && !step.Quality.HasValue &&
                (!step.Token.HasValue || step.Event == "PlaybackDone"),
            "text" => scopeOk && noQuestion && step.Text != null && step.Text.Length <= 512 && step.Event == null && step.Path == null &&
                !step.Token.HasValue && (!step.Quality.HasValue || double.IsFinite(step.Quality.Value) &&
                step.Quality.Value is >= 0 and <= 1),
            "wav" => scopeOk && noQuestion && !string.IsNullOrWhiteSpace(step.Path) && step.Path.Length <= 1024 && step.Event == null &&
                step.Text == null && !step.Token.HasValue && !step.Quality.HasValue,
            "plan" => noReceipt && noQuestion && !string.IsNullOrWhiteSpace(step.Path) && step.Path.Length <= 1024 &&
                step.Event == null && step.Text == null && step.Token == null && step.Final == null && step.Quality == null,
            "question" => noReceipt && Identifier(step.Id) && step.Purpose is ("battery_inspection" or "full_assessment" or "callback") &&
                step.Path == null && step.Event == null && step.Text == null && step.Token == null && step.Final == null && step.Quality == null,
            _ => false
        };
        if (!valid) throw new InvalidDataException($"Invalid input at step {index}.");
        return new(step.Type, step.Event, step.Token, step.Text, step.Path, step.Final ?? true, step.Quality ?? 1,
            step.Id, step.Purpose, step.QuestionId, step.PlanRevision);
    }
}
