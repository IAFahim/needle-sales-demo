using System.Text.RegularExpressions;

// Small talk around an answer: "thank you", "hi Emma", "okay", "how are you".
// People say these all the time on a call. None of them is an answer, and none
// of them should spend the question's retry budget or end the call.
static class Courtesy
{
    public enum Kind { None, Thanks, Greeting, HowAreYou, Filler, Hold, Repeat }

    const string Gap = @"[\s,.!?;:…-]*";
    const string Unit = @"(?:thank you(?: (?:so|very) much)?(?: for (?:calling|asking|checking(?: in)?|your time|that))?|thanks(?: (?:a lot|so much|for (?:calling|asking|that)))?" +
        @"|okay|ok|alright|all right|great|cool|perfect|sounds good|got it|i see" +
        @"|hi|hello|hey|hiya|good (?:morning|afternoon|evening)|nice to (?:meet|hear from) you" +
        @"|how are you(?: doing)?(?: today)?|how's it going|how are things" +
        @"|i'm back|okay i'm back|i'm here|sorry about that|sorry for the wait|thanks for waiting|thanks for holding" +
        @"|unfortunately|sadly|i'm afraid|sorry|oh|ah|uh|um|hmm+|mm|well|but|and|so)(?: emma)?";
    // Only thanks and greetings come off the end: "the roof is great" keeps its "great".
    const string Tail = @"(?:thank you(?: (?:so|very) much)?(?: for (?:calling|asking|checking(?: in)?|your time|that))?|thanks(?: (?:a lot|so much|for (?:calling|asking|that)))?" +
        @"|how are you(?: doing)?(?: today)?|how about you|and you|and yourself|nice to (?:meet|hear from) you)(?: emma)?";
    // "I'm good" answers "would you like a battery?" as a no, so it only counts as small talk while greeting.
    const string GreetingReply = @"|i'm (?:good|fine|great|well|okay|doing (?:good|well|great|fine|okay|alright))|not bad|doing (?:good|well|great|fine)";

    static readonly Regex Leading = Build(@"\A(?:" + Unit + @"\b" + Gap + @")+");
    static readonly Regex Trailing = Build(@"(?:" + Gap + @"\b" + Tail + @")+" + Gap + @"\z");
    static readonly Regex LeadingGreeting = Build(@"\A(?:(?:" + Unit + GreetingReply + @")\b" + Gap + @")+");
    static readonly Regex TrailingGreeting = Build(@"(?:" + Gap + @"\b(?:" + Tail + GreetingReply + @"))+" + Gap + @"\z");
    // The "thanks" in "no thanks" is the answer, never small talk.
    static readonly Regex NoThanks = Build(@"\bno[,.]? thank(?:s| you)\b");
    static readonly Regex Asked = Build(@"\bhow (?:are you|are things|'s it going|is it going)\b|\bhow's it going\b");
    static readonly Regex Thanked = Build(@"\bthank(?:s| you)\b");
    static readonly Regex Greeted = Build(@"\b(?:hi|hello|hey|hiya|good (?:morning|afternoon|evening))\b");
    static readonly Regex HoldOn = Build(@"\A(?:(?:um|uh|oh|okay|ok|sure|yeah)[\s,.]+)*(?:(?:can|could) you (?:hold on|hang on|give me a (?:sec|second|moment|minute)|wait a (?:sec|second|moment|minute))(?: (?:a|one) (?:sec|second|moment|minute))?|(?:hold|hang) on(?: (?:a|one|just a) (?:sec|second|moment|minute))?|one (?:sec|second|moment|minute)|just a (?:sec|second|moment|minute)|give me a (?:sec|second|moment|minute)|let me (?:think|see|check)(?: (?:my|the|our) (?:calendar|schedule))?|wait a (?:sec|second|moment|minute))(?: please)?" + Gap + @"\z");
    static readonly Regex Again = Build(@"\A(?:(?:um|uh|oh|sorry)[\s,.]+)*(?:what|huh|pardon(?: me)?|come again|sorry|excuse me|say (?:that|it) again|(?:i )?didn't (?:catch|hear|get) (?:that|you|it)|(?:i'm )?sorry,? (?:i )?didn't (?:catch|hear|get) (?:that|you|it)|(?:can|could|would) you (?:repeat|say) (?:that|it|the question)(?: again)?|(?:sorry,? )?who|(?:can|could) you speak (?:up|louder)|speak (?:up|louder)|you(?:'re| are) (?:breaking|cutting) up|you cut out|(?:it's a |sorry,? )?(?:bad|poor) (?:connection|line|reception)|i (?:can't|couldn't) hear you)(?: please)?" + Gap + @"\z");
    // A question tacked onto an answer: "Yes, who's calling?" The answer still counts.
    static readonly Regex Aside = Build(@"[\s,.!;-]+(?<ask>why|why do you ask|who(?:'s| is) (?:calling|this|it)|who are you|what(?:'s| is) (?:this|it|the call) (?:about|regarding|for)|what do you need|how can i help(?: you)?|what can i do for you)[?.!\s]*\z");

    static Regex Build(string pattern) => new(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public static bool Protected(string words) => NoThanks.IsMatch(words);

    // Returns the answer left after taking small talk off both ends. Empty means the
    // whole turn was small talk.
    public static string Strip(string words, bool greeting)
    {
        if (Protected(words) || UhHuh.IsMatch(words)) return words;
        var lead = greeting ? LeadingGreeting : Leading;
        var tail = greeting ? TrailingGreeting : Trailing;
        var core = lead.Replace(words.Trim(), "", 1);
        core = tail.Replace(core, "", 1);
        return core.Trim().Trim(',', ';', ':', '-').Trim();
    }

    // Splits "Yes, who's calling?" into the answer and whether they asked who (true) or why (false).
    static readonly Regex LeadAside = Build(@"\A(?<ask>who(?:'s| is) (?:asking|calling|this|it)|who are you|why do you ask)[?.,!]+\s+");

    public static (string Answer, bool? Who) SplitAside(string words)
    {
        var lead = LeadAside.Match(words);
        if (lead.Success && lead.Length < words.Length)
            return (words[lead.Length..].Trim(), lead.Groups["ask"].Value.StartsWith("who", StringComparison.OrdinalIgnoreCase));
        var match = Aside.Match(words);
        if (!match.Success || match.Index == 0) return (words, null);
        var ask = match.Groups["ask"].Value.ToLowerInvariant();
        return (words[..match.Index].Trim(), ask.StartsWith("who", StringComparison.Ordinal));
    }

    // "Uh-huh" is a yes, not "uh" followed by "huh?".
    static readonly Regex UhHuh = Build(@"\A\s*uh[- ]?huh\b");

    public static Kind Read(string words, string core)
    {
        if (UhHuh.IsMatch(words)) return Kind.None;
        if (core.Length > 0)
        {
            if (HoldOn.IsMatch(core)) return Kind.Hold;
            if (Again.IsMatch(core)) return Kind.Repeat;
            return Kind.None;
        }
        if (Again.IsMatch(words)) return Kind.Repeat;
        if (Asked.IsMatch(words)) return Kind.HowAreYou;
        if (Thanked.IsMatch(words)) return Kind.Thanks;
        if (Greeted.IsMatch(words)) return Kind.Greeting;
        return Kind.Filler;
    }

    public static string Reply(Kind kind, string question, int turn) => kind switch
    {
        Kind.HowAreYou => "I'm doing well, thanks for asking. " + question,
        Kind.Thanks => (turn % 2 == 0 ? "You're welcome. " : "Of course. ") + question,
        Kind.Greeting => "Hi there. " + question,
        Kind.Hold => "Sure, take your time.",
        Kind.Repeat => "Sure. " + question,
        _ => (turn % 2 == 0 ? "Just to check, " : "So, ") + char.ToLowerInvariant(question[0]) + question[1..]
    };
}
