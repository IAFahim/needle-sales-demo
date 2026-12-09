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

    public bool Whole { get; init; }

    internal InquiryReport(InquiryFact[] facts) => Facts = Array.AsReadOnly(facts);

    public InquiryReport Covering(bool whole) => new(Facts.ToArray()) { Whole = whole };
}

public static class SpeechCues
{
    static readonly Regex OptOutCue = new(
        @"\b(?:stop|quit|cease)\s+(?:calling|phoning|ringing|contacting|texting|dialing|bothering|bugging|harassing|pestering)\b|" +
        @"\b(?:do\s+not|don't|don’t|dont|never)\s+(?:[a-z']+\s+){0,2}(?:call|phone|ring|contact|text|dial)\b|" +
        @"\b(?:take|get)\s+(?:me|us|my\s+(?:number|name)|this\s+(?:phone\s+)?number|our\s+number)\s+off\b|" +
        @"\b(?:remove|delete)\s+(?:me|us|my\s+(?:number|name|info)|this\s+(?:phone\s+)?number|our\s+number)\b|" +
        @"\bdo[\s-]+not[\s-]+call\b|\bno[\s-]+call\b|\b(?:no|any)\s+more\s+calls\b|\bunsubscribe\b|\bleave\s+(?:me|us)\s+alone\b|" +
        @"\bharass(?:ment|ing|ed)?\b|\breport(?:ing)?\s+(?:you|this|your\s+company)\b|\b(?:lose|forget|erase)\s+(?:my|our|this)\s+(?:phone\s+)?number\b|\bopt\s+(?:me\s+|us\s+)?out\b|\bdnc\b|" +
        @"\b(?:not|never|don't|don’t|dont)\s+(?:[a-z']+\s+){0,3}be\s+(?:called|contacted|phoned)\b|" +
        @"(?:\A|[.!?;,])\s*(?:(?:please|just|so|now|ok|okay|and|i\s+said)\s+)*stop(?:\s+(?:it|now|please|already|this|that))*\s*(?:[.!?;,]|\z)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    static readonly Regex DeclineCue = new(@"\b(?:not\s+interested|no\s+thanks|no\s+thank\s+you|i\s+decline)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    public static bool OptOut(string text) => OptOutCue.IsMatch(text);

    public static bool Decline(string text) => DeclineCue.IsMatch(text);
}

public static class InquiryProbe
{
    const string Vehicle = @"(?:e\.?\s?v(?:\s?\.?'?s)?|electric (?:cars?|vehicles?))";
    const string Room = @"rooms?";
    const string Garage = @"garages?";
    const string Number = @"(?:[0-9]{1,3}|zero|one|two|three|four|five|six|seven|eight|nine|ten|eleven|twelve|" +
        @"thirteen|fourteen|fifteen|sixteen|seventeen|eighteen|nineteen|twenty|an?)";
    const string Nouns = Vehicle + "|" + Room + "|" + Garage;
    static Regex R(string p) => new(p, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    static readonly Regex Clauses = R(@"(?:[^.!?;\r\n]|\.[a-z0-9])+");
    static readonly Regex Fire = R(@"\b(?:fire|smoke|smoking|flames?|burning|burn(?:s|ed)? down|overheating|thermal runaway)\b");
    const string Adjectives = @"(?:(?:whole|entire|solar|electric|home|main|power|car|ev) )*";
    const string Burnable = @"(?:house|home|garage|roof|attic|kitchen|basement|panels?|battery|batteries|system|inverter|charger|cars?|evs?|" +
        @"tesla|meter|breakers?(?: box| panel)?|outlets?|wires|wiring|powerwall|power wall|fuse box|junction box|cables?|cords?|plugs?|" +
        @"sockets?|walls?|ceiling|shed|carport|truck|vehicle|unit|dryer|stove|oven|transformer|apartment|building|place|thing)";
    const string Thing = @"(?:(?:my|our|the|a)(?: neighbou?r'?s| neighbou?rs')? " + Adjectives + Burnable + "|it|something|everything)";
    const string Burning = @"(?:on fire|burning|smoking|sparking|melting|full of smoke|filling (?:up )?with smoke|filled with smoke|" +
        @"in flames|engulfed|ablaze)";
    const string Gap = @"(?: (?:just|now|still|actually|literally|really|completely|totally|fully|all|already|currently|actively|" +
        @"definitely|[a-z]+ing and))*";
    static readonly Regex Active = R(@"\b(?:i (?:can )?(?:see|smell) (?:smoke|flames?|fire|sparks|something burning|burning)|" +
        @"(?:there is|there are|there’s|there's|theres) (?:a fire|fire|smoke|flames?|sparks)|" +
        Thing + @"(?: is| are|'s|’s)?" + Gap + " " + Burning + "|" +
        @"(?:we|i)(?: have| have got|'ve got|’ve got| got) (?:a )?fire|" +
        Thing + @"(?:'s|’s| just| has| have| already| is| are)* (?:caught|catching) (?:on )?fire|" +
        @"(?:smoke|flames?|sparks)(?: is| are|'s|’s)? (?:coming|pouring|billowing) (?:out of|from)|" +
        @"(?:smoke|flames?|fire)(?: is| are|'s|’s)? everywhere|sparks(?: are|'re)? flying|" +
        @"(?:a |the )?burning smell|smell of (?:burning|smoke)|smells (?:like|of) (?:something )?(?:burning|smoke)|" +
        @"(?:(?:my|our|the) )?smoke alarms?(?: is| are|'s|’s)? going off|" +
        @"(?:it is|it's|it’s|its) (?:on fire|smoking|burning|sparking))\b");
    static readonly Regex BareHazard = R(@"\A\s*" + Adjectives + Burnable + @"(?: is| are|'s|’s)?" + Gap + " " + Burning + @"\b");
    static readonly Regex FireCompound = R(@"\A\s*(?:pits?|places?|extinguishers?|insurance|hydrants?|department|station|doors?|walls?|" +
        @"safes?|rating|codes?|sprinklers?|escape|drills?|trucks?|plans?|rings?|wood|works|fighters?|man|proof|resistant|rated|safety|" +
        @"inspection|blankets?)\b");
    static readonly Regex HotNotFire = R(@"\A\s*(?:hot|through|money|cash|a hole|calories|daylight|the midnight)\b");
    static readonly Regex ExplainedSmell = R(@"\Ai (?:can )?smell (?:something )?burning\b\s*[,.]?\s*(?:oh[,\s]+)?(?:it|that)(?:['’]s| is) (?:just|only) (?:the |my |our )?(?:burnt |burned )?toast\s*[.!]?\s*\z");
    static readonly Regex FireShout = R(@"\A\s*(?:(?:help|fire)[\s,]+)*fire(?:[\s,]+(?:help|fire))*\s*\z");
    static readonly Regex NegatedLead = R(@"(?:\bno|\bnot|\bnever|\bwithout|n't|n’t)\s+(?:(?:a|any|the)\s+)?\z");
    const string Elsewhere = @"when|whenever|used to|yesterday|" +
        @"in (?:the|this|a|an) (?:video|photo|picture|training|image|example)|on (?:the|a) (?:screen|video)";
    const string Past = @"last (?:week|month|year|time|summer|winter|spring|fall)|(?:days?|weeks?|months?|years?) ago";
    const string Conditional = @"if|unless|whether|assuming|suppose|hypothetically|imagine|" +
        @"said|says|told me|reported|quote|quoted|example|heard that|" + Elsewhere;
    static readonly Regex NotReport = R(@"\b(?:" + Conditional + @"|maybe|might|possibly|think there|worry that|worried that)\b");
    static readonly Regex NotReportAfter = R(@"\b(?:" + Elsewhere + "|" + Past + @")\b");
    static readonly Regex QuestionLead = R(@"\b(?:is|are|was|were|does|do|did|would|could|can|will|should)\s+\z");
    static readonly Regex CountHedge = R(@"\b(?:give or take|more or less|roughly|approximately|ballpark|say|let's say|lets say|once|in case|eventually|before|until|pretend|assume|someday|" +
        @"not like|not that|nobody|no one|by the time|next year|next month|soon|wish|planning|plan to|hope|hoping|thinking)\b");
    static readonly Regex FollowUpQuestion = R(@"\b(?:when|how soon|who|what|where)\s+" +
        @"(?:can|could|should|will|would|do|does|is|are)\b");
    static readonly Regex Ev = R(@"\b" + Vehicle + @"\b");
    static readonly Regex Rooms = R(@"\b" + Room + @"\b");
    static readonly Regex GarageDenied = R(@"(?:\bno|\bnot|\bnever|\bnone|\bwithout|n't|n’t)\b[^.!?;]{0,40}\z");
    static readonly Regex SingleGarage = R(@"\b(?:(?:just|only)\s+(?:the\s+|a\s+)?(?:one\s+|single\s+)?|(?:one|1|a single)\s+)garage\b");
    static readonly Regex GarageAfter = R(@"\A\s*(?:sales?|doors?|openers?|fridges?|refrigerators?|freezers?|bays?|remotes?|keys?|codes?|" +
        @"lights?|floors?|shelv(?:es|ing)|cabinets?|bands?|gyms?|spots?|spaces?|stalls?|apartments?|" +
        @"(?:from|past|after|before|along|down|up|across)\b|(?:on|to) (?:the|your) (?:left|right)\b|in (?:the|that) (?:row|line|alley)\b)");
    static readonly Regex GarageGone = R(@"\b(?:(?:tore|tear|tearing|torn|knock(?:ed|ing)?|pull(?:ed|ing)?|burn(?:ed|t)|came|fell)\s+(?:it\s+|them\s+)?down|" +
        @"demolish(?:ed|ing)?|raz(?:e|ed|ing)|bulldoz(?:e|ed|ing)|convert(?:ed|ing)?|sold|no longer|got rid of)\b");
    static readonly Regex ThirdParty = R(@"\b(?:neighbou?rs?|neighbou?r's|neighbou?rs'|he|she|they|his|her|their|friends?|friend's|brother|sister|" +
        @"parents?|mom|mum|dad|mother|father|cousin|uncle|aunt|landlord|someone|somebody|everyone|everybody|next door)\b");
    static readonly Regex FirstPerson = R(@"\b(?:i|we|my|our|us|me)\b");
    static int LastIndex(Regex pattern, ReadOnlySpan<char> text)
    {
        int last = -1;
        foreach (var match in pattern.EnumerateMatches(text)) last = match.Index;
        return last;
    }
    static bool Disowned(ReadOnlySpan<char> before) => GarageDenied.IsMatch(before) || NotReport.IsMatch(before) ||
        GarageGone.IsMatch(before) || LastIndex(ThirdParty, before) > LastIndex(FirstPerson, before);
    static bool NotOwnedGarage(ReadOnlySpan<char> before, ReadOnlySpan<char> after) =>
        Disowned(before) || GarageAfter.IsMatch(after) || GarageGone.IsMatch(after);
    static readonly Regex Second = R(@"\b(?:(?:a |the |my |our )?(?:second|another) garage|(?:two|2) garages)\b");
    static readonly Regex Owner = R(@"\b(?:(?:i|we)(?: (?:do|also|currently|still|really))? (?:have|own)(?: got)?|" +
        @"(?:i|we)(?:'ve|’ve) got|(?:i|we) got|(?:i|we) drive|(?:my|our|the) (?:house|home|property) has|my|our)" +
        @"(?:\s*,?\s*(?:um+|uh+|er|erm|like)\b\s*,?)*\s+(?:currently\s+)?");
    static readonly Regex AuxBefore = R(@"\b(?:can|could|should|would|will|do|does|did|may|might|must|shall|to|gonna|wanna)\s+\z");
    static readonly Regex Term = R(@"\A\s*(?<n>" + Number + @")(?:\s+(?<rep>" + Number + @"))?(?:\s*(?:,|[-/–]|\bor\b|\bto\b)\s*(?<more>" +
        Number + @"))?\s+(?<noun>" + Nouns + @")\b(?:\s+(?:or|to)\s+(?<alternative>" + Number + @")\b)?");
    static readonly Regex Mention = R(@"\b(?<n>" + Number + @")(?:\s+(?<rep>" + Number + @"))?(?:\s*(?:,|[-/–]|\bor\b|\bto\b)\s*(?<more>" +
        Number + @"))?\s+(?<noun>" + Vehicle + "|" + Room + @")\b");
    static readonly Regex Continuation = R(@"\A\s*(?:,\s*(?:and\s+)?|and\s+)");
    static readonly Regex ListBreak = R(@"\s*(?:,\s*(?:and\s+)?|\band\s+)");
    static readonly Regex OtherItem = R(@"\A\s*" + Number + @"(?:\s+[a-z'-]+){1,3}\s*\z");
    static readonly Regex Brand = R(@"\b(?:teslas?|leafs?|leaves|bolts?|volts?|rivians?|lucids?|ioniqs?|mach-?e|polestars?|prius(?:es)?|" +
        @"hybrids?|plug-ins?|niros?|konas?|lightnings?|cybertrucks?|e-?trons?|taycans?|electric (?:suvs?|trucks?|vans?|pickups?|crossovers?|" +
        @"sedans?|minivans?|motorcycles?|motorbikes?|bikes?|scooters?|buses|bus|hatchbacks?|wagons?|coupes?|jeeps?|mopeds?))\b");
    static readonly Regex Temporary = R(@"\b(?:loaners?|on loan|loaned|lent|borrow(?:ed|ing)?|rentals?|rented|renting|courtesy cars?|" +
        @"demo cars?|test[- ]driv(?:e|es|ing))\b");
    const string Marker = @"actually(?:\s*,?\s*no)?|correction|no\s*,?\s*wait|no\s*,?\s*sorry|no|wait|sorry|i mean|or rather|make that|" +
        @"my bad|scratch that|oops|whoops|hold on";
    static readonly Regex HeadCorrection = R(@"\A\s*(?:" + Marker + @")\b\s*[:,]?\s*");
    static readonly Regex InlineCorrection = R(@"(?:(?:,|\(|—|–|\s-)\s*(?:" + Marker + @")|\s+(?:actually(?:\s*,?\s*no)?|no\s*,?\s*wait|i mean|or rather|make that))" +
        @"\b\s*[:,]?\s*");
    static readonly Regex PureNegation = R(@"\A\s*(?:no|nope|not really|wait)\s*\z");
    static readonly Regex BareNumber = R(@"\A\s*(?:just\s+|only\s+)?(?<n>" + Number + @")\s*[,)]?\s*\z");
    static readonly Regex Ellipsis = R(@"\b(?:" + Number + @"|a couple|a few|few|some|several)\s+(?:more|others?|extra|additional|spare)\b|" +
        @"\banother\b");
    static readonly Regex EllipsisAside = R(@"\A\s+(?:things?|questions?|times?|minutes?|seconds?|days?|weeks?|months?|years?|calls?|" +
        @"details?|points?|steps?|garages?|quick|thing|call|issue|reason)\b");
    static readonly Regex BareTail = R(@"\b(?<n>[0-9]{1,3}|zero|one|two|three|four|five|six|seven|eight|nine|ten|eleven|twelve|thirteen|" +
        @"fourteen|fifteen|sixteen|seventeen|eighteen|nineteen|twenty)(?:\s*(?:[,.;:!?…)—–]|\s-|\z)|\s+(?<cue>actually|with|including|" +
        @"counting|if|plus|in total|total|altogether|all together|or so|tops|max)\b)");
    static readonly Regex AndLead = R(@"\band\s+\z");
    static readonly Regex TailLead = R(@"\b(?:other|this|that|which|each|every|no|any|the|last|first|at|by|around|after|before|until|" +
        @"till|since|from|to|in|on|for|about|of|than|over|under|number|page|step|ext|extension|x|is|was|are|were)\s+\z");
    static readonly Regex ExtraVehicle = R(@"\b(?:not counting|not including|excluding|except|besides|apart from|aside from|on top of|" +
        @"plus (?:my|our|his|her|their))\b|\b(?:husband|wife|partner|spouse|son|daughter|kids?|roommate|mom|mother|dad|father|brother|" +
        @"sister|boyfriend|girlfriend|fiancée?|he|she)\s+(?:also\s+|still\s+)?(?:has|have|owns|drives|got|bought|leases)\s+" +
        @"(?:one|another|an?|his|her|their|[0-9]{1,3}|two|three|four|five)\b");
    static readonly Regex Pending = R(@"\b(?:both|all|they|them|it|which)(?:\s+(?:are|is|were)|'re|’re|'s|’s)?\s+(?:still\s+|both\s+)?" +
        @"(?:on order|on the way|arriving|coming|being delivered|not here yet|not delivered)\b");
    static readonly Regex LeadNumber = R(@"\A\s*(?:just\s+|only\s+)?" + Number + @"\b");
    static readonly Regex CorrectionGap = R(@"\A(?:[\s,.;:!?…()—–-]|\b(?:" + Marker + @"|just|only)\b)*\z");
    static readonly Regex NegatedOwner = R(@"\b(?:i|we) (?:don't|don’t|dont|do not|never|no longer) (?:have|own)\b|\b(?:have|own) none\b");
    static readonly Regex Pronoun = R(@"\b(?:any|none|them|it|one)\b");
    static readonly Regex Modifier = R(@"\A\s+(?:chargers?|charging|batteries|spaces?|doors?|ports?|systems?|outlets?|parking|spots?|stalls?|" +
        @"plates?|rebates?|credits?|tax|incentives?|lanes?|stations?|loaners?|rentals?|sales?|openers?|fridges?|freezers?|bays?|" +
        @"more|fewer|less|than|extra|on loan|loaned|borrowed|rented|from the dealer(?:ship)?|" +
        @"each|apiece|per|outside|upstairs|downstairs|at (?:home|work)|in (?:the|our|my) (?:garage|driveway|basement|attic|shop)|" +
        @"on (?:the )?(?:first|second|third|ground|main|top|upper|lower) floor|" +
        @"on (?:order|paper|the way)|coming|arriving|being delivered|in transit|but (?:not anymore|no longer))\b");
    static readonly Regex RoomModifier = R(@"\A[\s-]+(?:where|which|that|with|without|for|facing|getting|needing|left|free|empty|available|" +
        @"cabins?|houses?|homes?|apartments?|flats?|condos?|places?|units?|cottages?|bungalows?|ranch(?:es)?|suites?|layouts?|plans?|" +
        @"buildings?|rentals?|propert(?:y|ies)|setups?|additions?|extensions?|shacks?|lodges?|villas?|duplex(?:es)?|townhouses?|" +
        @"trailers?|structures?|designs?)\b");
    static readonly Regex TrailingNot = R(@"\A\s*,?\s*not\s*\z");
    const string Disposal = @"(?:sold|traded(?: in)?|scrapped|returned|donated|gave away|given away|stolen|totaled|totalled|" +
        @"wrecked|repossessed|crashed|destroyed|got rid of|get rid of|getting rid of|lost|tore down|torn down|knocked down|demolished|" +
        @"razed|bulldozed)";
    const string DisposalAdverbs = @"(?:(?:both|all|already|recently)\s+)*";
    static readonly Regex DisposedBefore = R(@"\b" + Disposal + @"(?:\s+(?:one|two|both|all|some|either|each|[0-9]{1,3}|of|them|it))*\s+\z");
    static readonly Regex DisposedAfter = R(@"\A(?:\s+|\s*,\s*)" + DisposalAdverbs +
        @"(?:(?:was|were|got)\s+|(?:has|have)\s+" + DisposalAdverbs + @"been\s+)?" + DisposalAdverbs + Disposal + @"\b");
    static readonly InquiryReport Empty = new([]);

    sealed record Observed(int At, string Evidence, int? Count, bool Conflicting);

    public static InquiryReport Observe(string? text, bool final)
    {
        if (!final || string.IsNullOrWhiteSpace(text) || text.Length > 512 ||
            text.Any(c => char.IsControl(c) && c is not ('\r' or '\n' or '\t'))) return Empty;

        var found = new Dictionary<InquiryTopic, Observed>();
        int lastTerm = -1, firstTerm = int.MaxValue;
        var consumed = new List<(int Start, int End)>();
        var quoted = QuotedCharacters(text);
        bool Unquoted(int at, int length) =>
            quoted is null || !quoted.AsSpan(at, length).Contains(true);
        bool strayLead = StrayLeadQuote(text);
        bool HazardUnquoted(int at, int length) => strayLead || Unquoted(at, length);
        foreach (Match clause in Clauses.Matches(text))
        {
            var raw = clause.Value;
            Mark(Fire, InquiryTopic.FireSafety);
            Mark(Ev, InquiryTopic.ElectricVehicles);
            Mark(Rooms, InquiryTopic.Rooms);
            Mark(Second, InquiryTopic.SecondGarage);
            foreach (Match active in Active.Matches(raw))
            {
                int end = active.Index + active.Length;
                var followUp = FollowUpQuestion.Match(raw, end);
                var after = followUp.Success ? raw.AsSpan(end, followUp.Index - end) : raw.AsSpan(end);
                var before = raw.AsSpan(0, active.Index);
                if (active.Value.EndsWith("fire", StringComparison.OrdinalIgnoreCase) && FireCompound.IsMatch(raw.AsSpan(end))) continue;
                if (active.Value.EndsWith("burning", StringComparison.OrdinalIgnoreCase) &&
                    (HotNotFire.IsMatch(raw.AsSpan(end)) || ExplainedSmell.IsMatch(text.AsSpan().Trim()))) continue;
                if (!NotReport.IsMatch(before) && !QuestionLead.IsMatch(before) && !NegatedLead.IsMatch(before) &&
                    !NotReportAfter.IsMatch(after) &&
                    HazardUnquoted(clause.Index + active.Index, active.Length))
                    found.TryAdd(InquiryTopic.ActiveHazard, new(clause.Index + active.Index, active.Value, null, false));
            }
            if ((FireShout.IsMatch(raw) || BareHazard.Match(raw) is { Success: true } bare && !(bare.Value.EndsWith("burning", StringComparison.OrdinalIgnoreCase) &&
                HotNotFire.IsMatch(raw.AsSpan(bare.Index + bare.Length)))) && HazardUnquoted(clause.Index, raw.Length))
                found.TryAdd(InquiryTopic.ActiveHazard, new(clause.Index, raw.Trim(), null, false));
            if (NotReport.IsMatch(raw) || CountHedge.IsMatch(raw)) continue;
            if (PureNegation.IsMatch(raw))
            {
                Conflict(null);
                continue;
            }
            if (NegatedOwner.IsMatch(raw))
            {
                if (Ev.IsMatch(raw)) Conflict(InquiryTopic.ElectricVehicles);
                if (Rooms.IsMatch(raw)) Conflict(InquiryTopic.Rooms);
                if (!Ev.IsMatch(raw) && !Rooms.IsMatch(raw) && Pronoun.IsMatch(raw)) Conflict(null);
            }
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
                if (!match.Success) return;
                if (topic == InquiryTopic.SecondGarage &&
                    NotOwnedGarage(raw.AsSpan(0, match.Index), raw.AsSpan(match.Index + match.Length))) return;
                found.TryAdd(topic, new(clause.Index + match.Index, match.Value, null, false));
            }
        }

        if (found.ContainsKey(InquiryTopic.SecondGarage) && SingleGarage.IsMatch(text)) found.Remove(InquiryTopic.SecondGarage);
        if (Brand.IsMatch(text) || Temporary.IsMatch(text)) Conflict(InquiryTopic.ElectricVehicles);
        if (ExtraVehicle.IsMatch(text)) Conflict(InquiryTopic.ElectricVehicles);
        if (Pending.IsMatch(text)) Conflict(null);
        if (lastTerm >= 0)
            foreach (Match tail in BareTail.Matches(text))
            {
                var number = tail.Groups["n"];
                if (number.Index >= firstTerm && Unquoted(number.Index, number.Length) &&
                    !consumed.Any(c => number.Index < c.End && c.Start < number.Index + number.Length) &&
                    !TailLead.IsMatch(text.AsSpan(0, number.Index)) &&
                    (tail.Groups["cue"].Success || !AndLead.IsMatch(text.AsSpan(0, number.Index)))) Conflict(null);
            }
        foreach (Match more in Ellipsis.Matches(text))
            if (!EllipsisAside.IsMatch(text.AsSpan(more.Index + more.Length)) && Unquoted(more.Index, more.Length)) Conflict(null);
        if (SpeechCues.OptOut(text) || SpeechCues.Decline(text))
            foreach (var topic in found.Keys.Where(t => t != InquiryTopic.ActiveHazard).ToArray()) found.Remove(topic);
        else
            foreach (Match mention in Mention.Matches(text))
            {
                int mentionEnd = mention.Index + mention.Length;
                if (!Unquoted(mention.Index, mention.Length) || consumed.Any(c => mention.Index < c.End && c.Start < mentionEnd) ||
                    Modifier.IsMatch(text.AsSpan(mentionEnd)) ||
                    Rooms.IsMatch(mention.Groups["noun"].Value) && RoomModifier.IsMatch(text.AsSpan(mentionEnd))) continue;
                var topic = Ev.IsMatch(mention.Groups["noun"].Value) ? InquiryTopic.ElectricVehicles : InquiryTopic.Rooms;
                int amount = ReadNumber(mention.Groups["n"].Value);
                if (found.TryGetValue(topic, out var known) && known.Count is int counted &&
                    (mention.Groups["more"].Success || amount != counted ||
                     mention.Groups["rep"].Success && ReadNumber(mention.Groups["rep"].Value) != amount))
                    found[topic] = known with { Count = null, Conflicting = true };
            }

        return found.Count == 0 ? Empty : new(found.OrderByDescending(x => x.Key == InquiryTopic.ActiveHazard)
            .ThenBy(x => x.Value.At).ThenBy(x => x.Key)
            .Select(x => new InquiryFact(x.Key, x.Value.Evidence, x.Value.Count, x.Value.Conflicting)).ToArray());

        void Conflict(InquiryTopic? only)
        {
            foreach (var (topic, value) in found.ToArray())
                if (value.Count is not null && (only is null || only == topic))
                    found[topic] = value with { Count = null, Conflicting = true };
        }

        void CountPart(string part, int at, bool correcting)
        {
            for (var correction = HeadCorrection.Match(part); correction.Success && correction.Length > 0;
                 correction = HeadCorrection.Match(part))
            {
                correcting = true;
                at += correction.Length;
                part = part[correction.Length..];
            }
            if (correcting && BareNumber.Match(part) is { Success: true } bare)
            {
                var counted = found.Where(x => x.Value.Count is not null).ToArray();
                var number = bare.Groups["n"];
                consumed.Add((at + number.Index, at + number.Index + number.Length));
                bool adjacent = lastTerm >= 0 && lastTerm <= at + number.Index &&
                    CorrectionGap.IsMatch(text.AsSpan(lastTerm, at + number.Index - lastTerm));
                if (counted.Length == 1 && !adjacent) Conflict(null);
                else if (counted.Length == 1 && Unquoted(at + number.Index, number.Length))
                    found[counted[0].Key] = counted[0].Value with { Evidence = number.Value, Count = ReadNumber(number.Value) };
                else if (counted.Length > 1) Conflict(null);
                return;
            }
            if (correcting && LeadNumber.IsMatch(part) && !Term.IsMatch(part)) Conflict(null);
            HashSet<InquiryTopic>? corrected = correcting ? [] : null;
            if (correcting) ReadTerms(part, 0, 0, at, corrected, true);
            foreach (Match owner in Owner.Matches(part))
                if (!AuxBefore.IsMatch(part.AsSpan(0, owner.Index)))
                    ReadTerms(part, owner.Index, owner.Index + owner.Length, at, corrected, false);
        }

        void ReadTerms(string part, int head, int start, int at, HashSet<InquiryTopic>? corrected, bool requirePrior)
        {
            while (start < part.Length)
            {
                var match = Term.Match(part[start..]);
                if (!match.Success)
                {
                    var gap = ListBreak.Match(part, start);
                    if (!gap.Success || gap.Index == start) break;
                    var item = part.AsSpan(start, gap.Index - start);
                    if (!OtherItem.IsMatch(item) || Ev.IsMatch(item) || Rooms.IsMatch(item) || item.Contains("garage", StringComparison.OrdinalIgnoreCase) ||
                        Brand.IsMatch(item)) break;
                    start = head = gap.Index + gap.Length;
                    continue;
                }
                int end = start + match.Length;
                consumed.Add((at + start, at + end));
                lastTerm = at + end;
                firstTerm = Math.Min(firstTerm, at + start);
                string noun = match.Groups["noun"].Value;
                InquiryTopic topic = Ev.IsMatch(noun) ? InquiryTopic.ElectricVehicles :
                    Rooms.IsMatch(noun) ? InquiryTopic.Rooms : InquiryTopic.SecondGarage;
                int count = ReadNumber(match.Groups["n"].Value);
                bool multiple = match.Groups["more"].Success || match.Groups["alternative"].Success ||
                    match.Groups["rep"].Success && ReadNumber(match.Groups["rep"].Value) != count;
                var tail = part.AsSpan(end);
                if (Unquoted(at + head, end - head) && !Modifier.IsMatch(tail) && !TrailingNot.IsMatch(tail) &&
                    (topic != InquiryTopic.Rooms || !RoomModifier.IsMatch(tail)) &&
                    (topic != InquiryTopic.SecondGarage || !NotOwnedGarage(part.AsSpan(0, head), tail)) &&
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
                    else
                        foreach (var (other, value) in found.ToArray())
                            if (other != topic && value.Count is not null)
                                found[other] = value with { Count = null, Conflicting = true };
                }
                else if (topic == InquiryTopic.SecondGarage && corrected is not null &&
                         found.TryGetValue(topic, out var garage) && garage.Count is not null)
                    found[topic] = garage with { Count = null, Conflicting = true };
                var next = Continuation.Match(part[end..]);
                if (next.Success) start = head = end + next.Length;
                else if (Term.IsMatch(part.AsSpan(end))) start = head = end + (part.Length - end - part.AsSpan(end).TrimStart().Length);
                else break;
            }
        }
    }

    static bool StrayLeadQuote(string text)
    {
        string trimmed = text.TrimStart();
        return trimmed.StartsWith('"') && trimmed.IndexOf('"', 1) < 0 && trimmed.IndexOfAny(['“', '”', '‘']) < 0;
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
            "eleven" => 11, "twelve" => 12, "thirteen" => 13, "fourteen" => 14, "fifteen" => 15, "sixteen" => 16,
            "seventeen" => 17, "eighteen" => 18, "nineteen" => 19, "twenty" => 20, "a" => 1, "an" => 1,
            _ => throw new InvalidOperationException("Unsupported count.")
        };
}
