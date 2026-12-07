#nullable enable
using System.Globalization;
using System.Text.RegularExpressions;

namespace SalesScenario;

public enum InquiryTopic { FireSafety, ActiveHazard, ElectricVehicles, Rooms, SecondGarage }

public sealed record InquiryFact(InquiryTopic Topic, string Evidence, int? Count, bool Conflicting);

public sealed class InquiryReport
{
    public IReadOnlyList<InquiryFact> Facts { get; }
    public bool Urgent => Facts.Any(x => x.Topic == InquiryTopic.ActiveHazard);
    public bool NeedsSpecialist => Facts.Count != 0;
    public bool NeedsVerification => Facts.Count != 0 && !Urgent;

    internal InquiryReport(InquiryFact[] facts) => Facts = Array.AsReadOnly(facts);
}

public static class InquiryProbe
{
    const string Vehicle = @"(?:evs?|electric (?:cars?|vehicles?))";
    const string Room = @"rooms?";
    const string Garage = @"garages?";
    const string Number = @"(?:[0-9]{1,3}|zero|one|two|three|four|five|six|seven|eight|nine|ten|eleven|twelve)";
    const string Nouns = Vehicle + "|" + Room + "|" + Garage;
    static Regex R(string p) => new(p, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    static readonly Regex Clauses = R(@"[^.!?;\r\n]+");
    static readonly Regex Fire = R(@"\b(?:fire|smoke|smoking|flames?|burning|burn(?:s|ed)? down|overheating|thermal runaway)\b");
    static readonly Regex Active = R(@"\b(?:i (?:see|smell|can see|can smell) (?:smoke|flames?)|" +
        @"(?:there is|there’s|there's) (?:a fire|smoke|flames?)|" +
        @"(?:my|our|the) (?:house|home|garage|roof|panels?|battery|system|inverter|charger) (?:is|are) (?:on fire|burning|smoking)|" +
        @"(?:my|our|the) smoke alarm is going off)\b");
    static readonly Regex NotReport = R(@"\b(?:if|unless|whether|when|whenever|assuming|suppose|hypothetically|imagine|maybe|might|possibly|used to|" +
        @"said|says|told me|reported|quote|quoted|example|heard that|think there|worry that|worried that|yesterday|" +
        @"in (?:the|this|a) (?:video|photo|picture|training|image)|on (?:the|a) (?:screen|video))\b");
    static readonly Regex FollowUpQuestion = R(@"\b(?:when|how soon|who|what|where)\s+" +
        @"(?:can|could|should|will|would|do|does|is|are)\b");
    static readonly Regex Ev = R(@"\b" + Vehicle + @"\b");
    static readonly Regex Rooms = R(@"\b" + Room + @"\b");
    static readonly Regex Second = R(@"\b(?:(?:a |the |my |our )?(?:second|another) garage|(?:two|2) garages)\b");
    static readonly Regex Owner = R(@"\b(?:(?:i|we) (?:have|own)|(?:i|we) drive|(?:my|our) (?:house|home|property) has|my|our)\s+(?:currently\s+)?");
    static readonly Regex Term = R(@"\A\s*(?<n>" + Number + @")(?:\s*(?:,|[-/–]|\bor\b|\bto\b)\s*(?<more>" +
        Number + @"))?\s+(?<noun>" + Nouns + @")\b(?:\s+(?:or|to)\s+(?<alternative>" + Number + @")\b)?");
    static readonly Regex Continuation = R(@"\A\s*(?:,\s*(?:and\s+)?|and\s+)");
    static readonly Regex HeadCorrection = R(@"\A\s*(?:actually|correction)\s*[:,]?\s+");
    static readonly Regex InlineCorrection = R(@",\s*(?:actually|correction)\s*[:,]?\s+");
    static readonly Regex Modifier = R(@"\A\s+(?:chargers?|charging|batteries|spaces?|doors?|ports?|systems?|outlets?|" +
        @"on (?:order|paper)|but (?:not anymore|no longer))\b");
    const string Disposal = @"(?:sold|traded(?: in)?|scrapped|returned|donated|gave away|given away)";
    const string DisposalAdverbs = @"(?:(?:both|all|already|recently)\s+)*";
    static readonly Regex DisposedBefore = R(@"\b" + Disposal + @"\s+\z");
    static readonly Regex DisposedAfter = R(@"\A(?:\s+|\s*,\s*)" + DisposalAdverbs +
        @"(?:(?:was|were|got)\s+|(?:has|have)\s+" + DisposalAdverbs + @"been\s+)?" + DisposalAdverbs + Disposal + @"\b");
    static readonly InquiryReport Empty = new([]);

    sealed record Observed(int At, string Evidence, int? Count, bool Conflicting);

    public static InquiryReport Observe(string? text, bool final)
    {
        if (!final || string.IsNullOrWhiteSpace(text) || text.Length > 512 ||
            text.Any(c => char.IsControl(c) && c is not ('\r' or '\n' or '\t'))) return Empty;

        var found = new Dictionary<InquiryTopic, Observed>();
        var quoted = QuotedCharacters(text);
        bool Unquoted(int at, int length) =>
            quoted is null || !quoted.AsSpan(at, length).Contains(true);
        foreach (Match clause in Clauses.Matches(text))
        {
            var raw = clause.Value;
            Mark(Fire, InquiryTopic.FireSafety);
            Mark(Ev, InquiryTopic.ElectricVehicles);
            Mark(Rooms, InquiryTopic.Rooms);
            Mark(Second, InquiryTopic.SecondGarage);
            foreach (Match active in Active.Matches(raw))
            {
                var followUp = FollowUpQuestion.Match(raw, active.Index + active.Length);
                var report = followUp.Success ? raw.AsSpan(0, followUp.Index) : raw.AsSpan();
                if (!NotReport.IsMatch(report) && Unquoted(clause.Index + active.Index, active.Length))
                    found.TryAdd(InquiryTopic.ActiveHazard, new(clause.Index + active.Index, active.Value, null, false));
            }
            if (NotReport.IsMatch(raw)) continue;
            int start = 0;
            foreach (Match correction in InlineCorrection.Matches(raw))
            {
                CountPart(raw[start..correction.Index], clause.Index + start, start > 0);
                start = correction.Index + correction.Length;
            }
            CountPart(raw[start..], clause.Index + start, start > 0);

            void Mark(Regex pattern, InquiryTopic topic)
            {
                var match = pattern.Match(raw);
                if (match.Success) found.TryAdd(topic, new(clause.Index + match.Index, match.Value, null, false));
            }
        }

        return found.Count == 0 ? Empty : new(found.OrderByDescending(x => x.Key == InquiryTopic.ActiveHazard)
            .ThenBy(x => x.Value.At).ThenBy(x => x.Key)
            .Select(x => new InquiryFact(x.Key, x.Value.Evidence, x.Value.Count, x.Value.Conflicting)).ToArray());

        void CountPart(string part, int at, bool correcting)
        {
            var correction = HeadCorrection.Match(part);
            if (correction.Success)
            {
                correcting = true;
                at += correction.Length;
                part = part[correction.Length..];
            }
            HashSet<InquiryTopic>? corrected = correcting ? [] : null;
            if (correcting) ReadTerms(part, 0, 0, at, corrected, true);
            foreach (Match owner in Owner.Matches(part))
                ReadTerms(part, owner.Index, owner.Index + owner.Length, at, corrected, false);
        }

        void ReadTerms(string part, int head, int start, int at, HashSet<InquiryTopic>? corrected, bool requirePrior)
        {
            while (start < part.Length)
            {
                var match = Term.Match(part[start..]);
                if (!match.Success) break;
                int end = start + match.Length;
                string noun = match.Groups["noun"].Value;
                InquiryTopic topic = Ev.IsMatch(noun) ? InquiryTopic.ElectricVehicles :
                    Rooms.IsMatch(noun) ? InquiryTopic.Rooms : InquiryTopic.SecondGarage;
                int count = ReadNumber(match.Groups["n"].Value);
                bool multiple = match.Groups["more"].Success || match.Groups["alternative"].Success;
                var tail = part.AsSpan(end);
                if (Unquoted(at + head, end - head) && !Modifier.IsMatch(tail) &&
                    !DisposedBefore.IsMatch(part.AsSpan(0, head)) && !DisposedAfter.IsMatch(tail) &&
                    (topic != InquiryTopic.SecondGarage || count == 2 || multiple))
                {
                    found.TryGetValue(topic, out var existing);
                    if (!requirePrior || existing is { Count: not null } || existing?.Conflicting == true)
                    {
                        bool correcting = corrected?.Add(topic) == true;
                        bool conflict = multiple || !correcting && (existing?.Conflicting == true ||
                            existing?.Count is int previous && previous != count);
                        if (conflict || correcting || existing?.Count is null)
                            found[topic] = new(existing?.At ?? at + head, part[head..end], conflict ? null : count, conflict);
                    }
                }
                var next = Continuation.Match(part[end..]);
                if (!next.Success) break;
                start = head = end + next.Length;
            }
        }
    }

    static bool[]? QuotedCharacters(string text)
    {
        bool[]? mask = null;
        char ends = '\0';
        for (int i = 0; i < text.Length; ++i)
        {
            char c = text[i];
            if (ends != '\0')
            {
                mask![i] = true;
                if (c == ends && (c is not ('\'' or '’') || i == text.Length - 1 || !char.IsLetterOrDigit(text[i + 1])))
                    ends = '\0';
            }
            else
            {
                ends = c switch
                {
                    '"' => '"',
                    '“' => '”',
                    '‘' => '’',
                    '\'' when i == 0 || char.IsWhiteSpace(text[i - 1]) || text[i - 1] is '(' or ',' or ':' => '\'',
                    _ => '\0'
                };
                if (ends != '\0') (mask ??= new bool[text.Length])[i] = true;
            }
        }
        return mask;
    }

    static int ReadNumber(string value) =>
        int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int count) ? count :
        value.ToLowerInvariant() switch
        {
            "zero" => 0, "one" => 1, "two" => 2, "three" => 3, "four" => 4, "five" => 5,
            "six" => 6, "seven" => 7, "eight" => 8, "nine" => 9, "ten" => 10,
            "eleven" => 11, "twelve" => 12, _ => throw new InvalidOperationException("Unsupported count.")
        };
}
