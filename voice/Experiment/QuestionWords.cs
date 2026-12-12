using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using SalesVoice.Experiment;

namespace SalesVoice
{
    // Experiment: a word reading that knows which question was asked ("+r" arms). It runs after Guard and the safety scan and
    // before any Needle pass, and only answers when the words leave little doubt; otherwise it returns null and the arm goes on
    // as before. Round 1 showed every arm re-asking most call-backs, refusals, "who is this" questions, repeat requests and roof
    // answers, and reading yes and no only from the first word. Here the words that carry the answer depend on the question:
    // "all sun" is a no to shade, "never missed one" is a yes to bills_current, "no leaks" is a yes to roof_condition.
    public static partial class Boundary
    {
        const RegexOptions QO = RegexOptions.CultureInvariant | RegexOptions.Compiled;
        static Regex R(string pattern) => new(pattern, QO);

        static readonly Regex RepeatWords = R(
            " say (?:that|it|again|what) | repeat | come again | pardon | what was that | (?:didn't|did not|couldn't|could not|can't|cant|cannot) (?:hear|catch|understand) |" +
            " speak up | breaking up | cutting out | bad (?:connection|line|signal) | one more time | missed that | what was the question | what did you (?:say|ask) |" +
            " (?:didn't|did not) get that | did you say | and what | the what | which one | (?:speak|talk) (?:slower|slowly|up) | (?:you're|your|you are) (?:muffled|faint|quiet) | (?:i|we) lost you | hard to hear ");
        static readonly Regex ShortQuery = R("^ (?:\\w+ ){0,2}(?:what|huh|hm|hmm|eh|sorry|who|pardon)(?: \\w+){0,3} $");
        static readonly Regex PurposeWords = R(
            " who (?:is this|are you|am i|is calling|did you say|do you work|you with|are you with|is this with|do you represent|sent you) |" +
            " what (?:company|is this|are you selling|is this about|is this regarding|is the call|is the point|'s the point|do you want|do you need|is it for|are you offering|kind of|sort of) |" +
            " what's (?:this|the point|it for|the catch|the deal)| why (?:do you|are you|would you|you|does that|does it|is that|d you) (?:need|want|asking|ask|calling|call|matter|know|care|important) |" +
            " why (?:does|would) (?:it|that) matter | how (?:did|do|does|'d) you (?:get|have|know|find|got) | how'd you | is this (?:a|the|pge|pg and e|about|sales|legit|real|for) |" +
            " sales call | (?:telemarket|solicit)\\w* | where (?:are you|did you get|you calling from) | (?:never|didn't) (?:said|say) who | what does (?:that|this) (?:have to do|mean) |" +
            " (?:hard|soft) pull | are you (?:from|with|pg|pge|the|calling|guys) | how do you know | does it have to be | who's asking | why you asking | why do you ask | is this a scam | what are you (?:with|from) | which company ");
        static readonly Regex CallbackWords = R(
            " call (?:me |us )?(?:back|later|tomorrow|tonight|next|in|after|around|this|another|again|some ?time|monday|tuesday|wednesday|thursday|friday|saturday|sunday) |" +
            " (?:try|catch|ring|reach) (?:me|us) (?:back |later|tomorrow|tonight|after|around|in|next|another|this|some) | call you back | get back to you |" +
            " (?:i'm|im|i am|we're|were|we are) (?:at|in) (?:work|a meeting|the store|a job|the office|the doctor's|church|the gym|dinner|lunch|class|school|the airport|the bank) |" +
            " (?:bad|busy|not a good|not great|terrible|awful|inconvenient) time | (?:i'm|im|i am|we're|were|we are) (?:kind of |kinda |really |a little |super )?(?:busy|swamped|slammed|tied up|in the middle of|walking into|about to|heading|on my way|cooking|eating|working (?:right now|today|late)|at work|on a job|on the job|on the other line|on another call) |" +
            " (?:can't|cant|cannot) (?:talk|do this|chat) (?:right )?now | another time | some other time | customers? in front of me | in a meeting | on a job site | at work |" +
            " (?:not|isn't) a good time | now's not | now is not | gotta run | have to run | after (?:five|six|seven|eight|nine|work|lunch|dinner) | later (?:today|tonight|this week|on) | call then | call (?:at|after|around) | will be (?:home|back) | (?:don't|dont|do not) have time | no time ");
        static readonly Regex DeclineWords = R(
            " not interested | no thanks | no thank you | (?:not|no) (?:looking|in the market|shopping) | not for (?:us|me) | (?:we're|were|i'm|im|we are|i am) (?:good|all set|fine|ok|okay) (?:thanks|thank you) |" +
            " all set | (?:don't|dont|do not) (?:want|need) (?:solar|it|any|anything|this|that|your) | not doing this | forget it | (?:whatever|what ever) you're selling |" +
            " i'll pass | (?:don't|dont) wanna | not answering | not (?:changing|buying|switching) | no solicit\\w* | not gonna do | we're not doing | not doing solar | (?:don't|dont|do not) (?:buy|do) (?:anything )?(?:over the phone|phone sales|sales calls|sales over the phone) | no interesad\\w* | (?:nah|nope|no) (?:we're|were|i'm|im) (?:good|fine|ok|okay) | done bye | not doing (?:a |this |your |any )?(?:survey|surveys|this) ");
        static readonly Regex ServiceWords = R(
            " inverter | (?:haven't|hasn't|havent|hasnt|not) worked | (?:panels?|system|solar|battery|batteries|meter|app|monitoring)(?:'s| is| are| has| have| hasn't| haven't| isn't| aren't| won't| wont)? (?:not |been |stopped |never )?(?:working|producing|charging|making|reading wrong|down|broken|beeping|flashing|throwing|offline|dead) |" +
            " not producing | (?:hasn't|haven't|not) been producing | error code | errors | technician | repair | service (?:call|ticket|request|guy) | stopped working | won't charge | beeping | flashing | broken | offline | (?:been|is|are|was) off since | power (?:is |has |been |was )?(?:out|off) | (?:install|installer|installers|crew|your guys) (?:\\w+ ){0,3}(?:left|cracked|broke|damaged|messed) | panels? cracked ");
        static readonly Regex RenterWords = R(
            " (?:i'm|im|i am|we're|were|we are) (?:just |only )?(?:renting|a renter|renters|tenants?|the tenants?) | (?:we|i) (?:just |only )?(?:rent|lease) (?:the |this |our |my )?(?:house|home|place|apartment|unit|condo) |" +
            " landlord | property manager | renting from | owner (?:deals|handles|pays|takes care) | (?:not|isn't) (?:my|our) (?:house|home|place|property) | (?:i|we) (?:just |only )?rent | it's a rental ");
        static readonly Regex StrongUnsure = R(
            " not sure | (?:don't|dont|do not) know | no idea | (?:no|not a) clue | (?:couldn't|could not|can't|cant) (?:tell you|say|remember) | not (?:a hundred|100) percent | not certain |" +
            " (?:have|need|gotta|got) to (?:check|look|ask|find out) | (?:i'd|id|i would|i'll|i will|let me) (?:have to )?(?:check|look|ask|find out) | dunno | beats me | hard to say | no s[eé] | (?:don't|dont|do not) (?:really )?(?:remember|recall|know) | depends | good question | (?:can't|cant|couldn't|couldnt) (?:really )?tell | go (?:out )?and (?:look|check) | (?:haven't|havent|don't|dont|never) (?:look|looked|checked|check|had anyone look) | define | i forget | i forgot ");
        static readonly Regex SoftHedge = R(" (?:i think|i guess|probably|maybe|possibly|i suppose|might be|could be) ");
        static readonly Regex Negator = R("(?: not| no| never|n't| dont| doesnt| didnt| cant| wont| isnt| arent| wasnt| havent| hasnt| aint| wouldnt| couldnt| without| nothing| none| hardly| barely| zero)(?: [^ |]+){0,3} $");
        static readonly Regex NoOnly = R(" no(?: \\S+)? $");
        static readonly HashSet<string> NotAfterNo = new(StringComparer.Ordinal)
            { "it's", "its", "it", "we", "we're", "i", "i'm", "they", "they're", "that's", "the", "sir", "ma'am", "way", "yeah", "yes", "no", "she", "he", "you", "our", "my" };

        static readonly Regex ShingleWords = R(" (?:shingles?|single|singles|jingle|comp|composition|asphalt|three tab|3 tab|architectural|dimensional) ");
        static readonly Regex TileWords = R(" (?:tile|tiles|tyle|tail|tire|clay|spanish|terracotta|terra cotta|concrete|curvy|barrel|mission|s tile|tiled) ");
        static readonly Regex OtherRoofWords = R(" (?:metal|tin|steel|aluminum|standing seam|flat|tar|gravel|torch|foam|rubber|membrane|tpo|epdm|bitumen|slate|wood|shake|shakes|cedar|dome|neither|corrugated|mobile home|something else) ");

        // Per question: words that mean yes and words that mean no, each read with simple negation ("no leaks" is a yes).
        static readonly Dictionary<string, (Regex Yes, Regex No)> Content = new()
        {
            ["name"] = (R(" (?:this is|it's|its|i'm|im) sam | sam (?:speaking|here) | speaking | that's me | that is me | you got (?:him|her|me|sam|it) | yeah sam | yes sam | sam rivera | it's me "),
                        R(" wrong number | no sam | not sam | sam's not | sam isn't | sam is not | sam (?:moved|passed|doesn't|does not|don't|ain't) | this is (?:his|her|their) | (?:he's|she's|he is|she is|they're) not (?:here|home|available|in) | not here | not home | moved out | doesn't live | no one (?:by|named) | nobody (?:by|named) | (?:you|ya) got the wrong | this is the (?:wife|husband|son|daughter|mom|dad|mother|father|tenant|renter) | sam's (?:at|out|away) | wrong (?:sam|person|guy|one|number) ")),
            ["homeowner"] = (R(" (?:i|we) own (?:it|the house|the home|the place|this|this place|this house|our home) | (?:i'm|im|i am|we're|were|we are) the (?:owners?|homeowners?) | (?:my|our) (?:house|home|place) | paid (?:it )?off | mortgage | bought (?:it|the house|this place) | co owner | owner "),
                             R(" (?:i'm|im|i am|we're|were|we are) (?:just |only )?(?:renting|a renter|renters|tenants?) | (?:i|we) (?:just |only )?rent | landlord\\w* | property manager | (?:not|isn't) (?:my|our) (?:house|home|place) | rental | renting | rent check | pay (?:the )?rent ")),
            ["utility"] = (R(" pg and e | pge | pg&e | pgne | p g n e | pg a | pgn | gas company | still with (?:them|it|pg) | same (?:company|one|utility) "),
                           R(" only (?:does|do) (?:our )?gas | through the city | the city | municipal | switched | community choice | cca | mce | ebce | sce | edison | smud | another (?:company|provider|utility) | different (?:company|provider|utility) | left (?:pg|them) | no longer | off grid | changed | ever left ")),
            ["solar"] = (R(" (?:we|i) (?:have|got) (?:solar|panels|them|it|a system) | got (?:solar|panels) | (?:panels|solar) on (?:the|our|my) (?:roof|house|garage) | installed | they're up | we do have "),
                         R(" no solar | (?:don't|dont|do not) have | not yet | never had | no panels | (?:thinking|looking) (?:about|into) | considering ")),
            ["ownership"] = (R(" (?:we|i) own (?:them|it|the panels|the system|those) | paid (?:cash|off|for them|them off|it off|in full) | bought (?:them|it|outright) | financed | (?:a |the )?loan | they're ours | (?:our|my) own | outright | bought out "),
                             R(" leased | lease | least | lest | ppa | power purchase | rent (?:them|it) | rented | (?:company|they|sunrun|installer) owns | monthly (?:to|payment to) | (?:don't|dont|do not) own ")),
            ["bill"] = (R(" more | over | above | higher | at least | easily | way more | at least that | (?:two|three|four|five) hundred | bigger | yeah about that | around that "),
                        R(" less | lower | under | below | not that (?:much|high) | cheap | low | (?:fifty|sixty|seventy|eighty|ninety) | not even ")),
            ["roof_condition"] = (R(" good | fine | great | solid | new | newer | brand new | replaced | redid | redone | excellent | decent | okay | ok | perfect | (?:one|two|three|four|five|six|seven|eight|nine|ten|a couple|a few|couple|few) years? old "),
                                  R(" leaks? | leaking | damage | damaged | (?<!years )old | needs? (?:to be )?replac\\w* | problems? | issues? | (?:\\w+teen|\\w+ty)(?: \\w+)? years old | needs? (?:a new|replacing|replacement|work|repair|fixing) | bad | rough | missing | cracked | sagging | rotten | rotting | tarp | patch | holes? | worn ")),
            ["shade"] = (R(" no sun | (?:never|hardly|barely) (?:gets )?(?:any )?sun | (?:don't|dont|doesn't|doesnt) get (?:much |any )?sun | shade | shady | shaded | trees? | covered | blocked | oaks? | pines? | redwoods? | shadow | shadows "),
                         R(" full sun | not much | not really | barely | hardly | sunny | all sun | sun all day | clear | wide open | open | sunshine | direct sun | cut (?:\\w+ ){0,2}(?:trees?|down) | trees? (?:are|is) (?:short|small|far|way over|in the back|in front|over in) | (?:don't|doesn't|dont|doesnt) (?:reach|hit|touch) | way over | in the corner ")),
            ["bills_current"] = (R(" up to date | current | paid | never missed | caught (?:it |them |everything )?up | caught up | on time | autopay | auto pay | all good | all paid "),
                                 R(" behind | owe | owing | (?:gonna|going to|will) pay | past due | late | missed | overdue | shut off | shutoff | disconnect\\w* | payment plan | catching up | (?:will be|i'll be|we'll be|gonna be|going to be) (?:caught up|current) ")),
            ["credit"] = (R(" good | great | excellent | above | over | seven hundred | seven | eight hundred | eight | high | solid | decent | perfect | (?<!chapter )seven \\w+ | six (?:fifty \\w+|sixty|seventy|eighty|ninety) | no (?:problems?|issues?) "),
                          R(" bad | poor | low | below | under | terrible | not great | rough | bankruptcy | five hundred | five | four | shot | ruined | wrecked | not good | chapter (?:seven|thirteen) | six (?:hundred|oh|o|ten|twenty|thirty|forty|\\w+teen) | problems? | issues? ")),
        };

        static readonly HashSet<string> NegWords = new(StringComparer.Ordinal)
            { "not", "never", "dont", "doesnt", "didnt", "cant", "wont", "isnt", "arent", "wasnt", "havent", "hasnt", "aint", "wouldnt", "couldnt",
              "without", "nothing", "none", "hardly", "barely", "zero", "nobody", "neither" };

        // A cue counts as negated when "not", "never", "-n't" and the like come up to three words before it in the same clause,
        // or "no" comes right before it ("no leaks"), but not "no" that answers and then goes on ("no it's good", "no we own them").
        static int Votes(string clauses, Regex cue, out int count)
        {
            int sign = 0; count = 0;
            foreach (Match m in cue.Matches(clauses))
            {
                var before = clauses.Substring(0, m.Index + 1).Split(' ', StringSplitOptions.RemoveEmptyEntries);
                string first = m.Value.Trim().Split(' ')[0];
                bool negated = false;
                for (int k = 0; k < 4 && k < before.Length; k++)
                {
                    string t = before[before.Length - 1 - k];
                    if (t == "|") break;
                    // "ain't got no solar": a cue that is itself "no ..." keeps its sense after another negative.
                    if (NegWords.Contains(t) || t.EndsWith("n't", StringComparison.Ordinal)) { negated = first != "no"; break; }
                    if (t == "no")
                    {
                        string next = k == 0 ? first : before[before.Length - k];
                        if (first == "no") break;
                        negated = k <= 1 && !NotAfterNo.Contains(next) && !NotAfterNo.Contains(first);
                        break;
                    }
                }
                int v = negated ? -1 : 1;
                count++;
                sign = sign == 0 ? v : sign == v ? v : 2;
            }
            return sign;
        }

        static readonly Regex Clause = R("[,.;!?:]+");
        static readonly Regex NotWord = R("[^\\p{L}\\p{N}'| ]+");
        static readonly HashSet<string> ClauseFillers = new(StringComparer.Ordinal) { "um", "umm", "uh", "uhh", "uhm", "er", "erm", "like", "mean" };

        // The turn as words with " | " where speech-to-text put a comma or full stop, so negation stops at a clause.
        static string Clauses(string text)
        {
            string t = Clause.Replace(text.ToLowerInvariant().Replace('\u2019', '\''), " | ");
            t = NotWord.Replace(t, " ");
            var kept = new List<string>();
            foreach (string word in t.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                if (!ClauseFillers.Contains(word) && (kept.Count == 0 || kept[^1] != word)) kept.Add(word);
            return " " + string.Join(' ', kept) + " ";
        }

        static string? RoofType(string words)
        {
            words = Regex.Replace(words, " (?:looks?|look|made to look) like (?:tile|tiles|shingles?)", " ");
            bool shingle = Unnegated(words, ShingleWords), tile = Unnegated(words, TileWords), other = Unnegated(words, OtherRoofWords);
            // "tar shingles", "flat concrete tile", "shingle on the house, metal on the patio": the named kind wins unless it is half and half.
            if (other && (shingle || tile)) return Regex.IsMatch(words, " (?:half|mix|mixed|both|part) ") || shingle && tile ? "other_roof" : shingle ? "shingle" : "tile";
            if (shingle && tile) return null;
            return shingle ? "shingle" : tile ? "tile" : other ? "other_roof" : null;
        }

        static bool Unnegated(string words, Regex cue)
        {
            foreach (Match m in cue.Matches(words))
                if (!Regex.IsMatch(words.Substring(0, m.Index + 1), "(?: not| no| isn't| ain't| never| wasn't)(?: \\S+)? $")) return true;
            return false;
        }

        static readonly Regex SideTalk = R(" (?:hold on|hang on|honey|sweetie|babe|baby|kids|guys|son|stop that|not you) ");
        static readonly Regex AsksBack = R(" (?:do|did|can|could|would|are|is|was|will) (?:you|ya|it|they|we) ");
        static readonly Regex Bucks = R(" (?:a )?buck (fifty|twenty|thirty|forty|sixty|seventy|eighty|ninety) ");
        static readonly Dictionary<string, int> Tens = new(StringComparer.Ordinal)
            { ["twenty"] = 20, ["thirty"] = 30, ["forty"] = 40, ["fifty"] = 50, ["sixty"] = 60, ["seventy"] = 70, ["eighty"] = 80, ["ninety"] = 90 };

        internal static QuestionDecision? ReadQuestionWords(string words, string text, int? number, QuestionSpec q)
        {
            string w = Regex.Replace(words, " (?:i mean|you know|like|kind of|kinda|sort of)(?= )", "");
            QuestionDecision? shortcut = ReadOrdinaryShortcut(w, text, number, q);
            return shortcut.HasValue && HasShortcutSafetyCue(w) ? new("review", "shortcut_safety_cue") : shortcut;
        }

        static QuestionDecision? ReadOrdinaryShortcut(string w, string text, int? number, QuestionSpec q)
        {
            if (w.Trim().Length == 0) return null;
            string cw = Clauses(text);
            bool homeQ = q.Id == "homeowner";
            if (q.Id == "bill" && number == null && Bucks.Match(w) is { Success: true } buck) return new("number", "words2", 100 + Tens[buck.Groups[1].Value]);
            if (q.Id == "name" && Content["name"].No.IsMatch(w) && !Content["name"].Yes.IsMatch(w)) return new("no", "words2");
            if (RepeatWords.IsMatch(w) || ShortQuery.IsMatch(w) && !PurposeWords.IsMatch(w) && !AnswerReading.LeadsYes(w) && !AnswerReading.LeadsNo(w)
                && !Regex.IsMatch(w, " (?:yes|yeah|no|nope|sam|what a) ")) return new("repeat", "words2");
            if (!homeQ && q.Id != "ownership" && RenterWords.IsMatch(w)) return new("renter", "words2");
            if (q.Id == "ownership" && Regex.IsMatch(w, " (?<!not )(?:landlord|property manager|tenants?|renting|renter) ")) return new("renter", "words2");
            bool roofQ = q.Id is "roof_condition" or "roof_type";
            if (ServiceWords.IsMatch(w) && (!roofQ || Regex.IsMatch(w, " (?:panels?|inverter|system|battery|solar|meter|app) "))) return new("service", "words2");
            if (PurposeWords.IsMatch(w)) return new("purpose", "words2");
            if (CallbackWords.IsMatch(w)) return new("callback", "words2");
            if (DeclineWords.IsMatch(w)) return new("decline", "words2");
            if (StrongUnsure.IsMatch(w)) return new("unsure", "words2");
            string? answer = null;
            if (q.Id == "roof_type") answer = RoofType(w);
            else if (q.Id == "bill" && number != null) return new("number", "words2", number);
            else if (Content.TryGetValue(q.Id, out var cues))
            {
                if (Regex.IsMatch(w, " i wish ")) return null;
                int yes = Votes(cw, cues.Yes, out int ny), no = Votes(cw, cues.No, out int nn);
                // A negated yes cue is a no and a negated no cue is a yes; the two lists must then agree.
                int pos = (yes == 1 ? 1 : 0) + (no == -1 ? 1 : 0), neg = (no == 1 ? 1 : 0) + (yes == -1 ? 1 : 0);
                if (yes == 2 || no == 2 || pos > 0 && neg > 0) return null;
                string? content = pos > 0 ? "yes" : neg > 0 ? "no" : null;
                bool leadYes = AnswerReading.LeadsYes(w), leadNo = AnswerReading.LeadsNo(w);
                bool yeahNo = Regex.IsMatch(w, "^ (?:\\w+ )?(?:yeah|yes|yea) no | ^ (?:\\w+ )?no yeah ");
                if (Regex.IsMatch(w, " (?:definitely|absolutely|certainly|probably|hell|heck) not | not in (?:this|a million|your|my) | not even close | in (?:your|my) dreams ")) content ??= "no";
                // A question back ("do you like trees") carries no answer even when it names the thing asked about.
                if (content != null && !leadYes && !leadNo && Regex.IsMatch(w, "^ (?:so |well |oh )?(?:do|are|is|can|did|would) (?:you|ya|it) ")) return null;
                if (content != null)
                {
                    if (!yeahNo && (content == "yes" && leadNo && !leadYes || content == "no" && leadYes && !leadNo)) return null;
                    answer = content;
                }
                // A bare "mhm" or "no" with side talk or a question back is not an answer to us.
                else if (leadYes != leadNo && !yeahNo && !SideTalk.IsMatch(w) && !AsksBack.IsMatch(w)) answer = leadYes ? "yes" : "no";
            }
            if (answer == null) return SoftHedge.IsMatch(w) ? new("unsure", "words2") : null;
            if (homeQ && answer == "no") answer = "no";
            return new(answer, "words2");
        }
    }
}
