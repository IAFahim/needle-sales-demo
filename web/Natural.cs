using System.Text.Json;
using System.Text.RegularExpressions;
using Machines;

static class Natural
{
    static readonly Dictionary<string, string> Lines = Load();
    static Dictionary<string, string> Load()
    {
        using var file = typeof(Natural).Assembly.GetManifestResourceStream("natural-lines.json")!;
        return JsonSerializer.Deserialize<Dictionary<string, string>>(file)!;
    }

    public static string Line(string key) => Lines[key];
    static readonly string[] Keys = ["", "Identity", "Homeowner", "Utility", "Solar", "Bill", "BillOver100",
        "RoofType", "RoofCondition", "Shade", "BillsCurrent", "Credit", "Ownership", "TrueUp", "TrueUpAmount",
        "Battery", "Ev", "PanelsEnough"];
    public static string Question(int id, string fallback) =>
        id > 0 && id < Keys.Length ? Line(Keys[id]) : fallback;

    static Regex Pattern(string p) => new(p, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
    static readonly Regex Trailing = Pattern(@"\b(?:aren't we using|are we using|are you using|i was going to ask|i wanted to ask|what was i|i was wondering if)(?: when| the| uh| um)?[.?!… ]*$");
    static readonly Regex Correction = Pattern(@"^(?:(?:no|wait|sorry|actually|uh|um)[,!. ]+)*(?:i (?:meant|said)|correction|you misheard me)[,:.!\s-]+(?<new>.+)$");
    static readonly Regex Filler = Pattern(@"^(?:(?:okay|ok|got it|great|perfect|oh|absolutely|all right|alright|understood|sure|i see|uh+|um+|ah+|thanks for (?:that|clarifying|confirming|sharing|telling me|letting me know)|thank you for (?:confirming|sharing|letting me know)|thanks|thank you)(?:,? sam)?[,!.\s—-]+)+");
    static readonly Regex Meta = Pattern(@"\b(?:simulated|simulation|demo|role.play|test (?:profile|call)|fictional|practice call|sample email)\b");
    static readonly Regex AsksAboutDemo = Pattern(@"\b(?:real|ai|bot|simulation|demo|test|qwen|details|data|my (?:name|address|number)|how (?:did|do) you know|where did you get)\b");
    static readonly Regex UtilitySound = Pattern(@"^(?:(?:yes|yeah|uh|um)[, ]+)*(?:p[ .]?[gd]\s*(?:n|and|&)\s*(?:e|a)|dna)[., ]+(?:yes|yeah|correct)[.! ]*$");
    static readonly Regex PanelSound = Pattern(@"^(?:(?:yeah|yes|uh|um|so)[, ]+)*(?:they are|they're|the panels are) (?:uh[ ,]+)?least(?:,? i think)?[.! ]*$");
    static readonly Regex HomeSound = Pattern(@"^(?:i'm|i am|are you) on (?:the|my) phone[.?! ]*$");
    static readonly Regex PanelOn = Pattern(@"^(?:they are|they're|the panels are) on[.?! ]*$");
    static readonly Regex RetryName = Pattern(@"^(?:yeah|yes|yep)[,. ]+(?:it's |this is )?(?:some river|sam river|sam riviera|sam ripper)[.! ]*$");
    static readonly Regex Answer = Pattern(@"^(?:yes|yes sir|yes ma'am|yes this is sam|yes speaking|yeah|yep|no|nope|not yet|i own the home|i own the house|they are owned|they are leased|i rent|we own them|we lease them)$");
    static readonly Regex UncertainUtility = Pattern(@"^(?:dna|p[ .]?[gd]\s*(?:n|and|&)\s*a)[.?! ]*$");

    public static string? Replacement(string? text) =>
        text != null && Correction.Match(text.Trim()) is { Success: true } m ? m.Groups["new"].Value.Trim() : null;

    public static string Interpret(int id, string words) => id switch
    {
        Questions.Utility when UtilitySound.IsMatch(words) => "PG&E, yes.",
        Questions.Ownership when PanelSound.IsMatch(words) => "They are leased.",
        Questions.Identity when RetryName.IsMatch(words) => "Yes, this is Sam.",
        _ => words
    };
    public static string? Check(int id, string words) => Trailing.IsMatch(words) ? Line("Trailing") : id switch
    {
        Questions.Utility when UncertainUtility.IsMatch(words) => Line("RetryUtility"),
        Questions.Ownership when PanelOn.IsMatch(words) => Line("RetryPanels"),
        Questions.Homeowner when HomeSound.IsMatch(words) => Line("RetryOwner"),
        _ => null
    };

    // Only short literal answers to the same unambiguous question share a Qwen label.
    // No dialogue, contact details, amounts, appointment confirmations or generated prose are cached.
    public static string? ShortAnswer(int id, string words, IReadOnlyList<Turn> history)
    {
        if (id is <= 0 or > 17 || words.Contains('?') || history.LastOrDefault()?.Applied is "Clarify" or "Answer question" or "Wait") return null;
        var key = string.Join(" ", words.ToLowerInvariant().Replace(",", "").TrimEnd('!', '.').Split(' ', StringSplitOptions.RemoveEmptyEntries));
        if (!Answer.IsMatch(key)) return null;
        if (key is "yes" or "yes sir" or "yes ma'am" or "yeah" or "yep") return "yes";
        return key == "nope" ? "no" : key;
    }

    public static string Clean(string line, string caller, bool allowEmpty = false)
    {
        var text = Filler.Replace(line.Trim(), "").Trim();
        if (text.Length == 0) return allowEmpty ? "" : Line("Retry");
        if (Meta.IsMatch(text) && !AsksAboutDemo.IsMatch(caller))
        {
            text = Regex.Replace(text, @"\b(?:in|for) (?:this|the) (?:simulation|demo|test call|test profile|fictional profile)[, ]*", " ", RegexOptions.IgnoreCase).Trim();
            if (Meta.IsMatch(text)) return allowEmpty ? "" : Line("Retry");
        }
        return text.Length == 0 ? Line("Retry") : char.ToUpperInvariant(text[0]) + text[1..];
    }

    public static string BookingLine(string text, string action) => action switch
    {
        "Offer days again" => "I have Tuesday or Wednesday open. Could either day work?",
        "Offer formats" => "I can offer a home visit or Google Meet. Would a home visit work?",
        "Offer times" => "How about ten, noon, four or six Pacific?",
        "Callback" => Line("Callback"),
        "Booking unconfirmed" => "Let's leave that open for now. Have a good day.",
        "Sample email kept" => "No email needed. " + text[(text.IndexOf(". ", StringComparison.Ordinal) + 2)..],
        _ => Clean(text, "")
    };
}
