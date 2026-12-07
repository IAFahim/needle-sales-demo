using System.Diagnostics;
using System.Text.Json;
using SalesScenario;
using SalesVoice;

if (args is ["checks", var root])
{
    Console.WriteLine(JsonSerializer.Serialize(new { candidateChecks = CandidateMindChecks.Run(root) }));
    return 0;
}
if (args is ["baselines", var input, var output, var modelPath])
{
    var model = CandidateMind.Load(modelPath);
    using var writer = new StreamWriter(output);
    foreach (string line in File.ReadLines(input))
    {
        if (line.Length == 0) continue;
        using var doc = JsonDocument.Parse(line);
        var r = doc.RootElement;
        string id = r.GetProperty("id").GetString(), text = r.GetProperty("text").GetString();
        string purpose = r.TryGetProperty("purpose", out var p) ? p.GetString() : "none";
        var deterministic = Lane(text, purpose, (_, _) => default);
        var behind = Lane(text, purpose, (t, pass) => model.Propose(t, pass, purpose));
        var direct = model.Classify(text, purpose);
        writer.WriteLine(JsonSerializer.Serialize(new
        {
            id,
            deterministic = new { intent = deterministic.Intent, abstained = deterministic.Intent == "unclear", reason = deterministic.Reason },
            candidateBehindBoundary = new { intent = behind.Intent, abstained = behind.Intent == "unclear", reason = behind.Reason },
            candidateCs = new { intent = direct.Intent, abstained = direct.Abstained, reason = direct.Reason }
        }));
    }
    return 0;
}
if (args is ["latency", var latencyModel, var latencyInput])
{
    var sw = Stopwatch.StartNew();
    var model = CandidateMind.Load(latencyModel);
    double loadMs = sw.Elapsed.TotalMilliseconds;
    var rows = File.ReadLines(latencyInput).Where(l => l.Length > 0).Select(l =>
    {
        using var doc = JsonDocument.Parse(l);
        return (doc.RootElement.GetProperty("text").GetString(), doc.RootElement.GetProperty("purpose").GetString());
    }).ToArray();
    foreach (var (t, p) in rows) model.Classify(t, p);
    const int rounds = 50;
    long allocated = GC.GetAllocatedBytesForCurrentThread();
    sw.Restart();
    for (int i = 0; i < rounds; ++i)
        foreach (var (t, p) in rows) model.Classify(t, p);
    double totalUs = sw.Elapsed.TotalMilliseconds * 1000;
    allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
    var each = new double[rows.Length];
    for (int i = 0; i < rows.Length; ++i)
    {
        long t0 = Stopwatch.GetTimestamp();
        for (int k = 0; k < 20; ++k) model.Classify(rows[i].Item1, rows[i].Item2);
        each[i] = Stopwatch.GetElapsedTime(t0).TotalMicroseconds / 20;
    }
    Array.Sort(each);
    Console.WriteLine(JsonSerializer.Serialize(new
    {
        loadMs = Math.Round(loadMs, 2), utterances = rows.Length * rounds, meanMicroseconds = Math.Round(totalUs / (rows.Length * rounds), 2),
        p50Microseconds = Math.Round(each[each.Length / 2], 2), p99Microseconds = Math.Round(each[(int)(each.Length * 0.99)], 2),
        maxMicroseconds = Math.Round(each[^1], 2), allocatedBytesPerUtterance = (double)allocated / (rows.Length * rounds),
        modelBytes = model.Bytes, model.Buckets
    }));
    return 0;
}
Console.Error.WriteLine("CandidateRunner checks <repo> | baselines <in.jsonl> <out.jsonl> <model> | latency <model> <in.jsonl>");
return 2;

static (string Intent, string Reason) Lane(string text, string purpose, Func<string, VoicePass, VoiceProposal> infer)
{
    var voice = Boundary.Classify(text, true, 1.0, infer);
    if (voice.Event == VoiceEvent.Stop) return ("stop_contact", voice.Reason);
    if (InquiryProbe.Observe(text, final: true).Urgent) return ("active_hazard", "urgent_inquiry");
    if (voice.Event == VoiceEvent.Unclear && (!voice.RequiresSafetyReview || voice.Reason == "ambiguous_context") &&
        purpose != "callback" && CalendarProbe.Observe(text, true, null).Kind == "CallbackRequest")
        return ("callback_request", "calendar_callback");
    string intent = voice.Event switch
    {
        VoiceEvent.Cancel => "cancel_agreement",
        VoiceEvent.Human => "request_person",
        VoiceEvent.IdentityQuestion => "caller_identity",
        VoiceEvent.DncPolicy => "dnc_policy",
        VoiceEvent.ServiceIssue => "service_issue",
        VoiceEvent.Sensitive => "sensitive_event",
        VoiceEvent.Unlawful => "unlawful_request",
        VoiceEvent.Repeat => "repeat",
        VoiceEvent.Acknowledge => "acknowledge",
        VoiceEvent.Decline => "decline",
        _ => "unclear"
    };
    return (intent, voice.Reason);
}
