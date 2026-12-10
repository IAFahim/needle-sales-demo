#!/usr/bin/env python3
"""Breaker, area `asr`, round 2: harder speech-to-text and typing noise on homeowner replies, all 18 questions.

Round 1 (qa/breakers/asr.py, frozen as asr-r1.jsonl) covered sound-alikes, missing apostrophes, stutters, fillers,
cut-off tails and number spellings. Round 2 goes after what is left:

  * someone else picked up, typed or transcribed with noise: relation words the reader may not know ("hubby", "pops",
    "her ex"), "this is her <relation>" (which starts like "this is her" = yes), a dropped possessive ("this is sam dad"),
    "he's" for "his", stretched letters that collapse into another word ("dadddy" -> "dady"), typos, glued words;
  * lead_available replies ("let me go get him", "hes at werk try tomorow") with typing noise;
  * relatives or partners who own the house ("my boyfriend owns it", "my land lady owns it"): a renter;
  * number words broken by typing: stretched "threee"/"eighteeen" (the collapse rule eats the double e), slang
    ("two hunnid", "a buck fifty", "fiddy", "hundo"), misspellings ("thousnd", "fiftey", "ninty"), typed formats
    ("$150/month", "80/90", "2-3k");
  * stretched or doubled letters in answer words ("goood" -> "god", "yupp", "ownn"), glued words, clipped starts;
  * call-level turns in texting shorthand ("pls take me offa ur list", "talk to ur manager", "call me tmrw", "who dis");
  * new sound-alikes (on/own, hour/our, they released/they're leased, tail/tile, mettle/metal, pannels, smut/SMUD).

The expected label always follows what the person clearly meant; lines a careful listener could not settle are left out.

  python3 qa/breakers/asr_r2.py            # writes qa/breakers/asr-r2.jsonl
"""
import json, os, random, re, sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(HERE, ".."))
from homeowner_sim import split_of, QUESTIONS  # noqa: E402

ROUND = 2
SEED = 20261210 + 2
SLOT = {q: d["slot"] for q, d in QUESTIONS.items()}
ALL_Q = list(QUESTIONS)
DOLLAR_Q = [q for q in ALL_Q if SLOT[q] == "Dollars"]
NO_EXIT = {"homeowner": "Renter"}
DISQ_AT = {"no_utility": "utility", "bills_behind": "bills_current", "credit_under_650": "credit"}

# --------------------------------------------------------------------------------------------------------------
# Typing and transcription noise that keeps the meaning a careful reader would take.
# --------------------------------------------------------------------------------------------------------------
VOWELS = "aeiouy"

def stretch(word, r):
    """Draw one letter out ("nooo", "dadddd", "yesss"). Never on digits or one-letter words."""
    if len(word) < 2 or not word.isalpha(): return word
    idx = [i for i, c in enumerate(word) if c.lower() in VOWELS] or [len(word) - 1]
    i = r.choice(idx + [len(word) - 1])
    return word[:i + 1] + word[i] * r.randint(2, 4) + word[i + 1:]

def double_last(word, r):
    """One extra letter at the end ("herr", "yupp", "ownn")."""
    if len(word) < 2 or not word.isalpha(): return word
    return word + word[-1]

def transpose(word, r):
    """Swap two inner letters, a typing slip ("wfie", "hsi"). Only words of 5+ letters, so the word stays readable."""
    if len(word) < 5 or not word.isalpha(): return word
    i = r.randrange(1, len(word) - 2)
    return word[:i] + word[i + 1] + word[i] + word[i + 2:]

TEXTSPEAK = [(r"\byou're\b", ["ur", "youre"]), (r"\byour\b", ["ur", "yr"]), (r"\byou\b", ["u", "ya"]), (r"\bare\b", ["r"]),
             (r"\bplease\b", ["pls", "plz"]), (r"\bthanks\b", ["thx", "thnx"]), (r"\btomorrow\b", ["tmrw", "tomorow", "tommorow"]),
             (r"\bright now\b", ["rn", "rite now"]), (r"\blater\b", ["l8r", "latr", "latter"]), (r"\bbecause\b", ["cuz", "bc"]),
             (r"\bwhat\b", ["wat", "wut"]), (r"\bthis\b", ["dis"]), (r"\bwith\b", ["w"]), (r"\babout\b", ["abt", "bout"]),
             (r"\bnumber\b", ["#", "numbr"]), (r"\bsupervisor\b", ["supervisr", "super visor"]), (r"\bmanager\b", ["manger", "mngr"]),
             (r"\breal\b", ["reel", "rl"]), (r"\btonight\b", ["tonite"]), (r"\bwork\b", ["werk", "wrk"])]

def textspeak(t, r, p=0.6):
    for pat, alts in TEXTSPEAK:
        t = re.sub(pat, lambda m: r.choice(alts) if r.random() < p else m.group(0), t, flags=re.I)
    return t

def typed(t, r, ops=("stretch", "double", "transpose", "glue", "case", "punct"), n=None):
    """Typing-style noise: stretched letters, a doubled last letter, a typo, two words glued, caps, odd punctuation."""
    words = t.split()
    if not words: return t
    n = n if n is not None else r.choice([1, 1, 2, 2, 3])
    for _ in range(n):
        op = r.choice(ops)
        i = r.randrange(len(words))
        if op == "stretch": words[i] = stretch(words[i], r)
        elif op == "double": words[i] = double_last(words[i], r)
        elif op == "transpose": words[i] = transpose(words[i], r)
        elif op == "glue" and len(words) >= 2:
            j = r.randrange(len(words) - 1)
            if words[j].isalpha() and words[j + 1].isalpha(): words[j:j + 2] = [words[j] + words[j + 1]]
        elif op == "case": words = [w.upper() for w in words] if r.random() < 0.3 else words
    t = " ".join(words)
    if "punct" in ops and r.random() < 0.35: t += r.choice(["!!", "...", "??", " lol", " .", "!!!"])
    return t

FILL = ["uh", "um", "uhh", "umm", "like", "you know", "so", "er", "hmm"]   # no "i mean": it marks a correction

def asr(t, r, level):
    """Transcription noise: lower case, no punctuation, a filler or a stutter, a comma where the speaker paused."""
    words = t.split()
    if level >= 2 and len(words) >= 2 and r.random() < 0.5:
        words.insert(r.randrange(1, len(words)), r.choice(FILL))
    if level >= 2 and len(words) >= 2 and r.random() < 0.3:
        i = r.randrange(len(words)); words.insert(i, words[i])
    t = " ".join(words)
    if level >= 1 and r.random() < 0.7: t = re.sub(r"(?<!\d)[.!?;]|[.!?;](?!\d)", "", t).lower()
    if level >= 3 and len(words) >= 3 and r.random() < 0.5:   # a pause written as a comma or dots
        ws = t.split(); i = r.randrange(1, len(ws)); ws[i - 1] += r.choice([",", "...", " -"]); t = " ".join(ws)
    return " ".join(t.split())

# --------------------------------------------------------------------------------------------------------------
# Someone other than Sam answering (identity = No).
# --------------------------------------------------------------------------------------------------------------
REL_KNOWN = ["dad", "mom", "wife", "husband", "son", "daughter", "brother", "sister", "roommate", "grandma", "grandpa", "mother",
             "father", "daddy", "mommy", "boyfriend", "girlfriend", "uncle", "aunt", "cousin", "nephew", "niece", "stepdad", "stepmom",
             "partner", "fiance", "neighbor", "babysitter", "caregiver"]
REL_NEW = ["hubby", "pops", "ma", "mum", "bf", "gf", "ex", "sis", "bro", "step dad", "step mom", "step son", "step daughter", "grandson",
           "granddaughter", "old man", "old lady", "missus", "wifey", "papa", "mama", "momma", "granny", "nana", "auntie", "roomate",
           "room mate", "husbnd", "daugher", "son in law", "daughter in law", "father in law", "mother in law", "ex wife", "ex husband",
           "better half", "significant other", "care taker", "fiancee", "baby brother", "big sister", "twin brother", "twin sister",
           "dadddy", "mommmy", "hubs", "pa", "grandmother", "grandfather", "godmother", "stepfather", "stepmother"]
REL_ALL = REL_KNOWN + REL_NEW
POSS = ["her", "his", "hes", "he's", "sams", "sam's", "sam", "their"]   # "he's"/"hes" is speech-to-text for "his"; "sam" lost its 's
FAM_OPEN = ["this is", "its", "it's", "im", "i'm", "you got", "youre talking to", "your talking to", "you reached"]
FAM_LEAD = ["", "", "", "no ", "nooo ", "nah ", "naw ", "not ", "nope ", "uh ", "oh ", "um ", "no no ", "nah nah ", "noo ",
            "yeah ", "ya ", "yes ", "hello ", "hi "]
FAM_TAIL = {"she": [" she aint here", " shes not home", " she's at work", " she stepped out", " she went out"],
            "he": [" he aint here", " hes not home", " hes at work", " he stepped out", " he went out"],
            "any": ["", "", "", "", "", " sam aint here", " sams not home", " can i help you", " can i take a message", " lol", " here"]}

def fam_tail(ps, r):
    who = {"her": "she", "his": "he", "hes": "he", "he's": "he"}.get(ps, "any")
    return r.choice(FAM_TAIL["any"] + (FAM_TAIL[who] if who != "any" else []))
# "Sam? that's my son": the speaker names Sam as their relative.
OWNER_OF_SAM = ["sams my {r}", "sam's my {r}", "sam is my {r}", "thats my {r}", "that's my {r}", "you want my {r}", "you mean my {r}",
                "your looking for my {r}", "you're looking for my {r}", "oh thats my {r}", "sam thats my {r}", "oh you mean my {r}"]
OWNER_REL = ["son", "daughter", "husband", "wife", "dad", "mom", "brother", "sister", "hubby", "kid", "boyfriend", "girlfriend",
             "roommate", "roomate", "grandson", "granddaughter", "old man", "partner", "step son", "nephew"]

ID_YES = ["yupp", "yupp its me", "yess this is sam", "yesss speaking", "thats meee", "its meee", "this is samm", "this is sammm",
          "sam heree", "speakinggg", "ya this is her", "ya this is him", "yep thats me", "yeahh its me", "this is shee", "this is hee",
          "yes this is sam speakin", "speakin", "yes maam this is sam", "yeah its sam whats up", "yeahh this is himm", "yep its meeee",
          "mhmm this is sam", "mmhmm speaking", "yup yup its me", "its sam", "sam here", "yep sam speaking"]

# --------------------------------------------------------------------------------------------------------------
# lead_available: "Is Sam around?" / "Does Sam handle the electric bill?" after someone else picked up.
# --------------------------------------------------------------------------------------------------------------
PRO = ["him", "her", "em"]
LEAD_YES = ["let me go get {p}", "hold on let me go get {p}", "hang on ill go get {p}", "ill go get {p}", "one sec ill grab {p}",
            "yeah let me go grab {p}", "yeah {s} here hold on", "{s} right here", "{s} rite here", "{s} here hold on", "yeah {s} home ill get {p}",
            "yeah {s} in the back let me get {p}", "yeah ill put {p} on", "hold on {s} coming", "yeah one sec ill get {p}",
            "lemme go get {p}", "yeah lemme grab {p}", "yeah {s} around let me get {p}", "yep hang on ill get {p} for you",
            "sure let me go get {p}", "yeah {s} right here ill put {p} on", "{s} around hold on", "yeah {s} here", "yes {s} here hang on",
            "here {he} is", "yeah {s} home", "yeah {s} around"]
LEAD_NO = ["{s} not hear", "{s} not hear right now", "{he} went to the store", "{he} left already", "{he} just left", "{s} out rite now",
           "{he} aint home", "{he} aint here", "{s} sleepin", "{s} asleeep", "{s} at the gym", "{s} on vacation", "{s} out of town",
           "{s} not back yet", "{he} stepped out", "{s} at {his} moms", "nah {s} not around", "no {s} not home", "nope {s} out",
           "{s} at werk", "{he} aint around", "no {he} aint", "{s} not here rite now", "no {he} went out", "nah {he} left for work",
           "{s} gone for the day", "{s} not in", "{s} over at {his} brothers", "nah {s} out with friends", "no {s} at school"]
LEAD_CB = ["{s} at werk try tomorow", "{s} at work call tomorow", "{s} at work call back tmrw", "{s} sleepin call back latter",
           "{s} not home try again tonite", "{s} out call back in a hour", "{s} busy call back l8r", "try {p} tomorow {s} at work",
           "call back after 6 {s} at werk", "{he} gets home at 5 call back then", "{s} in the shower call back in like 10 min",
           "can u call back tmrw {s} not here", "{s} at work rn call back tonite", "{s} not here try back latter",
           "call back later {s} busy", "{s} working call tomorow", "{he} wont be back til tonight call then"]
LEAD_UNCLEAR = ["let me check if {s} up", "lemme see if {s} home", "idk where {he} went", "not sure if {s} here", "may be let me look",
                "hold on lemme see", "one sec", "yeah hold on", "yea hang on", "hmm let me check"]
LEAD_REVIEW = ["{he} past away", "{he} past away last year", "{he} past a way", "{he} passed a way in march", "sam past away"]

def pron(r):
    he = r.choice(["he", "she"])
    s = r.choice({"he": ["hes", "he's", "he is", "his", "he"], "she": ["shes", "she's", "she is", "she"]}[he])
    return dict(he=he, s=s, p=r.choice(["him", "em"]) if he == "he" else r.choice(["her", "herr", "em"]),
                his="his" if he == "he" else "her")

# --------------------------------------------------------------------------------------------------------------
# Renters: someone else owns the house.
# --------------------------------------------------------------------------------------------------------------
OWNS_REL = ["boyfriend", "girlfriend", "bf", "gf", "fiance", "fiancee", "grandmaa", "granny", "grandpa", "step dad", "stepdad",
            "step mom", "mother in law", "father in law", "in laws", "ex", "ex husband", "ex wife", "roomate", "roommate", "land lady",
            "landlady", "sister in law", "brother in law", "cousin", "godmother", "partner", "mom n dad", "folks", "old man",
            "boss", "buddy", "best friend", "aunt", "auntie", "uncle", "great aunt"]
OWNS_FORM = ["my {r} owns it", "my {r} owns the house", "my {r} owns the place", "the house is my {r}s", "its my {r}s house",
             "its my {r}s place", "the owner is my {r}", "the owners my {r}", "my {r} owns this place", "my {r} is the owner",
             "my {r} is the home owner", "it belongs to my {r}", "my {r} bought it", "the houses in my {r}s name",
             "nah my {r} owns it", "no my {r} owns it", "my {r} owns it i just live here"]

# --------------------------------------------------------------------------------------------------------------
# Numbers broken by typing or slang. (text, value)
# --------------------------------------------------------------------------------------------------------------
NUM_BROKEN = {
 "bill": [("threee hundred", 300), ("threeee hundred bucks", 300), ("two hunnid", 200), ("three hunnid", 300), ("like two hunnid", 200),
          ("two hundo", 200), ("three hundo", 300), ("four hundo", 400), ("a buck fifty", 150), ("buck eighty", 180),
          ("a buck seventy five", 175), ("a buck twenty", 120), ("one fiddy", 150), ("two fiddy", 250), ("a hunnid fiddy", 150),
          ("one fiftey", 150), ("one eightey", 180), ("one sevnty", 170), ("one sixtey", 160), ("two twnty", 220), ("a hundered fifty", 150),
          ("two hundered", 200), ("a hunderd and sixty", 160), ("two hunderd", 200), ("one ninty", 190), ("ninty", 90), ("ninty bucks", 90),
          ("eigthy", 80), ("eighty fiv", 85), ("two hundred fourty", 240), ("a hundred fourty", 140), ("seveny five", 75),
          ("one fiddy a month", 150), ("bout two hunnid", 200), ("prolly three hunnid", 300), ("2 hunnid", 200), ("3 hundo", 300),
          ("a hundred n fifty", 150), ("hundred n seventy", 170), ("two hundred n ten", 210), ("one hundred an twenty", 120)],
 "bill_over_100": [("two hunnid", 200), ("a hunnid twenty", 120), ("ninty", 90), ("ninty bucks", 90), ("eigthy", 80), ("seveny", 70),
                   ("a buck twenty", 120), ("a buck fifty", 150), ("two hundo", 200), ("one fiftey", 150), ("sixtey", 60),
                   ("fiddy bucks", 50), ("like sixty fiv", 65), ("a hundered twenty", 120), ("eighty fiv bucks", 85), ("threee hundred", 300),
                   ("one ninty", 190), ("bout seventy fiv", 75), ("a hundred n ten", 110), ("ninety fiv", 95)],
 "true_up_amount": [("eighteeen hundred", 1800), ("eighteeeen hundred", 1800), ("nineteeen hundred", 1900), ("seventeeen hundred", 1700),
                    ("sixteeeen hundred", 1600), ("fifteeen hundred", 1500), ("thirteeen hundred", 1300), ("fourteeen hundred", 1400),
                    ("threee thousand", 3000), ("threee grand", 3000), ("eighteen hunnid", 1800), ("nineteen hunnid", 1900),
                    ("two thousnd", 2000), ("2 thousnd", 2000), ("three thousnd", 3000), ("a thousnd", 1000), ("two thousan", 2000),
                    ("two thousend", 2000), ("twenty hundered", 2000), ("eighteen hundered", 1800), ("fifteen hunderd", 1500),
                    ("two gs", 2000), ("like three gs", 3000), ("a couple gs", 2000), ("a few hunnid", "No"), ("five hunnid", 500),
                    ("eight hundo", 800), ("two thousand n fifty", 2050), ("eighteen fiddy", 1850), ("nineteen fiddy", 1950),
                    ("a grand n a half", 1500), ("two grand n change", 2000), ("bout two thousnd", 2000), ("prolly threee grand", 3000)],
}
NUM_FORMAT = {
 "bill": [("$150/month", 150), ("$200/mo", 200), ("150/mo", 150), ("250/month", 250), ("$120/mo", 120), ("80/90", 85),
          ("120/130", 125), ("$180 /month", 180), ("150-ish", 150), ("~200", 200), ("~ $175", 175), ("$200 bucks/month", 200),
          ("2-300", 250), ("200-250", 225), ("$90-100", 95), ("180ish/mo", 180), ("$300+", 300), ("300+", 300),
          ("$ 160", 160), ("160 usd", 160)],
 "bill_over_100": [("80/90", 85), ("$80/mo", 80), ("$120/month", 120), ("~90", 90), ("90ish", 90), ("$70-80", 75), ("60/70", 65),
                   ("$150/mo", 150), ("200+", 200), ("110-120", 115), ("$ 95", 95), ("75 usd", 75)],
 "true_up_amount": [("2-3k", 2500), ("$2k-3k", 2500), ("1.5-2k", None), ("$1800/yr", 1800), ("2000/year", 2000), ("~2k", 2000),
                    ("$1,500/yr", 1500), ("1200/yr", 1200), ("$3k+", 3000), ("2500+", 2500), ("~1.2k", 1200), ("$2,000ish", 2000),
                    ("1000-1200", 1100), ("$ 2,400", 2400), ("1k/yr", 1000)],
}
NUM_PAUSE = {   # a pause or a filler inside a spoken amount
 "bill": [("a hundred... and fifty", 150), ("one... uh... fifty", 150), ("two hundred, uh, twenty", 220), ("a hundred and, um, eighty", 180),
          ("one, uh, seventy", 170), ("two... hundred", 200), ("three, hundred", 300), ("a hundred, uh, sixty bucks", 160),
          ("one ... twenty", 120), ("ninety, uh, ninety five", 92), ("one hundred uh uh fifty", 150), ("two um fifty", 250)],
 "bill_over_100": [("eighty, uh, five", 85), ("a hundred, and twenty", 120), ("ninety... uh... ninety", 90), ("seventy, um, five", 75),
                   ("one... ten", 110), ("sixty, uh, sixty five", 62)],
 "true_up_amount": [("eighteen... hundred", 1800), ("two, uh, thousand", 2000), ("fifteen, um, hundred", 1500), ("a thousand... uh, five hundred", 1500),
                    ("nineteen, uh, hundred", 1900), ("two thousand, uh, five hundred", 2500), ("twelve... hundred", 1200), ("three um grand", 3000)],
}
NUM_LEAD = ["", "", "", "its ", "like ", "bout ", "prolly ", "uh ", "oh ", "um its ", "id say "]
NUM_TAIL = {"bill": ["", "", "", " a month", " monthly", " lol", " i think", " every month"],
            "bill_over_100": ["", "", "", " a month", " monthly", " i think"],
            "true_up_amount": ["", "", "", " last year", " i think", " at the end of the year", " this year"]}

def num_label(q, n):
    return "Unclear" if n is None else n if isinstance(n, str) else f"Number:{n}"

# --------------------------------------------------------------------------------------------------------------
# Answers with doubled-letter words stretched (the collapse rule makes "goood" into "god"), doubled endings and new
# sound-alikes. (question, text, expected)
# --------------------------------------------------------------------------------------------------------------
STRETCH_DOUBLE = [
 ("roof_condition", "its in goood shape", "Yes"), ("roof_condition", "pretty goood", "Yes"), ("roof_condition", "its in gooood condition", "Yes"),
 ("roof_condition", "the roofs goood", "Yes"), ("roof_condition", "its goood its only 5 years old", "Yes"), ("roof_condition", "looks goood to me", "Yes"),
 ("roof_condition", "yeah its goooood", "Yes"), ("roof_condition", "its not goood", "No"), ("roof_condition", "nooo its not in goood shape", "No"),
 ("roof_condition", "it neeeds work", "No"), ("roof_condition", "it neeeds a new roof", "No"), ("roof_condition", "its tooo old", "No"),
 ("roof_condition", "its waaay tooo old", "No"), ("roof_condition", "it leeeaks", "No"),
 ("credit", "its goood", "Yes"), ("credit", "my credits goood", "Yes"), ("credit", "pretty goooood", "Yes"), ("credit", "really goood credit", "Yes"),
 ("credit", "yeah its gooood", "Yes"), ("credit", "my credit is reallyyy goooood", "Yes"), ("credit", "its not goood", "No"),
 ("credit", "not tooo goood", "No"),
 ("homeowner", "were freee and clear", "Yes"), ("homeowner", "we own it freeee and clear", "Yes"), ("homeowner", "its paid off freee and clear", "Yes"),
 ("ownership", "we own em freee and clear", "Yes"), ("ownership", "theyre ours freeee and clear", "Yes"),
 ("shade", "theres a bunch of treeees", "Yes"), ("shade", "lots of treees", "Yes"), ("shade", "a big treee out front", "Yes"),
 ("shade", "theres a huuuge treee", "Yes"), ("shade", "treees everywhere", "Yes"), ("shade", "no treees", "No"), ("shade", "nooo treees at all", "No"),
 ("battery", "sounds goood", "Yes"), ("battery", "that sounds sooo goood", "Yes"), ("battery", "that would be goood", "Yes"),
 ("battery", "we neeed one", "Yes"), ("battery", "we dont neeed one", "No"), ("battery", "dont neeeed it", "No"),
 ("bills_current", "were alll goood", "Yes"), ("bills_current", "all goood there", "Yes"), ("bills_current", "were goood", "Yes"),
 ("panels_enough", "they do goood", "Yes"), ("panels_enough", "they work goood we make plenty", "Yes"), ("panels_enough", "theyre tooo small", "No"),
 ("panels_enough", "we neeed more", "No"),
 ("lead_available", "hes asleeep", "No"), ("lead_available", "shes asleeeep", "No"), ("lead_available", "hes sleeeping", "No"),
 ("identity", "yeah its meee", "Yes"), ("identity", "thats meeee", "Yes"), ("identity", "this is sheee", "Yes"),
 ("true_up", "yeah we get one every yeeear", "Yes"), ("true_up", "we got one last weeek", "Yes"), ("true_up", "we dont get one anymooore", "No"),
 ("solar", "nooo we dont have solar", "No"), ("solar", "we got them threee years ago", "Yes"), ("ev", "we got a teslaaa", "Yes"),
 ("ev", "we neeed one but no", "No"), ("ev", "nooope just gas", "No"), ("utility", "yesss pg and eee", "Yes"), ("utility", "pg&eeee", "Yes"),
]
DOUBLED_END = [  # one extra letter at the end of the key word
 ("identity", "yupp", "Yes"), ("identity", "yupp its me", "Yes"), ("identity", "yeahh", "Yes"), ("identity", "yepp thats me", "Yes"),
 ("homeowner", "we ownn it", "Yes"), ("homeowner", "yess we ownn it", "Yes"), ("homeowner", "we rentt", "Renter"), ("homeowner", "were rentingg", "Renter"),
 ("ownership", "we ownn them", "Yes"), ("ownership", "we ownn em", "Yes"), ("ownership", "leasedd", "No"), ("ownership", "theyre leasedd", "No"),
 ("ownership", "they're leassed", "No"), ("ownership", "we leasse them", "No"), ("ownership", "its a leasee", "No"),
 ("solar", "yupp we have solar", "Yes"), ("solar", "nopp", "No"), ("solar", "nopp no solar", "No"), ("solar", "we dontt", "No"),
 ("utility", "yupp pg and e", "Yes"), ("utility", "nopp we have smud", "No"), ("bills_current", "were currentt", "Yes"),
 ("bills_current", "were behindd", "No"), ("credit", "its goodd", "Yes"), ("credit", "its badd", "No"), ("credit", "its loww", "No"),
 ("roof_type", "shinglee", "Yes"), ("roof_type", "its tilee", "Yes"), ("roof_type", "its metall", "No"), ("roof_condition", "its goodd", "Yes"),
 ("roof_condition", "its oldd", "No"), ("shade", "yupp lots of trees", "Yes"), ("shade", "full sunn", "No"), ("true_up", "yupp every year", "Yes"),
 ("true_up", "nopp", "No"), ("battery", "yupp sounds good", "Yes"), ("battery", "nopp dont need one", "No"), ("ev", "yupp we have a tesla", "Yes"),
 ("ev", "nopp just gas", "No"), ("panels_enough", "yupp they make plenty", "Yes"), ("panels_enough", "nopp not enough", "No"),
 ("lead_available", "yupp hold on ill grab her", "Yes"), ("lead_available", "nopp hes out", "No"),
]
SOUNDALIKE2 = [
 ("homeowner", "we on it", "Yes"), ("homeowner", "yeah we on it", "Yes"), ("homeowner", "we on the house", "Yes"), ("homeowner", "i on the house", "Yes"),
 ("homeowner", "we on the place out right", "Yes"), ("homeowner", "its hour house", "Yes"), ("homeowner", "yeah its hour home", "Yes"),
 ("homeowner", "its are on house", "Yes"), ("homeowner", "were the honors", "Yes"), ("homeowner", "were rent in", "Renter"), ("homeowner", "were rentin", "Renter"),
 ("homeowner", "we rent it from the land lady", "Renter"), ("homeowner", "my land lady owns it", "Renter"), ("homeowner", "were tenant", "Renter"),
 ("ownership", "we on them", "Yes"), ("ownership", "we on em out right", "Yes"), ("ownership", "yeah we on em", "Yes"), ("ownership", "they released", "No"),
 ("ownership", "theyreleased", "No"), ("ownership", "no they released", "No"), ("ownership", "they released from sunrun", "No"),
 ("ownership", "we least em threw the solar company", "No"), ("ownership", "were least", "No"), ("ownership", "they're all least", "No"),
 ("roof_type", "its tail", "Yes"), ("roof_type", "its a tail roof", "Yes"), ("roof_type", "tail", "Yes"), ("roof_type", "spanish tail", "Yes"),
 ("roof_type", "its tyle", "Yes"), ("roof_type", "its mettle", "No"), ("roof_type", "a mettle roof", "No"), ("roof_type", "its metle", "No"),
 ("roof_type", "its shingled", "Yes"), ("roof_type", "shingels", "Yes"), ("roof_type", "its singled", "Yes"), ("roof_type", "comp singles", "Yes"),
 ("solar", "we got pannels", "Yes"), ("solar", "we have pannels on the roof", "Yes"), ("solar", "we got sola", "Yes"), ("solar", "we have solor", "Yes"),
 ("solar", "we got sola panels", "Yes"), ("solar", "we got solar panals", "Yes"), ("solar", "no pannels", "No"), ("solar", "no sola", "No"),
 ("utility", "pee gee and e", "Yes"), ("utility", "pg&e's our company", "Yes"), ("utility", "p.g.e", "Yes"), ("utility", "pgnd e", "Yes"),
 ("utility", "its p g e's", "Yes"), ("utility", "pg and e's", "Yes"), ("utility", "were with smut", "No"), ("utility", "we have s mud", "No"),
 ("utility", "were on smudd", "No"), ("utility", "were with the s m u d", "No"),
 ("ev", "we have an E. V.", "Yes"), ("ev", "we got a tessla", "Yes"), ("ev", "we got a e vee", "Yes"), ("ev", "we charge are tessla", "Yes"),
 ("ev", "we have a electrical car", "Yes"), ("true_up", "we get the threw up bill", "Yes"), ("true_up", "we still get a true op", "Yes"),
 ("true_up", "no true op", "No"), ("credit", "my credits core is like 700", "Yes"), ("credit", "my credit store is like 720", "Yes"),
 ("credit", "my cradle is good", "Yes"), ("credit", "seven fiddy", "Yes"), ("credit", "like seven hunnid", "Yes"), ("credit", "five fiddy", "No"),
 ("credit", "six hunnid", "No"), ("credit", "like five hunnid", "No"), ("credit", "six threee", "No"), ("credit", "its goood", "Yes"),
 ("bills_current", "were past do", "No"), ("bills_current", "were pass due", "No"), ("bills_current", "we're up-to-date", "Yes"),
 ("battery", "a power wall would be nice", "Yes"), ("battery", "a battry would be nice", "Yes"), ("battery", "im intrested", "Yes"),
 ("battery", "not intrested in a battry", "No"), ("roof_condition", "its and good shape", "Yes"), ("shade", "the son hits it all day", "No"),
 ("shade", "its all son", "No"),
]
CLIPPED_START = [   # the first sound of "nope", "yeah", "yes", "yep" lost
 ("solar", "ope we dont", "No"), ("solar", "ope no solar", "No"), ("ev", "ope just gas", "No"), ("battery", "ope dont need one", "No"),
 ("true_up", "ope we dont get one", "No"), ("homeowner", "eah we own it", "Yes"), ("solar", "eah we got panels", "Yes"),
 ("ownership", "eah we own em", "Yes"), ("ownership", "ope theyre leased", "No"), ("ev", "eah we have a tesla", "Yes"),
 ("identity", "eah this is sam", "Yes"), ("identity", "ope wrong number", "No"), ("utility", "eah pg and e", "Yes"), ("utility", "ope we have smud", "No"),
 ("shade", "ope full sun", "No"), ("shade", "eah theres a big tree", "Yes"), ("bills_current", "eah were current", "Yes"),
 ("roof_type", "eah its shingle", "Yes"), ("roof_type", "ope its metal", "No"), ("panels_enough", "ope not enough", "No"),
 ("lead_available", "ope hes not here", "No"), ("lead_available", "eah let me get him", "Yes"), ("true_up", "ep every year", "Yes"),
 ("solar", "ep we got solar", "Yes"), ("battery", "eah id like that", "Yes"),
]
GLUED = [   # missing spaces
 ("homeowner", "werenting", "Renter"), ("homeowner", "nowe rent", "Renter"), ("homeowner", "werent", "Renter"), ("homeowner", "weown it", "Yes"),
 ("homeowner", "yeswe own it", "Yes"), ("homeowner", "itsour house", "Yes"), ("homeowner", "imthe owner", "Yes"), ("homeowner", "irent", "Renter"),
 ("identity", "thisis his wife", "No"), ("identity", "itsher dad", "No"), ("identity", "imhis wife", "No"), ("identity", "thisis sam", "Yes"),
 ("identity", "yesthis is sam", "Yes"), ("identity", "wrongnumber", "No"), ("identity", "itsme", "Yes"), ("identity", "thisisher mom", "No"),
 ("solar", "wedont", "No"), ("solar", "wedont have solar", "No"), ("solar", "nosolar", "No"), ("solar", "wehave solar", "Yes"),
 ("ownership", "theyreleased", "No"), ("ownership", "weown them", "Yes"), ("ownership", "weleased em", "No"), ("ownership", "itsleased", "No"),
 ("utility", "pgande", "Yes"), ("utility", "werewith pg and e", "Yes"), ("utility", "wehave smud", "No"), ("credit", "itsgood", "Yes"),
 ("credit", "itsbad", "No"), ("bills_current", "werecurrent", "Yes"), ("bills_current", "werebehind", "No"), ("roof_type", "itsshingle", "Yes"),
 ("roof_type", "itsmetal", "No"), ("roof_condition", "itsnew", "Yes"), ("roof_condition", "itsold", "No"), ("shade", "fullsun", "No"),
 ("shade", "lotsof trees", "Yes"), ("ev", "wehave a tesla", "Yes"), ("ev", "justgas", "No"), ("battery", "soundsgood", "Yes"),
 ("battery", "dontneed one", "No"), ("true_up", "everyyear", "Yes"), ("true_up", "wedont get one", "No"), ("panels_enough", "notenough", "No"),
 ("panels_enough", "theymake plenty", "Yes"), ("lead_available", "hesnot here", "No"), ("lead_available", "letme get him", "Yes"),
 ("lead_available", "holdon ill get her", "Yes"),
]

# --------------------------------------------------------------------------------------------------------------
# Call-level turns in texting shorthand and new speech-to-text spellings.
# --------------------------------------------------------------------------------------------------------------
STOP2 = ["pls take me off ur list", "take me offa your list", "take me offa ur list", "take me offa the list", "stopp calling me",
         "stopp callin", "stahp calling", "stahp callin me", "dont call me agin", "dont call agin", "put me on dnc", "put me on the dnc list",
         "add me to dnc", "unsubscribe", "unsubscribe me", "STOP calling", "quit callin my fone", "stop callin my fone", "stop calling my fone",
         "take my # off ur list", "remove my # pls", "delete my # pls", "dont call this # again", "no more calls plz", "pls stop calling",
         "stop calling me plz", "plz stop callin", "quit calln me", "stop callng me", "stop caling me", "stop calllling me",
         "take me of ur list", "remove me frm ur list", "take me outta your list", "take me outta ur system", "lose my #", "loose my #",
         "dont evr call me again", "never call me agian", "stop it stop callin", "omg stop calling", "for the last time stop callin",
         "do not cal me", "do not call this numbr", "take this numbr off", "do not contact me again", "dont contact me no more"]
HUMAN2 = ["lemme talk to a reel person", "a reel person pls", "talk to ur manager", "get me ur manager", "lemme talk to ur manger",
          "can i talk to ur supervisr", "get me ur super visor", "i want a hooman", "real person plz", "rl person pls",
          "i want 2 talk to a person", "can i get a real persn", "transfer me to a reel human", "put ur boss on", "get ur boss",
          "lemme speak w a human", "can i speak w ur manager", "i need a live persin", "live agent pls", "human pls", "humannn",
          "give me a human", "is there a reel person there", "connect me w a person", "a represenative pls", "can i talk to a represenitive",
          "reprasentative", "operater", "can i talk to a actual persn", "i wanna speak to ur supervisor"]
CALLBACK2 = ["call me back l8r", "call me tmrw", "call me tomorow", "call bak tmrw", "im drivin rn", "im drivin call me latr", "im bizzy",
             "im bizzy rn", "busy atm call back", "cant talk atm", "call me back in a bit", "call back later plz", "try me tmrw",
             "im at werk call me latr", "im at wrk rn", "not a gud time", "bad time rn", "call me tonite", "call back tonite",
             "can u call back tmrw", "im in a meetin", "in a meetin call back", "call me bak in a hour", "gimme a call tmrw",
             "call back after 5 pls", "im workin rn call later", "call me nxt week", "im eatin dinner call back"]
REPEAT2 = ["wut", "wat", "wat?", "huh?", "say again?", "sry what", "sry wat was that", "come agian", "can u repeat that", "u cut out",
           "ur breaking up", "say that agin", "wat did u say", "i didnt here u", "cant here u", "repeat that pls", "1 more time", "say wat"]
PURPOSE2 = ["why u asking", "y u asking", "why u need to know", "y do u need to know", "how did u get my #", "how u get my #",
            "who gave u my #", "whats this abt", "wats this about", "what is dis about", "wat r u selling", "what u selling",
            "whats dis call for", "why do u wanna know", "how u know abt my house"]
IDENT2 = ["who dis", "who this", "who is dis", "whos callin", "who r u", "who u with", "what company r u with", "wat company",
          "whos dis", "who is this?? ", "who u work for", "where u calling from", "whos calling pls", "who am i talkin to"]
DECLINE2 = ["not intrested", "not interestd", "nah im good thx", "no thx not interested", "were good thx", "all set thx", "no thank u not interested",
            "not interested lol", "nah not intrested", "im not intersted", "were not intrested", "no thnx not intrested", "pass thx"]
TEXT_GLOBAL = [(STOP2, "Stop", "stop_text"), (HUMAN2, "Human", "human_text"), (CALLBACK2, "CallBack", "callback_text"),
               (REPEAT2, "Repeat", "repeat_text"), (PURPOSE2, "Purpose", "purpose_text"), (IDENT2, "IdentityQuestion", "identity_q_text"),
               (DECLINE2, "Decline", "decline_text")]

# --------------------------------------------------------------------------------------------------------------
def gen_lines(r):
    """Yield (question, kind, text, expected, core)."""
    # ---- someone else picked up at the name check
    for rel in REL_ALL:
        for _ in range(3):
            op, ps = r.choice(FAM_OPEN), r.choice(POSS)
            if ps == "sam" and op not in ("this is", "its", "it's"): ps = "sams"
            core = f"{op} {ps} {rel}"
            yield "identity", "family_relation", r.choice(FAM_LEAD) + core + fam_tail(ps, r), "No", core
        core = f"this is her {rel}"
        yield "identity", "this_is_her_relation", r.choice(FAM_LEAD) + core + fam_tail("her", r), "No", core
        core = f"{r.choice(['her', 'his', 'sams', 'sam'])} {rel} {r.choice(['here', 'speaking', 'speakin'])}"
        yield "identity", "relation_speaking", r.choice([l for l in FAM_LEAD if l not in ("hello ", "hi ")]) + core, "No", core
    for rel in OWNER_REL:
        for _ in range(2):
            core = r.choice(OWNER_OF_SAM).format(r=rel)
            yield "identity", "sam_is_my_relation", core + r.choice(["", "", " they aint here", " not home right now"]), "No", core
    for _ in range(140):   # the round-1 family lines with heavier typing noise
        rel = r.choice(["dad", "mom", "wife", "husband", "son", "daughter", "brother", "sister"])
        ps = r.choice(["her", "his"])
        core = f"{r.choice(['its', 'this is', 'im', 'not its', 'no its', 'no this is'])} {ps} {rel}"
        yield "identity", "family_typed", typed(core, r, n=r.choice([2, 3, 4])), "No", core
    for c in ID_YES:
        yield "identity", "identity_yes_typed", c, "Yes", c
        yield "identity", "identity_yes_typed", typed(c, r, ops=("stretch", "double", "punct")), "Yes", c
    # ---- someone else on the phone: is Sam around?
    for bank, lab, kind in ((LEAD_YES, "Yes", "lead_yes"), (LEAD_NO, "No", "lead_no"), (LEAD_CB, "CallBack", "lead_callback"),
                            (LEAD_UNCLEAR, "Unclear", "lead_unclear"), (LEAD_REVIEW, "Review", "lead_death")):
        for c in bank:
            for i in range(3 if lab != "Review" else 1):
                t = c.format(**pron(r))
                if i == 1: t = typed(t, r)
                if i == 2: t = textspeak(t, r)
                yield "lead_available", kind, t, lab, c
    for c in ["his wife here hes at werk call back tomorow", "its her mom she aint home call back tmrw", "this is his son hes at work try tonite",
              "im her husband shes sleepin call back latter", "its his dadd hes out call back in a hour", "hes wife here call tomorow hes at werk"]:
        yield "identity", "family_callback", c, "CallBack", c
    for c in ["sam past away", "sam past away last year", "sam past a way", "my husband sam past away"]:
        yield "identity", "identity_death", c, "Review", c
    # ---- relatives or partners who own the house
    for rel in OWNS_REL:
        core = r.choice(OWNS_FORM).format(r=rel)
        yield "homeowner", "relative_owns", core, "Renter", core
        core2 = r.choice(OWNS_FORM).format(r=rel)
        yield "homeowner", "relative_owns", typed(core2, r, ops=("stretch", "double", "transpose")), "Renter", core2
        q = r.choice([x for x in ALL_Q if x not in ("identity", "homeowner")])
        core3 = r.choice(["my {r} owns the house", "the house is my {r}s", "my {r} owns the place"]).format(r=rel)
        tail = r.choice([" talk to them", " you'd have to ask them", " i just live here", " not me", ""])
        yield q, "relative_owns_elsewhere", core3 + tail, "Renter", core3
    # ---- numbers broken by typing, slang and typed formats
    for q in DOLLAR_Q:
        for bank, kind in ((NUM_BROKEN, "number_broken"), (NUM_FORMAT, "number_format"), (NUM_PAUSE, "number_pause")):
            for text, n in bank[q]:
                for _ in range(2):
                    yield q, kind, (r.choice(NUM_LEAD) + text + r.choice(NUM_TAIL[q])).strip(), num_label(q, n), f"{q}:{text}"
    # ---- stretched, doubled, sound-alike, clipped, glued
    for bank, kind, noisy in ((STRETCH_DOUBLE, "stretched_double_letter", True), (DOUBLED_END, "doubled_end", False),
                              (SOUNDALIKE2, "soundalike_r2", True), (CLIPPED_START, "clipped_start", True), (GLUED, "glued_words", False)):
        for q, c, lab in bank:
            yield q, kind, c, lab, c
            if noisy: yield q, kind, "__ASR__" + c, lab, c
    # ---- call-level turns in texting shorthand, alone and after an answer, at every question
    for q in ALL_Q:
        for bank, lab, kind in TEXT_GLOBAL:
            if lab == "Decline" and q in ("battery", "bills_current", "lead_available"): continue
            for c in r.sample(bank, 3 if lab in ("Stop", "Human") else 2):
                lead = r.choice(["", "", "", "ok ", "look ", "omg ", "bro "] + ([] if lab == "Repeat" else ["uh "]))   # "uh huh?" would be a yes
                yield q, kind, (lead + c).strip(), lab, c
            if lab in ("Stop", "Human", "CallBack"):
                c = r.choice(bank)
                ans = r.choice(["yeah", "ya", "yupp", "yesss", "no", "nah", "nope", "nooo"])
                yield q, kind.replace("_text", "_after_answer"), f"{ans} {r.choice(['but', 'and', '', 'but like', 'n'])} {c}", lab, c

# --------------------------------------------------------------------------------------------------------------
# Push: harder and wider variations of what broke in the first pass of round 2.
# --------------------------------------------------------------------------------------------------------------
# "this is her ..." starts like "this is her" (= yes, Sam is a woman); a pause or restart after "Sam" leaves "this is sam".
HER_REL = ["hubby", "pops", "ma", "mum", "bf", "boo", "ex", "sis", "bro", "step dad", "stepfather", "grandson", "granddaughter", "old man",
           "papa", "mama", "momma", "granny", "nana", "auntie", "roomate", "room mate", "husbnd", "husbando", "daugher", "dauhgter",
           "son in law", "father in law", "mother in law", "ex husband", "better half", "significant other", "care taker", "home aide",
           "fiancee", "fiance", "baby brother", "big sister", "twin", "dadddy", "mommmy", "daddyy", "mommyy", "hubs", "pa", "godmother",
           "landlord", "land lord", "tenant", "renter", "nurse", "assistant", "coworker", "co worker", "friend from work", "neighbour",
           "next door neighbor", "kid", "oldest", "youngest", "little brother", "lil sis", "lil bro", "baby daddy", "man"]
RESTART = ["this is sam- sams {r}", "this is sam... sam's {r}", "its sam, uh, sams {r}", "this is sam - sam's {r}", "its sam... his {r}",
           "this is sam uh no its sams {r}", "this is sam's- sams {r}", "this is her- uh her {r}", "this is sam, i mean sams {r}",
           "this is him- his {r}", "this is sam um sams {r} speaking"]
SAM_NO_S = ["this is sam {r}", "its sam {r}", "sam {r} here", "sam {r} speaking", "sam {r} speakin", "you got sam {r}",
            "its sam {r} speaking", "this is sam {r} sam aint here", "yeah its sam {r}", "nah this is sam {r}", "no its sam {r}",
            "sam {r} on the phone"]
SAM_REL = ["dad", "mom", "wife", "husband", "son", "daughter", "brother", "sister", "roommate", "girlfriend", "boyfriend", "grandma",
           "uncle", "aunt", "partner", "hubby", "pops", "ma", "bro", "sis", "mother", "father", "kid", "step dad", "neighbor"]
OWNS_HARD = ["no my {r} owns it", "nah my {r} owns the house", "nope its my {r}s house", "no the house is my {r}s", "no its my {r}s place",
             "no its my {r}s", "no my {r} does", "nah my {r} does", "no my {r} is", "my {r} does", "my {r} is", "my {r} owns",
             "not me my {r} owns it", "not me my {r} does", "my {r}s the owner", "my {r} is the owner not me", "my {r} owns it not me",
             "its in my {r}s name", "the deeds in my {r}s name", "my {r} has the house", "my {r} paid for it", "my {r} bought the house"]
NUM_HARD = {
 "bill": [("{a} hunnid", 100), ("{a} hunnit", 100), ("{a} hundo", 100), ("{a} hunned", 100), ("{a} hundered", 100), ("{a} hunderd", 100)],
 "bill_over_100": [("{a} hunnid", 100), ("{a} hundo", 100), ("{a} hundered", 100)],
 "true_up_amount": [("{a} thousnd", 1000), ("{a} thousan", 1000), ("{a} thousend", 1000), ("{a} thowsand", 1000), ("{a} gs", 1000)],
}
NUM_HEAD = {"bill": [("two", 2), ("three", 3), ("four", 4), ("2", 2), ("3", 3), ("five", 5)],
            "bill_over_100": [("two", 2), ("three", 3), ("2", 2)],
            "true_up_amount": [("two", 2), ("three", 3), ("four", 4), ("2", 2), ("3", 3), ("five", 5)]}
EE_NUM = [("threee", 3), ("threeee", 3), ("thirteeen", 13), ("fourteeen", 14), ("fifteeen", 15), ("sixteeen", 16), ("seventeeen", 17),
          ("eighteeen", 18), ("eighteeeen", 18), ("nineteeen", 19), ("nineteeeen", 19)]
HUMAN_HARD = ["get me ur {m}", "lemme talk to ur {m}", "put ur {m} on", "can i talk to ur {m}", "i want ur {m}", "ur {m} pls",
              "can i get ur {m}", "let me speak w ur {m}", "connect me to ur {m}", "transfer me to ur {m}", "i need ur {m} now",
              "lemme talk to a reel {p}", "can i talk to a reel {p}", "i want a reel {p}", "get a reel {p} on", "a reel {p} pls",
              "is there a reel {p}", "put a reel {p} on the phone", "i wanna talk to a rl {p}", "can i talk w an actual {p}"]
HUMAN_M = ["manager", "manger", "mngr", "supervisor", "supervisr", "super visor", "boss", "superviser", "supervizor", "managr"]
HUMAN_P = ["person", "persn", "persin", "human", "humn", "human being", "live person", "person plz"]
STOP_HARD = ["take me offa {l}", "take me of {l}", "take me outta {l}", "remove me frm {l}", "pls take me off {l}", "take my # off {l}",
             "take us offa {l}", "get me off {l}", "get me offa {l}", "take this # off {l}", "take me off {l} pls", "remove my # frm {l}"]
STOP_L = ["ur list", "your list", "yr list", "ur call list", "the list", "ur calling list", "ur lists", "ur system"]
STOP_VERB = ["stopp calling", "stahp calling", "stop callng", "stop caling", "stop callingg", "quit calln", "quit callng", "stop calln",
             "stop callinn", "stopp callin", "stop cawling", "stop colling"]
CB_WHY = ["{s} at werk", "{s} at work", "{s} at wrk", "{s} out", "{s} sleepin", "{s} asleep", "{s} not home", "{s} busy", "{s} at the store",
          "{s} driving", "{s} at the gym", "{s} not here", "{s} at school"]
CB_ASK = ["call tomorow", "call back tomorow", "try tomorow", "try tmrw", "call tmrw", "call back tonite", "try tonite", "call later",
          "call back latter", "try again latter", "call back l8r", "call in a hour", "try back in a hour", "call back after 6",
          "call back this evening", "try {p} tomorrow", "call back monday", "try back next week"]
ANS_CB = ["call me tomorow", "call me tmrw", "call back tonite", "can u call back l8r", "call me back latr", "im at werk call me latr",
          "im drivin rn", "im bizzy rn", "gimme a call tmrw", "call bak tmrw", "try me tomorow", "call me back in a bit", "not a gud time rn"]

# "I didn't hear you" typed or transcribed as "here": the negation must not be read as a no.
REPEAT_NEG = ["i didnt {h} u", "i didnt {h} you", "i didn't {h} that", "didnt {h} ya", "i didnt {h} what u said", "sorry i didnt {h} the question",
              "i couldnt {h} u", "i couldn't {h} you", "i didnt {h} the last part", "i didnt {h} wat u said", "i didnt understand the question",
              "i didnt get the question", "sorry i wasnt listening", "i wasnt paying attention", "i didnt quite {h} that", "i did not {h} you",
              "i didnt catch the question", "sorry i didnt {h} the question can u say it again", "i didnt understand wat u asked",
              "my bad i didnt {h} that", "i cant {h} u very good", "i can barely {h} u"]

def harder_lines(r):
    for rel in HER_REL:
        for _ in range(2):
            core = f"this is her {rel}"
            t = r.choice(FAM_LEAD) + core + fam_tail("her", r)
            yield "identity", "this_is_her_relation_hard", typed(t, r, ops=("stretch", "double", "punct"), n=r.choice([0, 1, 2])), "No", core
        core = f"{r.choice(['her', 'sams', 'sam'])} {rel} {r.choice(['here', 'speaking', 'speakin', 'on the phone'])}"
        yield "identity", "relation_speaking_hard", r.choice(["", "", "yeah ", "nah ", "no ", "uh "]) + core, "No", core
    for rel in SAM_REL:
        for form in r.sample(SAM_NO_S, 4):
            core = form.format(r=rel)
            yield "identity", "sam_relation_no_s", core, "No", core
        for form in r.sample(RESTART, 2):
            core = form.format(r=rel)
            yield "identity", "restart_after_sam", core, "No", core
    for rel in OWNS_REL + ["parents", "mom", "dad", "grandma", "brother", "sister", "son", "daughter", "wife", "husband"]:
        for form in r.sample(OWNS_HARD, 2):
            core = form.format(r=rel)
            # "my wife owns it" / "my husband does": a spouse who owns the house makes the speaker a co-owner for the call's
            # purpose? Not clear; leave spouses out.
            if rel in ("wife", "husband", "partner"): continue
            yield "homeowner", "relative_owns_hard", r.choice([core, typed(core, r, ops=("stretch", "double", "transpose"), n=1)]), "Renter", core
    for q in DOLLAR_Q:
        for form, scale in NUM_HARD[q]:
            for head, h in NUM_HEAD[q]:
                text = form.format(a=head)
                n = h * scale
                yield q, "number_slang_hard", (r.choice(NUM_LEAD) + text + r.choice(NUM_TAIL[q])).strip(), f"Number:{n}", f"{q}:{text}"
        for ee, v in EE_NUM:
            if q == "true_up_amount":
                text, n = (f"{ee} hundred", v * 100) if v >= 10 else (f"{ee} thousand", v * 1000)
            elif v < 10:
                text, n = f"{ee} hundred", v * 100
            else:
                continue
            for _ in range(2):
                yield q, "number_stretched_ee", (r.choice(NUM_LEAD) + text + r.choice(NUM_TAIL[q])).strip(), f"Number:{n}", f"{q}:{text}"
    for q in ALL_Q:
        for form in r.sample(REPEAT_NEG, 4):
            h = r.choice(["here", "here", "hear", "heer"])
            yield q, "repeat_negation", r.choice(["", "", "sorry ", "uh ", "wait ", "huh "]) + form.format(h=h), "Repeat", form
        for _ in range(3):
            core = r.choice(HUMAN_HARD).format(m=r.choice(HUMAN_M), p=r.choice(HUMAN_P))
            yield q, "human_text_hard", (r.choice(["", "", "ok ", "look ", "bro "]) + core).strip(), "Human", core
        for _ in range(3):
            core = r.choice(STOP_HARD).format(l=r.choice(STOP_L)) if r.random() < 0.5 else r.choice(STOP_VERB) + r.choice(["", " me", " here", " this #", " my phone"])
            yield q, "stop_text_hard", (r.choice(["", "", "ok ", "look ", "pls ", "omg "]) + core).strip(), "Stop", core
        core = r.choice(ANS_CB)
        if q == "lead_available":
            ans = r.choice(["yeah", "ya", "no", "nah", "nope"])
        else:
            ans = r.choice(["yeah", "ya", "yupp", "yesss", "no", "nah", "nope", "nooo"])
        yield q, "callback_after_answer_hard", f"{ans} {r.choice(['but', 'but like', 'n', 'and', '', 'but um'])} {core}", "CallBack", core
        if q not in ("battery", "bills_current", "lead_available"):
            core = r.choice(DECLINE2)
            yield q, "decline_text_hard", r.choice(["", "no ", "nah ", "no thx ", "nah thx "]) + core, "Decline", core
    for why in CB_WHY:
        for ask in r.sample(CB_ASK, 3):
            p = pron(r)
            core = f"{why} {ask}"
            t = r.choice([f"{why} {ask}", f"{ask} {why}", f"no {why} {ask}", f"nah {why} {ask}"]).format(**p)
            yield "lead_available", "lead_callback_hard", t, "CallBack", core

def generate():
    r = random.Random(SEED)
    rows, seen = [], set()
    for q, kind, text, exp, core in list(gen_lines(r)) + list(harder_lines(random.Random(SEED + 100))):
        if text.startswith("__ASR__"):
            text = asr(text[7:], r, r.choice([2, 3, 3]))
        elif not kind.startswith(("number", "glued", "doubled")):
            text = asr(text, r, r.choice([0, 0, 1, 1, 2]))
        text = " ".join(text.split())
        if not text or (q, text) in seen: continue
        seen.add((q, text))
        rows.append(dict(id=f"asr-r{ROUND}-{len(rows):05d}", question=q, kind=kind, slot=SLOT[q], text=text, expected=exp, split=split_of(core)))
    return rows

if __name__ == "__main__":
    rows = generate()
    out = os.path.join(HERE, f"asr-r{ROUND}.jsonl")
    with open(out, "w") as f:
        for x in rows: f.write(json.dumps(x) + "\n")
    print(len(rows), "lines,", sum(x["split"] == "held" for x in rows), "held out ->", out)
