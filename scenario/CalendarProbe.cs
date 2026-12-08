#nullable enable
using System.Globalization;
using System.Text.RegularExpressions;

namespace SalesScenario;

public sealed class CalendarProposal
{
    readonly string[] weekdays, dates;
    public string Kind { get; }
    public string[] Weekdays => (string[])weekdays.Clone();
    public string[] Dates => (string[])dates.Clone();
    public string? Reply { get; }
    internal DateOnly? SameDay { get; }

    internal CalendarProposal(string kind, string[] weekdays, string[] dates, string? reply, DateOnly? sameDay = null) =>
        (Kind, this.weekdays, this.dates, Reply, SameDay) = (kind, weekdays, dates, reply, sameDay);
}

public static class CalendarProbe
{
    const string Lead = @"(?:i (?:need|want|would like)|i'd like|can i (?:get|have)) an appointment (?:on |for |in )?";
    const string Day = "(?:monday|tuesday|wednesday|thursday|friday|saturday|sunday)";
    const string WithdrawClause = "(?:forget that appointment|(?:i )?(?:do not|don't) (?:want to )?(?:book|schedule) " +
        "(?:anything|it|that appointment|(?:an|the) appointment(?: (?:on |for |in )?" + Day + ")?|" + Day + "))";
    static readonly Regex MatchTurn = new(@"\A(?<lead>" + Lead + @")?(?<a>" + Day +
        @")(?:(?: or (?:" + Lead + @")?(?<b>" + Day + @")|,? actually,? (?<c>" + Day + @")))?\z",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
    static readonly Regex ContextChoice = new(@"\A(?:(?:i (?:want|prefer)|let's do|make it) )?(?:that |this )?(?<day>" + Day + @")\z",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
    static readonly Regex Revise = new(@"\Aactually,? (?<c>" + Day + @")\z",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
    static readonly Regex Withdraw = new(@"\A(?:no,? )?" + WithdrawClause + @"(?:[.;] " + WithdrawClause + @")?\z",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
    static readonly Regex WithdrawDay = new(@"\b" + Day + @"\b", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
    static readonly Regex AskCallback = new(
        @"\A(?:(?:no, no, )?i(?:'m| am) (?:busy|in a meeting)[.,;]? )?(?:please,? )?" +
        @"(?:(?:can|could|would) you (?:please )?)?(?:call me(?: back)?|give me a call) later(?: instead)?(?:,? please)?\z",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
    static readonly CalendarProposal None = new("Ignored", [], [], null);
    internal const string IdentityReply = "No, I'm an automated assistant, not a human.";
    internal static readonly CalendarProposal Identity = new("IdentityQuestion", [], [], IdentityReply);
    static readonly CalendarProposal Withdrawn = new("Withdrawn", [], [], null);
    static readonly CalendarProposal Callback = new("CallbackRequest", [], [], "What day works for a callback?");
    static readonly string[] TimeFormats = ["h tt", "h:mm tt", "HH:mm", "h:mm:ss tt", "HH:mm:ss"];

    public static TimeOnly? ObserveTime(string? text)
    {
        if (text is null || text.Length > 64 || text.Any(char.IsControl) || SpeechCues.OptOut(text)) return null;
        var local = text.Trim().ToUpperInvariant().Replace("P.M.", "PM", StringComparison.Ordinal)
            .Replace("A.M.", "AM", StringComparison.Ordinal).TrimEnd('.', '?', '!').Trim();
        if (local.StartsWith("AT ", StringComparison.Ordinal)) local = local[3..].TrimStart();
        if (text.Length <= 40 && TimeOnly.TryParseExact(local, TimeFormats, CultureInfo.InvariantCulture,
            DateTimeStyles.None, out var resolved)) return resolved;
        return SpokenText.Time(SpokenText.Normalize(text));
    }

    public static CalendarProposal Observe(string? text, bool final, DateOnly? localDate, CalendarProposal? prior = null)
    {
        if (!final || text is null || text.Length > 512 || text.Any(char.IsControl) || SpeechCues.OptOut(text)) return None;
        string normalized = string.Join(' ', text.Trim().TrimEnd('.', '?', '!').TrimEnd()
            .Replace('’', '\'').ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries));
        if (AskCallback.IsMatch(normalized)) return Callback;
        normalized = StrayQuote(normalized);
        if (normalized is "are you human" or "are you a human") return Identity;
        if (prior?.SameDay is DateOnly same && same == localDate)
        {
            string day = same.DayOfWeek.ToString();
            bool next = normalized == "next " + day.ToLowerInvariant();
            if (normalized == "today" || next)
                return next && same.DayNumber > DateOnly.MaxValue.DayNumber - 7
                    ? new("Clarify", [day], [], "Which calendar date do you mean?")
                    : new("Preference", [day], [same.AddDays(next ? 7 : 0).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)], null);
        }
        bool inCalendar = prior?.Kind is "Preference" or "Corrected" or "Options" or "Clarify";
        if (inCalendar && Withdraw.IsMatch(normalized))
        {
            var clauses = normalized.Split('.', ';').Select(c => WithdrawDay.Match(c)).ToArray();
            if (clauses.Any(c => !c.Success)) return Withdrawn;
            var existing = prior!.Weekdays;
            var removed = clauses.Select(c => c.Value).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var kept = existing.Where(d => !removed.Contains(d)).ToArray();
            if (kept.Length == existing.Length)
                return new(prior.Kind, existing, prior.Dates, "That day is not in the current proposal.", prior.SameDay);
            if (kept.Length == 0) return Withdrawn;
            return Resolve(localDate, kept.Length == 1 ? "Preference" : "Options", kept);
        }
        var revised = Revise.Match(normalized);
        if (revised.Success) return inCalendar ? Resolve(localDate, "Corrected", revised.Groups["c"].Value) : None;
        if (inCalendar && ContextChoice.Match(normalized) is { Success: true } choice)
            return Resolve(localDate, "Preference", choice.Groups["day"].Value);
        var m = MatchTurn.Match(normalized);
        if (!m.Success || !(inCalendar || m.Groups["lead"].Success)) return Spoken(normalized, localDate, inCalendar) ?? None;
        if (m.Groups["c"].Success) return Resolve(localDate, "Corrected", m.Groups["c"].Value);
        string a = m.Groups["a"].Value;
        return m.Groups["b"].Success && a != m.Groups["b"].Value ?
            Resolve(localDate, "Options", a, m.Groups["b"].Value) : Resolve(localDate, "Preference", a);
    }

    static string StrayQuote(string text) =>
        text.StartsWith('"') && text.IndexOf('"', 1) < 0 && text.IndexOfAny(['“', '”', '‘']) < 0 ? text[1..].TrimStart() : text;

    static CalendarProposal? Spoken(string normalized, DateOnly? local, bool inCalendar)
    {
        var answer = SpokenText.Dates(SpokenText.Clean(normalized), inCalendar);
        if (answer is null) return null;
        var (kind, days) = answer.Value;
        if (days.All(d => d.Weekday is not null)) return Resolve(local, kind, days.Select(d => d.Weekday!).ToArray());
        if (!local.HasValue) return new("Clarify", [], [], "What is the caller’s local date?");
        var dates = new List<DateOnly>();
        foreach (var day in days)
        {
            var single = day.Weekday is not null ? Resolve(local, kind, day.Weekday) : null;
            if (single?.Kind == "Clarify") return single;
            DateOnly? resolved = single is not null
                ? DateOnly.ParseExact(single.Dates[0], "yyyy-MM-dd", CultureInfo.InvariantCulture)
                : day.Resolve(local.Value);
            if (resolved is not DateOnly value) return new("Clarify", [], [], "Which date do you mean?");
            dates.Add(value);
        }
        if (dates.Count == 2 && dates[0] == dates[1]) dates.RemoveAt(1);
        string finalKind = kind == "Options" && dates.Count == 1 ? "Preference" : kind;
        return new(finalKind, dates.Select(d => d.DayOfWeek.ToString()).ToArray(),
            dates.Select(d => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)).ToArray(), null);
    }

    static CalendarProposal Resolve(DateOnly? date, string kind, params string[] names)
    {
        DayOfWeek[] days = names.Select(s => Enum.Parse<DayOfWeek>(s, true)).Distinct().ToArray();
        string[] labels = days.Select(d => d.ToString()).ToArray();
        if (kind == "Options" && days.Length == 1) kind = "Preference";
        if (!date.HasValue) return new("Clarify", labels, [], "What is the caller’s local date?");
        var resolved = new string[labels.Length];
        for (int i = 0; i < days.Length; ++i)
        {
            int delta = ((int)days[i] - (int)date.Value.DayOfWeek + 7) % 7;
            if (delta == 0) return new("Clarify", labels, [], $"By {labels[i]}, do you mean today or next {labels[i]}?", date);
            if (DateOnly.MaxValue.DayNumber - date.Value.DayNumber < delta)
                return new("Clarify", labels, [], "Which calendar date do you mean?");
            resolved[i] = date.Value.AddDays(delta).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        }
        return new(kind, labels, resolved, null);
    }
}
