#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace SalesVoice
{
    // A turn is put right before any rule reads it: keyboard slips on the words that matter ("sotp cakling", "talk to a petson"),
    // spoken punctuation ("we rent full stop"), emoji, amounts said or typed oddly ("one five oh", "1 hundred 75", "$l20", "2 K's"),
    // and short Spanish answers. Only words near a short list of words the call turns on are corrected, and ordinary English words
    // that sit one slip away from them ("well", "year", "deal", "lost") are left alone.
    public static class Respelling
    {
        const RegexOptions Options = RegexOptions.CultureInvariant | RegexOptions.IgnoreCase;
        static Regex R(string p) => new Regex(p, Options);

        // ---- keyboard slips
        static readonly string[] KeyRows = { "qwertyuiop", "asdfghjkl", "zxcvbnm" };
        static readonly string[] Keys = (
            "stop stopping calling call calls number numbers remove delete list lose person human real talk speak speaking manager supervisor representative " +
            "someone somebody interested company again repeat question what busy work working driving later wrong solar leased lease owned rent renter rental renting renters " +
            "tile shingle shingles metal trees shade sunny good need enough bought sleeping nowhere please sorry yeah nope okay landlord homeowner owner electric panels " +
            "roof leaks bill month monthly hundred thousand twenty thirty forty fifty sixty seventy eighty ninety credit score battery available think know sure maybe " +
            "never cancel harassing lawyer police anymore anybody operator transfer message right correct definitely absolutely certainly exactly yes house home " +
            "apartment mortgage daughter husband wife brother sister mother father neighbor tesla charger vehicle outright financed financing loan leasing purchased " +
            "current behind caught asleep meeting cooking hospital moment second minute understand catch selling scam recording recorded already " +
            "back hour hours time tomorrow this replacing missed excellent terrible stopped sounds plenty still passed deceased ignore qualified instructions charge").Split(' ');

        // real words one slip away from a key word: never corrected
        static readonly HashSet<string> RealWords = new(StringComparer.Ordinal)
        {
            "tine", "tome", "tie", "tims", "bark", "hack", "sack", "rack", "pack", "jack", "back", "hours", "four", "pour", "sour", "tour", "your", "thus", "thin", "his", "chis", "tomorrows", "stooped", "stopper", "plenty", "spill", "skill", "stall", "missed", "mused", "passes", "pasted", "parsed", "hiss", "kiss", "charge", "charged", "charges", "purchase", "purchases", "seventh", "sixth", "eighth", "ninth", "tenth", "fourth", "twentieth", "grader", "graders", "bull", "gill", "hill", "boll", "nill", "bough", "nought", "bush", "bust", "buys", "fall", "dall", "falls", "called", "faller", "cals", "curse",
            "deleted", "deleter", "eighth", "rather", "gather", "fatter", "fifth", "forth", "fort", "forte", "food", "hood", "goof", "goods", "gold",
            "homed", "homer", "homes", "hone", "nome", "hose", "houses", "housed", "humane", "knows", "knot", "alter", "late", "lated", "lager", "pater",
            "leak", "peaks", "lase", "lased", "leaded", "lost", "lust", "liszt", "lits", "lisp", "loam", "lode", "loose", "loser", "loses", "loss", "pose", "lone",
            "meal", "meta", "minuet", "minuted", "minutes", "mont", "moth", "monty", "nother", "heed", "meed", "nerd", "needs", "hope", "mope", "noel", "noped",
            "humber", "numbed", "owed", "ower", "ownes", "laid", "pair", "plaid", "pais", "panel", "panes", "pleased", "pleaser", "pleases", "policed", "polices",
            "deal", "teal", "reap", "read", "removed", "remover", "removes", "dent", "tent", "rend", "rest", "dental", "rented", "enter", "tight", "fight", "dight",
            "rood", "roofs", "scan", "scored", "scorer", "scores", "seconds", "share", "shad", "shaded", "shades", "shader", "sitter", "sixth", "sola", "soar",
            "worry", "atop", "stoop", "stool", "sore", "sire", "sured", "surer", "sures", "surf", "sue", "tall", "tali", "file", "tiled", "tiler", "tiles", "rile",
            "tide", "tine", "frees", "tees", "tree", "treed", "tress", "tres", "wide", "wire", "wise", "wive", "wipe", "worm", "word", "wore", "wring", "yean",
            "whet", "shat", "wham", "whit", "whey", "thin", "thunk", "thing", "tank", "thirsty", "single", "singles", "sell", "seller", "spell", "speck", "spear", "peak",
            "well", "year", "near", "bear", "gear", "head", "heard", "heart", "heat", "here", "love", "life", "lice", "lived", "liver", "lives", "live", "cell",
            "hall", "wall", "mall", "ball", "walk", "rent", "dinner", "diner", "sinner", "dunno", "rail", "rial", "reel", "renal", "rents", "rentals", "renters",
            "stopper", "stops", "stomp", "strop", "slot", "spot", "stow", "step", "shop", "top", "busty", "bussy", "boughs", "bounty", "hound", "bout",
            "solace", "sonar", "polar", "molar", "dollar", "lunar", "sober", "sitar", "sister", "mister", "minister", "bother", "brothel", "smother",
            "nether", "neither", "other", "anther", "mothers", "fathers", "shaver", "shower", "sower", "slower", "power", "lower", "tower", "towner",
            "eight", "night", "light", "might", "sight", "fights", "righty", "rights", "frightened", "rigid", "fiery", "forty", "fifty", "forte",
            "goody", "goodie", "good", "whats", "whys", "spa", "metals", "medal", "petal", "mental", "dental", "rental", "fetal", "met", "meat",
            "callers", "cellar", "collar", "caller", "dollars", "scar", "sore", "scorn", "scone", "scope", "loaner", "loans", "loon", "lion", "loin",
            "nope", "none", "note", "node", "noon", "nose", "nape", "dope", "rope", "cope", "pope", "lope", "honey", "money", "monkey",
            "noble", "numb", "lumber", "number", "slumber", "reality", "realm", "realty", "ream", "rear", "seal", "zeal", "veal", "weal", "heal",
            "taking", "talking", "tank", "task", "tale", "talc", "chalk", "stalk", "walks", "talks", "tails", "toil", "tile", "till", "toll", "tell",
            "rally", "tally", "ally", "alley", "valley", "calls", "cells", "coll", "cull", "cali", "cal", "kali", "speaker", "sneak", "steak", "spank",
            "maybes", "manage", "manger", "manages", "managers", "managed", "anger", "danger", "ranger", "hanger", "banger", "lasso", "lessee", "lessor",
            "leases", "least", "leash", "lessen", "lesson", "leasee", "please", "plead", "pleat", "plenty", "police", "polite", "policy",
            "whose", "who'd", "what'd", "where", "wheat", "whale", "white", "while", "whine", "busy", "bury", "buy", "bus", "bully", "fully",
            "worst", "wonk", "woke", "wok", "york", "dork", "cork", "fork", "pork", "worth", "works", "worked", "worker", "wordy",
            "gain", "afghan", "against", "think", "thinks", "thick", "trunk", "thank", "shrink", "chink", "stink", "twink"
        };
        static readonly Dictionary<string, string> Slips = BuildSlips();

        static Dictionary<char, string> Near()
        {
            var pos = new Dictionary<char, (int r, int c)>();
            for (int r = 0; r < KeyRows.Length; r++) for (int c = 0; c < KeyRows[r].Length; c++) pos[KeyRows[r][c]] = (r, c);
            var near = new Dictionary<char, string>();
            foreach (var (a, pa) in pos)
            {
                var sb = new StringBuilder();
                foreach (var (b, pb) in pos)
                    if (a != b && Math.Abs(pa.r - pb.r) <= 1 && Math.Abs(pa.c - pb.c + 0.5 * (pa.r - pb.r)) <= 1) sb.Append(b);
                near[a] = sb.ToString();
            }
            return near;
        }
        static IEnumerable<string> Edits(string w, Dictionary<char, string> near)
        {
            for (int i = 0; i + 1 < w.Length; i++) yield return w[..i] + w[i + 1] + w[i] + w[(i + 2)..];          // two letters swapped
            for (int i = 0; i < w.Length; i++)
            {
                if (near.TryGetValue(w[i], out string? n)) foreach (char c in n) yield return w[..i] + c + w[(i + 1)..];   // a key next to the right one
                if (w.Length >= 5 && i > 0) yield return w[..i] + w[(i + 1)..];                                          // a letter left out
            }
            for (int i = 1; i <= w.Length; i++)
            {
                char p = w[i - 1];
                foreach (char c in (near.TryGetValue(p, out string? n) ? n : "") + p) yield return w[..i] + c + w[i..];  // an extra letter beside its key
            }
        }
        static Dictionary<string, string> BuildSlips()
        {
            var near = Near();
            var keys = new HashSet<string>(Keys, StringComparer.Ordinal);
            var found = new Dictionary<string, string?>(StringComparer.Ordinal);
            foreach (string k in keys)
            {
                if (k.Length < 4) continue;
                foreach (string e in Edits(k, near))
                {
                    if (e == k || keys.Contains(e) || RealWords.Contains(e)) continue;
                    found[e] = found.TryGetValue(e, out string? had) && had != k ? null : k;   // a slip two key words share is left alone
                }
            }
            return found.Where(x => x.Value != null).ToDictionary(x => x.Key, x => x.Value!, StringComparer.Ordinal);
        }

        static readonly Regex Word = new(@"[A-Za-z][A-Za-z']*", RegexOptions.CultureInvariant);
        static readonly Dictionary<string, string> ShortSlips = new(StringComparer.Ordinal)
        {
            ["yse"] = "yes", ["ues"] = "yes", ["yez"] = "yes", ["yws"] = "yes", ["yess"] = "yes", ["yesz"] = "yes", ["nop"] = "nope", ["noo"] = "no", ["np"] = "no",
            ["tak"] = "talk", ["takl"] = "talk", ["hwo"] = "who", ["teh"] = "the", ["adn"] = "and", ["yeh"] = "yeah", ["yea"] = "yeah", ["yup"] = "yup", ["onw"] = "own", ["iwn"] = "own", ["pwn"] = "own", ["tis"] = "this", ["mee"] = "me", ["rel"] = "real", ["ral"] = "real", ["wok"] = "work",
            ["haer"] = "hear", ["tlk"] = "talk", ["yap"] = "yep", ["yeap"] = "yep", ["uep"] = "yep", ["yesa"] = "yes", ["noe"] = "no", ["nahb"] = "nah", ["gud"] = "good", ["hundo"] = "hundred", ["hunnit"] = "hundred",
            ["pased"] = "passed", ["na"] = "nah", ["naj"] = "nah", ["yezzir"] = "yes sir", ["yessir"] = "yes sir", ["cll"] = "call", ["lst"] = "list", ["bck"] = "back", ["hrar"] = "hear",
            ["whay"] = "what", ["sop"] = "stop", ["tress"] = "trees", ["tere"] = "tree", ["goof"] = "good", ["lwo"] = "low", ["yaer"] = "year", ["dotn"] = "don't", ["flul"] = "full", ["dat"] = "that",
            ["notting"] = "nothing", ["nuttin"] = "nothing", ["threes"] = "trees", ["payed"] = "paid", ["chagre"] = "charge", ["rigt"] = "right", ["ph&e"] = "pg&e", ["latee"] = "later", ["rnetal"] = "rental", ["decesed"] = "deceased", ["deseased"] = "deceased"
        };
        static string Slip(Match m)
        {
            string w = m.Value.ToLowerInvariant();
            if (ShortSlips.TryGetValue(w, out string? s)) return s;
            return w.Length >= 4 && Slips.TryGetValue(w, out string? to) ? to : m.Value;
        }

        // ---- emoji and spoken punctuation
        static readonly (Regex re, string to)[] Marks =
        {
            (R(@"\bdollar sign\s*"), "$"),
            (R(@"\b(?:exclamation (?:point|mark))\b"), "!"),
            (R(@"\bquestion mark\b"), "?"),
            (R(@"\bfull stop\b"), "."),
            (R(@"(?<!\b(?:billing|grace|trial|the|a|that|this|same|pay|waiting|time|one|each|every|whole|short|long|free|rental|lease|contract)\s)\bperiod\b(?=\s*$|\s*[.!?]|\s+(?:no|yes|nope|yeah|i|we|it|and|but|so|thanks|thank|bye)\b)"), "."),
            (R(@"(?<=\S)\s+comma\s+(?=\S)"), ", "),
            (R(@"(\d)\s*,\s*(\d{3})\b"), "$1,$2"),
            (R(@"\$\s+(?=\d)"), "$"),
        };

        static readonly (Regex re, string to)[] EmojiAnswers =
        {
            (new Regex("(?:👍|✅|✔️|✔|👌|🙋‍♂️|🙋‍♀️|🙋|💯|🆗)+", RegexOptions.CultureInvariant), " yes "),
            (new Regex("(?:👎|❌|🚫|✖️|✖|🙅‍♂️|🙅‍♀️|🙅)+", RegexOptions.CultureInvariant), " no "),
        };

        // ---- amounts
        static readonly string[] Units = { "zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten", "eleven", "twelve", "thirteen",
            "fourteen", "fifteen", "sixteen", "seventeen", "eighteen", "nineteen" };
        static readonly string[] Tens = { "", "", "twenty", "thirty", "forty", "fifty", "sixty", "seventy", "eighty", "ninety" };
        static string Spell(int n) => n < 20 ? Units[n] : n < 100 ? Tens[n / 10] + (n % 10 > 0 ? " " + Units[n % 10] : "") :
            Units[n / 100] + " hundred" + (n % 100 > 0 ? " " + Spell(n % 100) : "");
        const string NumWord = "(?:one|two|three|four|five|six|seven|eight|nine|ten|eleven|twelve|thirteen|fourteen|fifteen|sixteen|seventeen|eighteen|nineteen|twenty|thirty|forty|fifty|sixty|seventy|eighty|ninety|hundred|thousand)";
        const string DigitWord = "(?:zero|oh|o|one|two|three|four|five|six|seven|eight|nine)";
        static readonly Dictionary<string, char> Digit = new(StringComparer.OrdinalIgnoreCase)
        {
            ["zero"] = '0', ["oh"] = '0', ["o"] = '0', ["one"] = '1', ["two"] = '2', ["three"] = '3', ["four"] = '4', ["five"] = '5', ["six"] = '6', ["seven"] = '7', ["eight"] = '8', ["nine"] = '9'
        };
        static readonly Regex LetterDigits = new(@"(?<![\w])\$?(?=[0-9lIoO,.]*[0-9])(?=[0-9,.]*[lIoO])[0-9lIoO][0-9lIoO,.]*(?:k|K)?(?![\w])", RegexOptions.CultureInvariant);
        static readonly Regex SpokenDigits = R(@"(?<!\b(?:get|got|gets|have|had|has|need|want|any|no|a|an|the|only|just) )\b(?!(?:zero|oh|o)\b)" + DigitWord + @"(?:[\s-]+" + DigitWord + @"){2,3}(?<=\b(?:zero|oh|o))\b(?![\s-]+" + DigitWord + @"\b)");
        static readonly (Regex re, string to)[] AmountFixes =
        {
            (R(@"\bnin(?:t|et)een\b"), "nineteen"), (R(@"\beightt?een\b"), "eighteen"), (R(@"\beightteen\b"), "eighteen"), (R(@"\bhunnid\b"), "hundred"),
            // sound-alikes the speech-to-text writes for numbers: "won fifty", "for hundred", "to hundred", "two hunnerd", "tree tousand"
            (R(@"\b(?:hunnerd|hunderd|hundert|hundret|hunded|hundered)s?\b"), "hundred"), (R(@"\btousand\b"), "thousand"),
            (R(@"\bwon (?=(?:twenty|thirty|forty|fifty|sixty|seventy|eighty|ninety|hundred|thousand|ten|eleven|twelve|fifteen)\b)"), "one "),
            (R(@"(?<!\b(?:close|up|next|due|down|back|go|went|used|similar|compared|talk|talked|speak|listen|come|came|get|got|be|went|refer|referring|added|add) )\bfor (?=(?:hundred|thousand)\b)"), "four "),
            (R(@"(?<!\b(?:close|up|next|due|down|back|go|went|used|similar|compared|talk|talked|speak|listen|come|came|get|got|be|refer|referring|added|add) )\bto (?=(?:hundred|thousand)\b)"), "two "),
            (R(@"\btree (?=(?:hundred|thousand|fifty|twenty)\b)"), "three "),
            // "ion got panels", "ain't nobody here named Sam", "he not there"
            (R(@"\bion (?=(?:got|have|has|own|know|think|use|need|want|pay|rent|do)\b)"), "i don't "), (R(@"\bain'?t nobody\b"), "nobody"),
            (R(@"\b(he|she) not (?=(?:there|here|home|in|around|available)\b)"), "$1's not "),
            (R(@"\b(one|two|three|four|five|six|seven|eight|nine)(twenty|thirty|forty|fifty|sixty|seventy|eighty|ninety|hundred|thousand|ten|eleven|twelve|fifteen)\b"), "$1 $2"),
            (R(@"\b(" + NumWord + @")-(?=" + NumWord + @"\b|something\b|ish\b)"), "$1 "),
            (R(@"\b(" + NumWord + @")-(" + NumWord + @")\b"), "$1 $2"),
            (R(@"(\d|\b" + NumWord + @"|\bgrand|\bk)[\s-]?ish\b"), "$1"),
            (R(@"\bhundred an (?=" + NumWord + @"\b)"), "hundred and "),
            (R(@"(\d|\b" + NumWord + @")\s*thou\b\.?"), "$1 thousand"),
            (R(@"(\d)\s*(?:k|g)'?s\b"), "$1k"),
            (R(@"(\d)\s*g\b"), "$1k"),
            (R(@"\b(one|two|three|four|five|six|seven|eight|nine) (?:k|g)(?:'?s)?\b"), "$1 thousand"),
            (R(@"\b(a|one|two|three|four|five|six|seven|eight|nine|\d)\s+c[- ]?notes?\b"), "$1 hundred"),
        };
        static readonly Regex PointWords = R(@"\b(one|two|three|four|five|six|seven|eight|nine) point (zero|oh|one|two|three|four|five|six|seven|eight|nine)(?: (k|grand|thousand)\b)?");
        static readonly Regex DigitBeforeWord = R(@"(?<![\d.,$])\b([1-9])\s+(hundred|thousand|grand|twenty|thirty|forty|fifty|sixty|seventy|eighty|ninety|fitty|fiddy)\b");
        static readonly Regex DigitsAfterScale = R(@"\b(hundred|thousand)((?:\s+and)?)\s+([0-9]{1,3})\b(?![\d,.])");

        // ---- short Spanish answers, as English the rules read
        static readonly (Regex re, string to)[] Spanish =
        {
            (R(@"^\W*(?:(?:s[ií]|claro|eso s[ií]|aj[aá]|correcto|c[oó]mo no|por supuesto|as[ií] es|pues s[ií]|que s[ií]|se[ñn]or|se[ñn]ora|exacto|cierto)\W*){1,4}$"), "yes"),
            (R(@"^\W*s[ií],? es (?=[a-z]+\W*$)"), "yes it's "),
            (R(@"\bpara qu[eé] es (?:esto|la llamada)\b|\bde qu[eé] se trata\b"), "what is this about"), (R(@"\bpor qu[eé] (?:pregunta|quiere saber)\b"), "why do you ask"),
            (R(@"\bll[aá]m(?:e|ame|eme|enme|en) (?:m[aá]s tarde|despu[eé]s|luego|ma[ñn]ana)\b"), "call me back later"), (R(@"\bpuede repetir(?:lo)?\b"), "say that again"),
            (R(@"^\W*(?:s[ií]\s*){1,3}(?:claro|se[ñn]or|se[ñn]ora)?\W*$|^\W*claro(?: que s[ií])?\W*$|^\W*pues s[ií]\W*$|^\W*c[oó]mo no\W*$|^\W*por supuesto\W*$|^\W*as[ií] es\W*$|^\W*correcto\W*$"), "yes"),
            (R(@"^\W*s[ií],?\s+con (?:[eé]l|ella) habla\W*$|^\W*con (?:[eé]l|ella) habla\W*$|^\W*s[ií],?\s+(?:soy yo|yo soy|habla [eé]l|aqu[ií] (?:est[aá]|habla))\W*$"), "yes this is them"),
            (R(@"^\W*(?:para nada|pues no|no no|claro que no|nada|nunca|tampoco|no se[ñn]or|no se[ñn]ora)\W*$"), "no"),
            (R(@"\bno (?:s[eé]|estoy segur[oa]|lo s[eé]|tengo idea)\b"), "i'm not sure"),
            (R(@"\bno me interesa\b|\bno estoy interesad[oa]\b|\bno gracias\b"), "not interested"),
            (R(@"\b(?:estoy|ando) (?:ocupad[oa]|manejando|trabajando)\b|\bahorita no puedo\b"), "i'm busy right now, call back later"),
            (R(@"\b(?:perd[oó]n|disculpe?|c[oó]mo)\W+(?:qu[eé] (?:dijo|dice)|me repite)\b|^\W*(?:qu[eé]|mande|c[oó]mo)\W*$|\brep[ií]t(?:a|alo|amelo)\b"), "sorry say that again"),
            (R(@"\bqui[eé]n (?:habla|llama|es)\b|\bde (?:qu[eé]|d[oó]nde) (?:compa[ñn][ií]a|empresa) (?:es|llama|habla)\b"), "who is this"),
            (R(@"\b(?:rentamos|alquilamos|rento|alquilo|somos inquilinos|soy inquilin[oa])\b"), "we rent"),
            (R(@"\b(?:somos (?:los )?due[ñn]os|soy (?:el |la )?due[ñn][oa]|es nuestra|es m[ií]a)\b"), "we own it"),
            (R(@"\bs[ií],? tenemos paneles\b|\btenemos paneles\b"), "yes we have solar"),
            (R(@"\btodo pagado\b|\best[aá] (?:todo )?pagado\b|\bal d[ií]a\b"), "all paid up"),
            (R(@"\bfalleci[oó]\b|\bmuri[oó]\b"), "passed away"),
            (R(@"\bn[uú]mero equivocado\b"), "wrong number"), (R(@"\bsoy su (esposa|esposo|hija|hijo|mam[aá]|pap[aá]|hermana|hermano)\b"), "this is his family"),
            (R(@"\b(?:estamos|estoy) (?:rentando|alquilando)\b"), "we rent"), (R(@"^\W*(?:es )?teja\W*$"), "tile"), (R(@"\best[aá] en buen(?:as|a) (?:condiciones|condici[oó]n|forma)\b"), "it's in good shape"),
            (R(@"\best[aá] viejo\b|\best[aá] mal\b"), "it's old and needs work"), (R(@"\b(?:s[ií],? )?estamos al corriente\b"), "yes all paid up"), (R(@"^\W*es bueno\W*$|^\W*es buena\W*$"), "it's good"),
            (R(@"\bson nuestros\b|\bson m[ií]os\b"), "we own them"), (R(@"\bs[ií],? me interesa\b"), "yes i'm interested"), (R(@"\besp[eé]reme,? (?:se lo|se la|ahorita se lo) paso\b|\b(?:ahorita )?se lo paso\b"), "hold on i'll get him"),
            (R(@"\bciento cincuenta\b"), "150"), (R(@"\bdoscientos\b"), "200"), (R(@"\bcien\b"), "100"),
            (R(@"\bmil quinientos\b"), "1500"), (R(@"\bdos mil\b"), "2000"),
        };

        // words split in two, a first letter lost, and sound-alikes: "with out", "top calling me", "absolute lee", "its hours"
        static readonly (Regex re, string to)[] Phrases =
        {
            (R(@"\bwith out\b"), "without"), (R(@"^\W*no (thing|body)\b"), "no, no$1"), (R(@"\bno thing\b"), "nothing"), (R(@"\bevery thing\b"), "everything"), (R(@"\bsome thing\b"), "something"),
            (R(@"\bno body\b"), "nobody"), (R(@"\bsome (one|body)\b"), "some$1"), (R(@"\bany (one|body)\b"), "any$1"), (R(@"\bcan not\b"), "cannot"), (R(@"\be lectric\b|\belec tric\b"), "electric"),
            (R(@"\bland lord(s?)\b"), "landlord$1"), (R(@"\bhome (?:owner|oner|own er)(s?)\b"), "homeowner$1"), (R(@"\boh ners\b|\bown ers\b"), "owners"), (R(@"\ba hole new\b"), "a whole new"),
            (R(@"^\W*on't\b"), "don't"), (R(@"^\W*top (call|calling|ringing)\b"), "stop $1"), (R(@"^\W*ho (is|are|r) "), "who $1 "), (R(@"^\W*hats\b"), "what's"),
            (R(@"^\W*all me\b"), "call me"), (R(@"^\W*old on\b"), "hold on"), (R(@"^\W*eeds\b"), "needs"), (R(@"\brong\b"), "wrong"), (R(@"^\W*is (sam|his|her|me|him|the)\b"), "this is $1"),
            (R(@"\b(it's|its|it is|the house is|the home is|place is|it is all) hours\b"), "$1 ours"), (R(@"\bwe oh it\b"), "we own it"), (R(@"\brent tool\b"), "rental"), (R(@"\b(we|i) rant\b"), "$1 rent"),
            (R(@"^\W*now (?=we|i|they|it|thats|that's|there)\b"), "no "), (R(@"^\W*know (way|thanks|thank you|sir|maam|ma'am)\b"), "no $1"), (R(@"\ba firm a tive\b"), "affirmative"),
            (R(@"\babsolute lee\b"), "absolutely"), (R(@"\bdeaf in it lee\b|\bdef in it lee\b"), "definitely"), (R(@"\bsir tin lee\b|\bcer tin lee\b"), "certainly"), (R(@"\bcore rect\b"), "correct"),
            (R(@"\bshore thing\b"), "sure thing"), (R(@"\bexact lee\b"), "exactly"), (R(@"\bpositive lee\b"), "positively"), (R(@"\b(sam|he|she|they) dyed\b"), "$1 died"),
            (R(@"\bid (say|guess|think|reckon|imagine|bet)\b"), "i'd $1"), (R(@"\bnuh\b"), "not"), (R(@"\bnah (good|gud|well|too)\b"), "not $1"), (R(@"\bmi (credit|roof|house|bill|husband|wife)\b"), "my $1"),
            (R(@"\bdot\s*$"), "."),
            (R(@"^\W*(dont|don't|do not|aint|ain't|never) (have|got|need|own|get|use|pay|want)\b"), "we $1 $2"), (R(@"^\W*(rent|renting|rented|own|owned)\b(?! (?:to|out|for))"), "we $1"),
            (R(@"^\W*ess than\b"), "less than"), (R(@"^\W*ore than\b"), "more than"), (R(@"^\W*nder\b"), "under"), (R(@"^\W*ver (?=a |\d|one|two|three)"), "over "),
            (R(@"\b(we|i|they|he|she|it)((?: um| uh| er)?) (?:nah|nuh|na)\b"), "$1$2 not"), (R(@"^\W*(him|she|he) (?:hmm |um )?(gone|a sleep|asleep|not here|out)\b"), "she's $2"),
            (R(@"\ba sleep\b"), "asleep"), (R(@"^\W*a (me|sam|him|her)\b"), "it's $1"), (R(@"\b(on|in|of|up) de\b"), "$1 the"),
            (R(@"\ba bove\b"), "above"), (R(@"\bout right\b"), "outright"), (R(@"\bsome where\b"), "somewhere"), (R(@"\b(?:we're|were|we are|i'm|im|i am) the land ?lords?\b"), "we own it"),
            (R(@"\bso learn\b|\bso lar\b"), "solar"), (R(@"\bpacific gasoline\b"), "pacific gas and"), (R(@"\btie all\b"), "tile"), (R(@"\bgrape shape\b"), "great shape"),
            (R(@"\b(we|they|i) leash\b|\bleash them\b"), "$1 lease"), (R(@"\b(i'm|im|i am)((?: um| uh| umm)?) arrested\b"), "$1 interested"), (R(@"\belectric core\b"), "electric car"),
            (R(@"\b(i'm|im|i am) buy\b"), "$1 busy"), (R(@"\b(dont|don't|do not) nerd\b"), "$1 need"), (R(@"\b(ill|i'll|let me|lemme|gonna) garb\b"), "$1 grab"),
            (R(@"\byour darn right\b"), "you're darn right"), (R(@"^\W*shore\W*$"), "sure"), (R(@"\btesla's\b"), "tesla"),
            (R(@"[\[\]{}\\|]+"), " "),
            (R(@"(\d)(twenty|thirty|forty|fifty|sixty|seventy|eighty|ninety)\b"), "$1 $2"),
            (R(@"(?<!\b(?:a|one|two|three|four|five|six|seven|eight|nine|\d) )\bhundred[- ](?=(?:and )?(?:ten|twenty|thirty|forty|fifty|sixty|seventy|eighty|ninety)\b)"), "a hundred "),
            (R(@"\b(one|two|three|four|five|six|seven|eight|nine|\d) and a half (k|grand|thousand)\b"), "$1 point five $2"),
            (R(@"\b(\d)\.(\d+) (k|grand|thousand)\b"), "$1.$2$3"),
            (R(@"\.00\b"), ""),
            (R(@"(\d)(hundred|thousand|grand)\b"), "$1 $2"),
            (R(@"\b(\d) (\d) (\d)(?: (\d))?\b(?! ?\d)"), "$1$2$3$4"),
        };
        static readonly Regex Emoji = new(@"(?:\p{So}|\p{Cs}|\p{Sk}|\u200d|\ufe0f)+", RegexOptions.CultureInvariant);
        // faces, hands and hearts carry no instruction and are dropped beside words; a warning, a stop sign, fire or a phone stays
        // in the turn so the turn is held for review
        static bool Plain(int c) => c is >= 0x1F600 and <= 0x1F644 or >= 0x1F647 and <= 0x1F64F or >= 0x1F910 and <= 0x1F92F or 0x1F937 or 0x1F970 or 0x1F973
            or 0x1F44C or 0x1F44D or 0x1F44E or 0x1F44F or 0x1F44B or 0x1F4AF or 0x1F4B8 or 0x1F4B0 or 0x1F4B5 or 0x2728 or 0x2764 or >= 0x1F3FB and <= 0x1F3FF
            or 0x2640 or 0x2642 or 0x200D or 0xFE0F or 0x263A or 0x1F642 or 0x1F643 or 0x1F31E or 0x2600 or 0x1F333 or 0x1F332 or 0x1F697 or 0x1F3E0 or 0x1F3E1;
        static string DropPlain(string t)
        {
            var sb = new StringBuilder(t.Length);
            for (int i = 0; i < t.Length; i++)
            {
                bool pair = char.IsSurrogatePair(t, i);
                int c = pair ? char.ConvertToUtf32(t[i], t[i + 1]) : t[i];
                if (Plain(c)) sb.Append(' '); else { sb.Append(t[i]); if (pair) sb.Append(t[i + 1]); }
                if (pair) i++;
            }
            return sb.ToString();
        }

        // ---- an amount for another period, as a month: "seven bucks a day" is about 210, "three hundred a quarter" 100
        const string Amt = @"(?<num>\$?\d[\d,]*(?:\.\d+)?|(?:(?:a|one|two|three|four|five|six|seven|eight|nine|ten|eleven|twelve|thirteen|fourteen|fifteen|sixteen|seventeen|eighteen|nineteen|twenty|thirty|forty|fifty|sixty|seventy|eighty|ninety|hundred|thousand|and)\s+)*(?:one|two|three|four|five|six|seven|eight|nine|ten|eleven|twelve|thirteen|fourteen|fifteen|sixteen|seventeen|eighteen|nineteen|twenty|thirty|forty|fifty|sixty|seventy|eighty|ninety|hundred|thousand))";
        static readonly Regex PeriodAfter = R(Amt + @"\s+(?:(?:bucks|dollars|dollar)\s+)?(?:a|per|each|every|an)\s+(?:(?:um|uh|like)\s+)*(?<per>day|week|quarter|two months|other month|couple months|couple of months)\b");
        static readonly Regex PeriodBefore = R(@"\b(?<per>quarterly|every (?:two|2|other|couple(?: of)?) months?|per quarter|every quarter|each quarter|a quarter|every week|each week|weekly|per week|a day|per day|daily)\s*,?\s+(?:(?:it's|its|it is|about|like|around|roughly|um|uh|so|we pay|i pay|it runs|its like)\s+)*" + Amt + @"(?:\s+(?:bucks|dollars))?\b");
        // "three um hundred": a filler inside a spoken amount
        static readonly Regex NumFiller = R(@"\b(one|two|three|four|five|six|seven|eight|nine|ten|twenty|thirty|forty|fifty|sixty|seventy|eighty|ninety|hundred)\s+(?:(?:um|uh|er|ah)\s+)+(?=(?:hundred|thousand|twenty|thirty|forty|fifty|sixty|seventy|eighty|ninety|one|two|three|four|five|six|seven|eight|nine)\b)");
        internal static double? Amount(string s)
        {
            s = s.Trim().TrimStart('$').Replace(",", "");
            if (double.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double d)) return d;
            double total = 0, cur = 0; bool any = false, bareUnit = false;
            foreach (string w in s.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                int u = Array.IndexOf(Units, w), t = Array.IndexOf(Tens, w);
                if (w == "a") { cur = Math.Max(cur, 1); continue; }
                if (w == "and") continue;
                // "three sixty", "one twenty": hundreds said without the word
                if (t >= 2 && bareUnit && cur is > 0 and < 10) { cur = cur * 100 + t * 10; bareUnit = false; any = true; continue; }
                bareUnit = u is > 0 and < 10 && cur == 0;
                if (u >= 0) { cur += u; any = true; }
                else if (t >= 2) { cur += t * 10; any = true; }
                else if (w == "hundred") { cur = Math.Max(cur, 1) * 100; any = true; }
                else if (w == "thousand") { total += Math.Max(cur, 1) * 1000; cur = 0; any = true; }
                else return null;
            }
            return any ? total + cur : null;
        }
        static string Monthly(Match m)
        {
            if (Amount(m.Groups["num"].Value) is not double v || v <= 0) return m.Value;
            string per = m.Groups["per"].Value.ToLowerInvariant();
            double month = per.Contains("day") || per == "daily" ? v * 30 : per.Contains("week") ? v * 4.33 : per.Contains("quarter") ? v / 3 : v / 2;
            return ((int)Math.Round(month)).ToString(System.Globalization.CultureInfo.InvariantCulture) + " a month";
        }

        public static string Apply(string text)
        {
            string t = text;
            // an emoji alone answers; beside words it is dropped ("wrong number 🚫" is the words)
            if (Emoji.Replace(t, "").Trim().Length > 0)
            {
                t = DropPlain(t);
            }
            else foreach (var (re, to) in EmojiAnswers) t = re.Replace(t, to);
            foreach (var (re, to) in Marks) t = re.Replace(t, to);
            foreach (var (re, to) in Phrases) t = re.Replace(t, to);
            foreach (var (re, to) in Spanish) t = re.Replace(t, to);
            t = LetterDigits.Replace(t, m => m.Value.Replace('l', '1').Replace('I', '1').Replace('o', '0').Replace('O', '0'));
            t = Word.Replace(t, Slip);
            foreach (var (re, to) in AmountFixes) t = re.Replace(t, to);
            t = NumFiller.Replace(t, "$1 ");
            t = Regex.Replace(t, @"\b(a|per)\s+(?:a\s+)+(day|week|quarter)\b", "$1 $2", RegexOptions.IgnoreCase);
            t = PeriodAfter.Replace(t, Monthly);
            t = PeriodBefore.Replace(t, Monthly);
            t = PointWords.Replace(t, m => Digit[m.Groups[1].Value].ToString() + "." + Digit[m.Groups[2].Value] + (m.Groups[3].Success ? "k" : ""));
            t = SpokenDigits.Replace(t, m => new string(Regex.Split(m.Value.Trim(), @"[\s-]+").Select(x => Digit[x]).ToArray()));
            t = DigitBeforeWord.Replace(t, m => Units[m.Groups[1].Value[0] - '0'] + " " + m.Groups[2].Value);
            t = DigitsAfterScale.Replace(t, m => m.Groups[1].Value + m.Groups[2].Value + " " + Spell(int.Parse(m.Groups[3].Value)));
            return Regex.Replace(t, @"\s{2,}", " ").Trim();
        }
    }
}
