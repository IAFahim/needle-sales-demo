using System.Text;
using System.Text.Json;
using Needle;
using SalesVoice;

static bool ValidId(string? id) => id is { Length: > 0 and <= 100 } && id.All(c => char.IsAsciiLetterOrDigit(c) || "._:/-".Contains(c));

static VoiceDecision Audio(Models models, string path, bool final)
{
    if (!final) return models.Text("", false, 0);
    return models.Pcm(WavInput.Read(path));
}

static void Emit(VoiceDecision d, Models model, string? id = null, int turn = 0)
{
    Console.WriteLine(JsonSerializer.Serialize(new { id, turn, @event = d.Event.ToString(), reason = d.Reason, number = d.Number, globalCalls = model.GlobalCalls, localCalls = model.LocalCalls,
        globalOutcome = model.GlobalOutcome, localOutcome = model.LocalOutcome, globalConfidence = model.GlobalConfidence, localConfidence = model.LocalConfidence,
        asrLanguage = model.AsrLanguage, asrWords = model.AsrWords, asrQuality = model.AsrQuality }));
}

try
{
    if (args is ["selftest"]) return Checks.Run();
    if (args.Length >= 4 && args[0] == "experiment")
    {
        string? Flag(string name) { int at = Array.IndexOf(args, name); return at > 0 && at + 1 < args.Length ? args[at + 1] : null; }
        var floors = Flag("--floors")?.Split(',').Select(f => double.Parse(f, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
        var headRows = Flag("--head-rows") is string rows ? int.Parse(rows, System.Globalization.CultureInfo.InvariantCulture) : 0;
        return SalesVoice.Experiment.Runner.RunAll(args[1], args[2] == "-" ? SalesVoice.Experiment.Runner.AllArms : args[2].Split(','), args[3], Flag("--llama"), floors, Flag("--head-dump"), headRows, Flag("--calibration"));
    }
    if (args is not (["text", _] or ["batch", _] or ["wav", _, _, _] or ["wav-batch", _, _]))
    {
        Console.Error.WriteLine("Usage: SalesVoice selftest | text NEEDLE | batch NEEDLE | wav NEEDLE WHISTLE WAV | wav-batch NEEDLE WHISTLE");
        return 2;
    }
    using var models = new Models(args[1], args[0] is "wav" or "wav-batch" ? args[2] : null);
    if (args[0] == "wav")
    {
        Emit(Audio(models, args[3], true), models);
        return 0;
    }
    using var input = new StreamReader(Console.OpenStandardInput(), Encoding.UTF8);
    if (args[0] == "text")
    {
        string line = input.ReadLine() ?? "";
        Emit(models.Text(line, true, 1), models);
    }
    else
    {
        string? line;
        while ((line = input.ReadLine()) != null)
        {
            if (line.Length > 8192) throw new InvalidDataException();
            using var doc = JsonDocument.Parse(line);
            var row = doc.RootElement;
            string? id = row.GetProperty("id").GetString();
            int turn = row.GetProperty("turn").GetInt32();
            if (!ValidId(id) || turn < 0) throw new InvalidDataException();
            bool final = row.GetProperty("final").GetBoolean();
            // Optional "slot": the question just asked (AnswerSlot name, for example "YesNo" or "Dollars"). Absent means None.
            AnswerSlot slot = row.TryGetProperty("slot", out var s) ? Enum.Parse<AnswerSlot>(s.GetString() ?? "None") : AnswerSlot.None;
            VoiceDecision result = args[0] == "batch"
                ? models.Text(row.GetProperty("text").GetString() ?? "", final, row.GetProperty("quality").GetDouble(), slot,
                    row.TryGetProperty("question", out var q) ? Topics.Parse(q.GetString()) : AnswerTopic.None)
                : Audio(models, row.GetProperty("path").GetString() ?? "", final);
            Emit(result, models, id, turn);
        }
    }
    return 0;
}
catch (Exception e) when (e is not OutOfMemoryException)
{
    Console.Error.WriteLine($"Input or inference failed ({e.GetType().Name}). No effect was performed.");
    return 2;
}
