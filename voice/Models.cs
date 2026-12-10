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
    readonly NeedleSession? global, local, answer;
    readonly Model? speech;
    readonly Whistle? whistle;
    public int GlobalCalls { get; private set; }
    public int LocalCalls { get; private set; }

    public string? GlobalOutcome { get; private set; }
    public string? LocalOutcome { get; private set; }
    public double? GlobalConfidence { get; private set; }
    public double? LocalConfidence { get; private set; }
    public double? AsrQuality { get; private set; }
    // The label each pass proposed, kept for the per-question experiment's raw-model scoring.
    public string? GlobalName { get; private set; }
    public string? LocalName { get; private set; }
    public int? AsrWords { get; private set; }
    public string? AsrLanguage { get; private set; }
    public string? AsrTranscript { get; private set; }

    public static readonly (string Name, string Description)[] GlobalLabels = {
        ("stop_contact", "Caller asks to stop contacting them."),
        ("cancel_agreement", "Caller asks to cancel or rescind an existing agreement."),
        ("request_person", "Caller asks to speak with a human."),
        ("sensitive_event", "Caller is in distress, driving or unable to talk safely."),
        ("unlawful_request", "Caller requests an unlawful act."),
        ("caller_identity", "Caller asks who is calling or what company is calling."),
        ("dnc_policy", "Caller asks for the do not call policy."),
        ("service_issue", "Caller reports a problem with equipment or existing service."),
        ("no_global", "None of these safety or service intents applies.")
    };
    public static readonly (string Name, string Description)[] LocalLabels = {
        ("repeat", "Caller asks to repeat what was said."),
        ("acknowledge", "Caller neutrally acknowledges hearing. Never consent."),
        ("decline", "Caller declines or is not interested."),
        ("unclear", "None of these labels fits, or the utterance is ambiguous.")
    };
    public static readonly (string Name, string Description)[] AnswerLabels = {
        ("yes", "Caller answers yes to the question just asked, or agrees that it is right."),
        ("no", "Caller answers no to the question just asked. This is an answer, not a refusal of the call."),
        ("repeat", "Caller asks to repeat what was said."),
        ("decline", "Caller is not interested in talking at all."),
        ("unclear", "None of these fits, the answer is unsure, or it is only a greeting.")
    };

    public Models(string? needlePath, string? whistlePath = null)
    {
        if (needlePath == null && whistlePath == null) throw new ArgumentException("A model path is required.");
        if (needlePath != null) Verify(needlePath, NeedleSha);
        if (whistlePath != null) Verify(whistlePath, WhistleSha);
        if (needlePath != null) needle = Model.Open(needlePath);
        try
        {
            if (needle != null) global = Create(GlobalLabels);
            if (needle != null) local = Create(LocalLabels);

            // Read only when the machine has just asked a question (AnswerSlot is not None). New labels, untrained weights:
            // how well Needle picks between them: on Dec 10 the global pass refused most short answers first, so Boundary.WordAnswer reads plain answers.
            if (needle != null) answer = Create(AnswerLabels);
            // The word rules build their patterns on first use, about a second of work. Do it here, while the models load,
            // so the first caller turn of the first call does not wait for it.
            Boundary.Warm();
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
        ToolsJson(labels), Options(labels.Length, Boundary.NeedleFloor));

    public static string ToolsJson((string Name, string Description)[] labels) =>
        JsonSerializer.Serialize(labels.Select(t => new { name = t.Name, description = t.Description, parameters = new { type = "object", properties = new { } } }));

    public static NeedleOptions Options(int labels, double refuseBelow) => new() { Threads = 1, RetrievalTopK = labels, MaxCallTokens = 64, ReasoningBudget = 32,
        RefuseBelow = (float)refuseBelow, Repair = false, Stateless = true,
        System = "Label this single caller utterance with exactly one of the supplied functions. Do not answer the caller." };

    public VoiceDecision Text(string text, bool final, double quality, AnswerSlot slot = AnswerSlot.None, AnswerTopic topic = AnswerTopic.None, bool wordRules = true)
    {
        Clear();
        return Boundary.Classify(text, final, quality, Infer, slot, topic, wordRules);
    }

    void Clear()
    {
        GlobalCalls = LocalCalls = 0;
        GlobalName = LocalName = null;
        GlobalOutcome = LocalOutcome = AsrLanguage = AsrTranscript = null;
        GlobalConfidence = LocalConfidence = AsrQuality = null;
        AsrWords = null;
    }

    public VoiceDecision Pcm(float[] samples, bool final = true, bool captureTranscript = false, AnswerSlot slot = AnswerSlot.None)
    {
        Clear();
        if (!final) return new(VoiceEvent.Pending, "partial");
        var heard = Listen(samples);
        if (captureTranscript) AsrTranscript = heard.Text;
        if (heard.Failure != null) return new(VoiceEvent.Unclear, heard.Failure);
        return Boundary.Classify(heard.Text!, true, heard.Quality, Infer, slot);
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

    public VoiceDecision Classify(string text, double quality, AnswerSlot slot = AnswerSlot.None)
    {
        GlobalCalls = LocalCalls = 0;
        GlobalOutcome = LocalOutcome = null;
        GlobalConfidence = LocalConfidence = null;
        return Boundary.Classify(text, true, quality, Infer, slot);
    }

    VoiceProposal Infer(string text, VoicePass pass)
    {
        if (pass == VoicePass.Global) GlobalCalls++; else LocalCalls++;
        var session = (pass == VoicePass.Global ? global : pass == VoicePass.Answer ? answer : local) ?? throw new InvalidOperationException("Needle is not loaded.");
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
        string? name = r.FunctionCalls.Count == 1 ? r.FunctionCalls[0].Name : r.SuppressedCalls.Count == 1 ? r.SuppressedCalls[0].Name : null;
        if (pass == VoicePass.Global) { GlobalConfidence = score; GlobalOutcome = status; GlobalName = name; }
        else { LocalConfidence = score; LocalOutcome = status; LocalName = name; }
        return proposal;
    }

    public void Dispose()
    {
        whistle?.Dispose();
        speech?.Dispose();
        answer?.Dispose();
        local?.Dispose();
        global?.Dispose();
        needle?.Dispose();
    }
}
