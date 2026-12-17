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
    Console.WriteLine(JsonSerializer.Serialize(new { id, turn, @event = d.Event.ToString(), reason = d.Reason, globalCalls = model.GlobalCalls, localCalls = model.LocalCalls,
        globalOutcome = model.GlobalOutcome, localOutcome = model.LocalOutcome, globalConfidence = model.GlobalConfidence, localConfidence = model.LocalConfidence,
        asrLanguage = model.AsrLanguage, asrWords = model.AsrWords, asrQuality = model.AsrQuality }));
}

try
{
    if (args is ["selftest"]) return Checks.Run();
    if (args is not (["text", _] or ["batch", _] or ["wav", _, _, _] or ["wav-batch", _, _]))
    {
        Console.Error.WriteLine("Usage: SalesVoice selftest | text NEEDLE | batch NEEDLE | wav NEEDLE WHISTLE WAV | wav-batch NEEDLE WHISTLE");
        return 2;
    }
    using var models = new Models(args[1], args[0] is "wav" or "wav-batch" ? args[2] : null);
    if (args[0] == "text")
    {
        string line = Console.ReadLine() ?? "";
        Emit(models.Text(line, true, 1), models);
    }
    else if (args[0] == "wav") Emit(Audio(models, args[3], true), models);
    else
    {
        string? line;
        while ((line = Console.ReadLine()) != null)
        {
            if (line.Length > 8192) throw new InvalidDataException();
            using var doc = JsonDocument.Parse(line);
            var row = doc.RootElement;
            string? id = row.GetProperty("id").GetString();
            int turn = row.GetProperty("turn").GetInt32();
            if (!ValidId(id) || turn < 0) throw new InvalidDataException();
            bool final = row.GetProperty("final").GetBoolean();
            var slot = AnswerSlot.None;
            if (args[0] == "batch" && row.TryGetProperty("slot", out var property))
            {
                var name = property.GetString();
                if (!Enum.TryParse(name, out slot) || !Enum.IsDefined(slot) || slot.ToString() != name)
                    throw new InvalidDataException();
            }
            VoiceDecision result = args[0] == "batch"
                ? models.Text(row.GetProperty("text").GetString() ?? "", final, row.GetProperty("quality").GetDouble(), slot)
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
