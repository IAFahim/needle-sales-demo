using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using SalesVoice;

sealed class VoiceReader(string? needle, string? whistle, string? asrUrl) : IDisposable
{
    readonly Models? models = needle is null && whistle is null ? null : new(needle, whistle);
    public bool Qwen { get; } = needle is null;
    readonly object gate = new();
    readonly HttpClient http = new(new SocketsHttpHandler { AllowAutoRedirect = false, UseProxy = false })
    {
        Timeout = TimeSpan.FromSeconds(23), MaxResponseContentBufferSize = 65536
    };
    public bool HasAudio => whistle is not null;
    sealed record Remote(string Model, string Text, double? Quality);

    async Task<SpeechTranscript?> Transcribe(float[] audio, string name)
    {
        // Only server configuration can name a destination. Remote inference
        // always uses the loopback end of an owner-managed SSH tunnel.
        if (!Uri.TryCreate(asrUrl, UriKind.Absolute, out var url) || url.Scheme != "http" ||
            url.Host != "127.0.0.1" || url.UserInfo != "") return null;
        try
        {
            using var pcm = new ByteArrayContent(MemoryMarshal.AsBytes(audio.AsSpan()).ToArray());
            pcm.Headers.ContentType = new("application/octet-stream");
            using var response = await http.PostAsync(new Uri(url, "/asr/" + name), pcm);
            if (!response.IsSuccessStatusCode) return null;
            var result = await response.Content.ReadFromJsonAsync<Remote>();
            if (result is null || result.Model != name || result.Text is null) return null;
            if (string.IsNullOrWhiteSpace(result.Text))
                return new("", double.NaN, null, 0, "en", "no_english_speech");
            if (result.Quality is not (>= 0 and <= 1)) return null;
            return new(result.Text, result.Quality.Value, result.Quality, null, "en", null);
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException or IOException)
        {
            return null;
        }
    }

    public async Task<(string Text, VoiceDecision Decision, VoiceTrace Trace)> Read(
        string? typed, float[]? audio, AnswerSlot slot, string? recognizer)
    {
        var timer = Stopwatch.StartNew();
        var selected = recognizer switch
        {
            "cohere" => "Cohere Transcribe 2",
            "nano" => "Cohere Transcribe 2 Nano",
            "whisper" => "Whisper large-v3-turbo",
            _ => null
        };
        var remote = audio is not null && selected is not null ? await Transcribe(audio, recognizer!) : null;
        lock (gate)
        {
            bool cascade = typed is not null && recognizer is "cascade" or "cascade-cohere";
            var heard = audio is null ? null : remote ?? models!.Listen(audio, language: "en");
            var text = typed ?? heard?.Text ?? "";
            var decision = heard?.Failure is { } failure
                ? new VoiceDecision(VoiceEvent.Unclear, failure)
                : Qwen ? new VoiceDecision(VoiceEvent.Pending, "waiting_for_qwen")
                : models!.Classify(text, heard?.Quality ?? 1, slot, fromSpeech: audio is not null || cascade);
            var input = recognizer == "cascade-cohere" ? "Cohere Transcribe 2" : cascade ? "Qwen3-ASR 0.6B" : audio is null ? "Text" : remote is null ? "Whistle" : selected!;
            // An empty remote transcription bypasses the local models entirely.
            bool skipped = Qwen || heard?.Failure is not null;
            if (!skipped && models is null) throw new InvalidOperationException("Classifier unavailable.");
            return (text, decision, new VoiceTrace(input, heard?.Language, heard?.AsrQuality,
                decision.Event.ToString(), decision.Reason, decision.Number, skipped ? 0 : models!.GlobalCalls + models!.LocalCalls,
                skipped ? null : models!.GlobalOutcome, skipped ? null : models!.GlobalConfidence,
                skipped ? null : models!.LocalOutcome, skipped ? null : models!.LocalConfidence, timer.ElapsedMilliseconds,
                input == "Whistle" ? selected : null));
        }
    }

    public void Dispose()
    {
        http.Dispose();
        models?.Dispose();
    }
}

sealed record VoiceTrace(string Input, string? Language, double? AsrQuality, string Label, string Reason, int? Number,
    int ModelPasses, string? GlobalResult, double? GlobalConfidence, string? LocalResult, double? LocalConfidence,
    long Milliseconds, string? UnavailableRecognizer, string? Brain = null, bool CachedDecision = false,
    string? Interpreted = null, bool Corrected = false, string[]? Recalled = null);
