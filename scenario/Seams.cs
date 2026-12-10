#nullable enable
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using SalesVoice;

namespace SalesScenario;

public static class SeamSchema
{
    public const string Header = "seams.v1", Ear = "ear.v1", Mind = "mind.v1", Mouth = "mouth.v1", Clock = "clock.v1";
    public const string Brain = "statesmith";
}

public sealed record EarRecord(int Turn, string Source, bool Final, bool Heard, bool HasText, double? Quality,
    string? Language, int? Words, string? Failure, string? Text);

public sealed record MindInference(int GlobalCalls, int LocalCalls, string? GlobalOutcome, string? LocalOutcome,
    double? GlobalConfidence, double? LocalConfidence);

public sealed record MindRecord(int Turn, string Source, VoiceDecision Decision, MindInference? Inference,
    CalendarProposal? Calendar, CalendarProposal? CalendarLead, TimeOnly? Time, InquiryReport Inquiry);

public sealed record MouthRecord(int Turn, string Source, long Prompt, long Token, bool Completed);

public sealed record ClockRecord(int Seq, string Source, string Kind, string? Event, long? Token, long? AtMs);

public sealed record MindContext(DateOnly? CallerDate, CalendarProposal? Prior, string? Purpose = null);

public interface IEar
{
    string Name { get; }
    EarRecord Observe(int turn, ScenarioStep step, string caseDirectory, bool listen);
}

public interface IMind
{
    string Name { get; }
    MindRecord Propose(int turn, ScenarioStep step, EarRecord ear, MindContext context);
}

public interface IMouth
{
    string Name { get; }
    MouthRecord Receipt(int turn, long? stepToken, long prompt);
}

public interface IClock
{
    string Name { get; }
    ClockRecord Tick(int seq, ScenarioStep step);
}

public sealed record SeamSet(IEar Ear, IMind Mind, IMouth Mouth, IClock Clock);

public sealed record SeamChoice(string Kind, string? File)
{
    public static SeamChoice Parse(string seam, string text, string? directory)
    {
        string[] plain = seam switch
        {
            "ear" => ["whistle", "text"],
            "mind" => ["needle", "extractors"],
            "mouth" => ["fixed"],
            "clock" => ["steps"],
            _ => throw new InvalidDataException("Unknown seam.")
        };
        if (Array.IndexOf(plain, text) >= 0) return new(text, null);
        int colon = text.IndexOf(':');
        string kind = colon > 0 ? text[..colon] : "";
        string file = colon > 0 ? text[(colon + 1)..] : "";
        bool known = kind == "recorded" || seam == "mind" && kind == "candidate";
        if (!known || file.Length is 0 or > 1024 || file.Any(char.IsControl))
            throw new InvalidDataException($"Invalid --{seam} choice. See --help.");
        return new(kind, directory == null ? Path.GetFullPath(file) : Path.GetFullPath(file, directory));
    }
}

public static class SeamGate
{
    static readonly HashSet<string> InquiryGlue = new(StringComparer.Ordinal)
    {
        "we", "i", "our", "my", "us", "me", "we've", "i've", "we're", "it's", "that's", "what's", "how's", "there's",
        "have", "has", "had", "got", "own", "also", "and", "a", "an", "the", "so", "um", "umm", "uh", "uhh", "er", "erm", "like",
        "yeah", "yes", "yep", "ok", "okay", "well", "actually", "just", "only", "both", "too", "plus", "about", "around", "roughly",
        "there", "are", "is", "it", "its", "that", "this", "what", "how", "does", "do", "would", "will", "can", "could", "mean",
        "means", "for", "size", "system", "matter", "change", "affect", "count", "of", "them", "those", "all", "right", "sure",
        "oh", "hmm", "mm", "currently", "here", "house", "home", "total", "in", "at", "with", "as", "then", "anyway",
        "which", "any", "panels", "panel", "solar", "price", "cost", "bigger", "need", "more", "many", "much", "garage", "garages",
        "ev", "evs", "rooms", "room", "cars", "car", "electric", "vehicles", "vehicle", "be", "if", "risk", "safe", "cause",
        "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten", "eleven", "twelve", "second", "another",
        "suv", "suvs", "van", "vans", "truck", "trucks", "pickup", "pickups", "couple", "few",
        "think", "attached", "detached", "drive", "each", "per"
    };

    public static bool InquiryCovers(string? text, InquiryReport? inquiry)
    {
        if (string.IsNullOrWhiteSpace(text) || inquiry is null || inquiry.Facts.Count == 0) return false;
        string rest = text.Replace('\u2019', '\'');
        foreach (var fact in inquiry.Facts)
        {
            if (string.IsNullOrEmpty(fact.Evidence)) continue;
            int at = rest.IndexOf(fact.Evidence, StringComparison.OrdinalIgnoreCase);
            if (at >= 0) rest = string.Concat(rest.AsSpan(0, at), " ", rest.AsSpan(at + fact.Evidence.Length));
        }
        var word = new System.Text.StringBuilder();
        foreach (char c in rest + " ")
        {
            if (c > '\u007f') return false;
            if (char.IsLetterOrDigit(c) || c == '\'') { word.Append(char.ToLowerInvariant(c)); continue; }
            if (!char.IsWhiteSpace(c) && c is not ('.' or ',' or '?' or '-' or ';' or ':')) return false;
            if (word.Length == 0) continue;
            string w = word.ToString().Trim('\'');
            word.Clear();
            if (w.Length > 0 && !InquiryGlue.Contains(w)) return false;
        }
        return true;
    }

    public static readonly CalendarProposal Ignored = new("Ignored", [], [], null);
    static readonly HashSet<string> UnclearReasons = new(StringComparer.Ordinal)
    {
        "turn_length", "ambiguous_global", "asr_quality", "ambiguous_context", "private_or_numeric_turn", "no_words",
        "model_abstained", "unresolved_global", "unrecognized_proposal", "ungrounded", "confirm_target",
        "ambiguous_acknowledgment", "no_label", "invalid_audio", "no_english_speech", "invalid_observation",
        "ear_unheard", "no_recorded_proposal", "invalid_proposal", "instruction_injection", "threat",
        "greeting_only", "hedged_answer", "mixed_answer", "decline_or_answer", "answer_unclear"
    };
    static readonly HashSet<string> EarFailures = new(StringComparer.Ordinal) { "invalid_audio", "no_english_speech", "invalid_observation" };
    static readonly HashSet<string> Outcomes = new(StringComparer.Ordinal)
        { "inference_failed", "refused", "not_one_call", "invalid", "no_confidence", "candidate", "unexpected_arguments" };
    static readonly HashSet<string> Kinds = new(StringComparer.Ordinal)
        { "Ignored", "Clarify", "Options", "Preference", "Corrected", "Withdrawn", "CallbackRequest", "IdentityQuestion" };
    static readonly HashSet<string> Replies = BuildReplies();
    internal static IEnumerable<string> ReplyTexts => Replies;
    static readonly System.Text.RegularExpressions.Regex LanguageTag = new(@"\A[a-z]{2,3}(?:-[A-Za-z0-9]{2,8})?\z",
        System.Text.RegularExpressions.RegexOptions.CultureInvariant | System.Text.RegularExpressions.RegexOptions.NonBacktracking);

    static HashSet<string> BuildReplies()
    {
        var set = new HashSet<string>(StringComparer.Ordinal)
        {
            "What day works for a callback?", "Which calendar date do you mean?", "Which date do you mean?", "What is the caller’s local date?",
            "That day is not in the current proposal.", CalendarProbe.IdentityReply
        };
        foreach (var day in Enum.GetNames<DayOfWeek>()) set.Add($"By {day}, do you mean today or next {day}?");
        return set;
    }

    public static EarRecord Invalid(EarRecord ear, int turn) =>
        new(turn, ear.Source, ear.Final, true, false, null, null, null, "invalid_observation", null);

    public static MindRecord Invalid(int turn, string source) =>
        new(turn, source, new VoiceDecision(VoiceEvent.Unclear, "invalid_proposal"), null, Ignored, null, null, InquiryEmpty);

    public static readonly InquiryReport InquiryEmpty = new([]);

    public static bool Valid(EarRecord ear, int turn, ScenarioStep step) =>
        ear.Turn == turn &&
        (ear.Quality is null || double.IsFinite(ear.Quality.Value) && ear.Quality.Value is >= 0 and <= 1) &&
        (ear.Language is null || LanguageTag.IsMatch(ear.Language)) &&
        (ear.Words is null || ear.Words.Value is >= 0 and <= 10000) &&
        (ear.Failure is null || EarFailures.Contains(ear.Failure)) &&
        (ear.Text is null || ear.Text.Length <= 4096) &&
        (ear.HasText || ear.Text is null) &&
        (ear.Heard || ear.Failure is null) &&
        (step.Type == "wav" || ear.Language is null && ear.Words is null && ear.Failure is null);

    public static bool Valid(MindRecord mind, int turn)
    {
        if (mind.Turn != turn || mind.Inquiry is null || !Enum.IsDefined(mind.Decision.Event)) return false;
        string? reason = mind.Decision.Reason;
        bool paired = mind.Decision.Event switch
        {
            VoiceEvent.Pending => false,
            VoiceEvent.Unclear => reason != null && UnclearReasons.Contains(reason),
            VoiceEvent.Stop => reason == "direct_stop",
            VoiceEvent.IdentityQuestion => reason is "exact_identity_question" or "global",
            VoiceEvent.Repeat or VoiceEvent.Decline => reason is "local" or "answer",
            VoiceEvent.Human => reason is "global" or "answer",
            VoiceEvent.IdentityQuestion when reason == "answer" => true,
            VoiceEvent.Purpose or VoiceEvent.CallBack => reason == "answer",
            VoiceEvent.Disqualified => reason is "credit_under_650" or "bills_behind" or "no_utility",
            VoiceEvent.Acknowledge => reason == "local",
            VoiceEvent.Yes or VoiceEvent.No => reason is "answer" or "answer_and_purpose",
            VoiceEvent.Number or VoiceEvent.Renter => reason == "answer",
            _ => reason == "global"
        };
        if (!paired) return false;
        if (mind.Inference is { } i && (i.GlobalCalls is < 0 or > 1 || i.LocalCalls is < 0 or > 1 ||
            i.GlobalOutcome != null && !Outcomes.Contains(i.GlobalOutcome) || i.LocalOutcome != null && !Outcomes.Contains(i.LocalOutcome) ||
            i.GlobalConfidence is double g && !double.IsFinite(g) || i.LocalConfidence is double l && !double.IsFinite(l))) return false;
        if (!Valid(mind.Calendar) || !Valid(mind.CalendarLead)) return false;
        var facts = mind.Inquiry.Facts;
        return facts.Count <= 5 && facts.Select(f => f.Topic).Distinct().Count() == facts.Count &&
            facts.All(f => Enum.IsDefined(f.Topic) && f.Count is null or (>= 0 and <= 999) && (f.Evidence is null || f.Evidence.Length <= 512));
    }

    static bool Valid(CalendarProposal? p)
    {
        if (p is null) return true;
        var weekdays = p.Weekdays;
        var dates = p.Dates;
        return Kinds.Contains(p.Kind) && weekdays.Length <= 7 && weekdays.Distinct().Count() == weekdays.Length &&
            weekdays.All(d => Enum.TryParse<DayOfWeek>(d, false, out var day) && day.ToString() == d) &&
            dates.Length <= 2 && dates.All(d => DateOnly.TryParseExact(d, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _)) &&
            (p.Reply is null || Replies.Contains(p.Reply));
    }

    public static string? Words(EarRecord ear, ScenarioStep step) =>
        ear.Failure != null || !ear.Heard ? null : ear.Text ?? (ear.HasText && step.Type == "text" ? step.Text : null);

    public static VoiceDecision? Floor(EarRecord ear, string? words, VoiceDecision proposed)
    {
        if (proposed.Event == VoiceEvent.Stop || words == null) return null;
        var floor = Boundary.Classify(words, true, ear.Quality ?? double.NaN, static (_, _) => default);
        bool binding = floor.Event == VoiceEvent.Stop ||
            floor.Event == VoiceEvent.IdentityQuestion && floor.Reason == "exact_identity_question" ||
            floor.RequiresSafetyReview && !(proposed.RequiresSafetyReview && proposed.Reason != "ambiguous_context");
        if (binding) return floor.Event != proposed.Event || floor.Reason != proposed.Reason ? floor : null;
        return proposed.Event is VoiceEvent.Decline or VoiceEvent.Acknowledge or VoiceEvent.Repeat && !ShortAnswerCovers(words)
            ? new VoiceDecision(VoiceEvent.Unclear, "ambiguous_context") : null;
    }

    static readonly HashSet<string> ShortAnswerGlue = new(StringComparer.Ordinal)
    {
        "no", "nope", "nah", "not", "interested", "interest", "thanks", "thank", "you", "okay", "ok", "okey", "sure", "yes", "yeah",
        "yep", "yup", "alright", "fine", "i", "i'm", "im", "am", "see", "got", "gotcha", "it", "it's", "its", "understand", "understood",
        "hear", "heard", "mm", "mmm", "hmm", "mhm", "uh", "um", "huh", "oh", "well", "say", "that", "again", "repeat", "please", "sorry",
        "what", "pardon", "right", "now", "at", "this", "the", "moment", "time", "really", "just", "so", "much", "very", "we're", "we",
        "are", "all", "set", "good", "great", "cool", "don't", "dont", "need", "want", "come", "one", "more", "could", "can", "would",
        "speak", "up", "louder", "slower", "slowly", "didn't", "didnt", "catch", "missed", "go", "on", "ahead", "sir", "ma'am", "maam",
        "appreciate", "but", "and", "hello", "hi", "hey", "sounds", "makes", "sense", "a", "an", "today", "anything", "thing", "for",
        "do", "be", "is", "was", "there", "they", "she", "he", "said", "you're", "youre", "how", "about", "maybe", "later", "kind",
        "of", "bit", "little", "honestly", "though", "totally", "absolutely", "definitely", "fair", "enough", "noted", "in", "solar",
        "panel", "panels", "your", "offer", "product", "service", "any", "anymore", "quote", "with", "to", "too", "or", "if", "already"
    };

    public static bool ShortAnswerCovers(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return false;
        var word = new System.Text.StringBuilder();
        int words = 0;
        foreach (char c in text.Replace('\u2019', '\'') + " ")
        {
            if (c > '\u007f' || char.IsDigit(c)) return false;
            if (char.IsLetter(c) || c == '\'') { word.Append(char.ToLowerInvariant(c)); continue; }
            if (!char.IsWhiteSpace(c) && c is not ('.' or ',' or '?' or '!' or '-' or ';' or ':')) return false;
            if (word.Length == 0) continue;
            string w = word.ToString().Trim('\'');
            word.Clear();
            if (w.Length == 0) continue;
            if (!ShortAnswerGlue.Contains(w) || ++words > 16) return false;
        }
        return words > 0;
    }

    public static InquiryReport? HazardFloor(string? words, VoiceDecision decided, InquiryReport proposed)
    {
        if (decided.Event == VoiceEvent.Stop || proposed.Urgent || words == null) return null;
        return ActiveHazard(words);
    }

    public static InquiryReport? ActiveHazard(string? words)
    {
        if (words == null) return null;
        var observed = InquiryProbe.Observe(words, final: true);
        if (observed.Urgent) return observed;
        foreach (string reading in HazardReading.Readings(words))
        {
            var again = InquiryProbe.Observe(reading, final: true);
            if (again.Urgent) return new([again.Facts.First(f => f.Topic == InquiryTopic.ActiveHazard)]);
            if (HazardReading.Active(reading) is { Length: > 0 } evidence) return new([new(InquiryTopic.ActiveHazard, evidence, null, false)]);
        }
        return null;
    }

    public static bool Valid(MouthRecord receipt, int turn, long prompt) =>
        receipt.Turn == turn && receipt.Prompt == prompt;

    public static ClockRecord Check(ClockRecord tick, int seq, ScenarioStep step, ref long? lastAt)
    {
        if (tick.Seq != seq) throw new InvalidDataException("The clock skipped, repeated or reversed a step.");
        if (tick.Kind != step.Type || tick.Event != step.Event || tick.Token != step.Token)
            throw new InvalidDataException("The clock does not match the case step.");
        if (tick.AtMs is long at)
        {
            if (at < 0 || lastAt is long last && at < last) throw new InvalidDataException("The clock went backwards.");
            lastAt = at;
        }
        return tick;
    }
}

public sealed class TextEar : IEar
{
    public string Name => "text";
    public EarRecord Observe(int turn, ScenarioStep step, string caseDirectory, bool listen)
    {
        if (step.Type != "text")
        {
            if (step.Final) throw new InvalidDataException("--ear text cannot read final WAV steps. Use --ear whistle or --ear recorded:<file>.");
            return new(turn, Name, false, false, false, null, null, null, null, null);
        }
        return new(turn, Name, step.Final, listen && step.Final, true, step.Quality, null, null, null, step.Text);
    }
}

public sealed class WhistleEar(Models? models) : IEar
{
    public string Name => "whistle";
    public EarRecord Observe(int turn, ScenarioStep step, string caseDirectory, bool listen)
    {
        if (step.Type == "text") return new TextEar().Observe(turn, step, caseDirectory, listen) with { Source = Name };
        if (!step.Final || !listen) return new(turn, Name, step.Final, false, false, null, null, null, null, null);
        if (models == null) throw new InvalidDataException("Final WAV steps also require --whistle.");
        var heard = models.Listen(WavInput.Read(Path.GetFullPath(step.Path, caseDirectory)));
        return new(turn, Name, true, true, heard.Text != null, heard.AsrQuality, heard.Language, heard.Words, heard.Failure, heard.Text);
    }
}

public abstract class LiveMind : IMind
{
    public abstract string Name { get; }
    protected abstract (VoiceDecision Decision, MindInference? Inference) Decide(string text, double quality, MindContext context);

    public MindRecord Propose(int turn, ScenarioStep step, EarRecord ear, MindContext context)
    {
        if (ear.Failure != null)
            return new(turn, Name, new VoiceDecision(VoiceEvent.Unclear, ear.Failure), Zero, null, null, null, SeamGate.InquiryEmpty);
        if (!ear.Heard || !ear.HasText || ear.Text == null)
            return new(turn, Name, new VoiceDecision(VoiceEvent.Unclear, "ear_unheard"), Zero, null, null, null, SeamGate.InquiryEmpty);
        string text = ear.Text;
        var (decision, inference) = Decide(text, ear.Quality ?? double.NaN, context);
        var calendar = CalendarProbe.Observe(text, true, context.CallerDate, context.Prior);
        CalendarProposal? lead = null;
        if (text.IndexOfAny(['.', '?', ';']) is int split && split > 0 &&
            InquiryProbe.Observe(text[(split + 1)..], final: true).Facts.Count > 0)
            lead = CalendarProbe.Observe(text[..split], true, context.CallerDate, context.Prior);
        var inquiry = InquiryProbe.Observe(text, final: true);
        return new(turn, Name, decision, inference, calendar, lead, CalendarProbe.ObserveTime(text), inquiry.Covering(SeamGate.InquiryCovers(text, inquiry)));
    }

    protected static readonly MindInference Zero = new(0, 0, null, null, null, null);
}

public sealed class NeedleMind(Models? models) : LiveMind
{
    public override string Name => "needle";
    protected override (VoiceDecision, MindInference?) Decide(string text, double quality, MindContext context)
    {
        if (models == null) throw new InvalidDataException("Final text and WAV steps require --needle.");
        var decision = models.Classify(text, quality);
        return (decision, new(models.GlobalCalls, models.LocalCalls, models.GlobalOutcome, models.LocalOutcome,
            models.GlobalConfidence, models.LocalConfidence));
    }
}

public sealed class ExtractorMind : LiveMind
{
    public override string Name => "extractors";
    protected override (VoiceDecision, MindInference?) Decide(string text, double quality, MindContext context) =>
        (Boundary.Classify(text, true, quality, static (_, _) => default), Zero);
}

public sealed class CandidateSeamMind(CandidateMind model) : LiveMind
{
    public override string Name => "candidate:" + model.Sha256[..12];

    protected override (VoiceDecision, MindInference?) Decide(string text, double quality, MindContext context)
    {
        VoiceProposal? global = null, local = null;
        var decision = Boundary.Classify(text, true, quality, (t, pass) =>
        {
            var proposal = model.Propose(t, pass, context.Purpose);
            if (pass == VoicePass.Global) global = proposal;
            else local = proposal;
            return proposal;
        });
        return (decision, new(global == null ? 0 : 1, local == null ? 0 : 1, global == null ? null : "candidate",
            local == null ? null : "candidate", global?.Confidence, local?.Confidence));
    }
}

public sealed class FixedMouth : IMouth
{
    public string Name => "fixed";
    public MouthRecord Receipt(int turn, long? stepToken, long prompt) => new(turn, Name, prompt, stepToken ?? prompt, true);
}

public sealed class StepClock : IClock
{
    public string Name => "steps";
    public ClockRecord Tick(int seq, ScenarioStep step) => new(seq, Name, step.Type, step.Event, step.Token, null);
}

public static class SeamWire
{
    public static readonly JsonSerializerOptions Write = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    static readonly JsonSerializerOptions Read = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        NumberHandling = JsonNumberHandling.Strict,
        MaxDepth = 8,
        AllowDuplicateProperties = false
    };

    public const int MaxBytes = 4 * 1024 * 1024;

    public sealed class FileWire<T>
    {
        public string? Schema { get; set; }
        public string? Case { get; set; }
        public string? Source { get; set; }
        public bool? DebugText { get; set; }
        public T[]? Records { get; set; }
    }

    public sealed class EarWire
    {
        public string? Schema { get; set; }
        public int? Turn { get; set; }
        public string? Source { get; set; }
        public bool? Final { get; set; }
        public bool? Heard { get; set; }
        public bool? HasText { get; set; }
        public double? Quality { get; set; }
        public string? Language { get; set; }
        public int? Words { get; set; }
        public string? Failure { get; set; }
        public string? Text { get; set; }
    }

    public sealed class InferenceWire
    {
        public int? GlobalCalls { get; set; }
        public int? LocalCalls { get; set; }
        public string? GlobalOutcome { get; set; }
        public string? LocalOutcome { get; set; }
        public double? GlobalConfidence { get; set; }
        public double? LocalConfidence { get; set; }
    }

    public sealed class CalendarWire
    {
        public string? Kind { get; set; }
        public string[]? Weekdays { get; set; }
        public string[]? Dates { get; set; }
        public string? Reply { get; set; }
        public string? SameDay { get; set; }
    }

    public sealed class FactWire
    {
        public string? Topic { get; set; }
        public int? Count { get; set; }
        public bool? Conflicting { get; set; }
        public string? Evidence { get; set; }
    }

    public sealed class MindWire
    {
        public string? Schema { get; set; }
        public int? Turn { get; set; }
        public string? Source { get; set; }
        public string? Intent { get; set; }
        public string? Reason { get; set; }
        public InferenceWire? Inference { get; set; }
        public CalendarWire? Calendar { get; set; }
        public CalendarWire? CalendarLead { get; set; }
        public string? Time { get; set; }
        public FactWire[]? Inquiry { get; set; }
        public bool? InquiryWhole { get; set; }
    }

    public sealed class MouthWire
    {
        public string? Schema { get; set; }
        public int? Turn { get; set; }
        public string? Source { get; set; }
        public long? Prompt { get; set; }
        public long? Token { get; set; }
        public bool? Completed { get; set; }
    }

    public sealed class ClockWire
    {
        public string? Schema { get; set; }
        public int? Seq { get; set; }
        public string? Source { get; set; }
        public string? Kind { get; set; }
        public string? Event { get; set; }
        public long? Token { get; set; }
        public long? AtMs { get; set; }
    }

    public static EarWire Of(EarRecord r, bool debug) => new()
    {
        Schema = SeamSchema.Ear, Turn = r.Turn, Source = r.Source, Final = r.Final, Heard = r.Heard, HasText = r.HasText,
        Quality = r.Quality, Language = r.Language, Words = r.Words, Failure = r.Failure, Text = debug ? r.Text : null
    };

    static CalendarWire? Of(CalendarProposal? p) => p == null ? null : new()
    {
        Kind = p.Kind, Weekdays = p.Weekdays, Dates = p.Dates, Reply = p.Reply,
        SameDay = p.SameDay?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
    };

    public static MindWire Of(MindRecord r, bool debug) => new()
    {
        Schema = SeamSchema.Mind, Turn = r.Turn, Source = r.Source, Intent = r.Decision.Event.ToString(), Reason = r.Decision.Reason,
        Inference = r.Inference is { } i ? new()
        {
            GlobalCalls = i.GlobalCalls, LocalCalls = i.LocalCalls, GlobalOutcome = i.GlobalOutcome, LocalOutcome = i.LocalOutcome,
            GlobalConfidence = i.GlobalConfidence, LocalConfidence = i.LocalConfidence
        } : null,
        Calendar = Of(r.Calendar), CalendarLead = Of(r.CalendarLead),
        Time = r.Time?.ToString("HH:mm:ss", CultureInfo.InvariantCulture),
        Inquiry = r.Inquiry.Facts.Select(f => new FactWire
            { Topic = f.Topic.ToString(), Count = f.Count, Conflicting = f.Conflicting, Evidence = debug ? f.Evidence : null }).ToArray(),
        InquiryWhole = r.Inquiry.Whole ? true : null
    };

    public static MouthWire Of(MouthRecord r) => new()
        { Schema = SeamSchema.Mouth, Turn = r.Turn, Source = r.Source, Prompt = r.Prompt, Token = r.Token, Completed = r.Completed };

    public static ClockWire Of(ClockRecord r) => new()
        { Schema = SeamSchema.Clock, Seq = r.Seq, Source = r.Source, Kind = r.Kind, Event = r.Event, Token = r.Token, AtMs = r.AtMs };

    public static string CaseHash(ScenarioCase c)
    {
        var files = c.Steps.Select(s => s.Path == null ? null : FileHash(Path.GetFullPath(s.Path, c.Directory))).ToArray();
        var canonical = JsonSerializer.SerializeToUtf8Bytes(new { c.Start, c.Context, c.Steps, files }, Write);
        return Convert.ToHexString(SHA256.HashData(canonical)).ToLowerInvariant();
    }

    static string FileHash(string path)
    {
        if (!System.IO.File.Exists(path)) return "missing";
        using var stream = System.IO.File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
    }

    public static byte[] Load(string path)
    {
        using var stream = File.OpenRead(path);
        var buffer = new byte[MaxBytes + 1];
        int size = stream.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false);
        if (size > MaxBytes) throw new InvalidDataException("A recorded seam file exceeds 4 MiB.");
        return buffer[..size];
    }

    public static string Digest(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes))[..12].ToLowerInvariant();

    public static FileWire<T> Parse<T>(byte[] bytes, string schema, ScenarioCase c, string seam)
    {
        FileWire<T>? file;
        try { file = JsonSerializer.Deserialize<FileWire<T>>(bytes, Read); }
        catch (JsonException) { throw new InvalidDataException($"The recorded {seam} file is not a valid {schema} record file."); }
        if (file?.Schema != schema || file.Records == null || file.Source == null || file.DebugText == null)
            throw new InvalidDataException($"The recorded {seam} file is not a valid {schema} record file.");
        if (file.Case != CaseHash(c)) throw new InvalidDataException($"The recorded {seam} file belongs to a different case.");
        if (file.Records.Length > 1000) throw new InvalidDataException($"The recorded {seam} file has too many records.");
        return file;
    }

    public static byte[] Records<T>(string schema, ScenarioCase c, string source, bool debug, IEnumerable<T> records) =>
        JsonSerializer.SerializeToUtf8Bytes(new FileWire<T>
            { Schema = schema, Case = CaseHash(c), Source = source, DebugText = debug, Records = records.ToArray() }, Write);

    internal static InvalidDataException Bad(string seam, int index) => new($"Recorded {seam} record {index} is invalid.");

    internal static CalendarProposal? ToProposal(CalendarWire? w, string seam, int index)
    {
        if (w == null) return null;
        if (w.Kind == null || w.Weekdays == null || w.Dates == null) throw Bad(seam, index);
        DateOnly? same = null;
        if (w.SameDay != null)
        {
            if (!DateOnly.TryParseExact(w.SameDay, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)) throw Bad(seam, index);
            same = d;
        }
        return new(w.Kind, w.Weekdays, w.Dates, w.Reply, same);
    }
}

public sealed class RecordedEar : IEar
{
    readonly Dictionary<int, EarRecord> records = new();
    public string Name { get; }
    public bool DebugText { get; }
    public bool MissingText => records.Values.Any(r => r.HasText && r.Text == null);

    public RecordedEar(byte[] bytes, ScenarioCase c)
    {
        Name = "recorded:" + SeamWire.Digest(bytes);
        var file = SeamWire.Parse<SeamWire.EarWire>(bytes, SeamSchema.Ear, c, "ear");
        DebugText = file.DebugText!.Value;
        var voice = Enumerable.Range(0, c.Steps.Length).Where(i => c.Steps[i].Type is "text" or "wav").ToHashSet();
        foreach (var (w, i) in file.Records!.Select((w, i) => (w, i)))
        {
            if (w == null || w.Schema != SeamSchema.Ear || w.Turn is not int turn || !voice.Contains(turn) || w.Source == null ||
                w.Final is not bool final || w.Heard is not bool heard || w.HasText is not bool hasText ||
                (!DebugText && w.Text != null))
                throw SeamWire.Bad("ear", i);
            var record = new EarRecord(turn, w.Source, final, heard, hasText, w.Quality, w.Language, w.Words, w.Failure, w.Text);
            if (!SeamGate.Valid(record, turn, c.Steps[turn]) || !records.TryAdd(turn, record)) throw SeamWire.Bad("ear", i);
        }
        if (records.Count != voice.Count) throw new InvalidDataException("The recorded ear file must hold one record per voice step.");
    }

    public EarRecord Observe(int turn, ScenarioStep step, string caseDirectory, bool listen) => records[turn] with { Source = Name };
}

public sealed class RecordedMind : IMind
{
    readonly Dictionary<int, MindRecord> records = new();
    public string Name { get; }

    public RecordedMind(byte[] bytes, ScenarioCase c)
    {
        Name = "recorded:" + SeamWire.Digest(bytes);
        var file = SeamWire.Parse<SeamWire.MindWire>(bytes, SeamSchema.Mind, c, "mind");
        bool debug = file.DebugText!.Value;
        var voice = Enumerable.Range(0, c.Steps.Length).Where(i => c.Steps[i].Type is "text" or "wav").ToHashSet();
        foreach (var (w, i) in file.Records!.Select((w, i) => (w, i)))
        {
            if (w == null || w.Schema != SeamSchema.Mind || w.Turn is not int turn || !voice.Contains(turn) || w.Source == null ||
                w.Intent == null || !Enum.TryParse<VoiceEvent>(w.Intent, false, out var intent) || intent.ToString() != w.Intent ||
                w.Inquiry == null) throw SeamWire.Bad("mind", i);
            MindInference? inference = null;
            if (w.Inference is { } x)
            {
                if (x.GlobalCalls is not int g || x.LocalCalls is not int l) throw SeamWire.Bad("mind", i);
                inference = new(g, l, x.GlobalOutcome, x.LocalOutcome, x.GlobalConfidence, x.LocalConfidence);
            }
            TimeOnly? time = null;
            if (w.Time != null)
            {
                if (!TimeOnly.TryParseExact(w.Time, "HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var t))
                    throw SeamWire.Bad("mind", i);
                time = t;
            }
            var facts = new List<InquiryFact>();
            foreach (var f in w.Inquiry)
            {
                if (f?.Topic == null || !Enum.TryParse<InquiryTopic>(f.Topic, false, out var topic) || topic.ToString() != f.Topic ||
                    f.Conflicting is not bool conflicting || (!debug && f.Evidence != null)) throw SeamWire.Bad("mind", i);
                facts.Add(new(topic, f.Evidence!, f.Count, conflicting));
            }
            var record = new MindRecord(turn, w.Source, new VoiceDecision(intent, w.Reason!), inference,
                SeamWire.ToProposal(w.Calendar, "mind", i), SeamWire.ToProposal(w.CalendarLead, "mind", i), time, new InquiryReport(facts.ToArray()) { Whole = w.InquiryWhole == true });
            if (!SeamGate.Valid(record, turn) || !records.TryAdd(turn, record)) throw SeamWire.Bad("mind", i);
        }
    }

    public MindRecord Propose(int turn, ScenarioStep step, EarRecord ear, MindContext context) =>
        records.TryGetValue(turn, out var r) ? r with { Source = Name } :
        new(turn, Name, new VoiceDecision(VoiceEvent.Unclear, "no_recorded_proposal"), null, null, null, null, SeamGate.InquiryEmpty);
}

public sealed class RecordedMouth : IMouth
{
    readonly Dictionary<int, (long Token, bool Completed)> records = new();
    public string Name { get; }

    public RecordedMouth(byte[] bytes, ScenarioCase c)
    {
        Name = "recorded:" + SeamWire.Digest(bytes);
        var file = SeamWire.Parse<SeamWire.MouthWire>(bytes, SeamSchema.Mouth, c, "mouth");
        var receipts = Enumerable.Range(0, c.Steps.Length).Where(i => c.Steps[i] is { Type: "event", Event: "PlaybackDone" }).ToHashSet();
        foreach (var (w, i) in file.Records!.Select((w, i) => (w, i)))
        {
            if (w == null || w.Schema != SeamSchema.Mouth || w.Turn is not int turn || !receipts.Contains(turn) || w.Source == null ||
                w.Prompt is not long prompt || prompt < 0 || w.Token is not long token || token < 0 || w.Completed is not bool done ||
                !records.TryAdd(turn, (token, done))) throw SeamWire.Bad("mouth", i);
        }
        if (records.Count != receipts.Count) throw new InvalidDataException("The recorded mouth file must hold one receipt per PlaybackDone step.");
    }

    public MouthRecord Receipt(int turn, long? stepToken, long prompt)
    {
        var (token, done) = records[turn];
        return new(turn, Name, prompt, token, done);
    }
}

public sealed class RecordedClock : IClock
{
    readonly ClockRecord[] ticks;
    public string Name { get; }

    public RecordedClock(byte[] bytes, ScenarioCase c)
    {
        Name = "recorded:" + SeamWire.Digest(bytes);
        var file = SeamWire.Parse<SeamWire.ClockWire>(bytes, SeamSchema.Clock, c, "clock");
        if (file.Records!.Length != c.Steps.Length) throw new InvalidDataException("The recorded clock file must hold one tick per step.");
        ticks = new ClockRecord[c.Steps.Length];
        long? last = null;
        foreach (var (w, i) in file.Records.Select((w, i) => (w, i)))
        {
            if (w == null || w.Schema != SeamSchema.Clock || w.Seq is not int seq || w.Kind == null || w.Source == null) throw SeamWire.Bad("clock", i);
            var tick = new ClockRecord(seq, w.Source, w.Kind, w.Event, w.Token, w.AtMs);
            ticks[i] = SeamGate.Check(tick, i, c.Steps[i], ref last);
        }
    }

    public ClockRecord Tick(int seq, ScenarioStep step) => ticks[seq] with { Source = Name };
}

public sealed class SeamRecorder(ScenarioCase scenario, bool debug)
{
    readonly List<SeamWire.EarWire> ear = new();
    readonly List<SeamWire.MindWire> mind = new();
    readonly List<SeamWire.MouthWire> mouth = new();
    readonly List<SeamWire.ClockWire> clock = new();

    public void Add(EarRecord r) => ear.Add(SeamWire.Of(r, debug));
    public void Add(MindRecord r) => mind.Add(SeamWire.Of(r, debug));
    public void Add(MouthRecord r) => mouth.Add(SeamWire.Of(r));
    public void Add(ClockRecord r) => clock.Add(SeamWire.Of(r));

    public IReadOnlyDictionary<string, byte[]> Files(SeamSet seams) => new Dictionary<string, byte[]>(StringComparer.Ordinal)
    {
        ["ear.json"] = SeamWire.Records(SeamSchema.Ear, scenario, seams.Ear.Name, debug, ear),
        ["mind.json"] = SeamWire.Records(SeamSchema.Mind, scenario, seams.Mind.Name, debug, mind),
        ["mouth.json"] = SeamWire.Records(SeamSchema.Mouth, scenario, seams.Mouth.Name, debug, mouth),
        ["clock.json"] = SeamWire.Records(SeamSchema.Clock, scenario, seams.Clock.Name, debug, clock)
    };
}

public static class SeamFactory
{
    public static SeamSet Build(ScenarioCase c, SeamChoice ear, SeamChoice mind, SeamChoice mouth, SeamChoice clock, Models? models) =>
        new(Ear(c, ear, models), Mind(c, mind, models), Mouth(c, mouth), Clock(c, clock));

    static byte[] Bytes(SeamChoice choice) => SeamWire.Load(choice.File!);

    public static IEar Ear(ScenarioCase c, SeamChoice choice, Models? models) => choice.Kind switch
    {
        "whistle" => new WhistleEar(models),
        "text" => new TextEar(),
        "recorded" => new RecordedEar(Bytes(choice), c),
        _ => throw new InvalidDataException("Unknown ear.")
    };

    public static IMind Mind(ScenarioCase c, SeamChoice choice, Models? models) => choice.Kind switch
    {
        "needle" => new NeedleMind(models),
        "extractors" => new ExtractorMind(),
        "recorded" => new RecordedMind(Bytes(choice), c),
        "candidate" => new CandidateSeamMind(Candidate(choice.File!)),
        _ => throw new InvalidDataException("Unknown mind.")
    };

    public static CandidateMind Candidate(string file)
    {
        string card = Path.Combine(Path.GetDirectoryName(file) ?? ".", "model-card.json");
        string? sha = null;
        try
        {
            if (File.Exists(card) && new FileInfo(card).Length <= 1024 * 1024)
            {
                using var doc = JsonDocument.Parse(File.ReadAllBytes(card));
                if (doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty("model", out var model) &&
                    model.ValueKind == JsonValueKind.Object && model.TryGetProperty("sha256", out var value) &&
                    value.ValueKind == JsonValueKind.String) sha = value.GetString();
            }
        }
        catch (JsonException) { sha = null; }
        if (sha is not { Length: 64 } || !sha.All(char.IsAsciiHexDigit))
            throw new InvalidDataException("The candidate mind needs a model-card.json next to the model that names its sha256.");
        if (!File.Exists(file)) throw new InvalidDataException("The candidate model could not be read.");
        try { return CandidateMind.Load(file, sha); }
        catch (KeyNotFoundException) { throw new InvalidDataException("Unsupported candidate model format."); }
        catch (FormatException) { throw new InvalidDataException("Unsupported candidate model format."); }
        catch (JsonException) { throw new InvalidDataException("Unsupported candidate model format."); }
    }

    public static IMouth Mouth(ScenarioCase c, SeamChoice choice) => choice.Kind switch
    {
        "fixed" => new FixedMouth(),
        "recorded" => new RecordedMouth(Bytes(choice), c),
        _ => throw new InvalidDataException("Unknown mouth.")
    };

    public static IClock Clock(ScenarioCase c, SeamChoice choice) => choice.Kind switch
    {
        "steps" => new StepClock(),
        "recorded" => new RecordedClock(Bytes(choice), c),
        _ => throw new InvalidDataException("Unknown clock.")
    };
}
