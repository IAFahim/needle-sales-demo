#nullable enable
using System.Buffers;
using System.Security.Cryptography;
using System.Text.Json;
using SalesVoice;

namespace SalesScenario;

public readonly record struct CandidateDecision(string Intent, string Top, double Confidence, bool Abstained, string Reason);

public sealed class CandidateMind
{
    public const string Format = "candidate-mind-v3";
    public const int MaxChars = 512;
    public const string NoCall = "unclear";
    public static readonly string[] Labels = { "stop_contact", "cancel_agreement", "request_person", "sensitive_event",
        "active_hazard", "unlawful_request", "caller_identity", "dnc_policy", "service_issue", "callback_request", "repeat",
        "acknowledge", "decline", "unclear" };
    public static readonly string[] Purposes = { "none", "battery_inspection", "full_assessment", "callback" };
    static readonly int[] ProtectedIndexes = { 0, 4, 3 };
    static readonly string[] GlobalLabels = { "stop_contact", "cancel_agreement", "request_person", "sensitive_event",
        "unlawful_request", "caller_identity", "dnc_policy", "service_issue" };
    static readonly string[] LocalLabels = { "repeat", "acknowledge", "decline" };
    static readonly Dictionary<string, CandidateMind> Loaded = new(StringComparer.Ordinal);
    static readonly object Gate = new();
    const uint Offset = 0x811C9DC5, Prime = 0x01000193;
    const int StackBuckets = 4096;

    readonly short[] weights;
    readonly int[] bias;
    readonly int mask;
    readonly double scale;
    readonly string[] cueWords;
    readonly string[] cueFirst, cueSecond;
    readonly string[] endWords;
    readonly string[] endFirst, endSecond;

    public string Sha256 { get; }
    public int Buckets { get; }
    public double Threshold { get; }
    public double Guard { get; }
    public double StopThreshold { get; }
    public double EndGuard { get; }
    public long Bytes { get; }

    CandidateMind(short[] weights, int[] bias, int buckets, double scale, double threshold, double guard, double stopThreshold,
        double endGuard, string[] cueWords, string[] cueFirst, string[] cueSecond, string[] endWords, string[] endFirst,
        string[] endSecond, string sha, long bytes)
    {
        this.endWords = endWords;
        this.endFirst = endFirst;
        this.endSecond = endSecond;
        this.cueWords = cueWords;
        this.cueFirst = cueFirst;
        this.cueSecond = cueSecond;
        this.weights = weights;
        this.bias = bias;
        Buckets = buckets;
        mask = buckets - 1;
        this.scale = scale;
        Threshold = threshold;
        Guard = guard;
        StopThreshold = stopThreshold;
        EndGuard = endGuard;
        Sha256 = sha;
        Bytes = bytes;
    }

    public static CandidateDecision Classify(string modelPath, string? text, string? purpose)
    {
        CandidateMind model;
        string key = Path.GetFullPath(modelPath);
        lock (Gate)
        {
            if (!Loaded.TryGetValue(key, out model!))
            {
                model = Load(key);
                Loaded[key] = model;
            }
        }
        return model.Classify(text, purpose);
    }

    public static CandidateMind Load(string path, string? expectedSha256 = null)
    {
        var info = new FileInfo(path);
        if (info.Length > 16 * 1024 * 1024) throw new InvalidDataException("Candidate model exceeds 16 MiB.");
        return Parse(File.ReadAllBytes(path), expectedSha256);
    }

    internal static CandidateMind Parse(byte[] bytes, string? expectedSha256 = null)
    {
        if (bytes.Length > 16 * 1024 * 1024) throw new InvalidDataException("Candidate model exceeds 16 MiB.");
        string sha = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        if (expectedSha256 != null && !sha.Equals(expectedSha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Unrecognized candidate model revision.");
        using var doc = JsonDocument.Parse(bytes);
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object || root.GetProperty("format").GetString() != Format)
            throw new InvalidDataException("Unsupported candidate model format.");
        if (!Same(root.GetProperty("labels"), Labels) || !Same(root.GetProperty("purposes"), Purposes))
            throw new InvalidDataException("Candidate model labels or purposes do not match.");
        int buckets = root.GetProperty("buckets").GetInt32();
        if (buckets < 2 || buckets > 1 << 20 || (buckets & (buckets - 1)) != 0)
            throw new InvalidDataException("Candidate model bucket count must be a power of two.");
        double scale = root.GetProperty("scale").GetDouble(), threshold = root.GetProperty("threshold").GetDouble(),
            guard = root.GetProperty("guard").GetDouble(), stopThreshold = root.GetProperty("stop_threshold").GetDouble(),
            endGuard = root.GetProperty("end_guard").GetDouble();
        if (!double.IsFinite(scale) || scale <= 0 || !double.IsFinite(threshold) || threshold is < 0 or > 1 ||
            !double.IsFinite(guard) || guard < 0 || !double.IsFinite(stopThreshold) || stopThreshold is < 0 or > 1 ||
            !double.IsFinite(endGuard) || endGuard < 0)
            throw new InvalidDataException("Candidate model calibration is invalid.");
        var biasElement = root.GetProperty("bias");
        if (biasElement.GetArrayLength() != Labels.Length) throw new InvalidDataException("Candidate model bias has the wrong size.");
        var bias = new int[Labels.Length];
        int i = 0;
        foreach (var b in biasElement.EnumerateArray()) bias[i++] = b.GetInt32();
        byte[] raw = Convert.FromBase64String(root.GetProperty("weights").GetString() ?? "");
        if (raw.Length != 2L * buckets * Labels.Length) throw new InvalidDataException("Candidate model weights have the wrong size.");
        var weights = new short[buckets * Labels.Length];
        for (int j = 0; j < weights.Length; ++j) weights[j] = (short)(raw[2 * j] | raw[2 * j + 1] << 8);
        var cueWords = root.GetProperty("cue_words").EnumerateArray().Select(e => Token(e, false)).ToArray();
        var pairs = Pairs(root.GetProperty("cue_pairs"), false);
        var endWords = root.GetProperty("end_cue_words").EnumerateArray().Select(e => Token(e, true)).ToArray();
        var endPairs = Pairs(root.GetProperty("end_cue_pairs"), true);
        return new CandidateMind(weights, bias, buckets, scale, threshold, guard, stopThreshold, endGuard, cueWords,
            pairs.Select(p => p.Item1).ToArray(), pairs.Select(p => p.Item2).ToArray(), endWords,
            endPairs.Select(p => p.Item1).ToArray(), endPairs.Select(p => p.Item2).ToArray(), sha, bytes.Length);
    }

    static (string, string)[] Pairs(JsonElement element, bool question) => element.EnumerateArray().Select(p =>
    {
        if (p.GetArrayLength() != 2) throw new InvalidDataException("Candidate model cue pair must have two tokens.");
        return (Token(p[0], question), Token(p[1], question));
    }).ToArray();

    static string Token(JsonElement element, bool question)
    {
        string value = element.GetString() ?? "";
        if (question && value == "?") return value;
        if (value.Length == 0 || value.Any(c => c is not (>= 'a' and <= 'z' or >= '0' and <= '9' or '\'')))
            throw new InvalidDataException("Candidate model cue must be one normalized token.");
        return value;
    }

    static bool Same(JsonElement element, string[] expected)
    {
        if (element.ValueKind != JsonValueKind.Array || element.GetArrayLength() != expected.Length) return false;
        int i = 0;
        foreach (var e in element.EnumerateArray())
            if (e.GetString() != expected[i++]) return false;
        return true;
    }

    public static int PurposeIndex(string? purpose)
    {
        if (purpose is null) return 0;
        int index = Array.IndexOf(Purposes, purpose);
        if (index < 0) throw new ArgumentException("Unknown question purpose: " + purpose);
        return index;
    }

    public CandidateDecision Classify(string? text, string? purpose)
    {
        string p = Purposes[PurposeIndex(purpose)];
        if (string.IsNullOrEmpty(text) || text.Length > MaxChars) return new(NoCall, NoCall, 0, true, "unusable");
        Span<char> line = stackalloc char[MaxChars * 3 + 2];
        Span<int> starts = stackalloc int[MaxChars + 1];
        Span<int> lengths = stackalloc int[MaxChars + 1];
        int length = Normalize(text, line, starts, lengths, out int tokens);
        if (tokens == 0) return new(NoCall, NoCall, 0, true, "unusable");
        int count = 2 + 2 * tokens + (tokens + 1) + tokens;
        for (int n = 3; n <= 5; ++n) count += Math.Max(0, length - n + 1);
        int[]? rented = count > StackBuckets ? ArrayPool<int>.Shared.Rent(count) : null;
        Span<int> found = rented ?? stackalloc int[StackBuckets];
        try
        {
            int filled = Features(line[..length], starts, lengths, tokens, p, found);
            var used = found[..filled];
            used.Sort();
            return Decide(used, line[..length], starts, lengths, tokens);
        }
        finally
        {
            if (rented != null) ArrayPool<int>.Shared.Return(rented);
        }
    }

    public VoiceProposal Propose(string text, VoicePass pass, string? purpose = null)
    {
        var d = Classify(text, purpose);
        if (d.Abstained) return default;
        if (pass == VoicePass.Global)
            return new(Array.IndexOf(GlobalLabels, d.Intent) >= 0 ? d.Intent : "no_global", d.Confidence);
        return new(Array.IndexOf(LocalLabels, d.Intent) >= 0 ? d.Intent : NoCall, d.Confidence);
    }

    static int Normalize(string text, Span<char> line, Span<int> starts, Span<int> lengths, out int tokens)
    {
        int at = 0, current = -1;
        tokens = 0;
        line[at++] = ' ';
        foreach (char raw in text)
        {
            char c = raw is '’' or '‘' or '`' ? '\'' : raw;
            if (c is >= 'A' and <= 'Z') c = (char)(c + 32);
            if (c is >= 'a' and <= 'z' or >= '0' and <= '9' or '\'')
            {
                if (current < 0)
                {
                    current = at;
                    starts[tokens] = at;
                }
                line[at++] = c;
            }
            else
            {
                Close(line, ref at, ref current, starts, lengths, ref tokens);
                if (c is '"' or '“' or '”' or '?')
                {
                    starts[tokens] = at;
                    line[at++] = c == '?' ? '?' : '"';
                    lengths[tokens++] = 1;
                    line[at++] = ' ';
                }
            }
        }
        Close(line, ref at, ref current, starts, lengths, ref tokens);
        return JoinLetters(line, starts, lengths, ref tokens);
    }

    static bool Letter(ReadOnlySpan<char> line, ReadOnlySpan<int> starts, ReadOnlySpan<int> lengths, int index) =>
        lengths[index] == 1 && line[starts[index]] is >= 'a' and <= 'z';

    static int JoinLetters(Span<char> line, Span<int> starts, Span<int> lengths, ref int tokens)
    {
        int write = 1, kept = 0, i = 0;
        while (i < tokens)
        {
            int j = i;
            while (j < tokens && Letter(line, starts, lengths, j)) ++j;
            int start = write;
            if (j - i >= 3)
            {
                for (int k = i; k < j; ++k) line[write++] = line[starts[k]];
                i = j;
            }
            else
            {
                int from = starts[i], length = lengths[i];
                for (int k = 0; k < length; ++k) line[write++] = line[from + k];
                ++i;
            }
            starts[kept] = start;
            lengths[kept++] = write - start;
            line[write++] = ' ';
        }
        tokens = kept;
        return write;
    }

    static void Close(Span<char> line, ref int at, ref int current, Span<int> starts, Span<int> lengths, ref int tokens)
    {
        if (current < 0) return;
        lengths[tokens++] = at - current;
        line[at++] = ' ';
        current = -1;
    }

    static uint Mix(uint h, ReadOnlySpan<char> s)
    {
        foreach (char c in s) h = (h ^ (byte)c) * Prime;
        return h;
    }

    static uint Mix(uint h, char c) => (h ^ (byte)c) * Prime;

    static ReadOnlySpan<char> Token(ReadOnlySpan<char> line, ReadOnlySpan<int> starts, ReadOnlySpan<int> lengths, int index, int tokens) =>
        index < 0 ? "<s>" : index >= tokens ? "</s>" : line.Slice(starts[index], lengths[index]);

    int Features(ReadOnlySpan<char> line, ReadOnlySpan<int> starts, ReadOnlySpan<int> lengths, int tokens, string purpose, Span<int> found)
    {
        int n = 0;
        found[n++] = (int)(Mix(Mix(Offset, "p="), purpose) & (uint)mask);
        Span<char> digits = stackalloc char[2];
        int size = Math.Min(tokens, 12);
        ReadOnlySpan<char> sizeText = size >= 10 ? digits[..2] : digits[..1];
        if (size >= 10) { digits[0] = '1'; digits[1] = (char)('0' + size - 10); } else digits[0] = (char)('0' + size);
        found[n++] = (int)(Mix(Mix(Offset, "n="), sizeText) & (uint)mask);
        uint purposeLead = Mix(Mix(Mix(Offset, "pw="), purpose), '=');
        for (int i = 0; i < tokens; ++i)
        {
            var t = line.Slice(starts[i], lengths[i]);
            found[n++] = (int)(Mix(Mix(Offset, "w="), t) & (uint)mask);
            found[n++] = (int)(Mix(purposeLead, t) & (uint)mask);
        }
        for (int i = -1; i < tokens; ++i)
        {
            uint h = Mix(Mix(Mix(Offset, "b="), Token(line, starts, lengths, i, tokens)), ' ');
            found[n++] = (int)(Mix(h, Token(line, starts, lengths, i + 1, tokens)) & (uint)mask);
        }
        for (int i = -1; i < tokens - 1; ++i)
        {
            uint h = Mix(Mix(Mix(Offset, "t="), Token(line, starts, lengths, i, tokens)), ' ');
            h = Mix(Mix(h, Token(line, starts, lengths, i + 1, tokens)), ' ');
            found[n++] = (int)(Mix(h, Token(line, starts, lengths, i + 2, tokens)) & (uint)mask);
        }
        uint chars = Mix(Offset, "c=");
        for (int width = 3; width <= 5; ++width)
            for (int i = 0; i + width <= line.Length; ++i)
                found[n++] = (int)(Mix(chars, line.Slice(i, width)) & (uint)mask);
        return n;
    }

    static bool Cued(ReadOnlySpan<char> line, ReadOnlySpan<int> starts, ReadOnlySpan<int> lengths, int tokens, string[] cueWords,
        string[] cueFirst, string[] cueSecond)
    {
        for (int i = 0; i < tokens; ++i)
        {
            var t = line.Slice(starts[i], lengths[i]);
            foreach (string w in cueWords)
                if (t.SequenceEqual(w)) return true;
            if (i + 1 < tokens)
            {
                var next = line.Slice(starts[i + 1], lengths[i + 1]);
                for (int k = 0; k < cueFirst.Length; ++k)
                    if (t.SequenceEqual(cueFirst[k]) && next.SequenceEqual(cueSecond[k])) return true;
            }
        }
        return false;
    }

    CandidateDecision Decide(ReadOnlySpan<int> sorted, ReadOnlySpan<char> line, ReadOnlySpan<int> starts, ReadOnlySpan<int> lengths, int tokens)
    {
        int labels = Labels.Length;
        Span<long> sums = stackalloc long[labels];
        sums.Clear();
        int unique = 0;
        for (int i = 0; i < sorted.Length; ++i)
        {
            if (i > 0 && sorted[i] == sorted[i - 1]) continue;
            ++unique;
            int baseIndex = sorted[i] * labels;
            for (int k = 0; k < labels; ++k) sums[k] += weights[baseIndex + k];
        }
        double root = Math.Sqrt(unique);
        Span<double> z = stackalloc double[labels];
        int top = 0;
        for (int k = 0; k < labels; ++k)
        {
            z[k] = ((double)sums[k] / root + (double)bias[k]) * scale;
            if (z[k] > z[top]) top = k;
        }
        double total = 0;
        Span<double> e = stackalloc double[labels];
        for (int k = 0; k < labels; ++k)
        {
            e[k] = Math.Exp(z[k] - z[top]);
        }
        for (int k = 0; k < labels; ++k) total += e[k];
        double confidence = e[top] / total;
        string label = Labels[top];
        if (confidence < Threshold) return new(NoCall, label, confidence, true, "low_confidence");
        if (top == 0 && confidence < StopThreshold) return new(NoCall, label, confidence, true, "stop_confidence");
        if (Array.IndexOf(ProtectedIndexes, top) < 0 && label != NoCall)
            foreach (int k in ProtectedIndexes)
                if (e[k] / total >= Guard) return new(NoCall, label, confidence, true, "protected_guard");
        if (top is 1 or 12)
        {
            double mass = 0;
            foreach (int k in ProtectedIndexes) mass += e[k] / total;
            if (mass >= EndGuard) return new(NoCall, label, confidence, true, "end_guard");
            if (Cued(line, starts, lengths, tokens, endWords, endFirst, endSecond)) return new(NoCall, label, confidence, true, "end_cue");
        }
        if (top != 0 && top != 4 && label != NoCall && Cued(line, starts, lengths, tokens, cueWords, cueFirst, cueSecond))
            return new(NoCall, label, confidence, true, "withdrawal_cue");
        return new(label, label, confidence, false, "model");
    }
}
