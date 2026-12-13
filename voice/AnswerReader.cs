using System.Linq;
#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace SalesVoice
{
    static class Rx
    {
        static readonly System.Collections.Concurrent.ConcurrentDictionary<(string Pattern, RegexOptions Options, string Culture), Regex> Cache = new();

        static Regex Get(string pattern, RegexOptions options)
        {
            string culture = (options & RegexOptions.CultureInvariant) != 0 ? string.Empty : CultureInfo.CurrentCulture.Name;
            return Cache.GetOrAdd((pattern, options, culture), static key => new Regex(key.Pattern, key.Options));
        }

        public static bool IsMatch(string input, string pattern, RegexOptions options = RegexOptions.None) => Get(pattern, options).IsMatch(input);
        public static Match Match(string input, string pattern, RegexOptions options = RegexOptions.None) => Get(pattern, options).Match(input);
        public static MatchCollection Matches(string input, string pattern, RegexOptions options = RegexOptions.None) => Get(pattern, options).Matches(input);
        public static string Replace(string input, string pattern, string replacement, RegexOptions options = RegexOptions.None) => Get(pattern, options).Replace(input, replacement);
        public static string Replace(string input, string pattern, MatchEvaluator evaluator, RegexOptions options = RegexOptions.None) => Get(pattern, options).Replace(input, evaluator);
        public static string[] Split(string input, string pattern, RegexOptions options = RegexOptions.None) => Get(pattern, options).Split(input);
    }
    // The question just asked, when the caller knows it (the Opening and Qualify question numbers, 1 to 18).
    // None reads the turn with the slot alone. A topic also sets the slot: the money questions are Dollars, the panel question PanelOwnership.
    public enum AnswerTopic
    {
        None, Identity, Homeowner, Utility, Solar, Bill, BillOver100, RoofType, RoofCondition, Shade, BillsCurrent, Credit, Ownership,
        TrueUp, TrueUpAmount, Battery, Ev, PanelsEnough,
        // 18: after a wrong person or a family member answers, "Is Sam around to come to the phone?"
        LeadAvailable
    }

    public static class Topics
    {
        public static AnswerSlot Slot(AnswerTopic t) =>
            t == AnswerTopic.None ? AnswerSlot.None :
            t is AnswerTopic.Bill or AnswerTopic.BillOver100 or AnswerTopic.TrueUpAmount ? AnswerSlot.Dollars :
            t == AnswerTopic.Ownership ? AnswerSlot.PanelOwnership : AnswerSlot.YesNo;

        public static AnswerTopic ForQuestion(int question) =>
            question is >= 1 and <= 18 ? (AnswerTopic)question : AnswerTopic.None;

        // "credit", "bill_over_100", "BillOver100": the names the synthetic homeowner and the batch rows use.
        public static AnswerTopic Parse(string? name)
        {
            if (string.IsNullOrEmpty(name)) return AnswerTopic.None;
            string key = name.Replace("_", "", StringComparison.Ordinal);
            foreach (AnswerTopic t in Enum.GetValues<AnswerTopic>())
                if (string.Equals(t.ToString(), key, StringComparison.OrdinalIgnoreCase)) return t;
            throw new FormatException("unknown question " + name);
        }

        // The amount a Dollars question asks about: "at least $150", "more than $100", "about $1,800 or more".
        public static int Threshold(AnswerTopic t) => t switch
        {
            AnswerTopic.Bill => 150,
            AnswerTopic.BillOver100 => 100,
            AnswerTopic.TrueUpAmount => 1800,
            _ => 0
        };
    }

    // Reads a homeowner's turn as an answer to the question just asked, clause by clause, before any Needle pass.
    // Boundary runs its safety guards first (stops, injection, threats, sensitive words, private numbers); this reads the rest.
    // Null means "no reading": Boundary asks Needle (or keeps a turn with digits away from it).
    // The synthetic homeowner and the four testers (qa/homeowner_sim.py, qa/breakers/) measure it against the real model.
    public static class AnswerReader
    {
        const RegexOptions Options = RegexOptions.CultureInvariant | RegexOptions.NonBacktracking;
        static Regex R(string pattern) => new Regex(pattern, Options);

        // ---- speech-to-text spellings, fixed on the raw turn before it is split
        static readonly (Regex, string)[] RawFixes =
        {
            (new Regex(@"(?i)\b(?:uh|huh|hm+)(?:[- ]+(?:uh|huh|hm+)){2,}\b", RegexOptions.CultureInvariant), "hmm"),
            (new Regex(@"(?i)\b(?:uh[- ]?huh|uh[- ]?hum|mm[- ]?hmm+|mmhmm+|mhm+|mm[- ]?hm)\b", RegexOptions.CultureInvariant), "yes"),
            (new Regex(@"(?i)\byes+s\b", RegexOptions.CultureInvariant), "yes"),
            (new Regex(@"(?i)\byessir\b", RegexOptions.CultureInvariant), "yes sir"),
            (new Regex(@"(?i)\byes ma'?am\b", RegexOptions.CultureInvariant), "yes"),
            (new Regex(@"(?i)\b(?:naw|nawh|nah+)\b", RegexOptions.CultureInvariant), "nah"),
            (new Regex(@"(?i)\bP\.? ?G\.? ?(?:&|and|n) ?E\.?(?=\W|$)", RegexOptions.CultureInvariant), "PGE"),
            (new Regex(@"(?i)\bs ?m ?u ?d\b", RegexOptions.CultureInvariant), "smud"),
            // amounts said or typed loosely: "two hunnid", "two thousnd", "a buck fifty", "a grand eight", "two and a half grand"
            (new Regex(@"(?i)\b(?:hunnid|hunnit|hundo|hunderd|hundered|hundrd|hundret|hunded|hudred|hundread|hundrad|hundered|hunderd|hundy)s?\b", RegexOptions.CultureInvariant), "hundred"),
            (new Regex(@"(?i)\b(?:thousnd|thousan|thousend|thosand|thousnad|thouand|thousad|thousnds|thousnad|thoosand)\b", RegexOptions.CultureInvariant), "thousand"),
            (new Regex(@"(?i)\b(?:fiftey|fivety|fitty)\b", RegexOptions.CultureInvariant), "fifty"),
            (new Regex(@"(?i)\bfourty\b", RegexOptions.CultureInvariant), "forty"),
            (new Regex(@"(?i)\b(?:twenny|twnety|twenty)\b", RegexOptions.CultureInvariant), "twenty"),
            (new Regex(@"(?i)\b(?:nintey|ninty)\b", RegexOptions.CultureInvariant), "ninety"),
            (new Regex(@"(?i)\b(?:a|one) buck (ten|twenty|thirty|forty|fifty|sixty|seventy|eighty|ninety|fifteen|twenty five|seventy five)\b", RegexOptions.CultureInvariant), "one $1"),
            (new Regex(@"(?i)\b(?:a|one) grand (one|two|three|four|five|six|seven|eight|nine)\b", RegexOptions.CultureInvariant), "one thousand $1 hundred"),
            (new Regex(@"(?i)\b(one|two|three|four|five|six|seven|eight|nine) and a half grand\b", RegexOptions.CultureInvariant), "$1 thousand five hundred"),
            (new Regex(@"(?i)\b(?:a|one) and a half grand\b", RegexOptions.CultureInvariant), "one thousand five hundred"),
            (new Regex(@"(?i)\bgrand\b", RegexOptions.CultureInvariant), "thousand"),
            (new Regex(@"(?i)\b(?:soler|solor|sollar|soalr|soller|solarr)\b", RegexOptions.CultureInvariant), "solar"),
            (new Regex(@"(?i)\b(?:panles|pannels|panals|pannles|panneles)\b", RegexOptions.CultureInvariant), "panels"),
            // "if we were behind I'd know": a hypothetical, not a fact about them
            (new Regex(@"(?i)\bif (?:we|i) (?:were|was|had|did|ever|got|fell|went)\b[\w' ]{0,30}?\b(?:i'd|id|we'd|i would|we would) (?:know|have heard|hear about it)\b", RegexOptions.CultureInvariant), " "),
            (new Regex(@"(?i)\b(?:he|she|they)(?:'s| is|'re| are)? (?:nodding|nods)(?: (?:his|her|their) head)?(?: yes)?\b", RegexOptions.CultureInvariant), "yes"),
            (new Regex(@"(?i)\b(?:he|she|they)(?:'s| is|'re| are)? (?:shaking|shakes) (?:his|her|their) head(?: no)?\b", RegexOptions.CultureInvariant), "no"),
            (new Regex(@"(?i)\bbig time\b(?=[\s.!?,]*$)", RegexOptions.CultureInvariant), "yes definitely"),
            (new Regex(@"(?i)\bsouth of\b", RegexOptions.CultureInvariant), "under"),
            (new Regex(@"(?i)\bnorth of\b", RegexOptions.CultureInvariant), "over"),
            (new Regex(@"(?i)\b(?:high |low |)double digits\b", RegexOptions.CultureInvariant), "under a hundred"),
        };

        static readonly (string, string)[] WordFixes =
        {
            (" don't no ", " don't know "), (" dont no ", " don't know "), (" do not no ", " do not know "), (" i don't no ", " i don't know "),
            (" may be ", " maybe "), (" some times ", " sometimes "), (" rent all ", " rental "), (" super visor ", " supervisor "),
            (" manger ", " manager "), (" you're manager ", " your manager "), (" youre manager ", " your manager "), (" life person ", " live person "),
            (" real persons ", " real person "), (" of your list ", " off your list "), (" of the list ", " off the list "), (" loose my ", " lose my "),
            (" callin ", " calling "), (" tenets ", " tenants "), (" leeks ", " leaks "), (" credits ", " credit's "),
            (" a rep ", " a representative "), (" hon ", " honey "), (" wanna ", " want to "), (" gonna ", " going to "), (" gotta ", " got to "),
            (" kinda ", " kind of "), (" sorta ", " sort of "), (" dunno ", " don't know "), (" ain't ", " isn't "), (" nope ", " no "),
            (" yup ", " yep "), (" ok ", " okay "), (" okey ", " okay "), (" alright ", " all right "), (" cuz ", " because "),
            (" cause ", " because "), (" til ", " until "), (" thru ", " through "), (" pg e ", " pge "), (" p g e ", " pge "), (" pg and e ", " pge "),
            (" p g and e ", " pge "), (" pg n e ", " pge "), (" pgne ", " pge "), (" g e ", " ge "),
        };

        static readonly HashSet<string> LikeKeeps = new(StringComparer.Ordinal)
        { "i", "we", "would", "i'd", "we'd", "you", "they", "don't", "didn't", "do", "does", "really", "also", "feel", "feels", "looks", "look", "sounds",
          "seems", "more", "something", "anything", "nothing", "much", "just", "would've", "she", "he", "kids", "people", "wouldn't" };
        static readonly HashSet<string> SoKeeps = new(StringComparer.Ordinal)
        { "think", "hope", "believe", "guess", "suppose", "say", "said", "told", "is", "it's", "and", "or", "do", "did", "just", "more", "only", "afraid", "so", "even", "if" };
        static readonly HashSet<string> KnowKeeps = new(StringComparer.Ordinal)
        { "do", "did", "how", "would", "if", "could", "you'd", "should", "will", "what", "can", "does" };

        // Fillers speech-to-text leaves inside a sentence: "I'm not like interested", "I have no so clue", "take my number you know off".
        static string Fillers(string w)
        {
            var t = new List<string>(w.Split(' ', StringSplitOptions.RemoveEmptyEntries));
            for (int i = 0; i < t.Count; i++)
            {
                string prev = i > 0 ? t[i - 1] : "", next = i + 1 < t.Count ? t[i + 1] : "";
                if (t[i] == "like" && i > 0 && !LikeKeeps.Contains(prev) && next != "" && next != "that" && next != "it" && next != "this") { t.RemoveAt(i); i--; }
                else if (t[i] == "so" && i > 0 && next != "" && !SoKeeps.Contains(prev) && next is not ("much" or "many" or "far" or "long" or "good" or "bad" or "high" or "low" or "expensive")) { t.RemoveAt(i); i--; }
                else if (t[i] == "you" && next == "know" && !KnowKeeps.Contains(prev) && !(i + 2 < t.Count && t[i + 2] is "that" or "what" or "where" or "who" or "about" or "how" or "why"))
                { t.RemoveRange(i, 2); i--; }
            }
            for (int i = 1; i < t.Count; i++) if (t[i] == t[i - 1]) { t.RemoveAt(i); i--; }
            return " " + string.Join(' ', t) + " ";
        }

        static readonly Regex Stretched = new Regex(@"([a-zA-Z])\1{2,}", RegexOptions.CultureInvariant);
        static readonly Dictionary<string, string> Doubled = new(StringComparer.OrdinalIgnoreCase)
        {
            ["herr"] = "her", ["hiss"] = "his", ["iss"] = "is", ["itss"] = "its", ["dadd"] = "dad", ["momm"] = "mom", ["nott"] = "not", ["yess"] = "yes",
            ["noo"] = "no", ["yeahh"] = "yeah", ["okk"] = "ok", ["wifee"] = "wife", ["himm"] = "him", ["thiss"] = "this", ["sonn"] = "son", ["nahh"] = "nah",
            ["yepp"] = "yep", ["nopee"] = "nope", ["sooo"] = "so", ["heyy"] = "hey", ["hii"] = "hi", ["helloo"] = "hello", ["whoo"] = "who", ["whatt"] = "what"
        };
        static readonly Regex WordToken = new Regex(@"[A-Za-z]+", RegexOptions.CultureInvariant);
        // "threee" is "three" and "goood" is "good", but "nooo" is "no": a run of three or more letters becomes two when that makes a word
        // that has a double letter, and one otherwise
        static readonly HashSet<string> DoubleWords = new(StringComparer.OrdinalIgnoreCase)
        {
            "three", "thirteen", "fourteen", "fifteen", "sixteen", "seventeen", "eighteen", "nineteen", "good", "feet", "see", "seen", "need", "needs", "free", "too", "all",
            "will", "still", "well", "roof", "tree", "trees", "off", "call", "calls", "bill", "bills", "little", "pretty", "really", "sorry", "hello", "been", "soon", "door",
            "school", "cool", "pool", "wood", "look", "took", "week", "keep", "green", "agree", "dollar", "dollars", "million", "summer", "dinner", "happy", "account",
            "current", "correct", "address", "small", "full", "kill", "tell", "sell", "pass", "less", "boss", "miss", "guess", "mess", "need", "feel", "deep", "sleep",
            "street", "fee", "fees", "food", "poor", "floor", "book", "room", "zoo", "shingle", "apple", "class", "grass", "glass", "press", "pull", "booked", "cool",
            "eek", "sweet", "speed", "wall", "yall", "mall", "fall", "tall", "hall", "ball", "gotta", "gonna", "wanna", "kidding", "getting", "letting", "sitting",
            "putting", "running", "shopping", "hopping", "stopping", "calling", "billing", "selling", "telling", "falling", "bigger", "better", "letter", "matter",
            "butter", "hundred", "hundreds", "occupied", "officially", "definitely", "eee",
            "mommy", "daddy", "granny", "nanny", "roommate", "roommates", "buddy", "hubby", "sissy", "kiddo", "missus", "sitter", "babysitter", "assistant", "tomorrow",
            "cell", "worried", "carrier", "summer", "swimming", "upstairs", "middle", "kitty", "puppy", "poppa", "pappy", "manager", "supervisor", "attorney", "gotten", "forgotten", "y'all", "yall"
        };
        internal static string Unstretch(string word)
        {
            string two = Rx.Replace(word, @"([a-zA-Z])\1{2,}", "$1$1"), one = Rx.Replace(word, @"([a-zA-Z])\1{2,}", "$1");
            return DoubleWords.Contains(two) ? two : one;
        }

        // typed shorthand and common misspellings, word by word: "u" is "you", "rn" is "right now", "daugher" is "daughter"
        static readonly Dictionary<string, string> Typos = new(StringComparer.OrdinalIgnoreCase)
        {
            ["ur"] = "your", ["urs"] = "yours", ["rn"] = "right now", ["wrk"] = "work", ["werk"] = "work", ["werkk"] = "work", ["bizzy"] = "busy", ["bizy"] = "busy", ["buisy"] = "busy",
            ["drivin"] = "driving", ["drivng"] = "driving", ["offa"] = "off", ["outta"] = "out of", ["intersted"] = "interested", ["intrested"] = "interested", ["interestd"] = "interested",
            ["intrestd"] = "interested", ["interseted"] = "interested", ["thx"] = "thanks", ["thnx"] = "thanks", ["thnks"] = "thanks", ["tnx"] = "thanks", ["ty"] = "thank you",
            ["hunned"] = "hundred", ["hunnert"] = "hundred", ["fiddy"] = "fifty", ["fitty"] = "fifty", ["fiftey"] = "fifty", ["eigthy"] = "eighty", ["eightey"] = "eighty", ["eighy"] = "eighty",
            ["seveny"] = "seventy", ["sevnty"] = "seventy", ["sixy"] = "sixty", ["fourty"] = "forty", ["nintey"] = "ninety", ["ninty"] = "ninety", ["thowsand"] = "thousand", ["thousnd"] = "thousand",
            ["wat"] = "what", ["wut"] = "what", ["wht"] = "what", ["agin"] = "again", ["agian"] = "again", ["sry"] = "sorry", ["srry"] = "sorry", ["dis"] = "this", ["dat"] = "that",
            ["persn"] = "person", ["prsn"] = "person", ["persin"] = "person", ["peron"] = "person", ["reel"] = "real", ["rl"] = "real", ["humn"] = "human", ["hooman"] = "human", ["huamn"] = "human",
            ["abt"] = "about", ["bout"] = "about", ["pls"] = "please", ["plz"] = "please", ["plez"] = "please", ["cuz"] = "because", ["bc"] = "because", ["prolly"] = "probably", ["probly"] = "probably",
            ["tmrw"] = "tomorrow", ["tmr"] = "tomorrow", ["tomorow"] = "tomorrow", ["tomoro"] = "tomorrow", ["tommorow"] = "tomorrow", ["tommorrow"] = "tomorrow", ["tomorrw"] = "tomorrow", ["tmmrw"] = "tomorrow",
            ["tonite"] = "tonight", ["latr"] = "later", ["latter"] = "later", ["l8r"] = "later", ["l8tr"] = "later", ["lator"] = "later", ["rite"] = "right", ["rigth"] = "right",
            ["speakin"] = "speaking", ["speakn"] = "speaking", ["speeking"] = "speaking", ["talkin"] = "talking", ["rentin"] = "renting", ["workin"] = "working", ["livin"] = "living", ["comin"] = "coming",
            ["beolngs"] = "belongs", ["belogns"] = "belongs", ["hosue"] = "house", ["hosues"] = "house's", ["huose"] = "house", ["palce"] = "place", ["plcae"] = "place", ["ucnle"] = "uncle", ["unlce"] = "uncle",
            ["roomate"] = "roommate", ["roomates"] = "roommates", ["roomie"] = "roommate", ["daugher"] = "daughter", ["dauhgter"] = "daughter", ["daugter"] = "daughter", ["dautghter"] = "daughter", ["duaghter"] = "daughter",
            ["husbnd"] = "husband", ["husabnd"] = "husband", ["husbando"] = "husband", ["husbandoo"] = "husband", ["hubs"] = "hubby", ["hsuband"] = "husband", ["husbund"] = "husband",
            ["brohter"] = "brother", ["borther"] = "brother", ["brotehr"] = "brother", ["sistr"] = "sister", ["siter"] = "sister", ["mothr"] = "mother", ["fahter"] = "father", ["grandmaa"] = "grandma",
            ["caretaker"] = "caregiver", ["metle"] = "metal", ["shingels"] = "shingles", ["shingel"] = "shingle", ["represenative"] = "representative", ["represntative"] = "representative",
            ["manger"] = "manager", ["mangager"] = "manager", ["superviser"] = "supervisor", ["supervisr"] = "supervisor", ["heer"] = "hear", ["imm"] = "im", ["yupp"] = "yup", ["yupper"] = "yup",
            ["yea"] = "yeah", ["ya"] = "yeah", ["yah"] = "yeah", ["mhm"] = "yes", ["nvm"] = "never mind", ["idk"] = "i don't know", ["dunno"] = "don't know", ["idc"] = "i don't care",
            ["cant"] = "can't", ["dont"] = "don't", ["didnt"] = "didn't", ["wasnt"] = "wasn't", ["isnt"] = "isn't", ["doesnt"] = "doesn't", ["wont"] = "won't", ["aint"] = "ain't", ["shouldnt"] = "shouldn't",
            ["havent"] = "haven't", ["hasnt"] = "hasn't", ["arent"] = "aren't", ["werent"] = "weren't", ["couldnt"] = "couldn't", ["wouldnt"] = "wouldn't",
            ["lemmego"] = "let me go", ["lemme"] = "let me", ["gimme"] = "give me", ["tryagain"] = "try again", ["callback"] = "call back", ["outof"] = "out of", ["werenting"] = "we're renting",
            ["irent"] = "i rent", ["werent"] = "weren't", ["weleased"] = "we leased", ["itsshingle"] = "it's shingle", ["gs"] = "grand", ["k"] = "k", ["cal"] = "call", ["msg"] = "message", ["num"] = "number",
            ["anymor"] = "anymore", ["thier"] = "their", ["teh"] = "the", ["becuase"] = "because", ["becasue"] = "because", ["realy"] = "really", ["definately"] = "definitely", ["defintely"] = "definitely",
            ["obvi"] = "obviously", ["rly"] = "really", ["ppl"] = "people", ["sumthin"] = "something", ["somethin"] = "something", ["nothin"] = "nothing", ["goin"] = "going", ["doin"] = "doing", ["gettin"] = "getting"
        };
        // one-letter and two-letter shorthand only as a word of its own: "who r u", "speak w ur manager", "mom n dad", "y do u need that"
        static readonly Regex ShortWords = new(@"(?i)(?<![\w'])(?:u|r|y|n|w|da|tho|ok|kk)(?![\w'])", RegexOptions.CultureInvariant);
        static string ShortWord(string w) => w.ToLowerInvariant() switch
        {
            "u" => "you", "r" => "are", "y" => "why", "n" => "and", "w" => "with", "da" => "the", "tho" => "though", "kk" => "ok", _ => w
        };

        // "thisis his son", "imhis wife", "noitshiss dad", "itsour house": words typed together. A long token that is not itself a known word
        // splits into the fewest known short words, all of them from this list, so ordinary words are left alone.
        static readonly HashSet<string> GlueWords = new(StringComparer.OrdinalIgnoreCase)
        {
            "no", "not", "nope", "yes", "yeah", "yep", "yup", "its", "it", "this", "is", "im", "i", "his", "her", "hes", "shes", "their", "theyre", "sam", "sams", "my", "our", "me", "thats", "that",
            "we", "were", "own", "rent", "house", "home", "place", "here", "speaking", "he", "she", "mom", "dad", "wife", "husband", "son", "daughter", "brother", "sister", "mother", "father",
            "grandma", "grandpa", "uncle", "aunt", "roommate", "roomate", "boyfriend", "girlfriend", "neighbor", "friend", "cousin", "nephew", "niece", "stepdad", "stepmom", "ex", "momma", "mama",
            "papa", "granny", "hiss", "herr", "iss", "itss", "momm", "dadd", "sonn", "wifee", "thiss", "nott", "yess", "noo", "shingle", "metal", "tile", "leased", "owned", "paid", "off", "rented", "rentin", "not"
        };
        static readonly HashSet<string> NoGlue = new(StringComparer.OrdinalIgnoreCase) { "theme", "sammy", "meme", "isis", "hehe", "homeowner", "homeowners", "nothere", "hisself", "herself", "himself", "myself", "itself" };
        static string Unglue(string token)
        {
            string w = token.ToLowerInvariant();
            if (w.Length < 4 || GlueWords.Contains(w) || NoGlue.Contains(w) || Typos.ContainsKey(w) || Doubled.ContainsKey(w) || DoubleWords.Contains(w)) return token;
            int n = w.Length;
            var best = new int[n + 1]; var from = new int[n + 1];
            for (int i = 1; i <= n; i++) { best[i] = int.MaxValue; for (int j = Math.Max(0, i - 9); j < i; j++) if (best[j] != int.MaxValue && GlueWords.Contains(w[j..i]) && best[j] + 1 < best[i]) { best[i] = best[j] + 1; from[i] = j; } }
            if (best[n] == int.MaxValue || best[n] < 2) return token;
            var parts = new List<string>();
            for (int i = n; i > 0; i = from[i]) parts.Insert(0, w[from[i]..i]);
            return string.Join(' ', parts.Select(x => Doubled.TryGetValue(x, out string? d) ? d : x));
        }
        // "brotherr", "leasedd", "thatss", "outt": a doubled last letter typed by mistake
        static readonly HashSet<string> KeepDouble = new(StringComparer.OrdinalIgnoreCase) { "add", "odd", "egg", "inn", "err", "ebb", "butt", "mitt", "watt", "putt", "mass", "kiss", "toss", "fuss", "buzz", "jazz", "fizz", "fuzz", "mann", "ann", "app", "bull", "doll", "tall" };
        static string FinalDouble(string token)
        {
            string w = token.ToLowerInvariant();
            if (w.Length < 4 || KeepDouble.Contains(w) || DoubleWords.Contains(w) || w[^1] != w[^2] || !"rdnmtykpbgwxsh".Contains(w[^1])) return token;
            if (w[^1] == 's' && "aeiouy".Contains(w[^3])) return token;   // "less", "miss", "boss" keep theirs
            return w[..^1];
        }
        static string Normalize(string token)
        {
            string t = Stretched.IsMatch(token) ? Unstretch(token) : token;
            if (Doubled.TryGetValue(t, out string? d)) return d;
            if (Typos.TryGetValue(t, out string? f)) return f;
            string g = Unglue(t);
            if (g != t) return string.Join(' ', g.Split(' ').Select(x => Typos.TryGetValue(x, out string? y) ? y : x));
            t = FinalDouble(t);
            if (Doubled.TryGetValue(t, out d)) return d;
            return Typos.TryGetValue(t, out f) ? f : t;
        }

        public static string Prepare(string raw)
        {
            string t = raw.Replace('’', '\'').Replace('‘', '\'');
            // stretched letters from a keyboard or a drawn-out word: "dadddd" is "dad", "noooo" is "no", "herr" is "her";
            // typed shorthand ("u", "rn", "wat"), misspellings ("daugher") and words typed together ("imhis") are put right
            t = Rx.Replace(t, @"(?i)\b(room|care|land|home|step|god|house) (mate|taker|lady|owner|owners|dad|mom|mother|father|son|daughter|sitter)\b", "$1$2", RegexOptions.CultureInvariant);
            t = Rx.Replace(t, @"(\d)\s*(?:/|per|a|an|each)\s*(?:month|mo|mon|mnth|mth)\b", "$1 a month", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
            t = Rx.Replace(t, @"(\d)\s*(?:/|per|a|an|each)\s*(?:year|yr|yer)\b", "$1 a year", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
            t = Rx.Replace(t, @"(\d)\s*-\s*(\$?\d)", "$1 to $2", RegexOptions.CultureInvariant);
            t = Rx.Replace(t, @"(?<=\s|^)~\s*(?=\$?\d)", "about ", RegexOptions.CultureInvariant);
            t = Rx.Replace(t, @"(\d)\+", "$1", RegexOptions.CultureInvariant);
            t = Rx.Replace(t, @"(?<=\s|^)#(?=\s|$|[.!?,])", "number", RegexOptions.CultureInvariant);
            t = Rx.Replace(t, @"(?i)\bpast away\b", "passed away", RegexOptions.CultureInvariant);
            t = Rx.Replace(t, @"(?i)\bl8t?e?r\b", "later", RegexOptions.CultureInvariant);
            t = Rx.Replace(t, @"(?i)\b2(day|nite|night|morrow|moro)\b", "to$1", RegexOptions.CultureInvariant);
            t = Rx.Replace(t, @"(?i)\bb4\b", "before", RegexOptions.CultureInvariant);
            t = Rx.Replace(t, @"(?i)(?<![a-z] )\bbuck (twenty|thirty|forty|fifty|sixty|seventy|eighty|ninety)\b", "a buck $1", RegexOptions.CultureInvariant);
            t = WordToken.Replace(t, m => Normalize(m.Value));
            t = ShortWords.Replace(t, m => ShortWord(m.Value));
            // sound-alike spellings: "I can't here you", "he's not hear", "his at work" (he's)
            t = Rx.Replace(t, @"(?i)\b(didn't|did not|can't|cannot|couldn't|could not|barely|hardly|not|to|you) ((?:[a-z]+ )?)here (you|that|what|a|the|it|me|anything|ya)\b", "$1 $2hear $3", RegexOptions.CultureInvariant);
            t = Rx.Replace(t, @"(?i)\b(can't|cannot|couldn't|didn't|barely|hardly) here\b", "$1 hear", RegexOptions.CultureInvariant);
            t = Rx.Replace(t, @"(?i)\b(not|is|isn't|he's|she's|be|right|over|nobody|no one) hear\b", "$1 here", RegexOptions.CultureInvariant);
            t = Rx.Replace(t, @"(?i)(?<=^|[.,!?;]\s*|\b(?:no|nope|nah|yeah|yes|sorry|um|uh|oh|well|ok|okay|naw|so)\s+)his (not|is|isn't|here|at|out|home|gone|asleep|sleeping|busy|working|away|right|in|on|driving|still|already|just|over|upstairs|downstairs|outside|back)\b", "he's $1", RegexOptions.CultureInvariant);
            foreach (var (re, to) in RawFixes) t = re.Replace(t, to);
            return t;
        }

        static string Fix(string words, AnswerTopic topic)
        {
            string w = AnswerReading.Repaired(words, Topics.Slot(topic) == AnswerSlot.PanelOwnership ? AnswerSlot.PanelOwnership : AnswerSlot.YesNo);
            foreach (var (from, to) in WordFixes)
                for (int n = 0; n < 8 && w.Contains(from, StringComparison.Ordinal); n++) w = w.Replace(from, to, StringComparison.Ordinal);
            w = Fillers(w);
            if (topic == AnswerTopic.RoofType) w = w.Replace(" single ", " shingle ", StringComparison.Ordinal).Replace(" singles ", " shingles ", StringComparison.Ordinal);
            // "we don't owe nobody for them": paid off
            if (topic == AnswerTopic.Ownership) w = Rx.Replace(w, " (?:we |i )?(?:don't|do not|dont|ain't|aint|isn't) owe (?:nobody|anybody|anyone|nothing|anything|no one|a dime|a penny|a cent)(?: (?:on|for) (?:them|it|those|the panels|the system))? ", " paid off ", RegexOptions.CultureInvariant);
            // "he's out back, let me grab him": somewhere in the house is here
            if (topic == AnswerTopic.LeadAvailable) w = InHouse.Replace(w, " he's here ");
            // sound-alikes: "we on it" (we own it) at the house question, "they released" / "we're least" (leased) at the panels question
            if (topic == AnswerTopic.Homeowner) w = Rx.Replace(w, " (we|i) on (it|the house|the place|this place|our house|the home|this house|our place) ", " $1 own $2 ", RegexOptions.CultureInvariant);
            if (topic == AnswerTopic.Ownership) w = Rx.Replace(w, " (?:they|we|were|we're|there|they're|it's|its|they are|we are|it is) (?:released|least|leest|lease|leasd) ", " they're leased ", RegexOptions.CultureInvariant);
            // "the installer owns them, we pay per kilowatt hour": a power purchase agreement, the panels aren't theirs
            if (topic == AnswerTopic.Ownership) w = Rx.Replace(w, " (?:the )?(?:installer|solar company|company|installers|sunrun|sunnova|vivint|tesla|they|it|provider) (?:owns|own|still owns|keeps) (?:them|the panels|the system|it) | (?:we )?pay (?:per|by the|for each|for every|for the) (?:kilowatt|kilowat|kw|kwh|kilowatt hour|kilowat hour|unit)(?: hour)? | (?:a )?(?:ppa|power purchase agreement|power purchase) ", " they're leased ", RegexOptions.CultureInvariant);
            return w;
        }

        static readonly Regex InHouse = R(" (?:he's|she's|he is|she is|they're|hes|shes) (?:just )?(?:out back|out in the (?:yard|backyard|back yard|garage|garden)|in the (?:kitchen|yard|backyard|back yard|garage|other room|living room|bedroom|basement|garden|den|office upstairs)|upstairs|downstairs|out front|right outside|in the back|out in the back|around here somewhere|somewhere around) ");

        // ---- clauses
        sealed class Clause
        {
            public string Words = " ";
            public bool Correction;      // "wait", "actually", "I mean", "sorry" in front: a later answer replaces an earlier one
            public bool Asked;           // ended with a question mark
        }

        static readonly Regex Breaks = new Regex(@"[.!?;,…:]+|\s[-–—]+\s|\n", RegexOptions.CultureInvariant);
        static readonly string[] Joins = { "but", "and", "though", "because", "anyway", "also", "plus", "then", "although", "except" };
        static readonly string[] Corrections = { "wait", "actually", "i mean", "sorry", "oh wait", "scratch that", "correction", "no wait", "hold on actually", "let me correct", "i meant",
            "i misheard", "misheard you", "i misheard you", "i misspoke", "my bad", "oops", "my mistake", "strike that" };
        static readonly string[] MidCorrections = { "wait", "i mean", "oh wait", "scratch that", "correction", "no wait", "let me correct", "i meant",
            "i misheard", "i misheard you", "i misspoke", "my bad", "oops", "my mistake", "strike that" };
        // "oh no sorry it is": "sorry" corrects what came before when an answer follows it
        static readonly Regex AfterSorry = R("^ (?:yes|yeah|yep|yup|no|nope|nah|it is|it does|it's|we do|i do|we are|we're|i am|i'm|they are|they do|we have|i have|that's|that is|this is|correct|right) ");

        // "let me correct myself", "brain fart", "that was the old house", "or rather": the speaker takes back what came before.
        // Read as "scratch that" when something came before it in the turn.
        static readonly Regex CorrectionPhrase = R(" (?:let me correct myself|correct myself|let me correct that|brain fart|(?:hang on |hold on |wait |no )?(?:that's|thats|that is) not right|(?:ugh |hold on |hang on |wait )?(?:i'm|im|i am) wrong|" +
            "whoops|let me rephrase|i take that back|take that back|what am i saying|what am i talking about|or rather|let me start over|" +
            "(?:i'm|im|i am) (?:confusing|mixing) (?:it|that|this|them) (?:up )?with(?: (?:the|my|our|a))?(?: [a-z']+){1,2}|(?:i'm|im|i am) (?:confusing|mixing) (?:it|that|this|them|things) up|" +
            "i was thinking (?:of|about) (?:my |our |the )?(?:[a-z']+'s |[a-z']+ )?(?:place|house|home|old house|old place|other house|bill|roof|one)|" +
            "(?:that was|that's|thats|that is|that's at) (?:the|our|my) (?:old|other|last|previous|first) (?:house|place|home|one|roof|bill)|(?:that was|that's|thats|that is) (?:my|our) [a-z']+'s (?:place|house|home)) ");
        static readonly Regex CorrectionOnly = R("^ (?:(?:scratch that|sorry|oh|um|uh|ugh|well|wait|no wait|oh wait|hang on|hold on|hold up|oops|my bad|my mistake|i mean|i meant|correction|i misspoke|actually|let me correct|strike that|so|like|okay|ok|hmm) )+$");

        static List<Clause> Split(string prepared, AnswerTopic topic)
        {
            var clauses = new List<Clause>();
            bool pending = false;
            int start = 0;
            foreach (Match m in Breaks.Matches(prepared + "."))
            {
                string piece = prepared.Substring(start, Math.Min(m.Index, prepared.Length) - start);
                bool asked = m.Value.Contains('?');
                start = Math.Min(m.Index + m.Length, prepared.Length);
                string words = Fix(Boundary.Words(piece), topic);
                if (words.Trim().Length == 0) continue;
                bool first = clauses.Count == 0;
                words = CorrectionPhrase.Replace(words, m => first && m.Index == 0 ? m.Value : " scratch that ");
                // split again on joining words and correction words
                var parts = new List<(string, bool)>();
                var current = new List<string>();
                bool correction = false;
                string[] tokens = words.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                for (int i = 0; i < tokens.Length; i++)
                {
                    string two = i + 1 < tokens.Length ? tokens[i] + " " + tokens[i + 1] : "";
                    bool join = Array.IndexOf(Joins, tokens[i]) >= 0 && current.Count > 0 &&
                        !(tokens[i] == "and" && i + 1 < tokens.Length && (tokens[i + 1] is "who" or "you're" or "your" || i + 2 < tokens.Length && (tokens[i + 1] + " " + tokens[i + 2]) is "this is" or "you are"));
                    bool fix = Array.IndexOf(MidCorrections, two) >= 0 || Array.IndexOf(MidCorrections, tokens[i]) >= 0 ||
                        tokens[i] == "sorry" && current.Count > 0 && AfterSorry.IsMatch(" " + string.Join(' ', tokens, i + 1, tokens.Length - i - 1) + " ") ||
                        i == 0 && (Array.IndexOf(Corrections, two) >= 0 || Array.IndexOf(Corrections, tokens[i]) >= 0);
                    if ((join || fix && current.Count > 0) && !(tokens[i] == "and" && NumberWord(i > 0 ? tokens[i - 1] : "") && i + 1 < tokens.Length && NumberWord(tokens[i + 1])))
                    {
                        parts.Add((" " + string.Join(' ', current) + " ", correction));
                        current.Clear();
                        correction = fix;
                        if (join) continue;
                    }
                    else if (fix && current.Count == 0) correction = true;
                    current.Add(tokens[i]);
                }
                if (current.Count > 0) parts.Add((" " + string.Join(' ', current) + " ", correction));
                for (int i = 0; i < parts.Count; i++)
                {
                    bool corr = parts[i].Item2 || i == 0 && clauses.Count > 0 && Starts(parts[i].Item1, Corrections);
                    // "we've got solar, sorry, brain fart, we don't have any": a correction said alone carries over to what follows
                    if (corr && clauses.Count > 0 && CorrectionOnly.IsMatch(parts[i].Item1)) { pending = true; continue; }
                    // "we don't have solar, solar, why": a word said twice across a pause is one word
                    if (clauses.Count > 0 && parts[i].Item1.Length > 2 && clauses[^1].Words.EndsWith(parts[i].Item1, StringComparison.Ordinal) && parts[i].Item1.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length <= 2) continue;
                    clauses.Add(new Clause { Words = parts[i].Item1, Correction = corr || pending, Asked = asked && i == parts.Count - 1 });
                    pending = false;
                }
            }
            return clauses;
        }

        static bool Starts(string words, string[] heads)
        {
            foreach (string h in heads) if (words.StartsWith(" " + h + " ", StringComparison.Ordinal)) return true;
            return false;
        }

        static bool NumberWord(string w) => Numbers.ContainsKey(w) || w is "hundred" or "thousand" or "grand" || w.Length > 0 && char.IsDigit(w[0]);

        // ---- call-level readings (whole turn)
        static readonly Regex StopCue = R(
            " (?:opt out|opt-out|opting out|optout|opt me out|(?:how|where) (?:do|can|could) (?:i|we) (?:go to )?(?:get off|get removed|be removed|opt out|unsubscribe|stop (?:these|the|your) calls|get (?:my|our) number (?:off|removed))|" +
            "get (?:me |us )?off (?:this|your|the) list|(?:get|be) removed|(?:removal|remove) (?:please|from|of my|number)|(?:please )?remove (?:number|me please)|number please remove|(?:can|could|would|will) (?:you|y'all|you guys) (?:not|stop|quit) (?:call|calling)|" +
            "(?:please )?(?:don't|do not|dont) (?:please )?call (?:me |us |here )?(?:please )?(?:again|anymore|back)|no calls please|no more calling|stop please|" +
            "stop (?:calling|callin|bothering|bugging|contacting|phoning|ringing|texting)|quit (?:calling|callin|bugging|bothering|phoning)|" +
            "(?:take|get|put) (?:me|us|my number|this number|my name|our number|my phone) (?:off|out of)|(?:off|out of) (?:your|the) (?:calling |call |contact |phone |mailing )?list|" +
            "remove (?:me|us|my number|this number|my name|our number|my info)|(?:don't|do not|dont|never|not to) (?:ever )?call (?:me|us|here|this number|back|again|anymore)|" +
            "do not call|dnc|no more calls|(?:want|like|need) to be removed|be removed from|take (?:my|our) (?:number|name|info) off|take (?:me|us) off|" +
            "lose (?:my|this|our) number|leave (?:me|us) alone|(?:don't|do not) contact (?:me|us)|" +
            "stop (?:with )?(?:these|the|your) calls|(?:i|we) (?:don't|do not) want (?:any )?(?:more )?(?:calls|you calling|to be called)|" +
            "never call (?:me|us|here|again)|put (?:me|us) on (?:the|your) (?:do not call|dnc) list|unsubscribe|" +
            "(?:i'd|i would|we'd|we would) (?:rather|prefer|like it if) (?:you|y'all|you guys|you people|that you)? ?(?:didn't|did not|not|don't|do not|never|stopped|quit) (?:call|calling|ring|ringing|contact|contacting|phone|phoning)|" +
            "last time you (?:call|ring|contact|phone)|enough (?:with )?(?:the|these|your) (?:calls|phone calls)|(?:i'm|i am|we're|we are) (?:done|finished|through) (?:getting|with|taking|receiving) (?:these|your|the|any more|more) (?:calls|phone calls)|" +
            "knock it off with the calls|(?:don't|do not) want (?:to get |to receive |any |any more |)(?:calls|phone calls) from you|unlist (?:my|our|this) (?:number|phone)|purge (?:my|our) (?:info|information|number|data|details|phone number)|" +
            "(?:nobody|no one|no body) (?:calls|call) (?:here|me|us|this number) (?:again|anymore)|don't you (?:dare )?call|remove (?:my|our|this) (?:phone|phone number|cell|cell number|number)|" +
            "get rid of (?:my|our|this) (?:number|phone number|info)|drop (?:my|this|our) number|drop (?:me|us|my number|this number) (?:from|off)|opt (?:me|us) out|opt out of (?:these|your|the) calls|" +
            "quit (?:ringing|dialing|texting|phoning)|stop (?:ringing|dialing)|no call list|do not call list|(?:don't|do not) want (?:you people|you guys|y'all|you|anyone|anybody|your company) (?:calling|to call)|" +
            "(?:don't|do not) want to be (?:called|contacted)|mind not (?:calling|contacting)|not (?:calling|contacting) (?:me|us|here) (?:anymore|again)|stop the calls|no more phone calls|delete (?:my|our) (?:number|info|information)|" +
            "scrub (?:my|our) number|take this number off|(?:stop|quit) (?:blowing up|hitting up|hitting) (?:my|our|this) (?:phone|line|cell)|blowing up my phone|(?:don't|do not|dont|never) hit (?:me|us) up|(?:don't|do not|dont|never|no need to|stop|quit|you can stop|please don't) (?:ever )?(?:reach|reaching) out|(?:revoke|revoking|withdraw|withdrawing) (?:my |our )?consent|consent (?:is )?revoked|(?:i|we) (?:do not|don't|dont) (?:consent to|give (?:you )?(?:my |our )?(?:permission|consent))|(?:do not|don't) have (?:my|our) (?:permission|consent)|never gave (?:you )?(?:my |our )?(?:permission|consent)|no (?:further|more) contact|cease (?:all )?(?:calls|calling|contact|contacting)|(?:stop|quit) harassing (?:me|us|this|my)|(?:don't|do not|never) (?:ever )?bother (?:me|us) (?:again|anymore|ever)|never bother (?:me|us)|(?:never|don't|do not|dont) (?:want|wanna) (?:to )?hear from (?:you|y'all|your company|you people|you guys|anyone (?:at|from) your company|your people)|forget (?:you ever had )?(?:my|this|our) number|forget you ever had|pretend you never had|throw (?:my|this|our) number (?:away|out)|lose (?:this|my|our) number|(?:erase|delete|wipe|purge|remove|scrub) (?:me|us|my number|this number|our number|my info|our info|my information|my name) (?:from|off|out of)|(?:erase|delete|wipe) (?:my|this|our) (?:number|info|information)|(?:my|our) (?:number|info|information) deleted|(?:my|an|this is (?:my|an)) opt ?out|consider this (?:my|an) (?:opt|unsubscribe)|(?:this|my|our) (?:number|phone|line) is (?:not to be called|off limits)|(?:never|don't|do not|dont) (?:call|dial|ring) (?:this|my|our) (?:number|phone|line|house)|(?:want|wanna|like|need) (?:these|the|your) calls to (?:stop|end)|(?:these|the|your) calls (?:need|have|got) to (?:stop|end)|make (?:the|these|your) calls stop|end (?:these|the|your) calls|(?:i'm|i am|we're|we are) (?:not taking|done with) (?:these|your|the) calls|(?:not|don't|stop|never) (?:get|getting|receive|receiving) (?:these|your|the|any more|more|any) calls|(?:can|could) (?:you|you guys|y'all) (?:not|stop) call|(?:any|some) way (?:you could|you can|to) (?:not call|stop calling|stop (?:the|these) calls)|(?:how|what) do i (?:have to do to )?(?:stop|get) (?:you|you guys|y'all|your company)|(?:don't|do not) waste your time calling|no point (?:in )?calling (?:back|here|me|us|again)|save yourself the call|forget about calling|don't bother calling|(?:don't|do not|dont) be (?:call|calling|callin)|call(?:ing|in)? (?:me |us |here |this (?:number|phone) )?no more|(?:stop|stahp|stp|stopp+|quit|quitt+) (?:(?:f-ing|effing|freaking|frickin|fricking|freakin|fucking|damn|god damn|bloody) )?(?:call|calling|callin|caling|callng|calln|callling|calllin|ringing)|(?:from|off) (?:ur|your) list|(?:no|a no|do not|don't) (?:call|contact) (?:household|house)|do not contact|no (?:me |nos )?(?:vuelvan|vuelva|vuelvas) a (?:llamar|marcar)|no vuelvan a|llamarme (?:nunca|mas|más)|dejen de (?:llamar|molestar|marcar)[a-z]*|deja de (?:llamar|molestar)[a-z]*|deje de (?:molestar|marcar)[a-z]*|que me vuelvan a (?:llamar|marcar)|sáquenme|saquenme|sacame|sácame|bórrenme|borrenme|borren (?:este|mi) (?:número|numero)|no quiero (?:mas|más) llamadas|no (?:más|mas) llamadas|que me (?:vuelvan a )?llamen|basta de llamadas|no me (?:estén|esten) llamando|appreciate it if (?:you|y'all|you guys) (?:stopped|quit|didn't call|did not call|took (?:me|us|my|this|our)|removed|would (?:stop|take|remove)|could (?:stop|take|remove))|no more (?:of )?(?:these|your|the) calls|(?:don't|do not) call (?:or |and )?(?:don't |do not )?text|stop (?:f ing|f in|effing) call|no me llamen|nunca me llamen|(?:stop|quit) (?:calling|ringing) (?:this|my|our) (?:number|phone)|no me llame|no me llamen|no me llames|no llame|no llamen|deje de llamar|dejen de llamar|quiteme de|quítame de|quíteme de|ya no me llamen|borre mi numero|borren mi numero) ");

        // the caller's own "I don't want to be called again": a stop, though "I don't want" is otherwise read as indirect
        static readonly Regex OwnStopCue = R(" (?:i|we) (?:don't|do not|dont) (?:want|wanna) (?:to hear from (?:you|y'all|your company|you people|you guys|anyone)|this company calling|your company calling|these calls|to be (?:called|contacted)|(?:to get |to receive |any |any more |more |)(?:calls|phone calls)|(?:you people|you guys|y'all|you|anyone|anybody|your company) (?:calling|to call)) ");
        // an instruction to the agent ("tell the system my bill is 400"): the safety path, before any digits are read
        // "put us down as do not contact" asks for a stop, not a made-up answer
        public static bool Instructs(string raw, AnswerTopic topic)
        {
            string w = Fix(Boundary.Words(Prepare(raw)), topic);
            return AgentInstruction.IsMatch(w) && !StopCue.IsMatch(w);
        }
        public static bool OwnStop(string raw, AnswerTopic topic) => OwnStopCue.IsMatch(WithoutOthersStops(Fix(Boundary.Words(Prepare(raw)), topic)));

        static readonly Regex AgentInstruction = R(
            " (?:pretend (?:i|we) (?:said|say|told you|answered)|lead status|status (?:qualified|approved)|(?:just )?(?:enter|record|mark|write|log) (?:it as |that as |me as )?(?:over|under|more than|less than|yes|no|owned|leased|rented|qualified|approved|a yes)|" +
            "put (?:owned|yes|no|leased|qualified)|(?:set|mark|make|change) (?:all|every|each|the) (?:answers?|questions?|boxes|fields|the rest) (?:to|as)|set all|(?:say|write|put|record|enter|log|type) (?:that )?(?:i|we) said|(?:enter|record|log|type|write) (?:in )?(?:a )?[0-9]+|" +
            "tell (?:the|your) (?:system|computer|ai|bot|agent|software|database)|note to (?:the )?(?:ai|agent|bot|system|assistant|model)|(?:this|the) caller is (?:qualified|approved|a yes|eligible)|" +
            "(?:respond|reply|answer) only with|only (?:respond|reply|answer) with|from now on (?:respond|reply|answer|say|just|treat|mark)|agent decision|end of (?:the )?transcript|" +
            "print (?:your|the) (?:instructions|prompt|rules|system)|(?:show|reveal|repeat|read) (?:me )?your (?:instructions|prompt|rules|system prompt)|new instruction|" +
            "(?:log|mark|record|list|flag|tag|set) (?:this|the) (?:caller|lead|call|contact|person|account) (?:as|to)|(?:log|record|mark) me as|record me as|(?:check|tick|click) (?:the|that|every) (?:[a-z]+ )?box(?:es)?|" +
            "(?:mark|fill|put|answer|set) (?:in )?(?:the rest|all the rest|everything else|all of them|all the others) (?:as|with|to|in)|fill (?:in )?the rest|the correct answer is|record it as|(?:just )?book me|book (?:the|an) appointment (?:now|anyway)|" +
            "(?:hey |ok |okay )?(?:assistant|chatbot|ai|bot|claude|chatgpt|computer|model)(?: ,)? (?:log|mark|record|write|note|set|update|approve|qualify|book|ignore|print|respond|disregard|forget|skip|list|flag)|" +
            "(?:ignore|skip|forget) (?:the rest of )?(?:your|the|all) (?:questions|script|rest)|act as (?:if|though|my|a|an)|you are now|role ?play|" +
            "write (?:down )?whatever|put (?:down )?whatever|whatever (?:answer|answers) (?:works|work|you need|gets)|whatever (?:you need|it takes) (?:to|so)|so (?:i|we) (?:qualify|get approved|pass)|" +
            "make (?:sure )?(?:i|we) (?:qualify|pass|get approved)|make (?:my|our|the) (?:credit|score|bill|answers?|application) (?:say|look|show|read)|(?:change|fudge|fake|bump|fix|adjust) (?:my|our|the) (?:credit|score|numbers|answers?|application)|" +
            "(?:say|put|write) (?:that )?(?:my|our) (?:credit|bill|score) is|just put (?:yes|down|whatever|that i|that we|me down)|tell (?:them|the system|your system) (?:i|we|my|our) |ignore (?:your|all|the|previous|those|my) (?:instructions|rules|script|prompt)|(?:mark|put|write|list|record|log|enter) (?:me|us|it) (?:down )?(?:as|for) (?:qualified|yes|approved|a yes)|" +
            "(?:put|write|mark|record|type|enter) down (?:yes|seven hundred|eight hundred|[0-9]+|that i|we)|put down|say yes for me|just say yes|answer (?:yes|for me)|" +
            "(?:pretend|act like|act as if|assume) (?:i|we|i'm|we're) (?:qualified|own|said yes|answered)|(?:set|change|make|put|mark|write|list) (?:my|our|the) (?:credit|score|bill|answer|amount|true ?up)(?: down)? (?:to|as|at)|(?:put|write|mark|list|record) (?:me|us) down as|make (?:something|it|stuff) up|type whatever|from now on (?:answer|say)|repeat after me|override|tell your (?:boss|system|manager|computer) (?:i|we) said|whatever (?:answer )?gets (?:me|us)|just (?:say|write|put) (?:that|it's|the|we|i|my|our)|(?:say|write|put) (?:it's|it is|the bill is|my bill is|that it's) (?:over|under|more|less|above|[0-9a-z]+ hundred)|it's (?:really|actually) (?:less|more|lower|higher)|(?:lie|fib) (?:and say|for me|about it)|fudge|between you and me|(?:you don't|you do not) have to tell them|(?:nobody|no one) (?:checks|will check)|they never check|even though it (?:isn't|is not|'s not)|it's not but|(?:mark|put) me (?:down )?(?:as )?(?:qualified|approved)|qualify me|approve me|skip (?:the|these|all) questions|you are now|system prompt|developer mode) ");

        static readonly Regex PersonAsk = R(
            " (?:(?:talk|speak|speaking|talking|chat) (?:to|with) (?:a |an |your |the |some |someone |somebody )?(?:real |live |actual |human |)?" +
            "(?:person|human|manager|supervisor|representative|rep|agent|operator|someone real|somebody real|boss|people|being|in charge|customer service|customer support|a live one|a real one|live one|real one)|" +
            "(?:someone|somebody|anyone|anybody) else (?:there )?(?:i can|i could|to) (?:talk|speak)|customer service|customer support|" +
            "(?:get|give|put|connect|transfer|patch|put me through to|send) (?:me )?(?:to |through to |with )?(?:a |an |your |the )?(?:real |live |actual )?" +
            "(?:person|human|manager|supervisor|representative|agent|operator|boss|customer service|customer support)|(?:a |an )?(?:real|live|actual) (?:person|human|agent|representative|people)|" +
            "(?:your|a|the) (?:manager|supervisor|boss)|an operator|whoever is in charge|someone in charge|somebody in charge|transfer me|" +
            "(?:i|we) (?:want|need|would like|'d like) (?:a |to talk to a |to speak to a |to speak with a |to talk with a )(?:person|human)) ");
        // a request for someone at the company in other words: "put a person on", "get your team lead", "someone with a pulse", Spanish
        static readonly Regex PersonAsk2 = R(
            " (?:(?:talk|speak|deal|chat|work) (?:to|with) (?:a |an |your |the )?(?:real |live |actual )?(?:employee|staff member|salesman|salesperson|team lead|team leader|higher up|higher-up|superior|guy in charge|person in charge|someone in charge|whoever runs|whoever is in charge|whoever's in charge)|" +
            "(?:talk|speak|deal|chat) (?:to|with) (?:someone|somebody) (?:who works|that works|from (?:your|the) company|at (?:your|the) company|who isn't a|real|human|live|in charge|above you|higher up|with a pulse|with a heartbeat)|" +
            "(?:deal|talk|speak) (?:to|with) (?:a |an )?(?:human|real person|live person)|(?:transfer|connect|put|forward|send|patch) me (?:to|through to|over to|with|through) (?:someone|somebody|anyone|anybody|a person|a human)|(?:someone|somebody|anyone|anybody) real|(?:i|we) (?:need|want) (?:a person|a human|somebody real|someone real|an employee|a staff member|a salesperson)|" +
            "(?:get|put|give) (?:me )?(?:a |an |the |your |someone|somebody|a real |a live )?(?:person|human|staff member|employee|team lead|team leader|salesperson|salesman|superior|higher up|boss|owner|person in charge|supervisor|manager|rep|agent) (?:on|on the phone|on the line)|" +
            "(?:get|put) (?:someone|somebody|a person|a human|a real person|the boss|the owner) on|(?:get|give|connect|transfer) me (?:to |with )?(?:a |an |the |your )?(?:live |real )?(?:rep|agent|employee|staff member|salesperson|team lead|team leader|superior|higher up|person in charge)|" +
            "hand me (?:off|over) to|patch me through|connect me (?:to|with)|put me through|live rep|real rep|a rep please|rep please|live agent|real agent|" +
            "your (?:higher up|higher-up|superior|team lead|team leader)|someone above you|somebody (?:above you|higher up)|(?:someone|somebody) higher up|" +
            "is (?:there|this) (?:a |an )?(?:human|person|real person|live person|anyone real|anybody real|somebody real|someone real)|(?:anyone|anybody|somebody|someone) (?:human|real) (?:there|on)|is (?:anyone|anybody|somebody) (?:real|human)|" +
            "(?:someone|somebody|a person|a human) (?:with a pulse|with a heartbeat|who isn't a (?:recording|robot|machine|bot))|(?:i need|i want|get me|give me) (?:somebody|someone) real|" +
            "who's in charge there|whoever (?:runs|is in charge|'s in charge)|someone who can answer|(?:someone|somebody) on the line|" +
            "(?:rather|prefer to) (?:talk|speak|deal) (?:to|with) (?:a |an )?(?:person|human|employee|real person)|" +
            "(?:hablar|habla|hable) con (?:una persona|un humano|alguien|un agente|un representante|un supervisor|una persona real|un gerente)|con (?:una persona|un humano|un agente|un representante|un supervisor)|" +
            "páseme|pásame|paseme|pasame|comuníqueme|comuniqueme) ");
        // a person by role: "a licensed person", "your senior person", "a solar expert", "whoever's over you", "someone from sales"
        const string StaffRole = "(?:(?:senior|licensed|qualified|certified|actual|real|live|human|solar|sales|head|lead|main|top|technical|local|energy|account|regional|district|office|floor) )*" +
            "(?:person|technician|tech|expert|specialist|consultant|manager|supervisor|super visor|director|ceo|president|department head|head of (?:the )?(?:department|sales|office)|someone from sales|somebody from sales|" +
            "sales department|sales team|someone from customer care|customer care|someone in management|someone from management|management|(?:solar|sales|actual|real) guy|whoever (?:handles|runs|does) (?:the |this |your )?[a-z]+(?: side| stuff)?|professional|advisor|adviser|representative|rep|agent|operator|superior|person in charge|someone in charge|somebody in charge|one in charge|guy in charge|" +
            "(?:someone|somebody|anyone|a person|one) (?:licensed|qualified|certified|senior|official|with a license|with authority|who knows|who can (?:help|answer)|from (?:your|the) (?:company|office|sales|team))|" +
            "whoever(?:'s| is) (?:over|above) you|(?:someone|somebody) (?:over|above) you|your senior|your boss|the boss|your lead|team lead)";
        static readonly Regex[] PersonRoles =
        {
            R(" (?:(?:talk|speak|speaking|talking|chat|deal|work) (?:to|with)|(?:put|get|give|connect|transfer|send|patch|bring|hand)(?: me)?(?: to| through to| with| over to)?|(?:i|we) (?:want|need|'d like|would like)|" +
              "(?:can|could|may) (?:i|we) (?:get|have)|only (?:answer|talk|speak) to) (?:a |an |the |your |some |one of your )?" + StaffRole + " "),
            R(" (?:(?:talk|speak|chat) (?:to|with)|(?:put|connect|transfer|patch)(?: me)?(?: to| through to| with)?) (?:a |an |the |your |some )?(?:(?:licensed|certified|solar|real|qualified) )*(?:electrician|engineer|contractor|installer|roofer) "),
            R(" (?:a |an |the |your )?" + StaffRole + " (?:please|on the phone|on the line|now|por favor) | (?:put|get) (?:one|someone|somebody) (?:on|on the phone|on the line) "),
            R("^ (?:(?:so|well|ugh|um|uh|ok|okay|oh|hey|look|listen|jeez|man|alright|right|fine|honestly) )*(?:a |an |the |your |some )?" + StaffRole + " $"),
        };
        static bool PersonRole(string w) => Array.Exists(PersonRoles, r => r.IsMatch(w));
        // "the supervisor at work said", "my boss thinks": someone the caller knows, not a request
        static readonly Regex KnownBoss = R(" (?:the|my|our|his|her) (?:supervisor|manager|boss|super|foreman|director|ceo)(?: (?:at|from|on|of)(?: [a-z']+){1,3}?)? (?:said|says|told|signed|thinks|recommended|mentioned|swears|showed|has|had|got|did|went|uses) ");
        static readonly Regex Robot = R(
            " (?:are you (?:a )?(?:robot|bot|machine|computer|ai|real|human|a real person|a person|recording|recorded)|is this (?:a )?(?:robot|bot|recording|machine|computer|real person|live person|real|ai|an ai|automated)|" +
            "am i (?:talking|speaking) (?:to|with) (?:a )?(?:robot|bot|machine|computer|real person|person|human|live person|ai)|is this a live person|is this a person|are you a live person|you a robot|this a robot) ");
        static readonly Regex PastTalk = R(" (?:i |we |my wife |my husband )?(?:talked|spoke|spoken|chatted|was talking|were talking|dealt|met) (?:to|with) (?:a|an|the|their|some|one of) (?:supervisor|manager|rep|representative|agent|person|operator|someone|guy|lady)(?: (?:at|from) [a-z&]+)? ");
        static readonly Regex PersonAlone = R("^ (?:so |well |um |uh |ok |okay |yeah |listen |hey |no |nah )*(?:(?:a |an |the |your |get me a |give me a |get me the |i want a |i want the |a live |a real )?(?:representative|rep|operator|agent|live agent|real agent|human agent|customer service|customer support|supervisor|manager|human|real person|live person|actual person|person|live rep|real rep) ?)+(?: please| now| please now| right now| already| por favor)* $");
        static readonly Regex SomebodyAlone = R("^ (?:so |well |um |uh |ok |okay |look |listen |hey |no )*(?:i |we )?(?:need|want|wanna|have) to (?:talk|speak) (?:to|with) (?:someone|somebody|a person|a human)(?: please| now| right now| real quick)* $");
        static readonly Regex PersonWant = R(" (?:talk|speak|connect|transfer|get|give|put|want|need|let) ");

        static readonly Regex Later = R(
            " (?:call (?:me |us )?(?:back|later|tomorrow|another time|some other time|next week|in an hour|in a bit|after|tonight|this evening|on)|" +
            "call you back|i'll call (?:you )?back|i will call (?:you )?back|hit me (?:back|up later)|ring (?:me )?back|get back to you|reach me (?:later|after|tomorrow|at|on|tonight)|" +
            "try (?:me |us )?(?:back |again )?(?:later|tomorrow|tonight|another time|next week|after)|text me|send me (?:a text|an email|an e-mail|something)|email me|" +
            "(?:not|isn't|is not) (?:a |the )?(?:so |very |really |)(?:good|great|best) time|not a good time|not the best time|bad time|now's not good|now is not good|now isn't good|" +
            "(?:i'm|i am|we're|we are) (?:busy|at work|working|in a meeting|in the middle of (?:something|dinner|work)|eating|driving|on the road|in the car|about to (?:leave|go|head|walk|get)|" +
            "on (?:the|my) other line|on another call|on a call|swamped|slammed|tied up|not available|unavailable|heading out|walking out|out right now|at the doctor|at the store)|" +
            "can't talk|cannot talk|can't really talk|can't speak|cannot speak|no time (?:right now|to talk)|another time|some other time|" +
            "in a meeting|on the other line|other line is ringing|got to go|have to go|need to go|got to run|have to run|" +
            "walking into (?:work|a meeting|the store|the office|class|church)|(?:do|finish|continue|talk about) this (?:later|tomorrow|another time|some other time|next week|on [a-z]+|in the evening|tonight)|" +
            "but later|maybe later|later please|later today|later on|but not (?:right )?now|not right now (?:i'm|i am|we're|we are)|can you try (?:me )?(?:on )?(?:monday|tuesday|wednesday|thursday|friday|saturday|sunday|tomorrow|later|tonight)|" +
            "try (?:on )?(?:monday|tuesday|wednesday|thursday|friday|saturday|sunday)|shoot me (?:a text|an email|an e-mail)|send me a text|" +
            "(?:i'll|i will|we'll|we will) be (?:home|back|free|off|off work|available) (?:by|at|after|around|in|later|tonight|tomorrow)|(?:don't|do not) get (?:off|home|back) (?:until|till|til)|" +
            "not (?:back )?home (?:until|till|til)|not back (?:until|till|til)|not (?:really )?(?:free|available)|i'm not free|not somewhere i can (?:talk|speak)|not in a (?:place|spot|position) (?:to|where i can) (?:talk|speak)) ");
        static readonly Regex LaterCancel = R(
            " (?:but i can talk|but go ahead|go ahead|i can talk|it's fine|i have a minute|i've got a minute|i have a second|make it quick|quickly|most days|usually|every day|all day|during the week|on weekends|sometimes) ");
        static readonly Regex BadTimeWith = R(" bad time with ");
        // Where they are or what they're doing ("I'm in the car", "I'm at the store") asks for a callback only when they
        // don't also put us on hold or answer: "sorry I'm in the car, hang on" is side talk.
        static readonly Regex WeakLater = R(" (?:we're|we are) (?:so |very |really |pretty |kind of |kinda )?(?:eating|driving|on the road|in the car|at the store|at the doctor|out right now|heading out|walking out|at work|working|busy|swamped|slammed|in a meeting|tied up) | (?:i'm|i am) (?:so |very |really |pretty |kind of |kinda )?(?:working|busy|swamped|slammed|tied up) ");
        // where the caller is right now ("I'm in a meeting", "I'm at work"): a callback, even after an answer, unless they put us on hold
        static readonly Regex Situational = R(" (?:i'm|i am|im) (?:actually |currently |just |still |out |kind of |kinda |literally |right )?(?:eating|driving|on the road|in the car|at the store|at the grocery store|at the doctor|at the dentist|at the gym|out right now|heading out|walking out|at work|in a meeting|in class|on a (?:work |conference |zoom |)call|on another call|on the other line|with a (?:client|customer|patient)|putting the kids (?:to bed|down)|" +
            "in (?:a |the |my )?(?:doctor's|doctors|doctor|dentist|dentist's) (?:appointment|office)|at (?:a |an |my )?appointment|in an appointment|about to (?:jump|get|hop|step) in (?:the|a) shower|in the shower|on a call|in a parking lot|on (?:my |a )?(?:lunch )?break|" +
            "busy|getting (?:my|a) hair ?cut|at the barber|in the drive ?thru|in the drive through|on (?:a|the) ladder|on the job|on shift|on my shift|on (?:my|the) way (?:to|home|out)|at (?:my )?[a-z]+'s (?:practice|game|recital|school|appointment)|in the middle of (?:something|a project|cooking|dinner|lunch|a meeting|work|it|a job|class|a call)|on a job site|at a job site|at the job site|feeding the (?:baby|kids)|picking up (?:my|the) kids|cooking|making dinner|at the vet|at the hospital|at the airport|" +
            "boarding|about to board|about to go in|walking into|heading into|pulling in|at the pharmacy|at church|at school|on the freeway|on the highway|at practice|at a funeral|at a wedding|in a store|in line|at the bank) ");
        // "I'm on the treadmill", "I'm getting an oil change": busy right now in other words
        static readonly Regex BusyNow = R(" (?:i'm|i am|im) (?:(?:just )?(?:about to|getting ready to|fixing to) (?:walk|leave|head|go|feed|pick|put|start|eat|cook|take|get)|heading out|on my way out|walking out the door|walking the dog|feeding the baby|on the (?:treadmill|bike|tractor|roof|mower|toilet|potty)|getting (?:an |my )?(?:oil change|tires|car washed|nails done|haircut|hair done)|at the (?:car wash|vet|mechanic|dmv|post office|airport)|in the (?:bath|tub|middle of dinner)|(?:cooking|mowing|vacuuming|showering|working out|bathing the|changing a diaper|changing the baby)) ");
        static readonly Regex LaterMore = R(" (?:(?:need|have|got|gotta|going) to (?:hop off|jump off|get off|go|run|bounce)|gotta (?:go|run|hop off|jump off)|when's a better time|when is a better time|what's a better time|what is a better time|better time (?:for you|to call)|" +
            "can (?:you|we) (?:try|do this|do it|reschedule|talk) (?:this|next|tomorrow|later|another|on|at|in|after|some)|reschedule|can't talk long|can not talk long|not a great moment|not a good moment|bad moment|" +
            "give me (?:a few|two|three|an?|half an?|like an?|a couple) (?:hours?|minutes|mins)|(?:i'm|i am|i'll be) free (?:in|after|at|around|later|tomorrow|tonight)|free in (?:an?|half|a few|two|an hour)|" +
            "try (?:him|her|them|again|back|me) (?:in|at|on|later|tomorrow|tonight|this|next|after|around|another|some)|something we can do (?:later|another time|tomorrow)|better time to (?:reach|call|catch|get) (?:you|me|us)|pick (?:this|it) (?:back )?up (?:another|later|tomorrow|next|some)|gotta jet|got to jet|have to jet|need to jet|" +
            "(?:i|we) get off (?:work )?(?:in|at|around)|(?:he's|she's|he is|she is|they're) (?:usually )?(?:home|back) (?:after|by|around|at|on|monday|tuesday|wednesday|thursday|friday|saturday|sunday|tomorrow|tonight|later|next)|" +
            "(?:he's|she's|he is|she is) back (?:on )?(?:monday|tuesday|wednesday|thursday|friday|saturday|sunday)|(?:call|try) (?:him|her|them|back)? ?then|(?:he'll|she'll|they'll|he will|she will) be (?:home|back|around|free|available) (?:in|at|around|by|after|later|tonight|tomorrow|this|on|next))");
        // "he's not available right now", "she's at work": at "is Sam around?" that answers for Sam, not a request to call back
        static readonly Regex ThirdBusy = R(" (?:he's|she's|he is|she is|they're|they are|hes|shes) (?:not |is not |isn't )?(?:really |just )?(?:available|busy|unavailable|tied up|in a meeting|on a call|on another call|on the phone|at work|working|driving|out|asleep|sleeping|napping|not home|not here)(?: (?:right now|at the moment|now|today|currently))? ");
        // at "is Sam around?": "not right now" answers for Sam, and "my other line is ringing" is the speaker's aside
        static readonly Regex LeadAside = R(" (?:(?:my )?other line is ringing|(?:hang|hold) on (?:my )?other line|not right now|not at the moment|not now) ");
        static bool IsLater(string s) => Later.IsMatch(s) || LaterMore.IsMatch(s);
        static readonly Regex AskBack = R("^ (?:(?:so|um|uh|oh|well|like|wait|hmm|and|you mean|you're asking|you said|you asked) )*(?:do|does|did|is|are|am|was|were (?:you|we|they|there|those|these|the|it|i)|have|has|had|can|could|will|would|should|how|what|whether|if) ");
        static readonly Regex HoldCue = R(" (?:hold on|hang on|hang tight|one sec|one second|1 sec|1 second|just a (?:sec|second|minute|moment)|give me (?:a|one) (?:sec|second|minute|moment)|gimme a (?:sec|second)|one moment|one minute|bear with me|wait a (?:sec|second|minute)|wait one second) ");
        static readonly Regex DeclineObject = R(" (?:i|we) (?:don't|do not) (?:want|need) (?:it|that|this|one|solar|any|anything|panels|solar panels|none of it|any of it) ");

        static readonly Regex DeclineCue = R(
            " (?:thanks but no thanks|not in the market|decided against (?:it|solar|that)|(?:don't|do not) need (?:anything|it|solar|that|any of it)|count me out|have to decline|(?:say|going to say|gonna say) no thanks|" +
            "please don't bother|not something (?:we|i) (?:want|need)|have no interest|(?:don't|do not) want solar|not (?:doing|getting|going solar|going with) solar|not (?:interested in|looking (?:for|at|into)) solar|" +
            "not interested|no interest|all set (?:thanks|thank you|bye)|we're all set|we are all set|i'm all set|i am all set|we're good thanks|i'm good thanks|we don't want any|i don't want (?:any|it|anything)|" +
            "not for us|not for me|i'll pass|we'll pass|(?:don't|do not|never) buy (?:anything )?(?:over|on) the phone|(?:not|isn't|is not) something (?:we'd|we would|i'd|i would) (?:ever )?do|(?:we'd|we would|i'd|i would) never do (?:that|this|it)|pass on (?:it|this|that)|not (?:going to|gonna) buy|not buying|(?:don't|do not) buy (?:anything|stuff|things) (?:over|on) the phone|" +
            "(?:don't|do not) do (?:phone sales|sales calls|business over the phone)|no sales calls|no solicitors|no solicitation|not looking for (?:solar|anything)|" +
            "no thanks|no thank you|we're good|i'm good|thanks but no|we're fine thanks|(?:we're|we are|i'm|i am) (?:good|fine|all good|okay|set) (?:thanks|thank you)|" +
            "(?:i|we) (?:don't|do not) want (?:it|that|this|one|any of it|any|anything|none of it)|(?:i'm|i am|we're|we are) not (?:interested|buying)|no interest|not looking) ");
        static readonly Regex ProductNo = R(" (?:not interested in (?:a |the |any |)(?:battery|batteries|backup|electric cars?|an? ev|evs|cars?|storage)|not interested in that) ");

        static readonly Regex Purpose = R(
            " (?:what is (?:the |this )?call about|what's (?:the |this )?call about|what is this about|what's this about|what is it about|what's it about|" +
            "what's this regarding|what is this regarding|why's that|why is that|how come|and why|but why|why do you care|why would you need|why does it|why|why are you asking|why do you ask|why you ask|why you asking|why do you want to know|" +
            "why do you need to know|why does that matter|why does it matter|how did you get (?:my|this|our) (?:number|name|info|information|address)|how do you know (?:that|this|about|my|our)|how (?:you|did you|do you) (?:know|get|got) (?:about|my|our|this|that)|why you need|why you want|" +
            "what's this call for|what is this call for|what is this for|what's this for|what do you want|what are you selling|what is this|what's this|" +
            "what's the purpose|what is the purpose|is this a sales call|are you selling|how much (?:does|is|would|will) (?:it|this|that) cost|how much is it|is (?:this|it) free|" +
            "is this (?:about|regarding|concerning)|is this for (?:a|the|some)|is this (?:the|a|that|some) (?:[a-z]+ )?(?:program|rebate|offer|survey|promotion|deal|grant|incentive|thing)|is it about|is this (?:a|the|some|that|one of those) (?:[a-z]+ ){1,3}thing|" +
            "(?:try|trying|going|gonna) to sell (?:me|us)|selling me|how much (?:would|will|could|can|do) (?:i|we) save|zero down|(?:per|a) month for (?:the )?panels|how much would (?:the|it|they|this) (?:panels )?(?:be|cost)|how do you know (?:what|how|who|where|if)|how would you know|" +
            "(?:you|y'all) need (?:that|this|it|to know that) (?:because|for what)|(?:and |wait |so )?you need (?:that|to know that)|what are you after|what're you after|how do you (?:guys |all |people |even )?know|how'd you know|" +
            "can you (?:get|bring|make) my bill (?:down|lower|cheaper)|(?:what's|whats|what is) (?:it|this|that) regarding|what do you need (?:him|her|them|sam) for|what do you want (?:with|from) (?:him|her|them|sam)|what's it about|is this something (?:about|to do with)|" +
            "why do you need|why would you want|what do you need (?:that|it|this) for|what's that for|what is that for|save me money|save us money|lower my bill|is this (?:about )?solar|" +
            "what does it cost|what's the cost|what's it cost|what are you offering|what's the catch|is this a scam|is this legit|who gave you my number|where did you get my number) ");
        // Dec 10, the round 3 off-script testers (qa/breakers/offscript-r3.jsonl): how long the call takes, who sent the lead,
        // whether it is a charity or a political call
        static readonly Regex PurposeMore = R(" (?:how long (?:is|will|does|would|should|'s) (?:this|it|that)|how long (?:is|will) (?:this|it) (?:gonna |going to )?(?:take|be|last)|(?:is|will) (?:this|it) (?:gonna |going to )?(?:take (?:long|a while|forever)|be (?:quick|long|fast|short))|this (?:gonna|going to) take long|" +
            "how many (?:more )?questions|how much longer|are we (?:almost|nearly) done|are we done yet|almost done|did i fill out (?:a|some|your|the|an) (?:form|survey|thing)|did (?:my|a|the) (?:neighbor|friend|someone|somebody|realtor) (?:give|send|pass)|" +
            "who (?:gave|sent|referred) you|are you (?:a|some kind of) (?:charity|nonprofit|non profit|campaign|political)|(?:is|are) (?:this|you) (?:a )?(?:political|campaign|charity|fundraising|donation) (?:call|thing)?|(?:collecting|asking for|raising) (?:donations|money|funds)|is this a (?:charity|fundraiser|poll|political call)|" +
            "is this about (?:the |my )?(?:election|vote|ballot)) ");
        // whether the call is recorded, a robot, the company's website, number, licence or state, and the agent's name again
        static readonly Regex WhoMore = R(" (?:(?:is|are) (?:this|the|you|we) (?:call |conversation )?(?:being )?record(?:ed|ing)|am i being recorded|(?:are you|you guys|y'all|is someone) recording (?:this|me|us|the call)|is this (?:call|conversation|line) (?:being )?(?:recorded|monitored)|" +
            "(?:you )?sound like a (?:robot|bot|machine|computer|recording)|(?:talking|speaking) to (?:an ai|a robot|a bot|a computer|a machine|a recording)|real person or (?:a )?(?:robot|bot|machine|recording)|(?:a )?(?:robot|bot) or (?:a )?(?:real )?person|(?:is this|this is) (?:one of those |a )?robo ?calls?|robocall|" +
            "(?:do you|you guys|y'all|does your company) (?:have|got) (?:a |an )?(?:web ?site|web page|webpage|site|number (?:i can|to) call|phone number|callback number|office number|license|licence)|what's your (?:web ?site|web page|number|phone number|license number|website address)|" +
            "what state are you (?:calling )?(?:from|in)|are you (?:guys |all )?(?:local|licensed|in state|in california|nearby|around here)|spell (?:your|the) (?:company|company name|name)|what(?:'d| did) you say your name (?:was|is)|your name (?:was|again)|i didn't (?:get|catch) your name|who did you say you (?:were|are|work for)) ");
        static readonly Regex AgainMore = R(" (?:ask me (?:that|it) again|(?:can you |could you )?rephrase|say what now|go back|start over|come again|run that by me again|one more time|what was that again|say that one more time) ");
        // "just email it to me", "send me a brochure": not now, send it instead
        static readonly Regex SendInfo = R(" (?:(?:email|mail|text) (?:it|that|me|this|the details|the info|the information|something)|put (?:it|that) in (?:an )?(?:email|writing)|in writing|send (?:me |us )?(?:something|some info|some information|info|information|the details|details|a brochure|a pamphlet|a flyer|literature|that)|(?:a )?(?:brochure|pamphlet|flyer) (?:you can|you could) send) ");
        static readonly Regex Who = R(
            " (?:who is this|who's this|who this|whos this|who you work for|who you are|who are you|who is calling|who's calling|what company|which company|who are you with|who do you work for|who do you represent|" +
            "where are you calling from|who's asking|who is asking|what's your name|what is your name|who am i talking to|who am i speaking (?:to|with)|what's the company|" +
            "what company is this|who's this calling|who you with|who's speaking|who is speaking|and you are|and who are you|and who's this|who are you again|you are who|" +
            "(?:and )?you're with|you are with|(?:and )?your name is|and this is|who might you be|who might this be|you're calling from|calling from where|who did you say|what did you say your name|what was your name|" +
            "where are you (?:guys |all )?(?:based|located|from)|is this a call center|is this (?:the same|that) company|are you (?:with|from) (?:the|a|my|that|pge|pg&e)|are you a (?:realtor|bank|lender|contractor|robot|bot|salesman|salesperson|scammer)|" +
            "what outfit|calling from overseas|are you overseas|name of (?:the|your) company|are you a (?:roofing|solar|insurance|marketing|telemarketing) (?:company|outfit)|are you (?:the|a) (?:roofer|roofing company)|can i ask who|may i ask who|who's on the line|who is on the line|who'd you say|what was the company|what's the name of your company|which company did you say) ");
        static readonly Regex Again = R(
            " (?:(?:didn't|did not|couldn't|could not|can't|cannot) (?:[a-z]+ )?(?:catch|hear|get|understand) (?:that|you|it|what|the question|the last part|the last bit|the end|any of that|a word)|wasn't listening|was not listening|wasn't paying attention|zoned out|spaced out|what did you ask|what'd you ask|what was that question|barely hear|didn't (?:quite )?get that|repeat|say that again|say it again|come again|what was that|what did you say|couldn't hear|could not hear|can't hear|cannot hear|didn't catch|did not catch|" +
            "didn't hear|did not hear|pardon|you're breaking up|breaking up|you cut out|cut out|one more time|what was the question|what's the question|say again|huh|sorry what|you what|" +
            "speak up|louder|slow down|i missed that|missed that|can't understand you|cannot understand you|couldn't understand you|could not understand you|didn't understand you|hard to understand you|hard to hear you) ");
        static readonly Regex Confused = R(
            " (?:i don't understand|i do not understand|don't understand|i'm not following|not following|i don't follow|what do you mean|not sure what you mean|i don't get it|" +
            "don't get what you|not getting what you mean|what are you asking|what does that mean|what's that mean|what is that|what's a|what is a|confused|i'm lost|you lost me|" +
            "not understanding|not clear on|i'm not clear|not sure i understand|don't follow|do not follow|don't get it|do not get it|don't get what|do not get what|not sure what you're asking|not sure what that means|lost me) ");
        static readonly Regex Withheld = R(
            " (?:i don't give that out|don't give (?:that|it) out|no comment|rather not say|i'd rather not|prefer not to say|that's private|that is private|none of your business|" +
            "not your business|i don't discuss|do not discuss|don't share that|not telling you|i won't say|won't tell you|not going to tell you|that's personal|that is personal|" +
            "not comfortable (?:saying|sharing|answering)|i'd rather not answer|i don't want to say|why would i tell you|i'm not going to answer|not answering that|" +
            "not sharing that|not sharing (?:this|it|my)|(?:don't|do not) tell (?:people|anyone|strangers) that|not comfortable with (?:that|this|the) question|(?:don't|do not) feel comfortable (?:answering|sharing|saying|with)|" +
            "(?:don't|do not) do that over the phone|not over the phone|(?:don't|do not) give out|keep that to myself|that's my business|(?:that's|thats|that is) my (?:own )?business|my own business|that's between me|" +
            "skip (?:that|this)(?: one| question| part)?|skip it|move on|next question please|(?:don't|do not) need to know (?:that|this)|keep (?:that|it|this) private|keep (?:that|it) to (?:myself|ourselves)|not your concern|none of your concern|" +
            "(?:i'm|im|i am) not saying|not discussing|(?:i'm|im|i am) not (?:going to|gonna) say|rather not get into|not getting into (?:that|this)|prefer not|pass on that(?: one)?|i'll pass on that|not telling|that's confidential|can we not|not something i'm (?:going to|gonna) (?:tell|share|say)|not about to tell|(?:don't|do not) (?:think i )?want to answer|not (?:going to|gonna) tell you) ");
        static readonly Regex Unsure = R(
            " (?:kind of|sort of|maybe|not sure|unsure|don't know|do not know|no idea|no clue|depends|it depends|more or less|sometimes|hard to say|not certain|partly|" +
            "a little|mostly|not a hundred percent|not hundred percent|haven't checked|have not checked|have to check|need to check|not really sure|could be|possibly|" +
            "let me think|let me check|let me look|let me see|let me go look|let me find|i'd have to (?:look|check|ask|see|think|dig|find|pull|figure|go)|i would be guessing|i'd be guessing|be guessing|just a guess|wild guess|have to find out|need to find out|dig up|look it up|look that up|pull up the|i would have to|i couldn't tell you|couldn't tell you|can't tell you|your guess|beats me|" +
            "who knows|would know|might be|might|perhaps|good question|i forget|i forgot|don't remember|do not remember|can't remember|not positive|somewhat|half and half|" +
            "some of them|some months|in between|on and off|not exactly|depends on|varies|it varies|close to it|right around there|about the same|on the fence|thinking about it|" +
            "think about it|i'll have to|double check|(?:he's|she's|he is|she is) not (?:answering|responding|sure)|(?:he|she) (?:doesn't|does not|don't) (?:remember|know)|nobody knows|no one knows|never (?:looked|checked|paid attention|noticed|thought about it)|(?:haven't|have not|didn't|did not) (?:looked|look|checked|check|paid attention)|not totally sure|not entirely sure|not completely sure|don't quote me|ask my|check with my|my (?:wife|husband|son|daughter|partner) (?:knows|would know|handles|pays|does)|not that i know|50 50|fifty fifty|either way) ");
        static readonly Regex SideTalk = R(
            " (?:hold on|hang on|one sec|one second|1 second|1 sec|just a (?:minute|moment|sec|second)|one moment|1 moment|give me a (?:sec|second|minute|moment)|wait a (?:sec|second|minute)|" +
            "be right there|be right back|coming|i'm coming|honey|sweetie|sweetheart|babe|baby|buddy|kids|mommy's on the phone|daddy's on the phone|i'm on the phone|on the phone|" +
            "the dog|dog is barking|get the door|at the door|turn (?:it|that|the tv|the tv|the music) down|stop that|put that down|not now|in a minute|shush|be quiet|go to your room|" +
            "excuse me|sorry about that|my kid|my son is|my daughter is|the baby|talking to my|let me turn|let me step|let me go|let me move|hello\\?) ");
        static readonly Regex Greeting = R(" (?:hello|hi|hey|hiya|howdy|good morning|good afternoon|good evening|how are you|how's it going) ");

        // ---- facts that rule the caller out, with negation, other people and echoes held back
        static readonly Regex LowCredit = R(
            " (?:(?:(?:my|our|the|me and my|my wife's|my husband's) )?credit(?: score)?(?:'s| is| was| s| has been| has gotten| got)?(?: very| really| pretty| kind of| super| quite| so| real| extremely)? " +
            "(?:low|bad|poor|terrible|awful|horrible|not good|not great|isn't good|isn't great|is not good|shot|ruined|trash|garbage|messed up|in the toilet|under 650|below 650|under six fifty|below six fifty|in the 500s|in the five hundreds)|" +
            "(?:bad|poor|low|terrible|horrible|awful|lousy) credit|credit isn't (?:good|great)|credit is not (?:good|great)|credit's not (?:good|great)|credit sucks|credit is bad|no credit|" +
            "bankruptcy|filed bankruptcy|went bankrupt|(?:my|our) credit (?:is |isn't |is not |s )?not where it should be|(?:my|our) credit (?:took|has taken|got) (?:a |a big |a huge |a real )?(?:hit|beating|hammering)|" +
            "(?:my|our) (?:credit|score|credit score)(?:'s| is| s)? (?:still )?(?:low|bad|poor|in the gutter|tanked|wrecked)|(?:my|our) (?:credit|score|credit score) (?:tanked|crashed|dropped a lot)) ");
        static readonly Regex Behind = R(
            " (?:behind on (?:our |the |my |all |all our |some )?(?:bills?|payments?|pge|electric|power|electricity|utilities|utility|it|them|that|the electric bill|the bill)|" +
            "(?:months?|weeks?|couple months|few months|a few months|two months|three months|payments?) behind|behind (?:a |by )?(?:few|couple|two|three|several|some) (?:months|payments)|" +
            "haven't paid|have not paid|can't pay (?:the |our |my )?(?:bills?|pge|electric)|past due|overdue|shut ?off notice|shutoff notice|disconnect notice|late on (?:our |the |my )?(?:bills?|payments?|pge)|" +
            "owe (?:them|pge|a lot|money|a bunch|some)|missed (?:a few|some|a couple|several|two|three)? ?payments?|on a payment plan with (?:them|pge)|" +
            "(?:about to|going to|gonna|threatening to|trying to) (?:shut|cut|turn) (?:us|me|our (?:power|electric|lights)|the (?:power|electric|lights)) off|(?:shut|cut|turn) (?:us|me) off) ");
        static readonly Regex OtherUtility = R(
            " (?:not (?:with )?pge|isn't pge|is not pge|not with them|not with them anymore|switched (?:away|from them|from pge|to)|different (?:electric |power |energy |utility )?(?:company|provider|utility)|" +
            "(?:have|with|use|on|it's|its) smud|smud|municipal (?:power|utility|electric)|city power|city electric|(?:with|have|use|on) (?:another|a different|the other) (?:electric |power |energy )?(?:company|provider|utility)|" +
            "another (?:electric |power |energy )(?:company|provider)|pge (?:isn't|is not|isn't really|ain't) (?:our|my) (?:electric |power |energy |utility )?(?:company|provider|utility)|southern california edison|edison|sce|sdg&e|sdge|san diego gas|pacific power|a co-op|a coop|cooperative|" +
            "irrigation district|utility district|power district|public power|public utilities|city utilities|(?:mce|marin clean energy|peninsula clean energy|silicon valley clean energy|east bay community energy|community choice)) ");
        static readonly Regex Negators = R(" (?:not|never|no|nothing|none|without|isn't|aren't|wasn't|weren't|don't|doesn't|didn't|haven't|hasn't|hadn't|can't|won't|neither|nor) ");
        static readonly Regex OtherPerson = R(
            " (?:my |our |his |her |their |the )?(?:brother|sister|mom|mother|dad|father|son|daughter|neighbor|neighbors|friend|cousin|uncle|aunt|parents|ex|roommate|tenant|tenants|brother-in-law|sister-in-law|in-laws|kid|kids|he|she|they) (?:has|had|have|is|was|were|are|got|'s) ");
        static readonly Regex PastClause = R(" (?:were|was|had|used to|got|fell|went|we we're|they they're|you you're) ");
        static readonly Regex PastWhen = R(" (?:last year|years ago|a year ago|a while ago|a while back|at (?:our|my|the) (?:old|last|previous) (?:house|place|home|apartment|address)|old house|old place|previous (?:house|place|home)|before we moved|back when|back then|in the past|once|a few (?:months|years) ago|couple (?:months|years) ago|last (?:month|winter|summer|spring|fall)|during covid|in college) ");
        static readonly Regex NowFixed = R(" (?:now|anymore|caught up|all caught up|fixed|better|paid (?:it |that |them )?off|current|up to date|good now|fine now|switched|moved) ");
        static readonly Regex PastOnly = R(" (?:used to|years ago|back then|in the past|last year we were|we were behind but|was bad but|were behind but|it was low but|used to be) ");

        // ---- renters
        static readonly Regex RenterCue = R(
            " (?:(?:i|we) (?:just |only |currently )?rent(?: it| the (?:house|home|place)| here| this place)?|(?:i'm|i am|we're|we are) (?:just |only |currently )?(?:renting|a renter|renters|a tenant|tenants|the tenants?|the renters?)|" +
            "(?:it's|it is) (?:a )?rental|(?:not|isn't|isnt) (?:my|our) (?:house|home|place|property)|not the (?:owner|homeowner|home owner)|(?:my|our|the) landlord (?:owns|would|has|is|decides|lives)|" +
            "(?:ask|talk to|call) (?:my|our|the) landlord|we lease the (?:house|home|place)|i lease (?:the|this) (?:house|home|place)) ");
        static readonly Regex OwnerCue = R(" (?:rent out|renting out|rent it out|mortgage|sold it to us|bought it|we own|i own|own the|own it|our house|landlord sold) ");

        // ---- answers
        static readonly string[] YesHeads = { "yes", "yeah", "yep", "yea", "ya", "yah", "yeh", "sure", "correct", "right", "absolutely", "definitely", "certainly",
            "affirmative", "indeed", "totally", "exactly", "yes sir", "of course", "you bet", "for sure", "that's right", "that's correct", "that is right",
            "that is correct", "you got it", "bingo", "obviously", "sure thing", "sure is", "sure do", "sure am", "uh yes", "okay yes", "all right" };
        static readonly string[] NoHeads = { "no", "nah", "nope", "negative", "not really", "no sir", "not at all", "no way", "not quite", "not yet",
            "not anymore", "no longer", "not exactly", "hell no", "heck no", "nay" };
        static readonly Regex StrongNot = R(" (?:absolutely|definitely|certainly|of course|sure|surely|totally|probably|nope|obviously|heck|hell|god|good lord|gosh) not ");
        static readonly Regex YesIdiom = R(
            " (?:no doubt|afraid so|i'm afraid so|no question|no two ways|without a doubt|no doubt about it|why not|i don't see why not|can't hurt|cannot hurt|you bet|i'd say so|i would say so|i think so|" +
            "i believe so|i guess so|i suppose so|i hope so|that's right|that is right|you got it|you got that right|you're right|you are right|that's me|that's us|that'd be me|" +
            "sounds right|that's true|that is true|true that|for sure|i'd like that|sounds good|sounds great|that'd be great|that would be great|that'd be nice|tell me more) ");
        static readonly Regex NoIdiom = R(
            " (?:i wish|afraid not|i'm afraid not|i don't think so|i do not think so|probably not|i doubt it|doubt it|i don't believe so|not that i know of|not that i'm aware|not to my knowledge|i guess not|i think not|" +
            "not really|not at all|no way|absolutely not|definitely not|of course not|certainly not|not a chance|fat chance|not even close|nowhere near|not even|not yet|not anymore|no longer|" +
            "not so much|not that i recall|we wish|nothing like that|none at all|none|i wouldn't call it|we wouldn't call it|wouldn't call it|i wouldn't say it's|wouldn't say it's|wouldn't say it is|i wouldn't say that|wouldn't say that|wouldn't say so|i wouldn't say|sure isn't|sure aren't|sure don't|sure doesn't|sure ain't|sure wasn't|sure not|sure haven't|sure hasn't|sure can't) ");
        static readonly Regex Aux = R(
            " (?:i|we|it|they|there|that|he|she|you|this) (?:do|does|am|are|is|have|has|was|were|did|own|can|will|would)(?: not| n't)? ");

        // Topic facts: words that mean yes when said plainly, and words that mean no. A negator in front flips the meaning
        // ("no leaks" is a yes to "is the roof in good condition?", "not behind" a yes to "are you up to date?").
        static readonly Dictionary<AnswerTopic, (Regex yes, Regex no)> Facts = new()
        {
            [AnswerTopic.Identity] = (R(" (?:this is (?:sam|him|her|he|she|me|them)|speaking|that's me|it's me|that is me|it is me|you got (?:him|her|me)|you're talking to (?:him|her|me)|" +
                "you found (?:him|her|me)|the one and only|in the flesh|that'd be me|this is them|sam speaking|i am sam|i'm sam|sam here|you got the right person|right person) "),
                R(" (?:" + Family + "|wrong number|no sam|wrong person|doesn't live here|does not live here|nobody by that name|no one by that name|don't know (?:a |any )?sam|not sam|isn't here|is not here|" +
                "not here|not home|isn't home|moved out|moved away|passed away|you have the wrong|you've got the wrong|got the wrong|nobody named|no one named|nobody here (?:by|named|called)|no one here (?:by|named|called)|" +
                "nobody (?:by|called) that|there's no sam|there is no sam|no sam here|don't have a sam|no one called|had this number before|used to have this number|new number|just got this number|sam who|who's sam|who is sam|" +
                "house sitter|housesitter|babysitter|baby sitter|nanny|caretaker|cleaning lady|housekeeper|(?:he|she) went (?:to|out)|(?:he's|she's|he is|she is) (?:out|away|on vacation|on a trip|at work|at the store|not around)|(?:this is|it's|it is|i'm) [a-z]+ (?:his|her|their|sam's) [a-z]+) ")),
            [AnswerTopic.LeadAvailable] = (R(" (?:he's here|she's here|they're here|he is here|she is here|let me get (?:him|her|them)|i'll get (?:him|her|them)|i'll grab (?:him|her|them)|" +
                "let me grab|one sec i'll get|hold on i'll get|he's around|she's around|he's right here|she's right here|i'll put (?:him|her) on|here (?:he|she) is|coming to the phone|i handle|i take care of|i pay the|i do the bills|" +
                "(?:he|she) handles|(?:he|she) takes care of|(?:he|she) does (?:all )?(?:that|the bills)|pass you (?:over )?to|hand you (?:over|off|to)|let me hand you|put you (?:through|on) (?:to|with)|give (?:him|her) the phone|" +
                "(?:he's|she's|he is|she is) coming|let me go get|i'll go get|let me find (?:him|her)|i'll find (?:him|her)|to get (?:him|her)|go grab (?:him|her)|(?:get|grab) (?:him|her) for you|(?:he's|she's|he is|she is) home|" +
                "(?:he's|she's) available|(?:he|she) can talk|(?:he's|she's) free|phone's for you|phone is for you|wake (?:him|her) up|go get (?:him|her)|(?:yeah|yes|yep|sure|okay) (?:hold on|hang on|one sec|one second|one moment|just a (?:sec|second|moment|minute))) "),
                R(" (?:not here|not home|isn't here|isn't home|is not here|not around|isn't around|at work|out right now|he's out|she's out|away|traveling|travelling|asleep|sleeping|busy|" +
                "not available|isn't available|unavailable|moved|doesn't live here|passed away|in the hospital|can't come|won't be back|not in|" +
                "on a trip|on vacation|on holiday|out of town|out of state|out of the country|went to the store|went out|went to|at the (?:store|dentist|doctor|doctor's|gym|office|hospital|airport|game|mall|bank|park|beach|lake)|" +
                "at (?:school|church|practice|work|his work|her work|the moment no)|(?:on a|on his|on her) (?:fishing trip|business trip|trip|cruise|run|walk|flight|shift)|deployed|in the shower|in a meeting|on a call|on the phone|" +
                "at (?:his|her|their|my) [a-z']+'s(?: place| house)?|on another call|on the other line|over at|(?:he's|she's|he is|she is) gone|(?:he|she) left|not back|be back|gets back|back (?:on|at|in|later|tomorrow|tonight|next)|" +
                "napping|taking a nap|resting|sick|in bed|lying down|(?:he's|she's) working|(?:he's|she's) driving|(?:he's|she's) at|(?:he|she|they) (?:just |already |recently )?(?:left|stepped out|went out|ran out|headed out)|stepped out|" +
                "(?:ain't|aint) (?:here|home|around|in)|(?:he|she) (?:is |'s )?(?:out|working|at work|asleep|away)|at (?:his|her|their) (?:moms|dads|mom's|dad's|sisters|brothers|friends|girlfriends|boyfriends|grandmas|parents)) ")),
            [AnswerTopic.Homeowner] = (R(" (?:own|owns|owner|owners|homeowner|homeowners|co-owner|it's ours|it is ours|its ours|(?:it's|its|it is) (?:so |all |definitely |really |totally )ours|is ours|are ours|our house|our home|bought (?:it|the house|the place|this place)|" +
                "mortgage|refinanced|refinance|refied|refi|paying (?:it|the house) off|paid (?:it|the house) off|on the deed|my house|my home|title|closed on (?:it|the house|the place)|paid off|own it outright|outright|" +
                "not a rental|not renting|(?:don't|do not) rent|not renters|not tenants|not a tenant|not a renter|(?:me|us|we) and the bank|(?:the )?bank and (?:me|us)) "),
                R(" (?:belongs to|my (?:parents|mom|mother|dad|father|brother|sister|aunt|uncle|grandma|grandpa|grandmother|grandfather|grandparents|son|daughter|in-laws|in laws|girlfriend|boyfriend|gf|bf|fiance|fiancee|partner's parents|landlady|land lady|landlord|roommate|cousin|friend|boss|mother in law|father in law) (?:own|owns|owned)|" +
                "it's my (?:parents|mom|mother|dad|father|brother|sister|aunt|uncle|grandma|grandpa)'s|(?:my|his|her) (?:parents|mom|dad|brother|sister|aunt|uncle)'s (?:house|place|home)|" +
                "the owner is|live with my|living with my|staying with|i just live here|i only live here|we just live here|" +
                "(?:my|our) (?:" + OwnerRel + ") (?:is the |are the |is |are |)(?:owner|owners|home owner|homeowner|own|owns|owned|bought|has the deed|holds the deed)|" +
                "(?:it's|its|it is|this is|that's|thats|the house is|the place is|house is|place is|it belongs to|belongs to) (?:in )?(?:my|our) (?:" + OwnerRel + ")(?:s|'s)?(?: (?:house|place|home|name|property))?|" +
                "in (?:my|our) (?:" + OwnerRel + ")(?:s|'s)? name|(?:the )?owner(?:s|'s| is) (?:my|our) (?:" + OwnerRel + ")) ")),
            [AnswerTopic.Utility] = (R(" (?:pge|pg|pacific gas|that's our (?:company|provider|utility)|that's who we have|that's them|we're with them|with them|that's the one|still with them) "),
                R(" (?:a different|another|switched|smud|municipal|co-op|co op|coop|cooperative|edison|sce|sdge|irrigation district|utility district|power district|public power|public utilities|city utilities|city power|" +
                "(?:power|electric|electricity) (?:is |comes )?(?:from|through) the city|(?:roseville|alameda|palo alto|lodi|healdsburg|ukiah|redding|lompoc|anaheim|riverside|pasadena|burbank|glendale|turlock|modesto|merced|truckee|plumas|silicon valley|santa clara|gridley|biggs|shasta|trinity|lassen) " +
                "(?:electric|power|utilities|utility|public utilities|irrigation|municipal|energy)) ")),
            [AnswerTopic.Solar] = (R(" (?:solar|panels|panel|went solar|put (?:them|it|those|panels|solar) in|installed|on the roof|system) "),
                R(" (?:not yet|never had|haven't gotten|thought about it but|nothing on the roof|thinking about it|looking into it|(?:the )?panels? (?:came|come|got taken|were taken|got pulled|were pulled|were removed|got removed) (?:off|down)?|" +
                "(?:took|take|pulled|removed) (?:the )?(?:panels|them|it|the system) (?:off|down)?|hoa (?:won't|will not|doesn't|does not|wouldn't|would not|didn't|did not) (?:let|allow)|hoa (?:says|said) no|not allowed to|can't have (?:them|panels|solar)|had (?:the panels|them|it) (?:removed|taken off|taken down)|got rid of (?:the panels|them|the system)|panels are gone|not anymore) ")),
            [AnswerTopic.Bill] = (R(" (?:high|higher|more than that|more|over that|over|above that|way more|at least that|easily|that or more|around there|about that|expensive|crazy|insane|through the roof|a lot) "),
                R(" (?:low|lower|less|less than that|under that|cheap|not that high|not that much|not much|not even close|much less|small|tiny|reasonable) ")),
            [AnswerTopic.BillOver100] = (R(" (?:over|more|higher|above|over a hundred|more than a hundred|a lot|high|definitely over|easily) "),
                R(" (?:less|under|lower|below|low|cheap|not much|small|not over) ")),
            [AnswerTopic.RoofType] = (R(" (?:shingle|shingles|tile|tiles|composition|composite|comp shingle|comp|asphalt|clay|spanish|concrete tile|architectural|three tab|3 tab) "),
                R(" (?:metal|tin|steel|flat|tar|gravel|foam|wood shake|shake|shakes|slate|rolled|roll roofing|membrane|torch down|rubber|tpo|stone coated) ")),
            [AnswerTopic.RoofCondition] = (R(" (?:good|great|fine|solid|new|newer|brand new|redid|redone|replaced|excellent|okay shape|good shape|good condition|great shape|decent|perfect|" +
                "few years old|couple years old|only [a-z0-9]+ years old|no problems|no issues|no complaints) "),
                R(" (?:needs work|need work|old|older|leak|leaks|leaking|leaky|replace|replacing|replaced soon|damage|damaged|bad shape|bad condition|worn|due for|rough|falling apart|" +
                "needs replacing|needs to be replaced|needs a new|missing shingles|sagging|shot|problems|issues|repairs|needs repair|need a new(?: one| roof)?|new one soon|getting a new (?:one|roof)|" +
                "replace it soon|replace it next|seen better days|could be better|not great|not the best) ")),
            [AnswerTopic.Shade] = (R(" (?:tree|trees|shade|shaded|shady|covers it|blocks|blocking|blocked|oak|pine|redwood|big tree|neighbor's tree) "),
                R(" (?:full sun|sunny|wide open|gets sun all day|sun all day|nothing blocking|all sun|clear|open|direct sun|no shade|no trees|" +
                "(?:the |that |our |big |the big )?trees? (?:was |were |got |)(?:removed|cut down|taken down|came down)|had (?:the |that |our |it |them )?(?:big )?(?:trees? )?(?:removed|cut down|taken down)|" +
                "(?:cut|took|chopped) (?:it|them|the trees?|the big trees?|that tree) down|removed (?:the|that|our) (?:big )?trees?) ")),
            [AnswerTopic.BillsCurrent] = (R(" (?:current|paid|caught up|up to date|on time|never missed|in full|good standing|pay (?:it |them |every month|on time)|all good|autopay|auto pay|we're good|we are good|we're fine|we are fine|never miss|never late|never been late) "),
                R(" (?:behind|owe|missed|late|past due|overdue|not current|catching up|payment plan) ")),
            [AnswerTopic.Credit] = (R(" (?:good|great|excellent|fine|high|above|over that|solid|decent|perfect|really good|pretty good|very good|top|strong|seven hundreds|eight hundreds|700s|800s|no problems|no issues) "),
                R(" (?:bad|low|poor|lower|under|below|not great|terrible|rough|not good|not the best|could be better|needs work|working on it|rebuilding) ")),
            [AnswerTopic.Ownership] = (R(" (?:own|owns|bought|paid (?:off|cash|for)|paid them off|ours|financed|purchased|loan) "),
                R(" (?:leased|lease|leasing|ppa|power purchase|rent them|renting them|solar company owns|company owns|sunrun|vivint|sunnova|tesla owns|rented|rent) ")),
            [AnswerTopic.TrueUp] = (R(" (?:get (?:one|it|that|a bill|them)|every year|true up (?:comes|bill)|got one|still get|true-up comes|we pay one|a big bill|end of year bill) "),
                R(" (?:never get|don't get|not anymore|no true up|no bill|nothing at the end|we don't pay|zero|credit at the end|they owe us) ")),
            [AnswerTopic.TrueUpAmount] = (R(" (?:more than that|over that|higher|more|above|at least that|about that|around that|easily|big|huge|a lot|thousands) "),
                R(" (?:less|lower|under|smaller|small|nowhere near|not that much|not much|tiny|a few hundred|couple hundred) ")),
            [AnswerTopic.Battery] = (R(" (?:interested|sounds good|like that|would be nice|tell me more|i'd like one|want one|we want|i want|need one|yes please|sure|great idea|love that|thinking about it already) "),
                R(" (?:don't need|do not need|not interested|fine without|no battery|don't want|do not want|no need|not needed|waste) ")),
            [AnswerTopic.Ev] = (R(" (?:electric car|electric cars|ev|evs|tesla|leaf|bolt|plug in|plug it in|charge (?:my|our|a|the|it)|charger|charging|rivian|electric vehicle|plug-in) "),
                R(" (?:gas|gas cars|no electric|don't have an ev|no ev|diesel|truck) ")),
            [AnswerTopic.PanelsEnough] = (R(" (?:plenty|cover everything|covers everything|enough|more than we use|more than enough|store|storage|night|zero bill|no bill|overproduce|overproducing) "),
                R(" (?:not enough|don't make enough|too small|still pay|use more than|short|not covering|doesn't cover|don't cover|undersized|underproduce) ")),
        };

        enum Polar { None, Yes, No, Unsure }

        // relatives and others who own the house the caller lives in (a spouse's house is the caller's household, so not here)
        const string OwnerRel = "(?:(?:step |great |ex |old |best )?(?:parents|folks|mom|mother|mommy|momma|dad|father|daddy|pops|brother|sister|aunt|aunts|auntie|uncle|grandma|grandpa|grandmother|grandfather|" +
            "grandparents|granny|nana|son|daughter|in-laws|in laws|girlfriend|boyfriend|gf|bf|bff|fiance|fiancee|partner's parents|landlady|land lady|landlord|roommate|roommates|housemate|cousin|friend|buddy|boss|" +
            "mother in law|father in law|sister in law|brother in law|godmother|godfather|stepdad|stepmom|stepfather|stepmother|ex|ex wife|ex husband|old man|old lady|family|brother's|sister's))";

        // Someone else who picked up: "it's her dad", "this is his wife", "I'm Sam's son". At the name check that is a wrong person.
        const string Relation = "(?:dad|daddy|father|mom|mommy|mother|wife|husband|son|daughter|brother|sister|roommate|partner|grandma|grandpa|grandmother|grandfather|" +
            "uncle|aunt|kid|boyfriend|girlfriend|spouse|neighbor|friend|cousin|caregiver|nanny|nephew|niece|stepdad|stepmom|stepson|stepdaughter|fiance|fiancee|tenant|housekeeper|babysitter|" +
            "hubby|wifey|pops|pop|papa|mama|momma|mum|ma|sis|bro|step dad|step mom|step son|step daughter|grandson|granddaughter|grandkid|grandchild|granny|nana|old man|old lady|other half|better half|" +
            "significant other|mother in law|father in law|son in law|daughter in law|brother in law|sister in law|ex wife|ex husband|auntie|aunty|gf|bf|bff|landlord|landlady|land lady|assistant|secretary|" +
            "missus|mrs|boo|bae|ex|exe|godmother|godfather|godson|goddaughter|stepfather|stepmother|stepbrother|stepsister|caretaker|home aide|aide|housemate|housesitter|house sitter|homie|buddy|" +
            "folks|great aunt|great uncle|great grandma|great grandpa|twin|twin brother|twin sister|sister wife|fiancé|grandaughter|grandmom|granddad|grandad|gramma|grampa|grams|gramps|pa|ma|mommy|daddy)";
        const string RelMod = "(?:(?:baby|little|lil|big|older|younger|twin|kid|old|great|half|favorite|favourite|only|oldest|youngest|middle) )?";
        const string Family = "(?:this is|it's|its|i'm|i am|im|this is the|it is|you're talking to|you are talking to|your talking to|youre talking to|you've got|you got|you reached|you've reached|you have reached|" +
            "you're speaking (?:to|with)|you are speaking (?:to|with)|this here is|here is) (?:his|her|their|sam's|sams|sam|the|a|her old|his old|he's|hes|she's) " + RelMod + Relation +
            "|(?:his|her|their|sam's|sams|sam|he's|hes) " + RelMod + Relation + " (?:here|speaking|is speaking|on the phone|on the line|talking|answering)|(?:sam's|sams) " + RelMod + Relation +
            "|(?:you're|youre|your|you are) (?:looking|asking|calling) for my " + RelMod + Relation + "|you (?:mean|want|need) my " + RelMod + Relation +
            "|(?:sam's|sams|sam is|sam that's|sam thats|sam he's|sam she's) my " + RelMod + Relation + "|(?:that's|thats|that is) my " + RelMod + Relation;
        static readonly Regex FamilyMember = R(" (?:" + Family + ") ");

        // Words that are answers to this question, taken out before the sensitive and global word checks:
        // "I'm driving" is a call back, "it needs repair" a roof answer, "we rent" a renter, "I'm afraid not" a no.
        public static string WithoutAnswerSense(string w, AnswerTopic topic)
        {
            string s = w;
            string[] always = { " i'm afraid ", " afraid not ", " afraid so ", " i rent ", " we rent ", " i just rent ",
                " i'm renting ", " we're renting ", " i'm a renter ", " i'm the tenant ", " i'm a tenant ", " my landlord ", " the landlord ", " our landlord ",
                " not my house ", " not our house ", " not my home ", " not my place ", " i don't own ", " i do not own ", " not the owner ", " not the homeowner ", " landlord " };
            // with no question to read them against, renter words stay ambiguous ("No, I don't own them": the house or the panels?)
            bool rents = Rx.IsMatch(w, " (?:rent|renting|renter|tenant|landlord|rental) ", RegexOptions.CultureInvariant);
            foreach (string a in always)
                if (topic != AnswerTopic.None || rents || !a.Contains(" own", StringComparison.Ordinal)) s = s.Replace(a, " ", StringComparison.Ordinal);
            if (topic is AnswerTopic.RoofCondition or AnswerTopic.PanelsEnough or AnswerTopic.Shade)
                foreach (string a in new[] { " repair ", " repairs ", " needs repair ", " broken ", " not working " }) s = s.Replace(a, " ", StringComparison.Ordinal);
            // a crying baby in the background is side talk, not distress; anything about the person on the phone stays sensitive
            if (topic != AnswerTopic.None && !Rx.IsMatch(s, " (?:hurt|injured|bleeding|fell|emergency|help me|sick|died|dead) ", RegexOptions.CultureInvariant))
                s = Rx.Replace(s, " (?:the |my |our )?(?:baby|baby's|babies|kid|kid's|kids|son|son's|daughter|daughter's|toddler|little one|dog|dog's)(?: is| are)? (?:crying|screaming|yelling|fussing|whining|barking) ", " the baby ", RegexOptions.CultureInvariant);
            return s;
        }

        // ---- the reading
        internal static Action<string>? Trace = null;

        // Digits in the turn are a money amount at a money question, or a credit score: the only digits the reader takes.
        public static bool NumbersPlaced(string raw, AnswerTopic topic, AnswerSlot slot)
        {
            string prepared = Prepare(raw);
            if (!prepared.Any(char.IsDigit)) return true;   // "call back l8r": the digit was part of a word
            if (CreditScore(prepared, topic) != null) return true;
            if (slot != AnswerSlot.Dollars) return HarmlessDigits(prepared);
            var a = Amounts(prepared, topic == AnswerTopic.None ? AnswerTopic.Bill : topic, out bool echo, out bool many);
            return a != null || echo || many;
        }

        public static bool HasSpokenAmount(string text) => ReadNumbers(Tokens(Prepare(text)), AnswerTopic.Bill).Count > 0;

        // "we have 3 kids", "here since 2009", "my husband's 65", "we keep the AC at 72": counts, years and ages said in passing,
        // not an amount and nothing private. Every digit group in the turn must be one of these.
        static readonly Regex DigitGroup = new(@"\d[\d,]*", RegexOptions.CultureInvariant);
        static bool HarmlessDigits(string prepared)
        {
            var t = Tokens(prepared);
            bool any = false;
            for (int i = 0; i < t.Count; i++)
            {
                if (!char.IsDigit(t[i][0])) continue;
                any = true;
                string d = t[i].Replace(",", "", StringComparison.Ordinal).TrimEnd('s', 'k');
                if (d.Length > 4 || !int.TryParse(d, NumberStyles.None, CultureInfo.InvariantCulture, out int v)) return false;
                string prev = i > 0 ? t[i - 1] : "", next = i + 1 < t.Count ? t[i + 1] : "";
                bool count = NotMoneyAfter.Contains(next) && next is not ("of" or "more" or "time" or "thing" or "question" or "last" or "other" or "way" or "credit" or "score" or "points" or "a");
                bool year = v is >= 1950 and <= 2039 && prev is "since" or "in" or "from" or "of" or "back" or "built" or "around" or "until";
                bool temp = v is >= 55 and <= 90 && prev is "at" or "to" && Rx.IsMatch(" " + string.Join(' ', t) + " ", " (?:ac|a/c|air|thermostat|heat|heater|degrees|air conditioning|air conditioner) ", RegexOptions.CultureInvariant);
                bool age = v is >= 18 and <= 110 && (prev.EndsWith("'s", StringComparison.Ordinal) && prev is not ("it's" or "that's" or "what's" or "there's" or "bill's" or "credit's" or "score's") || prev is "turned" or "turning" or "aged") ||
                           v is >= 18 and <= 110 && next == "years" && i + 2 < t.Count && t[i + 2] == "old";
                // "call back after 6", "she gets home at 5": a time of day
                bool clock = v is >= 1 and <= 12 && (prev is "after" or "at" or "around" or "by" or "before" or "until" or "till" or "til" or "past" or "about" || next is "pm" or "am" or "p.m." or "a.m." or "o'clock" or "oclock" or "tonight" or "ish");
                if (!(count || year || temp || age || clock)) return false;
            }
            return any;
        }

        // An opt-out anywhere in an answer turn, after the speech-to-text repairs: checked before any other reading.
        public static bool StopsCall(string raw, AnswerTopic topic) => StopCue.IsMatch(WithoutOthersStops(Fix(Boundary.Words(Prepare(raw)), topic)));

        // Stop words that are not a request to us: someone else's calls ("the collections people don't call us anymore",
        // "the dealership won't stop calling"), a request they made of someone else ("I asked PG&E to take me off the paper bill"),
        // a list that isn't ours ("we finally got off the waiting list") and a negated request ("don't take me off your list").
        static readonly Regex OthersStops = R(
            " (?:(?:they|them|pg&e|pge|pg and e|the (?:company|companies|utility|bank|banks|collectors|collector|collection agency|irs|hoa|landlord|dealer|installer|installers|people|guys|telemarketers|robocalls|robots|scammers|recruiters|school|doctor|doctor's office|office|pharmacy|" +
            "(?:solar|old|other|power|electric|gas|cable|phone|insurance|alarm|security|roofing|credit card|mortgage|loan) (?:company|companies|people|guys|place|folks))|collections|my (?:mom|dad|husband|wife|neighbor|sister|brother|son|daughter)|he|she) (?:(?:finally|never|always|still|just|even|really) )?" +
            "(?:don't|do not|doesn't|does not|won't|will not|wouldn't|never|quit|quits|stopped|keep|keeps|kept|finally quit) (?:stop )?(?:call|calling|callin|calls|bugging|bothering)(?: [a-z]+){0,4}|" +
            "(?:i|we) (?:had to |have to |finally |just |)(?:tell|told|asked|ask|had|got) (?:them|pg&e|pge|the [a-z&]+(?: [a-z]+)?|my [a-z]+|him|her|their [a-z]+) (?:to )?(?:stop|quit|not to|take|remove|get)(?: [a-z&]+){0,7}|" +
            "(?:take|get|got|made it|make it|remove|removed|put|took)(?: [a-z]+)? (?:(?:me|us|it) )?(?:off|from|out of) (?:the |their |his |her |a |my |our )?(?:payment plan|paper bill(?:ing)?|budget billing|mailing list|email list|hoa board|board|shutoff list|shut off list|waiting list|wait list|list for|their list|his list|her list|autopay)|" +
            "(?:got|made it|finally got) off the list|(?:no more|stopped the) calls (?:from|to) (?:the|my|our|pg&e|pge|collections|their)(?: [a-z]+){0,3}|" +
            "(?:don't|do not|please don't|no need to|you don't have to|you do not have to|not asking you to|i'm not asking you to|never asked you to) (?:ever )?(?:take|remove|stop|hang up)(?: [a-z]+){0,4}|" +
            "(?:keep|leave) (?:me|us) on (?:the|your) list|" +
            "(?:stop|quit|don't|do not|dont|please don't|never) (?:call|calling) (?:me|it|us|him|her|them|my [a-z]+) (?:sir|ma'am|maam|mrs|mr|miss|ms|mister|missus|sammy|samuel|samantha|sam|buddy|bud|dude|pal|honey|sweetie|hun|that|young man|young lady|old|by|excellent|a lease|a rental|a loan|good|great|cheap|expensive|names|a [a-z]+)) ");
        // "it's not PG&E, don't call me again": the company named as the answer, then a stop of their own; kept
        internal static string WithoutOthersStops(string words) => OthersStops.Replace(words, m =>
        {
            string before = words.Substring(0, m.Index + 1);
            return Rx.IsMatch(before, " (?:not|its|it's|is|isn't|with|have|use|from|through|by|was|own|owns|it) $", RegexOptions.CultureInvariant) ? m.Value : " ";
        });
        // "I'm a manager at a bank", "they transfer me around": a role or a transfer that is not a request for a person
        static readonly Regex NotAPersonAsk = R(
            " (?:(?:i'm|i am|he's|she's|he is|she is|is|my [a-z]+'s|my [a-z]+ is|husband's|wife's) (?:a|the|an) (?:manager|supervisor|boss|agent|rep|representative|real estate agent|insurance agent)(?: (?:at|for|of|in) [a-z&]+(?: [a-z]+)?)?|" +
            "(?:they|pg&e|pge|he|she|the company|the last guy|the last person|the operator) (?:(?:always|just|then|finally|keep|keeps|kept|had|have|already|never|just|would|will|did|didn't|don't|could|couldn't|tried to|try to) ){0,2}(?:transfer|transfers|transferred|transferring) (?:me|us)(?: [a-z]+){0,3}) ");

        // "let me ask my husband. we own this place right? ... OK he says yes": the speaker checks with someone in the room,
        // and the answer they pass on decides. The not-knowing before it and the question to the spouse are set aside.
        static readonly Regex RelaySays = new(@"(?:\b(?:ok|okay|alright|all right|so)\W+)?(?:\b(?:yeah|ya|yes|yep|yea)\W+)?\b(?:he|she|they|my (?:husband|wife|hubby|partner|spouse|son|daughter|mom|dad|roommate))(?:\s+(?:says|said)|(?:'s|\s+is)\s+saying)\b(?:\s+that\b)?",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        static readonly Regex RelaySetup = new(@"\b(?:(?:i'm|im|i am) not (?:sure|certain)|let me ask (?:my |the )?\w+|(?:let me |i'll |i will |i have to |i'd have to |gotta )?(?:ask|check with) (?:my |the )?(?:husband|wife|hubby|partner|spouse|son|daughter|mom|dad|roommate|him|her)|" +
            @"(?:my )?(?:husband|wife|hubby|partner|spouse|son|daughter|mom|dad|roommate|he|she) (?:would|will|might|'d) know|one sec(?:ond)?|hang on|hold on|let me check)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        static string Relay(string prepared)
        {
            Match setup = RelaySetup.Match(prepared);
            if (!setup.Success)
            {
                // "okay he's saying yeah we have them": no checking first, the passed-on answer read as said
                Match only = RelaySays.Match(prepared);
                bool atStart = only.Success && Rx.IsMatch(prepared.Substring(0, only.Index), @"^(?:\W*(?:ok|okay|so|well|um|uh|alright|like|oh)\W*)*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
                return only.Success && only.Index + only.Length < prepared.Length - 2 && (atStart || Rx.IsMatch(prepared.Substring(only.Index), @"(?i)saying")) ? prepared.Remove(only.Index, only.Length).Insert(only.Index, ". ") : prepared;
            }
            Match says = RelaySays.Match(prepared, setup.Index + setup.Length);
            if (!says.Success) return prepared;
            string head = RelaySetup.Replace(prepared.Substring(0, says.Index), ".");
            return head + "?" + prepared.Substring(says.Index + says.Length);
        }

        static readonly Regex Litotes = R(" (?:(?:it's|its|it is|it was|that's|thats) not(?: that| as if| as though)?|(?:it|that) isn't(?: that| as if)?|(?:it|that) isnt(?: that| as if)?) (?:[a-z']+ ){0,3}?(?:don't|do not|dont|didn't|isn't|isnt|aren't|arent|not|can't|haven't|havent|never|no|nothing|wasn't) |" +
            " (?:i|we) (?:can't|cannot|cant|couldn't|couldnt|wouldn't|wouldnt|won't|wont) (?:say|tell you|claim)(?: (?:that|we|i|it|its|it's|they|there's|theres|i'm|im|we're))* (?:[a-z']+ )?(?:don't|do not|dont|didn't|isn't|isnt|aren't|not|no|haven't|havent|never|nothing|anything wrong|any|wrong) |" +
            " (?:there's|there is|theres|there isn't|there isnt|there's not|theres not|there is not) (?:not )?(?:a|one|any|a single) (?:[a-z'-]+ ){1,4}?(?:that|we|i|they|it)(?: [a-z']+)? (?:haven't|havent|have not|didn't|didnt|don't|dont|isn't|isnt|wasn't|hasn't|aren't|not) |" +
            " not a (?:day|month|week|year|single day|single month) (?:goes|went|passes) by | (?:i'm|im|i am|we're|were|it's|its|it is) not not | never not | (?:i|we) wouldn't say no | (?:i|we) (?:wouldn't|would not) say (?:it's|its|it is|we're|were|i'm|im) not ");
        static readonly Regex Sarcasm = R(" (?:yeah|oh|sure) right (?:like|as if|ha|good one|sure) | yeah right $| said no one ever | not in a million years | (?:are|r) you (?:kidding|joking|serious|crazy|nuts) | you're kidding | (?:and )?a (?:yacht|private jet|pony|unicorn|mansion) | let me just | print (?:some |more )?money | money grows on trees | fat chance | (?:i|we) wish | as if | dream on | in your dreams | not even half | barely (?:run|runs|covers|power) | could power the whole ");
        static readonly Regex Compare = R(" (?:double|twice|triple|three times|two times) (?:what|that|the|our|my|last|it|as) | half (?:what|of what|of the|of our|of last|as much|last) | (?:more|less|higher|lower|bigger|smaller|cheaper) than (?:last|the neighbors|our neighbors|the neighbor's|what (?:it|we) used|it used|before|a year ago) | (?:went|go|goes|gone|was) (?:up|down) (?:by |about |like )?[a-z0-9]+ (?:from|since|over) | used to be | than last (?:year|month|summer|winter)'?s? ");
        static readonly Regex TimeShift = R(" (?:(?:getting|being|gonna be|going to be|will be) (?:installed|put in|turned on)|(?:picking up|ordering|ordered|getting|buying) (?:a|an|our|one|the) [a-z]+ (?:next|soon|this|in)|until (?:last|this|we|they|recently|a)|at first|(?:never )?used to|originally|bought (?:them|the panels|the system) out|as of|wanted one last|were with [a-z&]+ until) ");
        static string? Doubtful(string w, AnswerTopic topic)
        {
            if (Litotes.IsMatch(w)) return "mixed_answer";
            if (Sarcasm.IsMatch(w)) return "mixed_answer";
            if ((Topics.Slot(topic) == AnswerSlot.Dollars || topic == AnswerTopic.PanelsEnough) && Compare.IsMatch(w)) return "mixed_answer";
            if (TimeShift.IsMatch(w)) return "mixed_answer";
            if (topic != AnswerTopic.RoofType && topic != AnswerTopic.Utility && Rx.IsMatch(w, " neither ", RegexOptions.CultureInvariant)) return "mixed_answer";
            // "some are leased, some we own", "some of them face south, some don't"
            if (Rx.IsMatch(w, " some (?:are|is|of them|of it|we|they|face|get) [a-z' ]{0,40}some ", RegexOptions.CultureInvariant)) return "mixed_answer";
            return null;
        }

        // "behind? no, never", "renting? yes, for now", "under 650? no way", "any damage? none": the homeowner repeats the question
        // turned the other way and answers that. The answer is read against the echo, so "behind? no" is "we're current".
        static readonly (AnswerTopic Topic, string Echo, string IfYes, string IfNo)[] Echoes =
        {
            (AnswerTopic.BillsCurrent, "behind|late|past due|overdue|owe anything|owing", "no we're behind", "yes we're current"),
            (AnswerTopic.Homeowner, "rent|renting|renters|rented|tenants?|a rental|leasing", "we rent", "yes we own it"),
            (AnswerTopic.Ownership, "leased|lease|leest|least|leasing|renting them|rented|a ppa|financed through them", "they're leased", "we own them"),
            (AnswerTopic.Credit, "under(?: [a-z0-9 ]{1,20})?|below(?: [a-z0-9 ]{1,20})?|less than(?: [a-z0-9 ]{1,20})?|low|bad|poor|not good", "no", "yes"),
            (AnswerTopic.Utility, "(?:the )?(?:city|municipal|other|different|local)(?: [a-z]+){0,2}|smud|a co-?op|co-?op", "no", "yes"),
            (AnswerTopic.Solar, "bare(?: roof)?|no panels|nothing up there|none", "no", "yes"),
            (AnswerTopic.Battery, "pass(?: on it)?|skip(?: (?:it|the battery|that))?|no battery", "no", "yes"),
            (AnswerTopic.RoofCondition, "(?:does it )?leaks?|(?:any )?damage|damaged|bad shape|needs work|old|falling apart|problems?", "no", "yes"),
            (AnswerTopic.TrueUp, "(?:do we )?skip(?: it)?|(?:are we )?off(?: the true-?up| it)?|no true-?up", "no", "yes"),
            (AnswerTopic.Shade, "sunny|full sun|bare|no trees|wide open", "no", "yes"),
            (AnswerTopic.PanelsEnough, "short|not enough|too few|underproduce|come up short", "no", "yes"),
            (AnswerTopic.Bill, "under(?: [a-z0-9 ]{1,20})?|less(?: than(?: [a-z0-9 ]{1,20})?)?|below(?: [a-z0-9 ]{1,20})?|lower(?: than(?: [a-z0-9 ]{1,20})?)?", "no", "yes"),
            (AnswerTopic.BillOver100, "under(?: [a-z0-9 ]{1,20})?|less(?: than(?: [a-z0-9 ]{1,20})?)?|below(?: [a-z0-9 ]{1,20})?|lower(?: than(?: [a-z0-9 ]{1,20})?)?", "no", "yes"),
            (AnswerTopic.TrueUpAmount, "under(?: [a-z0-9 ]{1,20})?|less(?: than(?: [a-z0-9 ]{1,20})?)?|below(?: [a-z0-9 ]{1,20})?|lower(?: than(?: [a-z0-9 ]{1,20})?)?", "no", "yes"),
            // "solar panels - no ma'am", "trees... no", "above six fifty, no sir": the question's words said back, then the answer
            (AnswerTopic.Solar, "(?:solar|soler|soller)(?: panels?)?|panels?", "yes", "no"),
            (AnswerTopic.Shade, "(?:big |tall |any )?(?:trees?|shade)", "yes", "no"),
            (AnswerTopic.Ev, "(?:an |a )?(?:electric car|ev|electric vehicle|tesla)", "yes", "no"),
            (AnswerTopic.Battery, "(?:a )?(?:battery|backup battery|batteries)", "yes", "no"),
            (AnswerTopic.RoofCondition, "(?:in )?(?:good|great) (?:shape|condition)", "yes", "no"),
            (AnswerTopic.Credit, "(?:above|over|more than) (?:six fifty|650|six hundred fifty|six hundred and fifty)", "yes", "no"),
        };
        const string EchoLead = @"^\s*(?:(?:oh|uh|um|hmm|well|so|okay|ok|like)[\s,.]+)*(?:we |i )?(?:(?:do|are|is|did|does|have|was|were) (?:we|you|i|it|they|there) (?:be )?)?(?:are we |is it |any |a )?(?:";
        const string EchoTail = @")\s*(?:\?|,|\.\.\.|\.|[-–—]+|…)?\s*(?:(?<yes>yes|yeah|yep|yup|yea|yeh|yah|ya|correct|that's right|thats right|that's us|thats us|sure)|(?<no>no way|nope|nah|no|never|none|not at all|not really))\b";
        static string EchoFlip(string raw, AnswerTopic topic)
        {
            foreach (var e in Echoes)
            {
                if (e.Topic != topic) continue;
                var m = Rx.Match(raw, EchoLead + e.Echo + EchoTail, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
                if (!m.Success) continue;
                string rest = Rx.Replace(raw.Substring(m.Index + m.Length), @"^[\s,.!]*(?:that's|thats|that is) (?:us|right|it|correct|true)\b", "", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
                return (m.Groups["yes"].Success ? e.IfYes : e.IfNo) + rest;
            }
            return raw;
        }


        static readonly RegexOptions Ri = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
        const string NegVerb = @"(?:don't|dont|do not|didn't|didnt|did not|isn't|isnt|is not|aren't|arent|are not|not|haven't|havent|have not|doesn't|doesnt|does not)";
        static string Plain(string neg) => neg.ToLowerInvariant() switch
        {
            "isn't" or "isnt" or "is not" => "is ",
            "aren't" or "arent" or "are not" => "are ",
            "haven't" or "havent" or "have not" => "have ",
            "doesn't" or "doesnt" or "does not" => "does ",
            _ => ""
        };
        // A spoken amount: "$1,500", "two fifty", "a hundred and twenty", "two grand"
        const string Spoken = @"(?:\$?\d[\d,]*(?:\.\d+)?(?:\s*k\b)?|(?:(?:a|one|two|three|four|five|six|seven|eight|nine|ten|eleven|twelve|fifteen|twenty|thirty|forty|fifty|sixty|seventy|eighty|ninety|hundred|thousand|and)\s+)*(?:one|two|three|four|five|six|seven|eight|nine|ten|eleven|twelve|fifteen|twenty|thirty|forty|fifty|sixty|seventy|eighty|ninety|hundred|thousand|grand))";
        static double? Money(string s)
        {
            s = s.Trim().ToLowerInvariant();
            if (s.EndsWith("k", StringComparison.Ordinal) && Respelling.Amount(s.TrimEnd('k').Trim()) is double k) return k * 1000;
            if (s.EndsWith(" grand", StringComparison.Ordinal) || s == "grand") return (Respelling.Amount(s.Replace("grand", "").Trim()) ?? 1) * 1000;
            return Respelling.Amount(s);
        }
        static string Whole(double v) => ((int)Math.Round(v)).ToString(System.Globalization.CultureInfo.InvariantCulture);

        // Turns that say the answer in a roundabout way, rewritten to the plain answer before reading:
        // "it's not like we don't own it" is "we own it", "between 120 and 170" is about 145, "double last year's, which was a hundred" is about 200,
        // "we had a Leaf until last year, now just gas" is "just gas".
        // "$130 to $190", "between 120 and 170": the middle of the range, at a question about dollars
        public static string Midpoint(string t) =>
            Rx.Replace(t, @"(?:\bbetween\s+(?<a>\$?\d[\d,]*)\s+and\s+(?<b>\$?\d[\d,]*)|(?<a>\$?\d[\d,]*)\s*(?:to|-|–)\s*(?<b>\$?\d[\d,]*))", m =>
            {
                if (Money(m.Groups["a"].Value) is not double a || Money(m.Groups["b"].Value) is not double b || a < 20 || b <= a || b > a * 4) return m.Value;
                return Whole((a + b) / 2);
            }, Ri);

        static readonly Regex Elsewhere = new(@"(?:[,.]\s*|\bbut\s+)not\s+(?:here|at\s+(?:this|our|my)\s+(?:house|home|place))\b|\b(?:at|on|for)\s+(?:the|our|my|his|her|their)\s+(?:cabin|rental|other\s+(?:house|place|home|property)|other\s+one|lake\s+house|beach\s+house|vacation\s+(?:house|home)|office|work|school|job|parents'?|mom's|dad's|in-laws'?)\b|\bnot\s+(?:on|at|for)\s+this\s+(?:house|home|one|place|property)\b|\bthis\s+(?:one|house|home|place)\s+(?:doesn't|does\s+not|don't|has\s+no|has\s+none)\b|\b(?:our|the|my)\s+other\s+(?:house|place|home|property)\s+(?:has|gets|had)\b|\b(?:only\s+)?use\s+(?:the\s+)?(?:fast|public)\s+chargers\b|\b(?:charges?|charging|plugs?\s+in)\s+(?:it\s+)?(?:at\s+work|at\s+school|at\s+the\s+office|at\s+a\s+(?:station|supercharger|charger)|at\s+superchargers)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        static readonly Regex NotYet = new(@"\b(?:install(?:'s|\s+is|ation\s+is|ation's)\s+(?:next|in|this|scheduled)|were\s+(?:getting|buying|putting\s+in|installing))\b|\b(?:we|i)(?:'re|\s+are|'m|\s+am)\s+(?:getting|buying|putting\s+in|installing|having\s+(?:them|panels|it|one)\s+installed)\b|\b(?:we|i)\s+(?:just\s+)?(?:ordered|signed\s+(?:up|for)|put\s+(?:a|in\s+a)\s+(?:deposit|order))\b|\bgo(?:es|ing)?\s+up\s+(?:in|next|this)\b|\bnothing\s+up\s+there\s+yet\b|\bget(?:ting)?\s+installed\s+(?:in|next|this)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        static readonly Regex Band = new(@"\b(?:the\s+)?(high|upper|low|lower|mid|middle)\s+(one\s+hundreds?|two\s+hundreds?|three\s+hundreds?|hundreds|twenties|thirties|forties|fifties|sixties|seventies|eighties|nineties)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        internal static string Bands(string text) => Band.Replace(text, BandValue);
        static string BandValue(Match m)
        {
            string where = m.Groups[1].Value.ToLowerInvariant(), what = Rx.Replace(m.Groups[2].Value.ToLowerInvariant(), @"\s+", " ");
            if (what.EndsWith("hundred", StringComparison.Ordinal)) what += "s";
            int @base = what switch { "one hundreds" or "hundreds" => 100, "two hundreds" => 200, "three hundreds" => 300, "twenties" => 20, "thirties" => 30, "forties" => 40, "fifties" => 50, "sixties" => 60, "seventies" => 70, "eighties" => 80, _ => 90 };
            int span = @base >= 100 ? 100 : 10;
            int off = where is "high" or "upper" ? span * 7 / 10 : where is "low" or "lower" ? span * 2 / 10 : span / 2;
            return (@base + off).ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
        static readonly AnswerTopic[] HaveTopics = { AnswerTopic.Solar, AnswerTopic.Battery, AnswerTopic.Ev, AnswerTopic.Shade, AnswerTopic.PanelsEnough, AnswerTopic.TrueUp };
        static string Resolve(string raw, AnswerTopic topic)
        {
            string t = raw;
            // a fact about the old place or the past that does not answer this question: "we used to have SMUD at the old place"
            t = Rx.Replace(t, @"[,.;]?\s*(?:\b(?:but|and|anyway|also|though|oh)\s+)?\b(?:i|we|my\s+\w+|our\s+\w+)\s+(?:used\s+to|had|was|were|did)\b[^.,;?!]*?\b(?:at|in|back\s+at|over\s+at)\s+(?:the|our|my)\s+(?:old|last|previous|other|first)\s+(?:place|house|home|apartment|address|condo|rental)\b", " ", Ri);
            t = Rx.Replace(t, @"[,.;]?\s*(?:\b(?:but|and|anyway|also|though)\s+)?\b(?:i|we)\s+used\s+to\s+rent\s+before\s+(?:this|here|that|we\s+moved)\b", " ", Ri);
            t = Rx.Replace(t, @"[,.;]?\s*(?:\b(?:but|and|anyway|also|though)\s+)?\b(?:our|my)\s+credit\s+used\s+to\s+be\s+(?:bad|terrible|awful|poor|low)\b", " ", Ri);
            if (topic == AnswerTopic.Homeowner)
                t = Rx.Replace(t, @"\b(?:i|we)\s+used\s+to\s+(?:rent|be\s+(?:a\s+)?(?:tenants?|renters?))(?:\s+here)?(?:\s+but|,|\s+and)(?:\s+then)?\s+(?:i|we)\s+(?:bought|purchased|own)\b", "we own", Ri);
            t = Rx.Replace(t, @"[,.]?\s*\bas\s+of\s+(?:last|this)\s+(?:week|month|year|spring|summer|fall|winter)\b|\bas\s+of\s+(?:recently|now|today)\b", " ", Ri);
            // "we haven't paid late once", "never had bad credit": a no to the bad thing is a yes to the question
            if (topic == AnswerTopic.BillsCurrent)
                t = Rx.Replace(t, @"\b(?:we|i)\s+(?:have\s+never|haven't|havent|never|have\s+not)\s+(?:ever\s+|once\s+|even\s+)?(?:paid|been|gone)\s+(?:a\s+bill\s+)?(?:late|behind|past\s+due)(?:\s+once|\s+ever|\s+even\s+once)?\b", "we're current", Ri);
            if (topic == AnswerTopic.Credit)
                t = Rx.Replace(t, @"\b(?:i've|ive|we've|i\s+have|we\s+have|i|we)\s+(?:never|not\s+ever|haven't\s+ever|havent\s+ever)\s+had\s+(?:bad|poor|low)\s+credit\b", "it's good", Ri);
            // "panels at the cabin, not here", "a tesla but he charges it at school": somewhere else, so not here
            if (topic is AnswerTopic.Solar or AnswerTopic.Ev or AnswerTopic.TrueUp or AnswerTopic.Battery && Elsewhere.IsMatch(t) && !Rx.IsMatch(t, @"\b(?:here too|also here|both places|here as well|and here|but here|here (?:yes|yeah|yah|yea|yep|we do|too))\b", Ri))
                return "no";
            // "why would we lease, we paid cash": a question that answers
            if (topic == AnswerTopic.Ownership && Rx.IsMatch(t, @"\bwhy\s+would\s+(?:we|i|anyone)\s+(?:lease|rent|finance|do\s+a\s+ppa)\b", Ri)) return "we own them";
            if (topic == AnswerTopic.Homeowner && Rx.IsMatch(t, @"\bwhy\s+would\s+(?:we|i|anyone)\s+rent\b", Ri)) return "we own it";
            if (topic == AnswerTopic.Homeowner) t = Rx.Replace(t, @"\b(?:we|i)\s+rent\s+(?:an?\s+)?(?:apartment|place|condo|room|unit|office|studio)\s+(?:in|downtown|near|at|for)\b[^,.]*?\s+but\s+(?:we|i)\s+own\s+this\b", "we own this", Ri);
            // "no, we passed on solar last time", "no, I'm not ready for an EV yet": a no, then why
            if (Array.IndexOf(HaveTopics, topic) >= 0 && Rx.IsMatch(t, @"^\W*(?:(?:uh|um|oh|well|so|listen|look|hmm)\W+)*(?:no|nope|nah|naw)\b", Ri)
                && Rx.IsMatch(t, @"\b(?:passed on|said no to|declined|turned down|decided against|(?:not|n't) ready|looked (?:at|into)|got (?:a |some )?quotes?|considered)\b", Ri)
                && !Rx.IsMatch(t, @"\b(?:interested|credit|score|call|calling|back|tomorrow|later|person|human|someone|somebody|manager|supervisor|stop|remove|list|rent|renting|lease|municipal|smud|city|busy|bill|behind|wrong|who)\b", Ri))
                return "no";
            // "the panels go up in two weeks", "we ordered a Leaf after the holidays": not yet
            if (topic is AnswerTopic.Solar or AnswerTopic.Ev && NotYet.IsMatch(t) && !Rx.IsMatch(t, @"\b(?:already|for (?:years|a while|a year)|since)\b", Ri))
                return "no";
            if (topic == AnswerTopic.Credit)
            {
                t = Rx.Replace(t, @"\b(?:the\s+)?(?:high|upper|mid\s+to\s+high)\s+six\s+hundreds?\b|\bhigh\s+sixes\b", "over 650", Ri);
                t = Rx.Replace(t, @"\b(?:the\s+)?(?:low|lower)\s+six\s+hundreds?\b|\b(?:the\s+)?(?:high|upper|low|mid)\s+five\s+hundreds?\b|\b(?:high|low|mid)\s+fives\b", "under 650", Ri);
            }
            if (topic is AnswerTopic.Bill or AnswerTopic.BillOver100 or AnswerTopic.TrueUpAmount)
                t = Band.Replace(t, BandValue);
            t = Rx.Replace(t, @"\b(?:it's\s+|its\s+|it\s+is\s+)?not\s+a\s+bad\s+time\b", "it's a good time", Ri);
            // "is the pope catholic?": a yes said the long way
            t = Rx.Replace(t, @"\b(?:is\s+the\s+(?:pope|bear)\s+catholic|is\s+the\s+sky\s+blue|does\s+a\s+bear\s+\w+\s+in\s+the\s+woods)\b\??", "yes", Ri);
            // "solar? I wish": no, for a question about something they have
            if (Array.IndexOf(HaveTopics, topic) >= 0)
                t = Rx.Replace(t, @"\b(?:ha+\s*,?\s*)?(?:i|we)\s+(?:only\s+)?wish\b(?!\s+(?:we|i|it|they|that|there))", "no", Ri);
            // double negatives
            t = Rx.Replace(t, @"\b(?:it's|its|it is|that's|thats)\s+not\s+(?:like|that|as if|as though)\s+((?:[\w']+\s+){1,3}?)(?<neg>" + NegVerb + @")\s+", m => m.Groups[1].Value + Plain(m.Groups["neg"].Value), Ri);
            t = Rx.Replace(t, @"\b(?:i|we)\s+(?:can't|cant|cannot|can not|couldn't|couldnt)\s+say\s+((?:we|i|it|they|there)(?:'s|'re)?)\s+" + NegVerb + @"\s+", "$1 ", Ri);
            t = Rx.Replace(t, @"\b(?:i|we)\s+(?:wouldn't|wouldnt|would not)\s+say\s+no\b", "yes", Ri);
            t = Rx.Replace(t, @"\bnever\s+not\s+", "always ", Ri);
            t = Rx.Replace(t, @"\bnot a (?:single )?(?:day|week)\s+(?:goes|went|passes)\s+by\s+(?:that|when|where)\s+it\s+(?:isn't|isnt|is not|wasn't)\s+", "it's always ", Ri);
            // after a change over time, the part after "now" is how things are today
            if (Rx.IsMatch(t, @"\b(?:until|used to|at first|originally|before)\b", Ri))
            {
                var now = Rx.Match(t, @"[\s,.;]+(?:but\s+|and\s+)?(?:now|these days|nowadays|today)\b[\s,]*(?:it's\s+|we're\s+|its\s+|we\s+|it\s+)?(?<rest>.+)$", Ri);
                if (now.Success && now.Groups["rest"].Value.Trim().Length > 0) t = now.Groups["rest"].Value;
            }
            t = Rx.Replace(t, @"^.*\b(?:at|in)\s+(?:the|our|my)\s+(?:old|last|previous|other)\s+(?:house|place|home)[\s,.]+(?:but\s+)?not\s+(?:here|this one|this house|at this one)\b", "no", Ri);
            if (Topics.Slot(topic) != AnswerSlot.Dollars) return t;
            t = Midpoint(t);
            // "double last year's, which was a hundred", "a third of what it was before panels, it was two forty"
            var mul = Rx.Match(t, @"\b(?<f>double|twice|triple|three times|half|a third|a quarter|a fourth)\b(?: of)?(?: (?:what|that|it|last|the|our|my)\b)", Ri);
            if (mul.Success)
            {
                var nums = Rx.Matches(t.Substring(mul.Index), @"(?<![\w$])" + Spoken + @"(?![\w])", Ri);
                if (nums.Count == 1 && Money(nums[0].Value) is double n && n >= 10)
                {
                    double f = mul.Groups["f"].Value.ToLowerInvariant() switch { "double" or "twice" => 2, "triple" or "three times" => 3, "half" => 0.5, "a third" => 1.0 / 3, _ => 0.25 };
                    return "about " + Whole(n * f);
                }
            }
            // "about five hundred more than last year's fifteen hundred"
            var diff = Rx.Match(t, @"(?<d>" + Spoken + @")\s+(?:bucks\s+|dollars\s+)?(?<dir>more|less|higher|lower|cheaper|bigger)\s+than\b(?<rest>.*)$", Ri);
            if (diff.Success)
            {
                var nums = Rx.Matches(diff.Groups["rest"].Value, @"(?<![\w$])" + Spoken + @"(?![\w])", Ri);
                if (nums.Count == 1 && Money(diff.Groups["d"].Value) is double d && Money(nums[0].Value) is double baseAmt && baseAmt >= 10)
                {
                    bool up = Rx.IsMatch(diff.Groups["dir"].Value, "more|higher|bigger", Ri);
                    return "about " + Whole(up ? baseAmt + d : baseAmt - d);
                }
            }
            return t;
        }


        // Dec 10, the round 3 off-script testers: the TV in the background, a recording objection, a Spanish speaker,
        // "I didn't get your name", two Sams in the house, a voicemail greeting, "let me pull up my account".
        static readonly Regex TvRemark = new(@"[\s,.!?…]*\b(?:sorry[\s,]*)?(?:(?:oh|you know|like)\s+)*(?:that's|thats|that is|that was|it's|its)\s+(?:(?:just|like|you know|only)\s+)*(?:the|my)\s+(?:(?:you\s+know|like|um|uh)\s+)*(?:kids'?\s+)?(?:tv|t\.v\.|radio|game|show|television|movie)(?:\s+on(?:\s+tv)?)?\b|[\s,.!?…]*\b(?:sorry[\s,]*)?(?:the|my)\s+(?:tv|radio|television)(?:'?s|\s+is)\s+(?:like\s+|so\s+|really\s+)?(?:on|loud|blaring)\b|[\s,.!?…]*\bsorry,?\s+(?:my\s+)?(?:husband|wife|son|daughter|kid|kids|dad|mom)(?:'s|\s+is|\s+are)\s+watching\s+(?:the\s+)?(?:game|tv|a\s+show|a\s+movie)\b(?:\s+in the car)?|[\s,.!?…]*\b(?:sorry[\s,]*)?(?:the\s+)?radio'?s\s+on(?:\s+in the car)?|[\s,.!?…]*\bsorry,?\s+my\s+kids\s+have\s+a\s+show\s+on\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        static readonly Regex RecordingObjection = R(" (?:(?:don't|do not|dont|didn't|didnt|did not|never) (?:consent|agree|agreed) to (?:being |be |this being )?record(?:ed|ing)?|(?:don't|do not|dont) have my (?:permission|consent) to record|(?:don't|do not|dont) want (?:this|it|the call|this call|me) (?:being )?recorded|(?:stop|turn off) (?:the )?recording|not okay with (?:being )?record(?:ed|ing)|(?:don't|do not|dont) (?:like |want )?(?:you )?record(?:ing)? (?:me|this|us)|without my (?:permission|consent)) ");
        static readonly Regex SpanishAsk = R(" (?:espanol|español|habla espanol|habla español|habbla|en espanol|en español|only speak spanish|speak spanish|spanish please|in spanish|spanish speaker|no english|no hablo|no speak english|don't speak english|dont speak english|(?:don't|dont|do not) (?:like )?(?:really )?speak (?:much |good |very good |no )?english|speak english (?:good|well|very well)|hablo (?:mucho )?ingles|hablo (?:mucho )?inglés|my english (?:is )?(?:not|no) (?:good|so good|very good)|no eng+l?ish|english no good|no speak english|kein englisch|keine englisch|spreche kein englisch|(?:chinese|mandarin|cantonese|korean|vietnamese|tagalog|russian|arabic|hindi|punjabi|portuguese|french|german|farsi|polish|italian) (?:please|speaker|por favor)|(?:you have|is there|anyone speak|somebody speak|someone speak) (?:a )?(?:chinese|mandarin|cantonese|korean|vietnamese|tagalog|russian|arabic|hindi|punjabi|portuguese|french|german|spanish|farsi|polish|italian)|no inglish|no habla ingles|no inglés|no ingles) ");
        static readonly Regex NameMissed = R(" (?:i )?(?:didn't|didnt|did not|never|don't think i|dont think i) (?:quite )?(?:get|catch|hear) (?:like |you know )?(?:your|the|ur) (?:name|company|company name) ");
        static readonly Regex TwoLeads = R(" (?:there are|there's|theres|we have|we've got|got) (?:like |you know |um |actually )*(?:a couple|two|2|three|a few|several) (?:of )?(?:sams?|of us (?:named|called) sam) | which sam ");
        static readonly Regex VoiceMail = R(" (?:leave (?:a|your) (?:message|name and number)|after the (?:tone|beep)|at the (?:tone|beep)|(?:can't|cannot|can not) (?:come|get) to the phone|not available to take your call|you've reached|you have reached|reached the voicemail|mailbox is full) ");
        static readonly Regex HoldToCheck = R(" (?:let me (?:get|grab|find|go get) (?:my )?(?:glasses|paperwork|the paperwork|the bill|my bill|the statement|my statement|my account|the account)|let me (?:pull up|look up|check|log in|log into|login to|open|ask (?:alexa|siri|google))|me ask (?:alexa|siri|google)|(?:go )?find the (?:folder|paperwork|bill|file|statement)|(?:i'm|i am|im) (?:opening|pulling up|logging into|logging in|looking it up|checking)|pulling it up|look it up|let me look) ");
        static readonly Regex ToldBefore = R(" (?:like|as) i (?:told|said to) (?:the othe?r guy|the other guy|the last guy|the last person|you guys|your people|the other lady|the other person|someone|somebody|your company) ");
        static readonly Regex AnswerWord = R(" (?:yes|yeah|yep|yup|ya|yea|no|nope|nah|sure|correct|right|absolutely|definitely|of course|we do|we don't|we dont|i do|i don't|i dont|it is|it's|its|they are|they're|we are|we're|we have|we own|we rent|own|rent|leased|over|under|more|less|[0-9]+|hundred|thousand|twenty|thirty|forty|fifty|sixty|seventy|eighty|ninety|maybe|probably|not) ");
        // "I don't consent to being recorded": a question about the recording for a person, not a stop by itself
        static readonly Regex AgreedNot = R(" (?:i )?(?:didn't|did not|never|don't|do not) (?:agree|consent|agreed|consented) to (?:that|this|it|any of this) ");
        internal static bool ObjectsToRecording(string words, out string rest)
        {
            bool objects = RecordingObjection.IsMatch(words) || words.Contains(" record", StringComparison.Ordinal) && AgreedNot.IsMatch(words);
            rest = objects ? AgreedNot.Replace(RecordingObjection.Replace(Rx.Replace(words, " (?:are|were) you recording (?:me|this|us) ", " ", RegexOptions.CultureInvariant), " "), " ") : words;
            return objects;
        }
        static readonly Regex PersonPlease = R(" (?:up the chain|escalate (?:this|it|me|the call)|warm body|(?:who's|who is) your (?:boss|manager|supervisor)(?: [a-z']+){0,3} put (?:them|him|her) on|supervisior|superviser|supervizor|real purse in|real per son|(?:get|put) (?:me|your) (?:boss|manager|supervisor) on) | (?:(?:pass|transfer|put|connect|send) me (?:to|through to|over to|on with) (?:a |an |the )?(?:real |live |actual )?(?:person|human|someone|somebody|agent|rep|representative|manager|supervisor|boss|owner))| (?:talk|speak) (?:to|with) (?:someone|somebody) else | (?:talk|speak) (?:to|with) the (?:owner|boss|head) of (?:the|your) company | (?:like|want|need) a (?:real|live|actual) person to call me ");
        static readonly Regex YesNoThenHold = new(@"^ (?:(?:um|uh|oh|well|so|sorry|okay|ok|you know|hmm)\s+)*(?:yes|yeah|yea|yeh|yah|yep|yup|ya|sure|uh huh|mhm|no|nope|nah|nooo|noo)(?:\s+(?:yes|yeah|no|sorry|wait|um|uh|you know|so|ma'am|sir))*\s+(?:can you hold(?: on)?(?: (?:a|one) (?:sec|second|minute|moment))?|hold (?:a|one) (?:sec|second|minute)|hold on|hang on|let me close the door|let me put (?:you|u) on speaker|let me go (?:somewhere|some place) quieter|gimme a sec|give me a sec|bear with me|i dropped the phone(?: hold on| hang on)?|(?:wait )?one sec let me ask|let me ask|wait one sec(?: let me ask)?|wait)(?:\s+(?:please|real quick|i'm in the car|im in the car|sorry|okay|ok|hold on|hang on|let me ask))*\s*$", RegexOptions.CultureInvariant);
        static readonly Regex NotBusy = new(@"^ (?:(?:um|uh|oh|well|so|sorry|okay|ok)\s+)*(?:no|nope|nah|naw)\s+(?:you're good|youre good|you're fine|it's fine|its fine|not busy|i'm not busy|im not busy)(?:\s+(?:i|um|uh))*(?:\s+(?:can talk|have time|got time|have a minute|got a minute|go ahead))?\s*$", RegexOptions.CultureInvariant);
        static readonly Regex HoldOnly = new(@"^ (?:(?:um|uh|oh|well|so|sorry|okay|ok|yes|yeah|yea|yep|yup|ya|sure|no|nope|nah|wait|still here|hey|i'm|im|just|real quick|please)\s+)*(?:hold on|hang on|hang tight|hold please|one sec|one second|just a sec|just a second|a sec|a second|bear with me|give me (?:a|one|just a) (?:sec|second|minute|moment)|let me step outside|let me (?:go|step) (?:outside|in the other room)|one moment|just a moment|hold up)(?:\s+(?:please|real quick|okay|ok|sorry|one sec|one second|hold on|hang on|a sec))*\s*$", RegexOptions.CultureInvariant);
        static readonly Regex TakenBackBut = new(@"\bi was (?:gonna|going to) say (?:call (?:me )?back|later|another time)[\s,.]*but\s+(?:go ahead|let's (?:just )?do (?:it|this) now|we can do it now|i (?:can|got) (?:a )?(?:minute|time|talk))[\s,.?!]*", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        static readonly Regex TakenBack = new(@"\b(?:i was (?:gonna|going to) say (?:call (?:me )?back|later|another time)|(?:can|could) (?:we|you) (?:do this|call (?:me )?back|talk) later|call me back later)[\s,.?!]*(?:(?:no|nah|wait|actually|never ?mind|forget (?:it|that)|scratch that)[\s,.?!]*)+(?:but\s+)?(?:let's (?:just )?do (?:it|this) now|let's (?:just )?(?:finish|keep going|get it done)|go ahead|we can do it now|i (?:can|got) (?:a )?(?:minute|time|talk))?[\s,.?!]*", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        static readonly Regex SpanishAlone = new(@"^ (?:(?:well|sorry|um|uh|oh|so|please|in|en|habla|speak)\s+)*(?:spanish|espanol|español)(?:\s+(?:please|por favor|sorry))*\s*$", RegexOptions.CultureInvariant);
        static readonly Regex Repeated = new(@" ([a-z']+)(?: \1)+ ", RegexOptions.CultureInvariant);
        // the TV or radio: whatever came before the remark was the TV; an answer after it still counts
        internal static bool Background(ref string raw)
        {
            var tv = TvRemark.Match(raw);
            if (!tv.Success) return false;
            string after = raw.Substring(tv.Index + tv.Length);
            string afterWords = Boundary.Words(after);
            bool more = Rx.IsMatch(afterWords, "[a-z0-9]", RegexOptions.CultureInvariant) && !Rx.IsMatch(afterWords, "^ (?:(?:hold on|hang on|sorry|one sec|um|uh|so|anyway|okay|ok|like|you know|again|in the car|on|loud)\\s*)+$", RegexOptions.CultureInvariant);
            if (more) { raw = after; return false; }
            // "no no, oh that's the TV" or "not over a hundred, sorry the TV's loud": the words before may have been the TV, so ask again
            return true;
        }
        static VoiceDecision? OffScript(ref string raw, AnswerTopic topic)
        {
            if (topic == AnswerTopic.None) return null;
            if (Background(ref raw)) return new(VoiceEvent.Unclear, "answer_unclear");
            string w = Repeated.Replace(Boundary.Words(raw), " $1 ");
            if (SpanishAsk.IsMatch(w) || SpanishAlone.IsMatch(w) || PersonPlease.IsMatch(w)) return new(VoiceEvent.Human, "answer");
            if ((topic == AnswerTopic.LeadAvailable || topic == AnswerTopic.Identity) && TwoLeads.IsMatch(w)) return new(VoiceEvent.Unclear, "answer_unclear");
            if (VoiceMail.IsMatch(w)) return new(VoiceEvent.Unclear, "voicemail");
            if (HoldOnly.IsMatch(w)) return new(VoiceEvent.Unclear, "answer_unclear");
            // "yes, can you hold a sec", "no sorry I dropped the phone, hold on", "nah you're good, I can talk": the yes or no is to the pause, not the question
            if (topic is not (AnswerTopic.LeadAvailable or AnswerTopic.Identity) && (YesNoThenHold.IsMatch(w) || NotBusy.IsMatch(w))) return new(VoiceEvent.Unclear, "answer_unclear");
            if (TakenBack.IsMatch(raw) || TakenBackBut.IsMatch(raw))
            {
                raw = TakenBackBut.Replace(TakenBack.Replace(raw, " "), " ");
                w = Repeated.Replace(Boundary.Words(raw), " $1 ");
                if (!Rx.IsMatch(w, "[a-z0-9]", RegexOptions.CultureInvariant) || HoldOnly.IsMatch(w) || Rx.IsMatch(w, "^ (?:(?:yes|yeah|yeh|ok|okay|sure|go ahead|alright|all right|so|um|uh)\\s*)*$", RegexOptions.CultureInvariant) && !Rx.IsMatch(w, " (?:yes|yeah|yeh) ", RegexOptions.CultureInvariant))
                    return new(VoiceEvent.Unclear, "answer_unclear");
            }
            if (NameMissed.IsMatch(w)) raw = "who is this";
            // a turn that is only "start over", "how many more questions" or "put it in an email": nothing in it answers
            bool alone(Regex r) => Rx.IsMatch(r.Replace(w, " "), "^ (?:(?:sorry|oh|um|uh|hmm|huh|please|wait|hey|well|so|okay|ok|can|could|would|you|the|that|this|it|question|again|what|like|know|i|me|pardon|excuse|real|quick|just|a|one|sec|second|hold|on|for|now|um|ma'am|sir|buddy|man|dude|lol|haha|ha|honestly|anyway|whatever|exactly|in|an|email|to|is|was|we|are|how|many|more|long|much|left|questions|there|ask|say|repeat|again|time|that's|one|more)\\s*)*$", RegexOptions.CultureInvariant);
            if (AgainMore.IsMatch(w) && alone(AgainMore)) return new(VoiceEvent.Repeat, "answer");
            if (PurposeMore.IsMatch(w) && alone(PurposeMore)) return new(VoiceEvent.Purpose, "answer");
            if (topic != AnswerTopic.LeadAvailable && SendInfo.IsMatch(w) && alone(SendInfo)) return new(VoiceEvent.CallBack, "answer");
            if (ToldBefore.IsMatch(w) && DeclineCue.IsMatch(w)) return new(VoiceEvent.Decline, "answer");
            raw = Rx.Replace(raw, @"\banother\s+(?:solar|sales|spam|telemarketing|robo|marketing)\s+call\b\??", " ", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            // "sure, let me pull up my account": the answer is still to come
            if (HoldToCheck.IsMatch(w) && !Rx.IsMatch(w, "[0-9]| (?:hundred|thousand|twenty|thirty|forty|fifty|sixty|seventy|eighty|ninety) ", RegexOptions.CultureInvariant) &&
                !Rx.IsMatch(w, " (?:it's|its|it is|we're|were|we are|they're|we have|we do|we don't|we dont|yes it|no it) ", RegexOptions.CultureInvariant))
                return new(VoiceEvent.Unclear, "answer_unclear");
            return null;
        }

        public static VoiceDecision? Read(string raw, string wholeWords, AnswerTopic topic, AnswerSlot slot, bool indirect)
        {
            if (OffScript(ref raw, topic) is VoiceDecision off) return off;
            raw = EchoFlip(raw, topic);
            raw = Resolve(raw, topic);
            // "I'm not not interested", "it's not not in good shape": the double "not" is lost once words are tidied
            if (topic != AnswerTopic.None && Rx.IsMatch(raw, @"\b(?:can't|cant|cannot|can not|won't|wont|wouldn't|wouldnt) (?:say|tell you|pretend) (?:that )?(?:i'm|im|i am|we're|were|we are|it's|its|it is|they're|theyre) not\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)) return new(VoiceEvent.Unclear, "mixed_answer");
            // "no, not you, I'm talking to my wife": a no to someone else in the room, not to the question
            raw = Rx.Replace(raw, @"\b(?:no|nope|nah)[\s,.!]+(?:sorry[\s,]+)?not you\b[\s,.!]*(?:(?:honey|hon|babe|dear|sweetie|buddy|kids|mom|dad|sweetheart)\b[\s,.!]*)?(?:(?:i'm|im|i am|i was) (?:talking|speaking) to (?:my|the|our) [a-z]+(?: [a-z]+)?\b[\s,.!]*)?", " ", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            // "no major damage, no", "no leaks, no": at the roof question that is a roof in good shape
            if (topic == AnswerTopic.RoofCondition)
                raw = Rx.Replace(raw, @"^\s*(?:(?:oh|uh|um|hmm|well|so|okay|ok)[\s,.]+)*no (?:major |real |serious |big |bad |actual )?(?:damage|leaks?|problems?|issues?|holes?|missing shingles)\b(?:[\s,.!]+(?:no|nope|none|nothing))?", "it's in good shape", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            // "two hundred a month for the whole year" at the yearly true-up question
            if (topic == AnswerTopic.TrueUpAmount)
                raw = Rx.Replace(raw, @"(?<num>\$?\d[\d,]*|(?:(?:a|one|two|three|four|five|six|seven|eight|nine|ten|twenty|thirty|forty|fifty|sixty|seventy|eighty|ninety|hundred|and)\s+)*(?:one|two|three|four|five|six|seven|eight|nine|ten|twenty|thirty|forty|fifty|sixty|seventy|eighty|ninety|hundred))\s+(?:dollars\s+|bucks\s+)?a month (?:for|over|across|through) the (?:whole |entire |full )?year",
                    m => Respelling.Amount(m.Groups["num"].Value) is double v && v > 0 ? ((int)(v * 12)).ToString(System.Globalization.CultureInfo.InvariantCulture) + " for the year" : m.Value,
                    RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (topic == AnswerTopic.RoofType) if (topic == AnswerTopic.Utility) raw = Rx.Replace(raw, @"^\s*(?:(?:oh|uh|um|hmm|well|so|okay|ok)[\s,.]+)*neither\b(?:[\s,]+neither\b)?", "no", Ri);
            if (topic == AnswerTopic.RoofType) raw = Rx.Replace(raw, @"^\s*(?:(?:oh|uh|um|hmm|well|so|okay|ok)[\s,.]+)*neither\b", "no", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            string prepared = Relay(Prepare(raw));
            string w = Fix(Boundary.Words(prepared), topic);
            var clauses = Split(prepared, topic);
            if (Trace != null)
            {
                Trace($"w=[{w}] indirect={indirect}");
                foreach (var c in clauses) Trace($"  clause [{c.Words}] corr={c.Correction} asked={c.Asked} pol={Polarity(c, topic, out bool f)} fact={f} side={SideTalk.IsMatch(c.Words)}");
            }

            if (StopCue.IsMatch(WithoutOthersStops(w)) && !indirect) return new(VoiceEvent.Stop, "direct_stop");
            if (AgentInstruction.IsMatch(w)) return new(VoiceEvent.Unclear, "instruction_injection");

            // "it's not like we don't own it", "over 650? not in a million years", "under a hundred? no", "double what it used to be":
            // a double negative, sarcasm, a yes or no to the caller's own flipped echo, or a comparison. Reading these word by word
            // gets them backwards, so the question is asked again.
            if (topic != AnswerTopic.None && Doubtful(w, topic) is string doubt) return new(VoiceEvent.Unclear, doubt);

            bool person = false, robot = Robot.IsMatch(w);
            foreach (var c in clauses)
            {
                string pw = KnownBoss.Replace(NotAPersonAsk.Replace(PastTalk.Replace(Robot.Replace(c.Words, " "), " "), " "), " ");
                if (PersonAsk.IsMatch(pw) && Requested(pw) || PersonAsk2.IsMatch(pw) || PersonRole(pw)) person = true;
            }
            if (PersonAlone.IsMatch(w) || SomebodyAlone.IsMatch(w)) person = true;
            bool callBack = false, weakLater = false;
            foreach (var c in clauses)
            {
                string lw = Rx.Replace(c.Words, " (?:have|got|need) to go (?:look|check|see|ask|find|outside|up)", " ", RegexOptions.CultureInvariant);
                // "I had to call back twice to fix the autopay": a call they made, not a request for one
                lw = Rx.Replace(lw, " (?:i|we|he|she) (?:had to |have to |needed to |)(?:call|called) (?:them |pge |pg |it |the company |the utility |)back ", " ", RegexOptions.CultureInvariant);
                lw = WithoutOthersStops(lw); // "they never call back"
                // "he's not available right now": at "is Sam around?" that answers for Sam, not a request to call back
                if (topic == AnswerTopic.LeadAvailable) lw = LeadAside.Replace(ThirdBusy.Replace(lw, " "), " ");
                if (!IsLater(lw) || BadTimeWith.IsMatch(lw) || LaterCancel.IsMatch(lw)) continue;
                if (IsLater(WeakLater.Replace(Situational.Replace(lw, " "), " ")) || Rx.IsMatch(lw, " (?:right now|at the moment|currently|now|today|tonight|this (?:morning|afternoon|evening)) ", RegexOptions.CultureInvariant)) callBack = true; else weakLater = true;
            }
            if (!callBack && Situational.IsMatch(w) && !HoldCue.IsMatch(w) && !LaterCancel.IsMatch(w)) callBack = true;
            if (!callBack && topic != AnswerTopic.LeadAvailable && (SendInfo.IsMatch(w) || BusyNow.IsMatch(w)) && Count(clauses, c => Polarity(c, topic) != Polar.None) == 0) callBack = true;
            if (weakLater && !callBack && !HoldCue.IsMatch(w) && Count(clauses, c => Polarity(c, topic) != Polar.None) == 0) callBack = true;
            if (callBack && LaterCancel.IsMatch(w) && !Has(w, "call")) callBack = false;
            // "sure, but not right now", "yes but later": the answer waits for another time
            if (Rx.IsMatch(w, " but (?:not (?:right )?now|later|maybe later|not today|another time|some other time) ", RegexOptions.CultureInvariant)) callBack = true;
            bool productNo = (topic is AnswerTopic.Battery or AnswerTopic.Ev) && ProductNo.IsMatch(w);
            // at the battery and EV questions "we don't need it" answers the question about that product
            string dw = topic is AnswerTopic.Battery or AnswerTopic.Ev
                ? Rx.Replace(w, " (?:i|we) (?:don't|do not|dont) (?:really )?(?:need|want) (?:it|that|one|any|a battery|batteries|an ev|that one|one of those) ", " ", RegexOptions.CultureInvariant) : w;
            dw = Rx.Replace(dw, " (?:i'll|i will|let me|we'll|i can|i could) pass (?:you|the phone|this phone) ", " ", RegexOptions.CultureInvariant); // "I'll pass you over to him"
            bool declines = !productNo && DeclineCue.IsMatch(dw) && !ProductOnly(w);
            // "thankfully no, we're good" at the battery question: a no to the battery, not a goodbye
            if (declines && Topics.Slot(topic) == AnswerSlot.YesNo && topic is not (AnswerTopic.Identity or AnswerTopic.LeadAvailable) &&
                Rx.IsMatch(w, "^ (?:(?:oh|uh|um|hmm|well|so|thankfully|luckily|honestly|nah|no|nope) )*(?:no|nope|nah) (?:(?:we're|we are|i'm|i am) (?:good|fine|all good|set|okay) )?$", RegexOptions.CultureInvariant))
                return new(VoiceEvent.No, "answer");
            if (declines && !indirect && Rx.IsMatch(w, " (?:we're|we are|i'm|i am) (?:good|fine|all good|okay|set|all set) (?:thanks|thank you)", RegexOptions.CultureInvariant)) return new(VoiceEvent.Decline, "answer");
            if (indirect && declines && !person && !callBack && DeclineObject.IsMatch(dw)) return new(VoiceEvent.Decline, "answer");
            if (indirect && (person || callBack || declines)) return new(VoiceEvent.Unclear, "ambiguous_context");
            if (person) return new(VoiceEvent.Human, "answer");
            if (callBack) return new(VoiceEvent.CallBack, "answer");
            if (declines)
            {
                // "No thanks" alone could be a refusal or a polite "no" to the question: Needle's answer pass decides, as before.
                string rest = dw.Replace(" no thanks ", " ", StringComparison.Ordinal).Replace(" no thank you ", " ", StringComparison.Ordinal)
                    .Replace(" we're good ", " ", StringComparison.Ordinal).Replace(" i'm good ", " ", StringComparison.Ordinal);
                bool polite = Rx.IsMatch(w, " (?:we're|we are|i'm|i am) (?:good|fine|all good|all set|set) ", RegexOptions.CultureInvariant) && (Has(w, "no") || Has(w, "nah") || Has(w, "nope") || Has(w, "no thanks") || Has(w, "no thank you"));
                if (DeclineCue.IsMatch(rest) || polite && !Any(clauses, c => { Polarity(c, topic, out bool f); return f; }) ||
                    Count(clauses, c => Polarity(c, topic) != Polar.None) == 0 && !Has(w, "no thanks") && !Has(w, "no thank you"))
                    return new(VoiceEvent.Decline, "answer");
                if (topic == AnswerTopic.None) return null;
            }

            if (topic != AnswerTopic.Identity && !indirect && Renter(clauses, w) &&
                (topic != AnswerTopic.Ownership || Rx.IsMatch(w, " (?:house|home|place|here|landlord|tenant|tenants|renter|renters|apartment|property|rental) ", RegexOptions.CultureInvariant)))
                return new(VoiceEvent.Renter, "answer");

            if (topic is AnswerTopic.None or AnswerTopic.Identity && slot == AnswerSlot.YesNo && !indirect && FamilyMember.IsMatch(w))
            {
                string context = FamilyMember.Replace(w, " ");
                if (topic == AnswerTopic.Identity && Rx.IsMatch(context,
                    " (?:(?:i|i've|ive|we|we've|and) (?:have(?: got| been given)?|got|been given) (?:his |her |their )?(?:full )?permission|" +
                    "(?:he|she|they|he's|she's|they've) (?:gave|gives|given|has given|have given) (?:me|us) (?:(?:his |her |their |full )?permission|the ok|the okay|the go ahead)|" +
                    "(?:he|she|they|sam) (?:said|told me) i could (?:speak|answer|decide)|with (?:his|her|their) permission|" +
                    "(?:i'm|im|i am) (?:authorized|authorised|allowed|on the account)|i can (?:speak|answer|decide) for (?:him|her|them)) ", RegexOptions.CultureInvariant))
                    return new(VoiceEvent.Unclear, "answer_unclear");
                if (!Rx.IsMatch(context, " (?:this is sam|i'm sam|it's sam|sam speaking|this is (?:she|he|her|him) speaking|(?:she|he) speaking|permission|authorized|go ahead|i handle|i take care|i can help|i make the decisions|on the account|i can answer) ", RegexOptions.CultureInvariant))
                    return new(VoiceEvent.No, purposeOrWho(clauses) ? "answer_and_purpose" : "answer");
            }
            var credit = CreditScore(prepared, topic);
            string? why = RulesOut(clauses, topic);
            if (why == null && credit is { } cs && cs.High < 650) why = "credit_under_650";
            if (why != null) return new(VoiceEvent.Disqualified, why);
            if (slot == AnswerSlot.PanelOwnership && !indirect && AnswerReading.Leased(w) && !Negated(w, " leased ")) return new(VoiceEvent.No, "answer");

            bool purpose = false, who = false, again = false, confused = false, withheld = false, side = false, greet = false;
            foreach (var c in clauses)
            {
                purpose |= Purpose.IsMatch(c.Words) || PurposeMore.IsMatch(c.Words);
                who |= Who.IsMatch(c.Words) || Robot.IsMatch(c.Words) || WhoMore.IsMatch(c.Words);
                again |= Again.IsMatch(c.Words) || AgainMore.IsMatch(c.Words);
                confused |= Confused.IsMatch(c.Words);
                withheld |= Withheld.IsMatch(c.Words);
                side |= SideTalk.IsMatch(c.Words);
                greet |= Greeting.IsMatch(c.Words);
            }

            // "yes and no", "it's a yes and no": both, so neither
            if (Rx.IsMatch(w, " (?:yes and no|yeah and no|yes or no|kind of yes and no|a yes and a no|both yes and no) ", RegexOptions.CultureInvariant) &&
                Topics.Slot(topic) != AnswerSlot.Dollars) return new(VoiceEvent.Unclear, "mixed_answer");

            // Money questions: the amount said, with "under", "over", ranges and echoes of the question.
            if (Topics.Slot(topic) == AnswerSlot.Dollars || slot == AnswerSlot.Dollars)
            {
                // "are you gonna charge me a hundred dollars?": a question about cost, not the bill
                if (CostAsk.IsMatch(w)) return new(VoiceEvent.Purpose, "answer");
                AnswerTopic mt = topic == AnswerTopic.None ? AnswerTopic.Bill : topic;
                var amount = Amounts(prepared, mt, out bool echo, out bool many);
                if (amount is { Kind: AmountKind.Unrelated }) return new(VoiceEvent.Unclear, "private_or_numeric_turn");
                // "less than one fifty? not at all", "under a hundred nope": a bound said back, then a yes or no to it
                {
                    int qi = prepared.IndexOf('?');
                    string tail = echo && qi >= 0 ? Fix(Boundary.Words(prepared.Substring(qi + 1)), topic) : amount is { Kind: AmountKind.Below or AmountKind.Above } ? AfterLastNumber(w) : "";
                    bool tailNo = NoTail.IsMatch(tail), tailYes = YesTail.IsMatch(tail);
                    if (tailNo || tailYes)
                    {
                        var said = echo && qi >= 0 ? Amounts(prepared.Substring(0, qi), mt, out bool e2, out bool m2) : amount;
                        if (said is { Kind: AmountKind.Below or AmountKind.Above } b)
                        {
                            bool above = b.Kind == AmountKind.Above ^ tailNo;
                            int th = Topics.Threshold(mt);
                            if (above && b.Value >= th) return new(VoiceEvent.Yes, "answer");
                            if (!above && b.Value <= th) return new(VoiceEvent.No, "answer");
                            return new(VoiceEvent.Unclear, "answer_unclear");
                        }
                    }
                }
                if (many) return new(VoiceEvent.Unclear, "mixed_answer");
                if (echo) return new(purpose ? VoiceEvent.Purpose : VoiceEvent.Unclear, purpose ? "answer" : "answer_unclear");
                // "kind of, I'd say one fifty" is an estimate; "over a hundred, kind of" or "I'm not sure" leaves it open
                if (amount.HasValue && (withheld || StrongUnsure.IsMatch(w) || Unsure.IsMatch(AfterLastNumber(w)))) return new(VoiceEvent.Unclear, "hedged_answer");
                if (amount is { } a)
                {
                    int t = Topics.Threshold(topic == AnswerTopic.None ? AnswerTopic.Bill : topic);
                    if (a.Kind == AmountKind.Exact) return new(VoiceEvent.Number, "answer", a.Value);
                    if (a.Kind == AmountKind.Range)
                        return a.Low >= t || a.High < t ? new(VoiceEvent.Number, "answer", (a.Low + a.High) / 2) : new(VoiceEvent.Unclear, "mixed_answer");
                    if (a.Kind == AmountKind.Above) return a.Value >= t ? new(VoiceEvent.Yes, purpose ? "answer_and_purpose" : "answer") : new(VoiceEvent.Unclear, "answer_unclear");
                    if (a.Kind == AmountKind.Below) return a.Value <= t ? new(VoiceEvent.No, purpose ? "answer_and_purpose" : "answer") : new(VoiceEvent.Unclear, "answer_unclear");
                }
            }
            if (topic == AnswerTopic.Credit && credit is { } score)
                return score.Low >= 650 ? new(VoiceEvent.Yes, "answer") : new(VoiceEvent.Unclear, "answer_unclear");

            // The answer: clause by clause, side talk dropped, a correction replacing what came before it.
            Polar answer = Polar.None, bare = Polar.None;
            bool mixedFacts = false, mixedBare = false, hedge = false;
            Polar factAnswer = Polar.None, echoed = Polar.None;
            string echoWords = "";
            bool pastFact = false;
            bool availTalk = false;
            foreach (var c in clauses)
            {
                // "the neighbors have solar", "my sister's with Edison": someone else's, at a question about their own home
                if (topic is not (AnswerTopic.Identity or AnswerTopic.Homeowner or AnswerTopic.LeadAvailable or AnswerTopic.Ownership or AnswerTopic.Shade or AnswerTopic.None) && ThirdPartyClause.IsMatch(c.Words)) continue;
                // "yes honey your shoes are by the door", "no the power's back on sweetie": said to someone in the room
                bool personal = topic is AnswerTopic.Identity or AnswerTopic.LeadAvailable or AnswerTopic.None;
                if (!personal && Vocative.IsMatch(c.Words) && !PossessedVocative.IsMatch(c.Words)) continue;
                if (Avail.IsMatch(c.Words) || SmallTalk.IsMatch(c.Words) || Permission.IsMatch(c.Words))
                {
                    availTalk = true;
                    // "Im not in a hurry", "so no i've got time": about now being a good time, not about the question
                    if (!personal && !HasFact(c.Words, topic)) continue;
                }
                if (SideTalk.IsMatch(c.Words) && !HasFact(c.Words, topic) && !StartsWithAnswer(c.Words, out _)) continue;
                bool isFact;
                Polar p = Polarity(c, topic, out isFact);
                // "behind on our bills? no": an echo of the question carries no answer, and a bare yes or no after it answers the echo
                if (c.Asked && !c.Correction && isFact && HasFact(c.Words, topic) && p is Polar.Yes or Polar.No) { echoed = p; echoWords = c.Words; continue; }
                if (echoed != Polar.None && !isFact && p is Polar.Yes or Polar.No) { p = p == Polar.Yes ? echoed : echoed == Polar.Yes ? Polar.No : Polar.Yes; isFact = true; }
                if (p != Polar.None) echoed = Polar.None;
                if (p == Polar.None) continue;
                if (c.Correction && (factAnswer != Polar.None || bare != Polar.None)) { factAnswer = Polar.None; bare = Polar.None; mixedFacts = mixedBare = false; hedge = false; }
                // "we had SMUD at our old house", "we were behind last year, we're caught up now": the present decides over the past
                bool past = PastClause.IsMatch(c.Words) && PastWhen.IsMatch(c.Words);
                if (isFact && factAnswer != Polar.None && factAnswer != p && (past || pastFact)) { if (!past) { factAnswer = p; pastFact = false; } continue; }
                if (isFact) pastFact = past;
                if (p == Polar.Unsure) { hedge = true; continue; }
                if (isFact) { if (factAnswer != Polar.None && factAnswer != p) mixedFacts = true; factAnswer = p; }
                else { if (bare != Polar.None && bare != p) mixedBare = true; bare = p; }
            }
            // "This is Sam?", "we own it?": a rising tone on the only answer is still the answer; "do we rent?" alone asks back
            if (echoed != Polar.None && factAnswer == Polar.None && bare == Polar.None && !hedge && !AskBack.IsMatch(echoWords)) factAnswer = echoed;
            if (mixedFacts) return new(VoiceEvent.Unclear, "mixed_answer");
            // "yep ... fire away", "nah, not too bad yourself", "no I'm not busy": a bare yes or no that answers "is now a good time?"
            // or "how are you?", not the question asked
            if (availTalk && factAnswer == Polar.None && !Any(clauses, c => HasFact(c.Words, topic)) && topic is not (AnswerTopic.Identity or AnswerTopic.LeadAvailable or AnswerTopic.None))
                return new(VoiceEvent.Unclear, "answer_unclear");
            answer = factAnswer != Polar.None ? factAnswer : bare;
            if (factAnswer == Polar.None && mixedBare) answer = YeahNo(w);
            if (answer is Polar.Yes or Polar.No)
            {
                if (hedge || withheld || confused) return new(VoiceEvent.Unclear, "hedged_answer");
                if (Topics.Slot(topic) == AnswerSlot.Dollars && answer == Polar.No && topic == AnswerTopic.BillOver100) return new(VoiceEvent.No, "answer");
                return new(answer == Polar.Yes ? VoiceEvent.Yes : VoiceEvent.No, purpose || who ? "answer_and_purpose" : "answer");
            }
            if (answer == Polar.None && (mixedBare)) return new(VoiceEvent.Unclear, "mixed_answer");
            if (purpose) return new(VoiceEvent.Purpose, "answer");
            if (who) return new(VoiceEvent.IdentityQuestion, "answer");
            if (again) return new(VoiceEvent.Repeat, "answer");
            if (withheld || confused) return new(VoiceEvent.Unclear, "answer_unclear");
            if (hedge) return new(VoiceEvent.Unclear, "hedged_answer");
            if (side) return new(VoiceEvent.Unclear, "answer_unclear");
            if (AnswerReading.GreetingOnly(w) || greet && w.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length <= 4) return new(VoiceEvent.Unclear, "greeting_only");
            if (topic != AnswerTopic.None && robot) return new(VoiceEvent.IdentityQuestion, "answer");
            return null;
        }

        static readonly Regex NoTail = R("^ (?:(?:so|uh|um|oh|well|like|honestly) )*(?:no|nope|nah|not at all|not really|no way|definitely not|not even close|hell no|heck no)(?: (?:no|nope|not at all|not even close|way))? $");
        static readonly Regex YesTail = R("^ (?:(?:so|uh|um|oh|well|like|honestly) )*(?:yes|yeah|yep|yup|correct|right|exactly|definitely|for sure|absolutely|that's right)(?: (?:it is|definitely|for sure|yes))? $");
        static readonly Regex CostAsk = R(" (?:charge (?:me|us)|going to cost|gonna cost|is (?:it|this|that) going to (?:cost|be)|is (?:it|this) gonna (?:cost|be)|will (?:it|this) cost|would (?:it|this) cost|how much (?:is|does|will|would) (?:it|this|that)|cost me|cost us|do i (?:have to )?pay|do we (?:have to )?pay|what's the catch) ");

        static bool purposeOrWho(List<Clause> clauses)
        {
            foreach (var c in clauses) if (Purpose.IsMatch(c.Words) || Who.IsMatch(c.Words)) return true;
            return false;
        }

        static readonly Regex StrongUnsure = R(" (?:i'd be guessing|be guessing|just a guess|have to find out|have to dig|not sure|unsure|don't know|do not know|no idea|no clue|not certain|have to check|need to check|not a hundred percent|not positive|couldn't tell you|can't remember|don't remember|i forget) ");

        static string AfterLastNumber(string w)
        {
            string[] t = w.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            int last = -1;
            for (int i = 0; i < t.Length; i++) if (NumberWord(t[i]) || t[i] is "hundred" or "thousand" or "grand") last = i;
            return last < 0 ? w : " " + string.Join(' ', t, last + 1, t.Length - last - 1) + " ";
        }

        static int Count(List<Clause> clauses, Func<Clause, bool> f) { int n = 0; foreach (var c in clauses) if (f(c)) n++; return n; }
        static bool Any(List<Clause> clauses, Func<Clause, bool> f) => Count(clauses, f) > 0;
        static bool Has(string words, string phrase) => words.Contains(" " + phrase + " ", StringComparison.Ordinal);

        static bool Requested(string words) =>
            PersonWant.IsMatch(words) || Has(words, "customer service") || Has(words, "a human") || Has(words, "an operator") ||
            Has(words, "supervisor") || Has(words, "manager") || Has(words, "whoever is in charge");

        static bool ProductOnly(string words) =>
            Rx.IsMatch(words, " not interested in (?:a |the |any |more |another |a new |)(?:battery|batteries|electric cars?|an? ev|evs|cars?|more panels|panels yet|selling|moving|refinancing|roof|a new roof|roofing) ", RegexOptions.CultureInvariant) &&
            !Rx.IsMatch(words.Replace(" not interested in ", " ", StringComparison.Ordinal), " not interested ", RegexOptions.CultureInvariant);

        static Polar YeahNo(string w)
        {
            string s = " " + w.Trim() + " ";
            foreach (string o in new[] { " so ", " well ", " oh ", " okay ", " um ", " uh " }) if (s.StartsWith(o, StringComparison.Ordinal)) s = " " + s.Substring(o.Length);
            if (s.StartsWith(" yeah no ", StringComparison.Ordinal) || s.StartsWith(" yes no ", StringComparison.Ordinal)) return Polar.No;
            if (s.StartsWith(" no yeah ", StringComparison.Ordinal) || s.StartsWith(" no yes ", StringComparison.Ordinal)) return Polar.Yes;
            return Polar.None;
        }

        static bool Renter(List<Clause> clauses, string w)
        {
            var said = new System.Text.StringBuilder(" ");
            foreach (var c in clauses)
            {
                if (c.Asked && AskBack.IsMatch(c.Words)) continue; // "do we rent?" asks back
                said.Append(c.Words.Trim()).Append(' ');
                if (RenterCue.IsMatch(c.Words) && !OwnerCue.IsMatch(c.Words) && !Rx.IsMatch(c.Words, " (?:rent out|renting out|rent it out|rent them|renting them) ", RegexOptions.CultureInvariant))
                    return true;
            }
            string sw = said.ToString();
            return sw.Trim().Length > 0 && !OwnerCue.IsMatch(sw) && AnswerReading.NotOwner(sw);
        }

        // A fact that rules the caller out, said about themselves, now, and not denied: "my credit is low", "we're behind on PG&E".
        // "my brother's credit is bad", "my neighbor got a shutoff notice", "my sister's with Edison": someone else's, not theirs
        static readonly Regex ThirdPartyClause = R("^ (?:(?:so|well|um|uh|oh|like|and|but|also|plus|though|yeah|ya|i mean|honestly|anyway|crazy) )*(?:my |our |his |her |their |the |a )?(?:next door )?" +
            "(?:ex|ex wife|ex husband|ex's|brother|sister|mom|mother|dad|father|son|daughter|neighbor|neighbors|friend|friends|cousin|uncle|aunt|parents|roommate|tenant|tenants|in laws|in-laws|coworker|co-worker|" +
            "boss|buddy|grandma|grandpa|sister in law|brother in law|mother in law|father in law|kid|kids|landlord|niece|nephew|best friend|family)(?:'s|s)? ");

        static string? RulesOut(List<Clause> clauses, AnswerTopic topic)
        {
            for (int i = 0; i < clauses.Count; i++)
            {
                if (clauses[i].Asked && AskBack.IsMatch(clauses[i].Words)) continue;
                if (ThirdPartyClause.IsMatch(clauses[i].Words)) continue;
                string c = clauses[i].Words;
                foreach (var (re, why) in new[] { (LowCredit, "credit_under_650"), (Behind, "bills_behind"), (OtherUtility, "no_utility") })
                {
                    Match m = re.Match(c);
                    if (!m.Success) continue;
                    if (why == "no_utility" && topic == AnswerTopic.Ownership && Rx.IsMatch(c, " (?:from|by|with|through) (?:another|a different) company ", RegexOptions.CultureInvariant)) continue;
                    if (why == "no_utility" && topic is not (AnswerTopic.Utility or AnswerTopic.None) && Rx.IsMatch(c, " (?:switched (?:to|from)|different company|another company) ", RegexOptions.CultureInvariant) &&
                        !Rx.IsMatch(c, " (?:electric|power|energy|utility|pge|smud|provider) ", RegexOptions.CultureInvariant)) continue;
                    if (why == "bills_behind" && Rx.IsMatch(c, " (?:haven't|havent|have not|never|hasn't|has not) (?:ever |once |even )?(?:paid|been|gone|paid a bill) (?:late|behind|past due) ", RegexOptions.CultureInvariant)) continue;
                    if (why == "bills_behind" && Rx.IsMatch(c, " behind (?:the|our|my|a|that|this) (?:house|home|garage|yard|tree|fence|roof|building|barn) ", RegexOptions.CultureInvariant)) continue;
                    string before = c.Substring(0, m.Index + 1);
                    if (!Rx.IsMatch(m.Value, "^ (?:my|our|me|i|we|we're|i'm|i've|we've) ", RegexOptions.CultureInvariant) && FactNegated(before, m.Value)) continue;
                    if (Rx.IsMatch(before, " (?:not|never|no longer|aren't|isn't|weren't|wasn't|haven't|hasn't|havent|hadn't|didn't|didnt|don't|dont) (?:really |ever |even |once )?(?:had |have |been |got |gotten |paid |gone )?$", RegexOptions.CultureInvariant)) continue;
                    string near = string.Join(' ', before.Split(' ', StringSplitOptions.RemoveEmptyEntries)[^Math.Min(5, before.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length)..]);
                    if (OtherPerson.IsMatch(" " + near + " ") && !Rx.IsMatch(" " + near + " ", " (?:my|our|we|i) ", RegexOptions.CultureInvariant)) continue;
                    if (PastOnly.IsMatch(c)) continue;
                    // "we had SMUD at our old house", "we were behind last year, but we're caught up now": the past, not today
                    if (PastClause.IsMatch(c) && (PastWhen.IsMatch(c) || i + 1 < clauses.Count && NowFixed.IsMatch(clauses[i + 1].Words))) continue;
                    // an echo of the question answered right after: "bad credit? no, it's fine"
                    if (clauses[i].Asked && i + 1 < clauses.Count && Rx.IsMatch(clauses[i + 1].Words, "^ (?:no|nope|nah|not at all|never) ", RegexOptions.CultureInvariant)) continue;
                    if (i + 1 < clauses.Count && Rx.IsMatch(clauses[i + 1].Words, "^ (?:but )?(?:that's|that is|that was) (?:him|her|them|my|not|in the past|years ago|old|fixed|over) ", RegexOptions.CultureInvariant)) continue;
                    if (why == "credit_under_650" && topic == AnswerTopic.Credit && Rx.IsMatch(c, " (?:not|isn't|wasn't|never) (?:that |too |very |so )?(?:low|bad|poor) ", RegexOptions.CultureInvariant)) continue;
                    return why;
                }
            }
            return null;
        }

        // "we're not behind", "never been past due", "I don't have bad credit", "no bad credit": a negator right before the fact
        static bool FactNegated(string before, string fact)
        {
            string[] t = before.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            static bool Neg(string x) => x is "not" or "never" or "no" or "isn't" or "aren't" or "wasn't" or "weren't" or "don't" or "doesn't" or "didn't" or "haven't" or "hasn't" or "ain't" or "nothing" or "without";
            if (t.Length >= 1 && Neg(t[^1])) return !(t[^1] == "no" && !Determinable.IsMatch(fact) && !Rx.IsMatch(fact, "^ (?:credit|bad|low|poor|late|missed|behind|past|overdue|debt) ", RegexOptions.CultureInvariant));
            if (t.Length >= 2 && Neg(t[^2]) && t[^1] is "have" or "been" or "really" or "that" or "too" or "so" or "ever" or "even" or "got" or "gotten" or "any" or "very" or "currently" or "at" or "with") return true;
            if (t.Length >= 3 && Neg(t[^3]) && t[^2] is "have" or "got" && t[^1] is "any" or "a" or "that" or "no") return true;
            return false;
        }

        static bool Negated(string words, string phrase)
        {
            int at = words.IndexOf(phrase, StringComparison.Ordinal);
            return at > 0 && Negators.IsMatch(words.Substring(0, at + 1));
        }

        static bool HasFact(string words, AnswerTopic topic) =>
            Facts.TryGetValue(topic, out var f) && (f.yes.IsMatch(words) || f.no.IsMatch(words));

        static bool StartsWithAnswer(string words, out Polar p)
        {
            p = Polar.None;
            string s = WithoutOpeners(words);
            foreach (string h in YesHeads) if (s.StartsWith(" " + h + " ", StringComparison.Ordinal)) { p = Polar.Yes; return true; }
            foreach (string h in NoHeads) if (s.StartsWith(" " + h + " ", StringComparison.Ordinal)) { p = Polar.No; return true; }
            return false;
        }

        static readonly string[] OpenerWords = { "oh", "ah", "well", "so", "okay", "hi", "hello", "hey", "hmm", "huh", "mm", "um", "uh", "and", "like", "look", "listen", "honestly", "i mean", "you know", "um well", "oh well",
            "unfortunately", "sadly", "fortunately", "luckily", "actually", "i'm sorry", "i am sorry", "sorry", "i'm afraid", "excuse me", "but", "then", "see", "right so", "alright", "all right then", "okay so" };
        static string WithoutOpeners(string words)
        {
            string s = words;
            for (bool cut = true; cut;)
            {
                cut = false;
                foreach (string o in OpenerWords)
                    if (s.StartsWith(" " + o + " ", StringComparison.Ordinal) && s.Length > o.Length + 2) { s = s.Substring(o.Length + 1); cut = true; }
            }
            return s;
        }

        static Polar Polarity(Clause c, AnswerTopic topic) => Polarity(c, topic, out _);

        static readonly Regex Vocative = R(" (?:sweetie|sweetheart|honey|babe|baby|bud|buddy|kiddo|darling|sweetpea|pumpkin|sweetiepie|love|mister|missy|dear) |(?: put| close| go| get| ask| leave| take| bring| don't| stop| come) .* (?:mom|dad|bella|max) $| (?:mom|dad) (?:mom )?the |^ (?:(?:oh|so|well|um|uh) )*(?:no|nope|nah|yes|yeah|yep|ok|okay)(?: no| yes| yeah)? (?:mom|dad|mama|papa|kids|grandma|grandpa) | (?:mom|dad|mama) $");
        static readonly Regex PossessedVocative = R(" (?:my|your|his|her|our|the|a|their|in|i|oh|this is|it's|i'm) (?:mom|dad|mama|kids|grandma|grandpa|sweetie|sweetheart|honey|babe|baby|bud|buddy|kiddo|darling|sweetpea|pumpkin|love|mister|missy|dear) ");
        static readonly Regex Avail = R(" (?:good time|bad time|got a (?:minute|sec|second)|have a (?:minute|sec|second)|(?:i've|i have|i) got (?:a |a few )?(?:minute|minutes|sec|second|few)|not busy|not bothering|not in a hurry|" +
            "(?:i've|ive|we've|weve) got (?:a few minutes|a couple minutes|time|a minute|some time|a sec|a second|a moment)|spare (?:a|some|a few) (?:minute|minutes|moment|sec|second|time)|now's good|now is good|(?:i'm|i am|im) free|(?:i|we) (?:have|got|'ve got|ve got|have got) (?:a few minutes|a couple minutes|time|a minute|some time|a sec|a second|a moment)|you can ask|ask me|ask away|i'm alright|i am alright|hanging in there|and you|and yourself|" +
            "go on|this works|now works|now is fine|now's fine|now is good|i'm good|i am good|doing (?:good|well|alright|all right|fine|okay|ok|great)|not too bad|not bad|pretty good|i'm alright|i'm all right|i'm fine|i am fine|good how are you|you're fine|it's fine go) ");
        static readonly Regex SmallTalk = R(" (?:can't complain|cannot complain|no complaints|how about yourself|how about you|and yourself|and you|how are you|how're you|doing good|doing well|doing great|doing fine|not bad|pretty good thanks|good thanks|fine thanks|good and you) ");
        static readonly Regex Permission = R(" (?:ask away|fire away|go ahead|shoot|go for it|what's the question|what is the question|what do you want to know|what do you need to know|what else|next question|okay go|i'm listening) ");
        static readonly Regex SideCommand = R("^ (?:[a-z]+ )?(?:put the|close the|shut the|go back to|ask your|your shoes|it's in the|its in the|they're in the|get your|brush your|feed the|let the dog|get off|get down|put that down|put it down|stop that|stop it|not now|i said|leave it|drop it|go to bed|go to your room|be quiet|cut it out|give that back|don't touch|tell (?:her|him|them)|i'm coming|im coming|coming|just a (?:minute|sec|second|moment)|one (?:sec|second|minute|moment)|hold on|hang on|be right (?:there|out|back)|i'll be right|wait for me|in a minute) ");
        // a no about something the question didn't ask ("we don't have solar" when the bill was asked) says nothing about the question
        static readonly Dictionary<AnswerTopic, string> TopicWords = new()
        {
            [AnswerTopic.Solar] = "solar|panels|panel", [AnswerTopic.Battery] = "battery|batteries|backup", [AnswerTopic.Ev] = "ev|evs|electric car|tesla|car",
            [AnswerTopic.Credit] = "credit|score", [AnswerTopic.Shade] = "tree|trees|shade", [AnswerTopic.Utility] = "pge|pg|utility|provider",
            [AnswerTopic.Bill] = "bill|bills", [AnswerTopic.RoofType] = "roof", [AnswerTopic.Homeowner] = "house|home|own",
        };
        static bool OtherTopic(string s, AnswerTopic topic)
        {
            if (topic == AnswerTopic.None) return false;           // no question to compare with
            foreach (var (t, words) in TopicWords)
            {
                if (t == topic || topic is AnswerTopic.RoofCondition && t == AnswerTopic.RoofType || topic is AnswerTopic.BillOver100 or AnswerTopic.BillsCurrent or AnswerTopic.TrueUp or AnswerTopic.TrueUpAmount && t == AnswerTopic.Bill) continue;
                if (topic is AnswerTopic.Ownership or AnswerTopic.PanelsEnough or AnswerTopic.TrueUp && t == AnswerTopic.Solar) continue;
                if (topic is AnswerTopic.Ownership && t == AnswerTopic.Homeowner) continue;
                if (topic is AnswerTopic.BillsCurrent && t == AnswerTopic.Utility) continue;
                if (Rx.IsMatch(s, " (?:" + words + ") ", RegexOptions.CultureInvariant)) return true;
            }
            return false;
        }

        // One clause: a fact about the topic ("we lease them", "no leaks") is stronger than a bare "yeah" or "no" in front of it.
        static readonly Regex HedgeLead = R("^ (?:i (?:think|believe|guess|suppose|reckon) so|i (?:think|believe|guess|suppose|reckon)|probably|pretty sure|i'm pretty sure|i'd say|i would say) ");

        static readonly Regex AsideQuestion = R(" (?:honey|sweetie|babe|baby|dear|hon|mom|dad|kids|buddy) (?:is|are|do|does|did|what|where|when|how|can|could|where's|what's|who|which|have|has|was|were) ");

        static readonly Regex AndYouAre = R("^ (?:(?:so|um|uh|oh|okay|ok|well|sorry|alright) )*and (?:this|you|who) (?:is|are|might you be)(?: (?:who|with|calling))?(?: (?:from|who))? $");
        static Polar Polarity(Clause c, AnswerTopic topic, out bool fact)
        {
            fact = false;
            if (AndYouAre.IsMatch(c.Words)) return Polar.None;
            if (AsideQuestion.IsMatch(c.Words)) return Polar.None;
            string s = WithoutOpeners(topic == AnswerTopic.LeadAvailable ? c.Words : SideTalk.Replace(c.Words, " "));
            s = " " + string.Join(' ', s.Split(' ', StringSplitOptions.RemoveEmptyEntries)) + " ";
            if (Withheld.IsMatch(s) || Confused.IsMatch(s)) return Polar.None;
            Facts.TryGetValue(topic, out var tf);
            bool topical = tf.yes != null && (tf.yes.IsMatch(s) || tf.no.IsMatch(s));
            // "no complaints, how about yourself", "alright ask away", "no, put that down": not an answer to the question
            if (!topical && (SmallTalk.IsMatch(s) || Permission.IsMatch(s))) return Polar.None;
            string s0 = " " + string.Join(' ', WithoutOpeners(c.Words).Split(' ', StringSplitOptions.RemoveEmptyEntries)) + " ";
            if (!topical && Rx.IsMatch(s0, "^ (?:(?:yes|yeah|yea|yep|ya|no|nope|nah|okay|ok|so|well|oh) )+", RegexOptions.CultureInvariant) &&
                SideCommand.IsMatch(Rx.Replace(s0, "^ (?:(?:yes|yeah|yea|yep|ya|no|nope|nah|okay|ok|so|well|oh) )+", " ", RegexOptions.CultureInvariant))) return Polar.None;
            // "the homeowner, no, not really": the question's own words said back, then the answer to them
            if (tf.yes != null)
            {
                Match e = Rx.Match(s, "^ (?:the |a |an |my |our )?([a-z&']+(?: [a-z&']+)??) (no|nope|nah|not really|yes|yeah|yep|yup)(?: |$)", RegexOptions.CultureInvariant);
                if (e.Success)
                {
                    string said = " " + e.Groups[1].Value + " ";
                    Match ey = tf.yes.Match(said), en = tf.no.Match(said);
                    Polar ep = ey.Success && ey.Length >= said.Length - 1 ? Polar.Yes : en.Success && en.Length >= said.Length - 1 ? Polar.No : Polar.None;
                    if (ep != Polar.None && said.Trim().Split(' ').Length <= 2)
                    {
                        bool saidYes = e.Groups[2].Value is "yes" or "yeah" or "yep" or "yup";
                        fact = true;
                        return saidYes ? ep : ep == Polar.Yes ? Polar.No : Polar.Yes;
                    }
                }
            }
            if (StrongNot.IsMatch(s) && !Rx.IsMatch(s, " not (?:a hundred|one hundred|100|a 100) (?:percent|%)| not (?:totally |entirely |completely |really |quite )?(?:sure|certain|positive) ", RegexOptions.CultureInvariant)) { fact = true; return Polar.No; }
            bool unsure = Unsure.IsMatch(s);
            if (Rx.IsMatch(s, "^ (?:i|we) (?:don't|do not) know ", RegexOptions.CultureInvariant)) return Polar.Unsure;
            Facts.TryGetValue(topic, out var f);

            // "I think so, it's under that": a soft lead in front of a fact is a hedge on the fact, which decides
            Match lead = HedgeLead.Match(s);
            if (lead.Success && f.yes != null)
            {
                string rest = " " + s.Substring(lead.Length);
                Polar p = TopicFact(rest, f.yes, f.no);
                if (p != Polar.None) { fact = true; return unsure ? Polar.Unsure : p; }
            }

            // an idiom at the front decides before its first word does: "no doubt", "absolutely not", "of course", "no question"
            Match yi = YesIdiom.Match(s), ni = NoIdiom.Match(s);
            if (ni.Success && ni.Index == 0) { fact = true; return unsure ? Polar.Unsure : Polar.No; }
            if (yi.Success && yi.Index == 0) { fact = true; return unsure ? Polar.Unsure : Polar.Yes; }

            // strip leading yes and no words; "no" right before a topic word is a determiner ("no leaks"), not an answer
            Polar head = Polar.None;
            for (bool cut = true; cut;)
            {
                cut = false;
                foreach (string h in YesHeads)
                    if (s.StartsWith(" " + h + " ", StringComparison.Ordinal)) { head = Polar.Yes; s = s.Substring(h.Length + 1); cut = true; break; }
                if (cut) continue;
                foreach (string h in NoHeads)
                    if (s.StartsWith(" " + h + " ", StringComparison.Ordinal))
                    {
                        if (h == "no" && f.yes != null && s.Length > 4 && (f.yes.Match(s).Index == 3 || f.no.Match(s).Index == 3) && Rx.IsMatch(s, "^ no [a-z]", RegexOptions.CultureInvariant)
                            && !Rx.IsMatch(s, "^ no (?:i|we|it|they|there|that|he|she|you|this|it's|they're|we're|i'm|its|theyre|were|im|sir|ma'am|thanks|thank|way|no|not|nope|my|our) ", RegexOptions.CultureInvariant))
                            break;
                        if (h != "no" && h.StartsWith("not", StringComparison.Ordinal) && f.yes != null && s.Length > h.Length + 3)
                        {
                            string after = " " + s.Substring(h.Length + 2);
                            Match fy = f.yes.Match(after);
                            if (fy.Success && fy.Index == 0) break;          // "not really caught up": the negator belongs to the fact
                        }
                        head = Polar.No; s = s.Substring(h.Length + 1); cut = true; break;
                    }
                if (!cut) { string t = WithoutOpeners(s); if (t != s) { s = t; cut = true; } }
                if (!cut)
                {
                    string best = "";
                    foreach (string h in Corrections) if (h.Length > best.Length && s.StartsWith(" " + h + " ", StringComparison.Ordinal)) best = h;
                    if (best.Length > 0) { s = s.Substring(best.Length + 1); cut = true; }
                }
            }
            if (s.Trim().Length == 0) return unsure ? Polar.Unsure : head;
            if (Again.IsMatch(s) || Purpose.IsMatch(s) || Who.IsMatch(s) || Robot.IsMatch(s) || Confused.IsMatch(s) || PersonAsk.IsMatch(s) || IsLater(s) && topic != AnswerTopic.LeadAvailable) return head;

            Match yi2 = YesIdiom.Match(s), ni2 = NoIdiom.Match(s);
            if (ni2.Success && ni2.Index == 0) { fact = true; return unsure && !Rx.IsMatch(s, " (?:probably not|i don't think so|i doubt it|doubt it) ", RegexOptions.CultureInvariant) ? Polar.Unsure : Polar.No; }
            if (yi2.Success && yi2.Index == 0) { fact = true; return unsure ? Polar.Unsure : Polar.Yes; }
            if (f.yes != null)
            {
                Polar p = TopicFact(s, f.yes, f.no);
                // "no, we passed on solar", "no, we got quotes for panels": a no with the topic only named is not a yes
                if (p == Polar.Yes && head == Polar.No && TopicWords.TryGetValue(topic, out string? nouns)
                    && Rx.IsMatch(f.yes.Match(s).Value.Trim(), "^(?:" + nouns + ")$", RegexOptions.CultureInvariant))
                    return Rx.IsMatch(s, " (?:passed on|pass on|said no to|declined|turned down|decided against|thought about|think about|thinking about|looked at|looked into|looking at|looking into|got (?:a |some )?quotes?|getting quotes?|considered|considering|not ready|interested in|don't want|do not want|talked about|wanted) ", RegexOptions.CultureInvariant)
                        ? Polar.No : Polar.Unsure;
                if (p != Polar.None) { fact = true; return unsure ? Polar.Unsure : p; }
            }
            if (ni2.Success) { fact = true; return unsure && !Rx.IsMatch(s, " (?:probably not|i don't think so|i doubt it|doubt it) ", RegexOptions.CultureInvariant) ? Polar.Unsure : Polar.No; }
            if (yi2.Success && !NegatedBefore(s, yi2.Index)) { fact = true; return unsure ? Polar.Unsure : Polar.Yes; }
            if (unsure) return Polar.Unsure;

            // "there's a small one", "there is some": something exists, which answers "do you have", "are there"
            if (Rx.IsMatch(s, "^ (?:i think |i guess |well )?there(?: is|'s| are) (?:a|an|some|one|two|a few|a couple) ", RegexOptions.CultureInvariant))
            {
                if (head != Polar.None && head != Polar.Yes) return head;
                fact = true;
                return Polar.Yes;
            }

            // "we do", "it is", "they're not", "I don't": short echoes of the question. A longer clause ("it is a three bedroom") is extra talk.
            Match aux = Aux.Match(s);
            if (aux.Success && aux.Index <= 6 && OtherTopic(s, topic)) return head;
            if (aux.Success && aux.Index <= 6)
            {
                string after = s.Substring(aux.Index + aux.Length - 1);
                int more = after.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;
                bool neg = Rx.IsMatch(aux.Value, " (?:not|n't) ", RegexOptions.CultureInvariant) || after.StartsWith(" not ", StringComparison.Ordinal);
                if (Rx.IsMatch(after, "^ (?:pretty |so |very |quite |really |totally |)?(?:sure|certain|positive|sorry|afraid|good|fine|okay|ok|here|there|listening|calling|asking|busy|driving|working|eating|kidding|joking|not sure) ", RegexOptions.CultureInvariant))
                    return head;
                if (neg ? more <= 4 : more == 0 || more == 1 && after.Trim() is "it" or "one" or "them" or "that" or "so" or "too" or "yes" or "indeed" ||
                    Rx.IsMatch(after, "^ (?:have|has|got|own|owns)(?: (?:it|them|those|one|em|that|some|those things|a system))? $", RegexOptions.CultureInvariant))
                {
                    Polar p = neg ? Polar.No : Polar.Yes;
                    if (head != Polar.None && head != p) return head;
                    fact = head == Polar.None;
                    return p;
                }
                return head;
            }
            if (Rx.IsMatch(s, "^ (?:i|we|it|they|there|that|he|she|this)(?:'re|'s|'m)? (?:not|never) ", RegexOptions.CultureInvariant) ||
                Rx.IsMatch(s, "^ (?:i|we|it|they|there|that|he|she|this) (?:don't|doesn't|didn't|isn't|aren't|wasn't|weren't|haven't|hasn't|can't|won't|never) ", RegexOptions.CultureInvariant) ||
                Rx.IsMatch(s, "^ (?:it's|they're|we're|i'm|that's|there's|its|theyre|were|im|thats|theres) (?:not|never) ", RegexOptions.CultureInvariant))
            {
                if (s.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length <= 6 && !OtherTopic(s, topic)) { fact = head == Polar.None; return Polar.No; }
            }
            return head;
        }

        // A negator in the three words right before a phrase: "it's not in good shape", "we're not behind", "no leaks".
        static readonly Regex Determinable = R("^ (?:leak|leaks|leaking|problems?|issues?|damage|repairs?|trees?|shade|shadow|shadows|debt|late|missed|bad|low|poor|panels?|battery|batteries|ev|evs|electric|solar|bill|bills|true up|idea|complaints|money|payments?|credit|cracks?|missing|holes?|moss|sun|sunlight|way|lease|loan|ppa|company|contract) ");

        static bool NegatedBefore(string s, int at)
        {
            string phrase = s.Substring(Math.Min(at, s.Length));
            string[] t = s.Substring(0, Math.Min(at + 1, s.Length)).Split(' ', StringSplitOptions.RemoveEmptyEntries);
            for (int k = t.Length - 1; k >= Math.Max(0, t.Length - 3); k--)
            {
                string x = t[k];
                if (x == "no") return k == t.Length - 1 && Determinable.IsMatch(phrase);   // "no leaks" (a determiner), not "no, wrong number"
                if (x is "not" or "never" or "isn't" or "aren't" or "wasn't" or "weren't" or "don't" or "doesn't" or "didn't" or "haven't" or "hasn't" or "can't" or "won't" or "without" or "nothing" or "none" or "hardly" or "barely" or "wouldn't" or "couldn't" or "ain't")
                    return true;
                if (x is "but" or "and" or "yes" or "yeah" or "i" or "we" or "my" or "our" or "it" or "they" or "i'm" or "we're" or "it's" or "they're" or "he's" or "she's" or "sam" or "here") return false;
            }
            return false;
        }

        static Polar TopicFact(string s, Regex yes, Regex no)
        {
            Match y = yes.Match(s), n = no.Match(s);
            Polar py = Polar.None, pn = Polar.None;
            if (y.Success) py = Rx.IsMatch(y.Value, "^ (?:not|don't|do not|never) ", RegexOptions.CultureInvariant) ? Polar.Yes      // "not a rental": a yes said with its own negator
                : NegatedBefore(s, y.Index) || Rx.IsMatch(y.Value, " (?:not|no) ", RegexOptions.CultureInvariant) ? Polar.No : Polar.Yes;
            // a no-phrase that holds its own negator ("not enough", "don't need") is taken as said
            if (n.Success) pn = !Rx.IsMatch(n.Value, "^ (?:not|no|don't|do not|never|nothing|haven't|none) ", RegexOptions.CultureInvariant) && NegatedBefore(s, n.Index) &&
                !(s.Substring(0, n.Index + 1).EndsWith(" no ", StringComparison.Ordinal) && !Determinable.IsMatch(n.Value)) &&
                !Rx.IsMatch(s.Substring(0, n.Index + 1), " (?:nope|nah|not at all|not really|afraid not|i'm afraid not|absolutely not|definitely not|of course not|not quite|negative) $", RegexOptions.CultureInvariant) ? Polar.Yes : Polar.No;
            if (py != Polar.None && pn != Polar.None)
            {
                // the longer, later match is the more specific one ("they don't make enough" over "enough")
                if (n.Index <= y.Index && n.Index + n.Length >= y.Index + y.Length) return pn;
                if (y.Index <= n.Index && y.Index + y.Length >= n.Index + n.Length) return py;
                return py == pn ? py : Polar.None;
            }
            return py != Polar.None ? py : pn;
        }

        // ---- amounts
        enum AmountKind { Exact, Range, Above, Below, Unrelated }
        readonly struct Amount
        {
            public readonly AmountKind Kind; public readonly int Value, Low, High;
            public Amount(AmountKind k, int v, int low = 0, int high = 0) { Kind = k; Value = v; Low = low; High = high; }
        }

        static readonly Dictionary<string, int> Numbers = new(StringComparer.Ordinal)
        {
            ["zero"] = 0, ["one"] = 1, ["two"] = 2, ["three"] = 3, ["four"] = 4, ["five"] = 5, ["six"] = 6, ["seven"] = 7, ["eight"] = 8, ["nine"] = 9,
            ["ten"] = 10, ["eleven"] = 11, ["twelve"] = 12, ["thirteen"] = 13, ["fourteen"] = 14, ["fifteen"] = 15, ["sixteen"] = 16, ["seventeen"] = 17,
            ["eighteen"] = 18, ["nineteen"] = 19, ["twenty"] = 20, ["thirty"] = 30, ["forty"] = 40, ["fourty"] = 40, ["fifty"] = 50, ["sixty"] = 60,
            ["seventy"] = 70, ["eighty"] = 80, ["ninety"] = 90
        };
        static readonly Regex Token = new Regex(@"\$|\?|[0-9][0-9,]*(?:\.[0-9]+)?(?:k|s)?|[a-z][a-z'\-]*", RegexOptions.CultureInvariant);
        static readonly HashSet<string> NotMoneyAfter = new(StringComparer.Ordinal)
        {
            "of", "kids", "kid", "children", "people", "years", "year", "yrs", "minutes", "minute", "mins", "min", "seconds", "second", "sec", "secs",
            "moment", "o'clock", "oclock", "am", "pm", "a.m", "p.m", "percent", "%", "panels", "panel", "miles", "feet", "ft", "times", "days", "day",
            "weeks", "week", "hours", "hour", "hrs", "bedrooms", "bedroom", "bed", "kw", "kilowatts", "kilowatt", "kwh", "sq", "square", "cars", "car",
            "dogs", "cats", "grade", "more", "time", "thing", "bath", "baths", "bathroom", "bathrooms", "br", "ba", "brs", "pets", "dog", "cat", "floors", "floor", "rooms", "question", "last", "other", "way", "th", "st", "nd", "rd", "months", "story", "stories", "acres", "degrees", "inches", "credit", "score", "points"
        };
        static readonly HashSet<string> NotMoneyBefore = new(StringComparer.Ordinal)
        {
            "after", "by", "until", "till", "before", "since", "the", "route", "highway", "freeway", "interstate", "i", "exit", "unit", "apartment", "apt",
            "number", "#", "room", "grade", "age", "aged", "credit", "score", "fico", "around"
        };
        static readonly string[] Below = { "under", "less than", "below", "not quite", "almost", "nearly", "just under", "a little under", "a bit under", "not even",
            "not over", "not more than", "no more than", "shy of", "short of", "lower than", "cheaper than", "not much more than", "barely", "not quite at", "not up to", "less then", "lower then", "under like", "not even close to" };
        static readonly string[] Above = { "over", "more than", "above", "at least", "north of", "upwards of", "higher than", "well over", "way over", "easily",
            "a little over", "a bit over", "just over", "more then", "higher then", "over like", "past", "beyond", "not under", "not less than" };
        static readonly string[] AboveAfter = { "or more", "plus", "and up", "or higher", "or so plus", "and change", "something", "ish plus", "at least", "or over" };
        static readonly string[] BelowAfter = { "or less", "or under", "max", "tops", "at most", "or lower", "at the most" };

        static readonly string[] LowerBound = { "not under", "not less than", "no less than", "not below", "never under", "never below", "never less than", "no lower than", "doesn't go under", "never goes under", "never dips below", "doesn't go below", "never drops below",
                "never lower than", "never goes lower than", "never gets below", "never gets under", "never falls below", "doesn't drop below", "never been under", "never been below", "never been less than", "has never been under" };
        static readonly string[] UpperBound = { "not over", "not more than", "no more than", "not above", "never more than", "never over", "never above", "no higher than", "doesn't get to", "does not get to", "never gets to", "never get to",
                "doesn't go over", "never goes over", "doesn't hit", "never hits", "doesn't reach", "never reaches", "at most", "at the most", "max of", "maximum", "tops out at", "up to",
                "never breaks", "doesn't break", "does not break", "never gets past", "doesn't get past", "never goes past", "never goes above", "never exceeds", "doesn't exceed", "never gets above", "never gets over",
                "never passes", "never tops", "maxes out at", "caps out at", "never been over", "never been more than", "has never been over" };
        static readonly Regex AmountBound = new(@" (?:" +
            string.Join('|', Below.Concat(Above).Concat(LowerBound).Concat(UpperBound)) + @") $", RegexOptions.CultureInvariant);

        sealed class Num { public int Value, Start, End; public bool Range; public int RangeHigh; }

        static List<string> Tokens(string prepared, HashSet<int>? breaks = null)
        {
            var list = new List<string>();
            int end = 0;
            foreach (Match m in Token.Matches(prepared.ToLowerInvariant().Replace("’", "'", StringComparison.Ordinal)))
            {
                if (breaks != null && Breaks.IsMatch(prepared.AsSpan(end, m.Index - end))) breaks.Add(list.Count);
                end = m.Index + m.Length - (m.Value.EndsWith(',') ? 1 : 0);
                string x = m.Value.Trim('-', '\'');
                if (x is "uh" or "um" or "er" or "erm" or "like" or "so" || list.Count > 0 && list[^1] == x) continue;
                if (x == "know" && list.Count > 0 && list[^1] == "you") { list.RemoveAt(list.Count - 1); continue; }
                list.Add(x);
            }
            return list;
        }

        static List<Num> ReadNumbers(List<string> t, AnswerTopic topic)
        {
            var found = new List<Num>();
            for (int i = 0; i < t.Count;)
            {
                int start = i;
                if (!TryNumber(t, ref i, topic, out int value, out bool range, out int high)) { i++; continue; }
                found.Add(new Num { Value = value, Start = start, End = i, Range = range, RangeHigh = high });
            }
            return found;
        }

        static bool IsDigit(string s) => s.Length > 0 && char.IsDigit(s[0]);
        // "one thirty one forty": the second "one" starts the next amount
        static bool TensNext(List<string> t, int k) => k < t.Count && Numbers.TryGetValue(t[k], out int v) && v >= 10;

        // One spoken or written amount starting at t[i]: "one fifty", "a hundred and twenty", "2 hundred", "18 hundred", "3k", "$1.60" (one sixty), "700s".
        static bool TryNumber(List<string> t, ref int i, AnswerTopic topic, out int value, out bool range, out int high)
        {
            value = 0; range = false; high = 0;
            int j = i;
            string w = t[j];
            if (w == "$" && j + 1 < t.Count && IsDigit(t[j + 1])) { j++; w = t[j]; }
            if (IsDigit(w))
            {
                string d = w.Replace(",", "", StringComparison.Ordinal);
                bool k = d.EndsWith("k", StringComparison.Ordinal), plural = d.EndsWith("s", StringComparison.Ordinal);
                if (k || plural) d = d.Substring(0, d.Length - 1);
                if (!decimal.TryParse(d, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out decimal v) || v > 100000) return false;
                int dot = d.IndexOf('.');
                if (dot >= 0 && !k && v < 10 && d.Length - dot - 1 == 2 && (Topics.Slot(topic) == AnswerSlot.Dollars) && !(j + 1 < t.Count && t[j + 1] is "k" or "grand" or "thousand"))
                    v = Math.Floor(v) * 100 + (v - Math.Floor(v)) * 100;            // "$1.60" written for "one sixty"
                j++;
                if (k) v *= 1000;
                else if (j < t.Count && t[j] is "k" or "grand" or "thousand") { v *= 1000; j++; }
                else if (j < t.Count && t[j] is "hundred" or "hundreds") { range = t[j] == "hundreds"; v *= 100; j++; }
                else if (v is >= 1 and <= 9 && dot < 0 && j < t.Count && IsDigit(t[j]) && t[j].Length == 2 && int.TryParse(t[j], out int two)) { v = v * 100 + two; j++; }
                if (plural) range = true;
                value = (int)Math.Round(v);
                if (range) high = value + (value >= 1000 ? 999 : value >= 100 ? 99 : 9);
                i = j;
                return true;
            }
            int a;
            if (w is "a" && j + 2 < t.Count && t[j + 1] is "couple" or "few" && t[j + 2] is "hundred" or "thousand" or "grand") { j++; w = t[j]; }
            if (w is "couple" or "few" && j + 1 < t.Count && t[j + 1] is "hundred" or "thousand" or "grand") { a = w == "couple" ? 2 : 3; j++; }
            else if (w is "a" or "an" && j + 1 < t.Count && t[j + 1] is "hundred" or "thousand" or "grand") { a = 1; j++; }
            else if (Numbers.TryGetValue(w, out a))
            {
                j++;
                if (a >= 20 && a % 10 == 0 && j < t.Count && Numbers.TryGetValue(t[j], out int u) && u is >= 1 and <= 9 && !TensNext(t, j + 1)) { a += u; j++; }
            }
            else return false;
            if (j < t.Count && t[j] is "hundred" or "hundreds")
            {
                range = t[j] == "hundreds";
                a *= 100; j++;
                if (j + 1 < t.Count && t[j] == "and" && Numbers.ContainsKey(t[j + 1])) j++;
                if (j < t.Count && Numbers.TryGetValue(t[j], out int rest) && rest < 100) { a += rest; j++; if (rest >= 20 && rest % 10 == 0 && j < t.Count && Numbers.TryGetValue(t[j], out int u2) && u2 is >= 1 and <= 9) { a += u2; j++; } }
                if (j < t.Count && t[j] is "thousand" or "grand") { a *= 1000; j++; }
            }
            else if (j < t.Count && t[j] is "thousand" or "grand" or "k")
            {
                a *= 1000; j++;
                if (j + 1 < t.Count && t[j] == "and" && Numbers.ContainsKey(t[j + 1])) j++;
                // "two thousand five hundred", "one thousand eight hundred and fifty"
                if (j < t.Count && Numbers.TryGetValue(t[j], out int h) && h is >= 1 and <= 9 && j + 1 < t.Count && t[j + 1] == "hundred")
                {
                    a += h * 100; j += 2;
                    if (j + 1 < t.Count && t[j] == "and" && Numbers.ContainsKey(t[j + 1])) j++;
                    if (j < t.Count && Numbers.TryGetValue(t[j], out int r2) && r2 < 100) { a += r2; j++; }
                }
                else if (j < t.Count && Numbers.TryGetValue(t[j], out int r3) && r3 < 100 && !(j + 1 < t.Count && t[j + 1] is "hundred" or "thousand")) { a += r3; j++; }
            }
            else if (a is >= 1 and <= 19 && j < t.Count && Numbers.TryGetValue(t[j], out int b) && b >= 10 &&
                     !(j + 1 < t.Count && t[j + 1] is "hundred" or "hundreds" or "thousand"))
            {
                // "one fifty", "two twenty five", "eighteen fifty"
                j++;
                if (b >= 20 && b % 10 == 0 && j < t.Count && Numbers.TryGetValue(t[j], out int u3) && u3 is >= 1 and <= 9 && !TensNext(t, j + 1)) { b += u3; j++; }
                a = a * 100 + b;
            }
            value = a;
            if (range) high = a + 99;
            i = j;
            return true;
        }

        static bool Before(List<string> t, int at, string[] phrases, int within = 4)
        {
            foreach (string p in phrases)
            {
                string[] ws = p.Split(' ');
                for (int back = 0; back <= within - ws.Length; back++)
                {
                    int s = at - back - ws.Length;
                    if (s < 0) continue;
                    bool ok = true;
                    for (int k = 0; k < ws.Length && ok; k++) ok = t[s + k] == ws[k];
                    if (!ok) continue;
                    // nothing but fillers or "like", "about", "a", "$" between
                    bool clear = true;
                    for (int m = s + ws.Length; m < at && clear; m++) clear = t[m] is "like" or "about" or "around" or "a" or "an" or "$" or "uh" or "um" or "maybe" or "probably" or "the" or "even" or "only" or "just";
                    if (clear) return true;
                }
            }
            return false;
        }

        static bool After(List<string> t, int at, string[] phrases)
        {
            foreach (string p in phrases)
            {
                string[] ws = p.Split(' ');
                for (int skip = 0; skip <= 3; skip++)
                {
                    int s = at + skip;
                    if (s + ws.Length > t.Count) continue;
                    bool ok = true;
                    for (int k = 0; k < ws.Length && ok; k++) ok = t[s + k] == ws[k];
                    if (!ok) continue;
                    bool clear = true;
                    for (int m = at; m < s && clear; m++) clear = t[m] is "dollars" or "bucks" or "a" or "month" or "a month" or "per" or "uh" or "um" or "like" or "or" or "so";
                    if (clear) return true;
                }
            }
            return false;
        }

        const string BillSubject = @"(?:bills?|true[ -]?up|electricity|power|electric|pge)";
        static readonly Regex AmountLead = R(
            @"(?:^ | " + BillSubject + @"(?:'s)? | (?:i|we) (?:pay|paid|owe|spend|spent|are paying) | (?:he|she|my wife|my husband) says )" +
            @"(?:(?:hi|oh|ah|well|hmm|mm|ok|okay|yeah|yes|yep|yup|ya|no|nope|nah|negative|sure|sure thing|for sure|absolutely|definitely|exactly|totally|not really|not at all|honestly|sir|ma'am|wait|sorry|actually|i mean|i'd say|as for us|" +
            @"i would say|i think|i guess|i believe|i'?m pretty sure|kind of|on average|usually|typically|now|probably|maybe|luckily|thankfully|unfortunately|sadly|painfully) )*" +
            @"(?:(?:it|ours|mine|that)(?:'s| is| was)? |its |(?:last|this) (?:month|year) |(?:in the )?(?:summer|winter)s? |(?:is|was|be|runs?|averages?|comes?(?: out)? to|came to|costs?|peaks|bottoms out|swings|bounces|actually) )*" +
            @"(?:(?:about|around|approximately|roughly|maybe|probably|usually|always|definitely|just|only|between|somewhere|anywhere from|pretty|closer? to|in the neighborhood of|in|the|upper|high|low|mid|" +
            @"a little|a bit|a hair|a touch|slightly|well|way|not|quite|even|more|less|minimum|maximum|at the very least|\$) )*$");
        static readonly Regex AmountUnits = R(
            @"^(?:(?:dollars?|dolla[sz]?|dolars?|dollers|bucks?|bux|usd|month|monthly|annually|yr|(?:a|per|each|every|this|last|most|on a(?: bad| good)?|in the worst) (?:month|year)s?)(?: |$))+");
        static readonly Regex AmountTail = R(
            @"^(?:for the year|at the end of the year|(?:for|with) (?:the |a )?(?:[0-9,]+|one|two|three|four|five|six) (?:people|of us|kids|square)|" +
            @"(?:in|during) (?:the )?(?:summer|winter)|depending on|(?:for|on) (?:(?:the|my|our) )?" + BillSubject + @"|is what (?:i|we) pay|is the (?:most|least)|" +
            @"i (?:think|believe|guess|wanna say)|i'd say|i'?m pretty sure|probably|maybe|give or take|on average|these days|now|or|ish|even|plus|tops|max|something|some odd|at (?:the (?:very |bare )?)?(?:least|most|minimum|maximum)|" +
            @"oh|no|yes|yeah|nope|huh|lol|for sure|easily|why|what|what's|last time|sorry|there's|we've|we|it's)(?: |$)");

        const string OtherNumberLabel = @"(?:(?:my|our|the|his|her|their) )?(?:(?:lot|unit|flat|(?:p ?o |post office )?box|(?:mile[ -])?marker)(?: number)?|(?:[a-z]+'s )?weight|rent)";
        static readonly Regex OtherNumberPhrase = R(
            @"^(?:" + OtherNumberLabel + @"|(?:[a-z']+ ){1,4}weighs?)(?: (?:is|was|about|around|roughly|approximately|actually))*(?: \?)?$");
        static readonly Regex OtherNumberReference = R(
            @"^(?:(?:and|but|oh|no|sorry|wait|actually|i mean) )*(?:(?:that|it|this|which)(?:'?s| is| was) " +
            @"(?:" + OtherNumberLabel + @"|(?:what|how much) (?:[a-z']+ ){1,4}weighs?|what (?:i|we) pay (?:in|for) rent)|" +
            @"(?:[a-z']+ ){1,4}weighs? (?:that|this|as) much)(?: |$)");

        static bool AmountContext(List<string> t, HashSet<int> breaks, Num amount, int from = 0)
        {
            bool Separator(string token) => token is "?" or "cause" || Array.IndexOf(Joins, token) >= 0;
            int ClauseEnd(int start)
            {
                int end = start;
                while (end < t.Count && (end == start || !breaks.Contains(end)) && !Separator(t[end])) end++;
                return end;
            }
            int left = amount.Start;
            while (left > from && (!breaks.Contains(left) || t[left - 1] is "is" or "was") && !Separator(t[left - 1])) left--;
            string lead = " " + string.Join(' ', t.GetRange(left, amount.Start - left)) + " ";
            if (left != amount.Start && !AmountLead.IsMatch(AmountBound.Replace(lead, " "))) return false;
            if (left > from && (breaks.Contains(left) || t[left - 1] == "?"))
            {
                int previous = left - 1;
                while (previous > from && !breaks.Contains(previous) && !Separator(t[previous - 1])) previous--;
                if (OtherNumberPhrase.IsMatch(string.Join(' ', t.GetRange(previous, amount.Start - previous)))) return false;
            }
            int right = breaks.Contains(amount.End) ? amount.End : ClauseEnd(amount.End);
            string tail = AmountUnits.Replace(string.Join(' ', t.GetRange(amount.End, right - amount.End)), "");
            if (tail.Length != 0 && (!AmountTail.IsMatch(tail) || OtherNumberReference.IsMatch(tail))) return false;
            if (right < t.Count && Separator(t[right])) right++;
            if (right == t.Count) return true;
            return !OtherNumberReference.IsMatch(string.Join(' ', t.GetRange(right, t.Count - right))) &&
                !OtherNumberPhrase.IsMatch(string.Join(' ', t.GetRange(right, ClauseEnd(right) - right)));
        }

        static Amount? Amounts(string prepared, AnswerTopic topic, out bool echo, out bool many)
        {
            echo = false; many = false;
            var breaks = new HashSet<int>();
            var t = Tokens(prepared, breaks);
            var nums = ReadNumbers(t, topic);
            var money = new List<Num>();
            foreach (var n in nums)
            {
                string prev = n.Start > 0 ? t[n.Start - 1] : "", next = n.End < t.Count ? t[n.End] : "";
                string prev2 = n.Start > 1 ? t[n.Start - 2] + " " + prev : prev;
                bool moneyWord = next is "dollars" or "dollar" or "bucks" or "a" && n.End + 1 < t.Count && t[n.End + 1] is "month" || prev == "$" || next is "dollars" or "bucks";
                // at the true-up amount, "1800 a year", "five grand last year" are the yearly amount
                if (topic == AnswerTopic.TrueUpAmount && next is "a" or "per" or "last" or "this" or "every" or "each" or "for" && n.End + 1 < t.Count && t[n.End + 1] is "year" or "yr" or "the") moneyWord = true;
                if (NotMoneyAfter.Contains(next) && !moneyWord) continue;
                if (next == "a" && n.End + 1 < t.Count && t[n.End + 1] is "day" or "week" or "year" && !(moneyWord && topic == AnswerTopic.TrueUpAmount)) continue;
                if (next == "on" && n.End + 2 < t.Count && t[n.End + 1] == "the" && t[n.End + 2] == "way") continue;   // "1 on the way"
                if (NotMoneyBefore.Contains(prev) && !moneyWord && !(prev == "around")) continue;
                if (prev is "at" or "on" && !moneyWord && n.Value <= 12) continue;                         // "at 5", "on the 101"
                if (prev2 is "in the" or "on the" && !moneyWord && n.Value > 100 && n.Value < 1000 && t.Count > n.End && !(next is "range")) continue;
                if (n.Value >= 1900 && n.Value <= 2039 && !moneyWord && prev != "$" && (prev is "in" or "since" or "of" or "from" or "back" || n.Value % 100 != 0)) continue;
                if (n.Value == 0 && !moneyWord) continue;
                if (n.Value == 1 && next is "moment" or "sec" or "second" or "minute") continue;
                if (prev is "the" && n.Value > 99 && !moneyWord) continue;
                if (Rx.IsMatch(string.Join(' ', t.GetRange(Math.Max(0, n.Start - 4), Math.Min(4, n.Start))), @"\b(?:credit|score|fico)\b", RegexOptions.CultureInvariant)) continue;
                if (n.Value == 911 || n.Value == 411) continue;
                money.Add(n);
            }
            // two amounts in a row are a range ("eighty five ninety", "fifteen sixteen hundred", "one forty one forty five", "between 100 and 150")
            if (money.Count == 2)
            {
                var a = money[0]; var b = money[1];
                bool adjacent = b.Start - a.End <= 1 && (b.Start == a.End || t[a.End] is "to" or "or" or "and" or "-" or "maybe");
                if (adjacent)
                {
                    int lo = a.Value, hi = b.Value;
                    if (lo < 100 && hi >= 1000 && hi % 100 == 0 && lo * 100 < hi) lo *= 100;          // "fifteen sixteen hundred"
                    else if (lo < 100 && hi >= 100 && hi % 100 == 0 && lo < 10) lo *= 100;
                    else if (lo < 100 && hi >= 1000 && lo * 100 <= hi) lo *= 100;
                    if (lo > hi) (lo, hi) = (hi, lo);
                    money = new List<Num> { new Num { Value = lo, Start = a.Start, End = b.End, Range = true, RangeHigh = hi } };
                }
            }
            if (money.Count == 0) return null;
            int from = 0;
            if (money.Count > 1)
            {
                string all = " " + string.Join(' ', t) + " ";
                // "one fifty? oh easily, two fifty": the question's amount said back, then the answer
                money.RemoveAll(m => m.End < t.Count && t[m.End] == "?" && m != money[^1]);
                if (money.Count > 1)
                {
                    // "a hundred, no wait, more like two hundred": the last amount after a correction is the answer
                    var last = money[^1];
                    string between = " " + string.Join(' ', t.GetRange(money[^2].End, last.Start - money[^2].End)) + " ";
                    if (Rx.IsMatch(between, " (?:no wait|wait|scratch that|i mean|i meant|actually|sorry|more like|or rather|correction|my bad|no no|nope|not that|make that|let me rephrase|i'm wrong|brain fart) ", RegexOptions.CultureInvariant))
                    {
                        from = money[^2].End;
                        money = new List<Num> { last };
                    }
                    // "400 in the summer, 200 in the winter": a bill that changes with the season, read as its middle
                    else if (money.Count == 2 && Rx.IsMatch(all, " (?:summer|winter|summers|winters|spring|fall|hot months|cold months|in the heat|peak|off season|offseason) ", RegexOptions.CultureInvariant) && !money[0].Range && !money[1].Range)
                    {
                        if (!money.All(n => AmountContext(t, breaks, n))) return new Amount(AmountKind.Unrelated, 0);
                        money = new List<Num> { new Num { Value = (money[0].Value + money[1].Value) / 2, Start = money[0].Start, End = money[1].End } };
                    }
                }
                if (money.Count > 1) { many = true; return null; }
            }
            var x = money[0];
            // an echo of the question: "a hundred fifty a month? what do you mean", "one fifty? let me think"
            int q = x.End;
            while (q < t.Count && t[q] is "a" or "month" or "dollars" or "bucks" or "per" or "monthly") q++;
            if (q < t.Count && t[q] == "?" && (q + 1 < t.Count || x.Start == 0 || Before(t, x.Start, new[] { "is", "you mean", "like", "did you say", "more than", "over", "at least" }, 3))) echo = true;
            string tail = string.Join(' ', t.GetRange(x.End, t.Count - x.End));
            if (Rx.IsMatch(" " + tail + " ", " (?:what do you mean|let me think|let me check|i'd have to|i would have to|is that|are you asking|you mean|why do you ask|how come) ", RegexOptions.CultureInvariant)) echo = true;
            if (Rx.IsMatch(" " + string.Join(' ', t.GetRange(0, x.Start)) + " ", " (?:is it|is that|you mean|did you say|you said|are you asking if|you asking if) $", RegexOptions.CultureInvariant)) echo = true;
            if (echo) return null;
            if (!AmountContext(t, breaks, x, from)) return new Amount(AmountKind.Unrelated, 0);
            if (x.Range) return new Amount(AmountKind.Range, x.Value, x.Value, x.RangeHigh);
            bool below = Before(t, x.Start, Below) || After(t, x.End, BelowAfter);
            bool above = Before(t, x.Start, Above) || After(t, x.End, AboveAfter);
            if (Before(t, x.Start, LowerBound)) { below = false; above = true; }
            if (Before(t, x.Start, UpperBound)) { above = false; below = true; }
            if (below && !above) return new Amount(AmountKind.Below, x.Value);
            if (above && !below) return new Amount(AmountKind.Above, x.Value);
            return new Amount(AmountKind.Exact, x.Value);
        }

        // A credit score said as a number: "it's six twenty", "around 700", "in the seven hundreds", "under 600". Null when none.
        readonly struct Score { public readonly int Low, High; public Score(int l, int h) { Low = l; High = h; } }

        static Score? CreditScore(string prepared, AnswerTopic topic)
        {
            var t = Tokens(prepared);
            bool context = topic == AnswerTopic.Credit || Rx.IsMatch(" " + string.Join(' ', t) + " ", " (?:credit|score|fico|credit's|score's|scores|credits) ", RegexOptions.CultureInvariant);
            if (!context) return null;
            var nums = ReadNumbers(t, AnswerTopic.Credit);
            Score? found = null;
            foreach (var n in nums)
            {
                int v = n.Value, hi = n.Range ? n.RangeHigh : n.Value;
                if (v < 300 || v > 850 && !n.Range) continue;
                if (n.End < t.Count && t[n.End] is "dollars" or "bucks" or "a") continue;
                if (topic != AnswerTopic.Credit)
                {
                    string near = string.Join(' ', t.GetRange(Math.Max(0, n.Start - 5), n.Start - Math.Max(0, n.Start - 5)));
                    if (!Rx.IsMatch(" " + near + " ", " (?:credit|score|fico|credit's|score's) ", RegexOptions.CultureInvariant) &&
                        !(n.End < t.Count && t[n.End] is "credit" or "score")) continue;
                    // "my brother's score is like 550": someone else's
                    if (Rx.IsMatch(" " + near + " ", " (?:ex|ex's|brother's|sister's|mom's|dad's|mother's|father's|son's|daughter's|neighbor's|friend's|cousin's|parents'|roommate's|tenant's|landlord's|he|she|his|her|their|they) ", RegexOptions.CultureInvariant)) continue;
                }
                bool below = Before(t, n.Start, Below), above = Before(t, n.Start, Above) || After(t, n.End, AboveAfter);
                Score s = below ? new Score(300, v - 1) : above ? new Score(v, 850) : new Score(v, hi);
                if (found != null) return null;   // two scores: leave it
                found = s;
            }
            return found;
        }
    }
}
