using System.Reflection;
using System.Text;
using System.Text.Json;
using SalesVoice;
using SalesVoice.Experiment;

Console.InputEncoding = Encoding.UTF8;
Console.OutputEncoding = new UTF8Encoding(false);
var guard = typeof(Boundary).GetMethod("Guard", BindingFlags.Static | BindingFlags.NonPublic)
    ?? throw new InvalidOperationException("Expected the pinned SalesVoice Guard method.");

while (Console.ReadLine() is string line)
{
    if (string.IsNullOrWhiteSpace(line)) continue;
    using var document = JsonDocument.Parse(line);
    var row = document.RootElement;
    var id = row.GetProperty("id").GetString()!;
    var question = QuestionSets.Get(row.GetProperty("q").GetString()!);
    var text = row.GetProperty("text").GetString()!;
    object?[] call = { text, true, 1d, question.Slot, null, null, null, null, true };
    var decision = (VoiceDecision?)guard.Invoke(null, call);
    Console.WriteLine(JsonSerializer.Serialize(new
    {
        id,
        guard = decision?.Reason,
        modelText = decision.HasValue ? null : (string?)call[6],
    }));
}
