#nullable enable
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace SalesScenario;

internal sealed record SpokenDay(string? Weekday, int Month = 0, int Day = 0, int? Year = null, bool OrdinalOnly = false,
    int? Offset = null, bool Invalid = false, DayOfWeek? Required = null)
{
    public DateOnly? Resolve(DateOnly today)
    {
        if (Invalid) return null;
        DateOnly? found;
        if (Offset is int offset)
            found = DateOnly.MaxValue.DayNumber - today.DayNumber < offset ? null : today.AddDays(offset);
        else if (OrdinalOnly)
        {
            found = Day >= today.Day ? SpokenText.TryDate(today.Year, today.Month, Day) : null;
            if (found is null && Day < today.Day)
                found = today.Month == 12 ? SpokenText.TryDate(today.Year + 1, 1, Day) : SpokenText.TryDate(today.Year, today.Month + 1, Day);
        }
        else if (Year is int year)
            found = SpokenText.TryDate(year, Month, Day) is DateOnly exact && exact >= today ? exact : null;
        else
        {
            found = SpokenText.TryDate(today.Year, Month, Day);
            if (found is null || found < today)
                found = SpokenText.TryDate(today.Year + 1, Month, Day) is DateOnly next && next.DayNumber - today.DayNumber <= 183
                    ? next : null;
        }
        return found is DateOnly value && (Required is null || value.DayOfWeek == Required) ? value : null;
    }
}

internal static class SpokenText
{
    static Regex R(string p) => new(p, RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    static readonly string[] Units = ["", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine"];
    static readonly string[] Teens = ["ten", "eleven", "twelve", "thirteen", "fourteen", "fifteen", "sixteen",
        "seventeen", "eighteen", "nineteen"];
    static readonly string[] UnitOrdinals = ["", "first", "second", "third", "fourth", "fifth", "sixth", "seventh", "eighth", "ninth"];
    static readonly string[] TeenOrdinals = ["tenth", "eleventh", "twelfth", "thirteenth", "fourteenth", "fifteenth", "sixteenth",
        "seventeenth", "eighteenth", "nineteenth"];
    static readonly Dictionary<string, int> DayWords = BuildDays(includeCardinal: true);
    static readonly Dictionary<string, int> OrdinalWords = BuildDays(includeCardinal: false);
    static readonly Dictionary<string, int> MinuteWords = BuildMinutes();
    static readonly Dictionary<string, int> HourWords = Enumerable.Range(1, 12)
        .ToDictionary(h => h < 10 ? Units[h] : Teens[h - 10], h => h, StringComparer.Ordinal);
    static readonly Dictionary<string, int> Months = new(StringComparer.Ordinal)
    {
        ["january"] = 1, ["february"] = 2, ["march"] = 3, ["april"] = 4, ["may"] = 5, ["june"] = 6, ["july"] = 7,
        ["august"] = 8, ["september"] = 9, ["october"] = 10, ["november"] = 11, ["december"] = 12,
        ["jan"] = 1, ["feb"] = 2, ["mar"] = 3, ["apr"] = 4, ["jun"] = 6, ["jul"] = 7, ["aug"] = 8, ["sep"] = 9,
        ["sept"] = 9, ["oct"] = 10, ["nov"] = 11, ["dec"] = 12
    };
    static readonly Dictionary<string, string> Weekdays = new(StringComparer.Ordinal)
    {
        ["monday"] = "Monday", ["tuesday"] = "Tuesday", ["wednesday"] = "Wednesday", ["thursday"] = "Thursday",
        ["friday"] = "Friday", ["saturday"] = "Saturday", ["sunday"] = "Sunday", ["mon"] = "Monday", ["tue"] = "Tuesday",
        ["tues"] = "Tuesday", ["wed"] = "Wednesday", ["thu"] = "Thursday", ["thur"] = "Thursday", ["thurs"] = "Thursday",
        ["fri"] = "Friday", ["sat"] = "Saturday", ["sun"] = "Sunday"
    };
    static readonly HashSet<string> Fillers = new(StringComparer.Ordinal) { "um", "umm", "uh", "uhh", "uhm", "er", "erm", "hmm", "mm" };

    static string Alternation(IEnumerable<string> words) =>
        string.Join('|', words.OrderByDescending(w => w.Length).Select(Regex.Escape));

    static readonly string Wd = "(?:" + Alternation(Weekdays.Keys) + @")\.?";
    static readonly string MonthPattern = "(?:" + Alternation(Months.Keys) + ")";
    static readonly string DayPattern = "(?:" + Alternation(DayWords.Keys) + @"|[0-9]{1,2}(?:st|nd|rd|th)?)";
    static readonly string OrdinalPattern = "(?:" + Alternation(OrdinalWords.Keys) + @"|[0-9]{1,2}(?:st|nd|rd|th))";
    static readonly Regex Lead = R(@"\A(?:i (?:need|want|would like)|i'd like|can i (?:get|have)) an(?:y)? appointment (?:on |for |in )?");
    static readonly Regex Ack = R(@"\A(?:(?:yeah|yes|yep|yup|okay|ok|sure|so|well|alright|oh)(?:,\s*|\s+))+");
    static readonly Regex Politeness = R(@"(?:,?\s+(?:please|thanks|thank you))+\z");
    static readonly Regex Markers = R(@",\s*no\s*,|,?\s*\b(?:no,?\s+wait|no,?\s+sorry|wait|sorry|actually|i mean|or rather)\b\s*,?");
    static readonly Regex DatePrefix = R(@"\A(?:on|how about|what about|let's do|lets do|let's say|lets say|let's go with|lets go with|" +
        @"go with|i'd prefer|i prefer|i'd say|i want|make it|make that)\s+");
    static readonly Regex TimePrefix = R(@"\A(?:at|how about|what about|let's do|lets do|let's say|lets say|make it|make that|" +
        @"i'd prefer|i prefer|let's go with|lets go with|go with)\s+");
    static readonly Regex Suffix = R(@"(?:\s+(?:works(?: for (?:me|us))?|would work|sounds good|is (?:good|fine|great|best|perfect)" +
        @"(?: for (?:me|us))?|would be (?:great|good|best|perfect|fine))|'s (?:good|fine|great|perfect|best))\z");
    static readonly Regex HeardFiller = R(@"\Ai'm " + Wd + @" (?:works|would work|sounds good|is (?:good|fine|great|best|perfect))\b");
    static readonly Regex ThisWeekday = R(@"\Athis (?:coming )?(?<wd>" + Wd + @")\z");
    static readonly Regex BareWeekday = R(@"\A(?<wd>" + Wd + @")\z");
    static readonly Regex WeekdayDate = R(@"\A(?<wd>" + Wd + @"),? (?<rest>.+)\z");
    static readonly Regex Slash = R(@"\A(?<m>[0-9]{1,2})/(?<d>[0-9]{1,2})(?:/(?<y>[0-9]{4}))?\z");
    static readonly Regex MonthDay = R(@"\A(?<mon>" + MonthPattern + @")\.? (?:the )?(?<day>" + DayPattern + @")(?:,? (?<y>[0-9]{4}))?\z");
    static readonly Regex DayOfMonth = R(@"\A(?:the )?(?<day>" + OrdinalPattern + @") of (?<mon>" + MonthPattern + @")(?:,? (?<y>[0-9]{4}))?\z");
    static readonly Regex TheOrdinal = R(@"\Athe (?<day>" + OrdinalPattern + @")\z");
    static readonly Regex DigitTime = R(@"\A(?<h>[0-9]{1,2})(?::(?<mm>[0-9]{2}))?\s?(?<ap>am|pm)\z");
    static readonly Regex ClockTime = R(@"\A(?<h>[0-9]{2}):(?<mm>[0-9]{2})\z");
    static readonly Regex WordTime = R(@"\A(?<h>" + Alternation(HourWords.Keys) + @")(?:[ -](?<mw>" + Alternation(MinuteWords.Keys) + @"))?" +
        @" (?:(?<ap>am|pm)|in the (?<part>morning|afternoon|evening)|at (?<part>night))\z");

    static Dictionary<string, int> BuildDays(bool includeCardinal)
    {
        var map = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int n = 1; n <= 31; n++)
        {
            string ordinal = n < 10 ? UnitOrdinals[n] : n < 20 ? TeenOrdinals[n - 10] : n % 10 == 0
                ? (n == 20 ? "twentieth" : "thirtieth") : null!;
            string cardinal = n < 10 ? Units[n] : n < 20 ? Teens[n - 10] : n % 10 == 0 ? (n == 20 ? "twenty" : "thirty") : null!;
            if (n > 20 && n % 10 != 0)
            {
                string tens = n < 30 ? "twenty" : "thirty";
                foreach (var join in new[] { " ", "-" })
                {
                    map[tens + join + UnitOrdinals[n % 10]] = n;
                    if (includeCardinal) map[tens + join + Units[n % 10]] = n;
                }
            }
            else
            {
                map[ordinal] = n;
                if (includeCardinal) map[cardinal] = n;
            }
        }
        return map;
    }

    static Dictionary<string, int> BuildMinutes()
    {
        var map = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int n = 1; n <= 9; n++) map["oh " + Units[n]] = n;
        for (int n = 10; n <= 19; n++) map[Teens[n - 10]] = n;
        foreach (var (word, tens) in new[] { ("twenty", 20), ("thirty", 30), ("forty", 40), ("fifty", 50) })
        {
            map[word] = tens;
            for (int n = 1; n <= 9; n++)
            {
                map[word + " " + Units[n]] = tens + n;
                map[word + "-" + Units[n]] = tens + n;
            }
        }
        return map;
    }

    internal static DateOnly? TryDate(int year, int month, int day) =>
        year is >= 1 and <= 9999 && month is >= 1 and <= 12 && day >= 1 && day <= DateTime.DaysInMonth(year, month)
            ? new DateOnly(year, month, day) : null;

    public static string Normalize(string text)
    {
        var s = text.ToLowerInvariant().Replace('’', '\'');
        foreach (var (from, to) in new[] { ("a. m.", "am"), ("p. m.", "pm"), ("a.m.", "am"), ("p.m.", "pm") })
            s = s.Replace(from, to, StringComparison.Ordinal);
        s = string.Join(' ', s.Trim().TrimEnd('.', '?', '!').Split(' ', StringSplitOptions.RemoveEmptyEntries));
        if (s.EndsWith("a.m", StringComparison.Ordinal) || s.EndsWith("p.m", StringComparison.Ordinal)) s = s[..^3] + s[^3] + "m";
        return s;
    }

    public static string Clean(string normalized)
    {
        var text = normalized.Replace("…", ", ").Replace("...", ", ").Replace(" - ", ", ").Replace(" — ", ", ")
            .Replace("a.m.", "am").Replace("p.m.", "pm");
        var tokens = new List<string>();
        foreach (var raw in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var word = raw;
            bool pause = false;
            while (word.Length > 0 && word[^1] is ',' or ';' or '!' or '?' or '.')
            {
                char last = word[^1];
                word = word[..^1];
                if (last != '.' || !Months.ContainsKey(word)) pause = true;
            }
            if (word.Length > 0 && !Fillers.Contains(word)) tokens.Add(word);
            if (pause) tokens.Add(",");
        }
        var builder = new StringBuilder();
        foreach (var token in tokens)
        {
            if (token == ",")
            {
                if (builder.Length > 0 && builder[^1] != ',') builder.Append(',');
                continue;
            }
            if (builder.Length > 0) builder.Append(' ');
            builder.Append(token);
        }
        return builder.ToString().Trim(',', ' ');
    }

    static string Strip(Regex pattern, string s)
    {
        var match = pattern.Match(s);
        return match.Success ? (match.Index == 0 ? s[match.Length..] : s[..match.Index]).Trim(',', ' ') : s;
    }

    static string Halve(string s)
    {
        int comma = s.IndexOf(", ", StringComparison.Ordinal);
        if (comma > 0 && s[..comma] == s[(comma + 2)..]) return s[..comma];
        var words = s.Split(' ');
        return words.Length % 2 == 0 && words.Length > 0 &&
            words.Take(words.Length / 2).SequenceEqual(words.Skip(words.Length / 2)) ? string.Join(' ', words.Take(words.Length / 2)) : s;
    }

    static List<string>? Segments(string s, out bool marked)
    {
        var parts = Markers.Split(s).Select(p => p.Trim(',', ' ')).Where(p => p.Length > 0).ToList();
        var markers = Markers.Matches(s);
        marked = markers.Count != 0;
        if (marked && s.AsSpan(markers[^1].Index + markers[^1].Length).Trim(", ").IsEmpty) return null;
        return parts.Count == 0 ? null : parts;
    }

    public static (string Kind, SpokenDay[] Days)? Dates(string cleaned, bool inCalendar)
    {
        var s = Strip(Ack, cleaned);
        var lead = Lead.Match(s);
        if (lead.Success) s = s[lead.Length..].Trim(',', ' ');
        else if (!inCalendar) return null;
        s = Strip(Politeness, Strip(Ack, s));
        if (HeardFiller.IsMatch(s)) s = s["i'm ".Length..];
        var segments = Segments(s, out bool marked);
        if (segments is null) return null;
        if (marked)
        {
            SpokenDay? last = null;
            foreach (var segment in segments)
                if ((last = Day(segment)) is null) return null;
            return ("Corrected", [last!]);
        }
        var options = s.Split(" or ");
        if (options.Length == 2 && Day(options[0].StartsWith("either ", StringComparison.Ordinal) ? options[0][7..] : options[0]) is { } a &&
            Day(options[1]) is { } b) return ("Options", [a, b]);
        return Day(s) is { } single ? ("Preference", [single]) : null;
    }

    static SpokenDay? Day(string segment)
    {
        var s = Halve(Strip(Suffix, Strip(DatePrefix, Halve(segment.Trim(',', ' ')))));
        if (s == "tomorrow") return new(null, Offset: 1);
        if (s == "the day after tomorrow") return new(null, Offset: 2);
        if ((ThisWeekday.Match(s) is { Success: true } m || (m = BareWeekday.Match(s)).Success))
            return new(Weekdays[m.Groups["wd"].Value.TrimEnd('.')]);
        if (WeekdayDate.Match(s) is { Success: true } wd && Explicit(wd.Groups["rest"].Value) is { } dated)
            return dated with { Required = Enum.Parse<DayOfWeek>(Weekdays[wd.Groups["wd"].Value.TrimEnd('.')]) };
        return Explicit(s);
    }

    static SpokenDay? Explicit(string s)
    {
        if (Slash.Match(s) is { Success: true } slash)
            return Make(int.Parse(slash.Groups["m"].Value, CultureInfo.InvariantCulture),
                int.Parse(slash.Groups["d"].Value, CultureInfo.InvariantCulture), slash.Groups["y"]);
        if ((MonthDay.Match(s) is { Success: true } named || (named = DayOfMonth.Match(s)).Success))
            return Make(Months[named.Groups["mon"].Value], DayNumber(named.Groups["day"].Value), named.Groups["y"]);
        if (TheOrdinal.Match(s) is { Success: true } ordinal)
        {
            int day = DayNumber(ordinal.Groups["day"].Value);
            return day is >= 1 and <= 31 ? new(null, Day: day, OrdinalOnly: true) : new(null, Invalid: true);
        }
        return null;
    }

    static SpokenDay Make(int month, int day, Group year)
    {
        int? y = year.Success ? int.Parse(year.Value, CultureInfo.InvariantCulture) : null;
        bool valid = month is >= 1 and <= 12 && day >= 1 && day <= DateTime.DaysInMonth(y ?? 2000, month);
        return valid ? new(null, month, day, y) : new(null, Invalid: true);
    }

    static int DayNumber(string value) =>
        DayWords.TryGetValue(value, out int word) ? word :
        int.TryParse(value.TrimEnd('s', 't', 'n', 'd', 'r', 'h'), NumberStyles.None, CultureInfo.InvariantCulture, out int digits)
            ? digits : 0;

    public static TimeOnly? Time(string normalized)
    {
        var s = Strip(Politeness, Strip(Ack, Clean(normalized)));
        var segments = Segments(s, out bool marked);
        if (segments is null || !marked && segments.Count != 1) return null;
        TimeOnly? last = null;
        foreach (var segment in segments)
            if ((last = Clock(segment)) is null) return null;
        return last;
    }

    static TimeOnly? Clock(string segment)
    {
        var s = Halve(Strip(Suffix, Strip(TimePrefix, Halve(segment.Trim(',', ' ')))));
        if (s is "noon" or "twelve noon") return new TimeOnly(12, 0);
        if (s is "midnight" or "twelve midnight") return new TimeOnly(0, 0);
        if (DigitTime.Match(s) is { Success: true } digit)
            return Hour(int.Parse(digit.Groups["h"].Value, CultureInfo.InvariantCulture),
                digit.Groups["mm"].Success ? int.Parse(digit.Groups["mm"].Value, CultureInfo.InvariantCulture) : 0, digit.Groups["ap"].Value);
        if (ClockTime.Match(s) is { Success: true } clock &&
            int.Parse(clock.Groups["h"].Value, CultureInfo.InvariantCulture) is int h24 and < 24 &&
            int.Parse(clock.Groups["mm"].Value, CultureInfo.InvariantCulture) is int m24 and < 60)
            return new TimeOnly(h24, m24);
        if (WordTime.Match(s) is { Success: true } word)
        {
            int hour = HourWords[word.Groups["h"].Value];
            int minute = word.Groups["mw"].Success ? MinuteWords[word.Groups["mw"].Value] : 0;
            if (word.Groups["ap"].Success) return Hour(hour, minute, word.Groups["ap"].Value);
            int? resolved = word.Groups["part"].Value switch
            {
                "morning" when hour < 12 => hour,
                "afternoon" when hour == 12 => 12,
                "afternoon" when hour <= 6 => hour + 12,
                "evening" when hour is >= 5 and < 12 => hour + 12,
                "night" when hour is >= 6 and < 12 => hour + 12,
                _ => null
            };
            return resolved is int value ? new TimeOnly(value, minute) : null;
        }
        return null;
    }

    static TimeOnly? Hour(int hour, int minute, string meridiem) =>
        hour is < 1 or > 12 || minute > 59 ? null :
        new TimeOnly(meridiem == "am" ? hour % 12 : hour % 12 + 12, minute);
}
