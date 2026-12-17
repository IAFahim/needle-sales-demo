using System.Diagnostics;
using SalesVoice;

sealed class VoiceReader(string needle, string? whistle) : IDisposable
{
    readonly Models models = new(needle, whistle);
    readonly object gate = new();
    public bool HasAudio => whistle is not null;

    public (string Text, VoiceDecision Decision, VoiceTrace Trace) Read(string? typed, float[]? audio, AnswerSlot slot)
    {
        lock (gate)
        {
            var timer = Stopwatch.StartNew();
            // The simulation is in English. Auto-detection on a short answer can switch languages.
            var heard = audio is null ? null : models.Listen(audio, language: "en");
            var text = typed ?? heard?.Text ?? "";
            var decision = heard?.Failure is { } failure
                ? new VoiceDecision(VoiceEvent.Unclear, failure)
                : models.Classify(text, heard?.Quality ?? 1, slot, fromSpeech: audio is not null);
            return (text, decision, new VoiceTrace(audio is null ? "Text" : "Whistle", heard?.Language, heard?.AsrQuality,
                decision.Event.ToString(), decision.Reason, decision.Number, models.GlobalCalls + models.LocalCalls,
                models.GlobalOutcome, models.GlobalConfidence, models.LocalOutcome, models.LocalConfidence, timer.ElapsedMilliseconds));
        }
    }

    public void Dispose() => models.Dispose();
}

sealed record VoiceTrace(string Input, string? Language, double? AsrQuality, string Label, string Reason, int? Number,
    int ModelPasses, string? GlobalResult, double? GlobalConfidence, string? LocalResult, double? LocalConfidence, long Milliseconds);
