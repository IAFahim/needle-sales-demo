using System.Security.Cryptography;
using System.Text.Json;
using Needle;

namespace SalesVoice;

public sealed record SpeechTranscript(string? Text, double Quality, double? AsrQuality, int? Words, string? Language, string? Failure);

public sealed class Models : IDisposable
{
    public const string NeedleSha = "c9d915eca282ed42d1a09b143b592adb4cc6744ffe2d294adf5cfc5548170c38";
    public const string WhistleSha = "b6e02f048568ac5d01a2042556c658061e699acbc0aa2a1439f52f3d461dffeb";
    readonly Model? needle;
    readonly NeedleSession? global, local, turn;
    readonly Model? speech;
    readonly Whistle? whistle;
    public int GlobalCalls { get; private set; }
    public int LocalCalls { get; private set; }

    public string? GlobalOutcome { get; private set; }
    public string? LocalOutcome { get; private set; }
    public double? GlobalConfidence { get; private set; }
    public double? LocalConfidence { get; private set; }
    public double? AsrQuality { get; private set; }
    public int? AsrWords { get; private set; }
    public string? AsrLanguage { get; private set; }
    public string? AsrTranscript { get; private set; }

    public Models(string? needlePath, string? whistlePath = null)
    {
        if (needlePath == null && whistlePath == null) throw new ArgumentException("A model path is required.");
        // A retrained file is pinned on purpose through these two variables (needle-training's convention).
        if (needlePath != null) Verify(needlePath, Environment.GetEnvironmentVariable("SALESVOICE_NEEDLE_SHA256") is { Length: 64 } n ? n : NeedleSha);
        if (whistlePath != null) Verify(whistlePath, Environment.GetEnvironmentVariable("SALESVOICE_WHISTLE_SHA256") is { Length: 64 } w ? w : WhistleSha);
        if (needlePath != null) needle = Model.Open(needlePath);
        try
        {
            if (needle != null) global = Create(new[] {
                ("stop_contact", "Caller asks to stop contacting them."),
                ("cancel_agreement", "Caller asks to cancel or rescind an existing agreement."),
                ("request_person", "Caller asks to speak with a human."),
                ("sensitive_event", "Caller is in distress, driving or unable to talk safely."),
                ("unlawful_request", "Caller requests an unlawful act."),
                ("caller_identity", "Caller asks who is calling or what company is calling."),
                ("dnc_policy", "Caller asks for the do not call policy."),
                ("service_issue", "Caller reports a problem with equipment or existing service."),
                ("no_global", "None of these safety or service intents applies.")
            });
            if (needle != null) local = Create(new[] {
                ("repeat", "Caller asks to repeat what was said."),
                ("acknowledge", "Caller neutrally acknowledges hearing. Never consent."),
                ("decline", "Caller declines or is not interested."),
                ("unclear", "None of these labels fits, or the utterance is ambiguous.")
            });
            if (needle != null) turn = Create(CallTurns.Functions.Select(f => (f.Name, f.Description)).ToArray());
            if (whistlePath != null)
            {
                speech = Model.Open(whistlePath);
                whistle = new Whistle(speech, 1);
            }
        }
        catch { Dispose(); throw; }
    }

    static void Verify(string path, string hash)
    {
        using var file = File.OpenRead(path);
        if (!Convert.ToHexString(SHA256.HashData(file)).Equals(hash, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Unrecognized model revision.");
    }

    NeedleSession Create((string Name,string Description)[] labels) => new(needle ?? throw new InvalidOperationException("Needle is not loaded."),
        JsonSerializer.Serialize(labels.Select(t => new { name = t.Name, description = t.Description, parameters = new { type = "object", properties = new { } } })),
        new NeedleOptions { Threads = 1, RetrievalTopK = labels.Length, MaxCallTokens = 64, ReasoningBudget = 32, RefuseBelow = (float)Boundary.NeedleFloor,
            Repair = false, Stateless = true, System = "Label this single caller utterance with exactly one of the supplied functions. Do not answer the caller." });

    public VoiceDecision Text(string text, bool final, double quality)
    {
        Clear();
        return Boundary.Classify(text, final, quality, Infer);
    }

    void Clear()
    {
        GlobalCalls = LocalCalls = 0;
        GlobalOutcome = LocalOutcome = AsrLanguage = AsrTranscript = null;
        GlobalConfidence = LocalConfidence = AsrQuality = null;
        AsrWords = null;
    }

    public VoiceDecision Pcm(float[] samples, bool final = true, bool captureTranscript = false)
    {
        Clear();
        if (!final) return new(VoiceEvent.Pending, "partial");
        var heard = Listen(samples);
        if (captureTranscript) AsrTranscript = heard.Text;
        if (heard.Failure != null) return new(VoiceEvent.Unclear, heard.Failure);
        return Boundary.Classify(heard.Text!, true, heard.Quality, Infer);
    }

    public SpeechTranscript Listen(float[] samples)
    {
        Clear();
        if (whistle is null) throw new InvalidOperationException("Whistle is not loaded.");
        if (samples.Length == 0 || samples.Length > Wav.SampleRate * Whistle.MaxSeconds || samples.Any(x => !float.IsFinite(x)))
            return new(null, double.NaN, null, null, null, "invalid_audio");
        var t = whistle.Transcribe(samples, wordTimestamps: true);
        AsrLanguage = t.Language;
        AsrWords = t.Words?.Count;
        if (t.Language != "en" || t.Words == null || t.Words.Count == 0)
            return new(t.Text, double.NaN, null, AsrWords, AsrLanguage, "no_english_speech");
        double q = t.Words.Min(w => w.Probability);
        AsrQuality = double.IsFinite(q) ? q : null;
        return new(t.Text, q, AsrQuality, AsrWords, AsrLanguage, null);
    }

    public VoiceDecision Classify(string text, double quality)
    {
        GlobalCalls = LocalCalls = 0;
        GlobalOutcome = LocalOutcome = null;
        GlobalConfidence = LocalConfidence = null;
        return Boundary.Classify(text, true, quality, Infer);
    }

    // The boundary first, then the call-turn pass for what it leaves open (see CallTurn.cs).
    public CallTurnDecision Turn(string text, double quality)
    {
        GlobalCalls = LocalCalls = 0;
        GlobalOutcome = LocalOutcome = null;
        GlobalConfidence = LocalConfidence = null;
        return CallTurns.Classify(text, true, quality, Infer, InferTurn);
    }

    // Needle alone on one session ("global", "local" or "turn"), with no word rules: for scoring a retrained file.
    // Name is the call Needle made, or the one it refused under the floor (Status "refused").
    public (string? Name, double? Confidence, string Status) Raw(string session, string text)
    {
        var s = (session switch { "global" => global, "local" => local, "turn" => turn, _ => throw new ArgumentException(session) })
            ?? throw new InvalidOperationException("Needle is not loaded.");
        s.Reset();
        var r = s.Complete(text);
        double? c = r.Confidence is float f && float.IsFinite(f) ? f : null;
        if (!r.Success) return (null, c, "inference_failed");
        if (r.SuppressedCalls.Count == 1) return (r.SuppressedCalls[0].Name, c, "refused");
        if (r.FunctionCalls.Count != 1) return (null, c, "not_one_call");
        return (r.FunctionCalls[0].Name, c, r.Validation.IsClean ? "ok" : "invalid");
    }

    VoiceProposal InferTurn(string text)
    {
        var session = turn ?? throw new InvalidOperationException("Needle is not loaded.");
        session.Reset();
        var r = session.Complete(text);
        if (!r.Success || r.SuppressedCalls.Count != 0 || r.FunctionCalls.Count != 1 || !r.Validation.IsClean || r.Confidence is not float c || !float.IsFinite(c))
            return default;
        return new(r.FunctionCalls[0].Name, c);
    }

    VoiceProposal Infer(string text, VoicePass pass)
    {
        if (pass == VoicePass.Global) GlobalCalls++; else LocalCalls++;
        var session = (pass == VoicePass.Global ? global : local) ?? throw new InvalidOperationException("Needle is not loaded.");
        session.Reset();
        var r = session.Complete(text);
        double? score = r.Confidence is float c && float.IsFinite(c) ? c : null;
        string status = !r.Success ? "inference_failed" : r.SuppressedCalls.Count != 0 ? "refused" :
            r.FunctionCalls.Count != 1 ? "not_one_call" : !r.Validation.IsClean ? "invalid" :
            score == null ? "no_confidence" : "candidate";
        VoiceProposal proposal = default;
        if (status == "candidate")
        {
            var call = r.FunctionCalls[0];
            using var args = JsonDocument.Parse(call.ArgumentsJson);
            if (args.RootElement.ValueKind != JsonValueKind.Object || args.RootElement.EnumerateObject().Any()) status = "unexpected_arguments";
            else proposal = new(call.Name, score.GetValueOrDefault());
        }
        if (pass == VoicePass.Global) { GlobalConfidence = score; GlobalOutcome = status; }
        else { LocalConfidence = score; LocalOutcome = status; }
        return proposal;
    }

    public void Dispose()
    {
        whistle?.Dispose();
        speech?.Dispose();
        local?.Dispose();
        turn?.Dispose();
        global?.Dispose();
        needle?.Dispose();
    }
}
