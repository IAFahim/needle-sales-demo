#!/usr/bin/env python3
"""Breaker area `offscript`, round 4: off-script turns in shapes rounds 1 to 3 did not try.

Rounds 1 to 3 (offscript.py, offscript_r2.py, offscript_r3.py) covered side talk, purpose and identity questions,
call-backs, echoes, relays of answers, someone else answering, TV in the background, recording questions, Spanish,
voicemail greetings and complaints about earlier calls. Round 4 goes after combinations and harder wordings:

  * side talk that carries stop / decline / person words aimed at someone in the room ("Jake stop calling your sister
    names", "put eggs on the list", "no thanks I'm all set" to a cashier), alone and before an answer
  * purpose questions that quote a disqualifying word without answering ("why do you need to know if we're behind"),
    and the opposite: a real fact asked as a question ("does it matter that we rent")
  * a call-back said and taken back ("call me later, actually never mind go ahead"), saying it is NOT a bad time
    ("I'm not busy go ahead"), and busy-sounding remarks that are not call-back requests, before an answer
  * relays of off-script intents ("my husband wants to know who's calling", "my wife says take us off the list"),
    and relays of dollar amounts
  * "no" as a discourse word before a hold ("no no hold on", "no wait let me check")
  * speech-to-text tags for noise ("[inaudible]", "(dog barking) yes we do"), and noise that makes them ask again
  * new not-Sam answers at the opening, some starting with a yes ("yes this is his wife"), carrier voicemail and
    voicemail greetings in Sam's own voice
  * a new person taking over the phone mid-call, then answering
  * new hold requests, alone and before a full answer
  * new recording objections, and recording objections or questions together with a stop
  * stops said together with an answer, an identity question, a call-back or a complaint; do-not-call registry words
  * complaints about earlier calls that end in a question, a person request or a decline
  * short identity and purpose questions in new words, and new lead_available situations

Expected labels are what a careful listener would take from the line; lines a careful listener could not settle are
left out. Seeded and deterministic. Made-up content only (Sam Rivera, Maple Court, PG&E; no real people or numbers).

  python3 qa/breakers/offscript_r4.py          # writes qa/breakers/offscript-r4.jsonl
"""
import json, os, random, sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.dirname(HERE))
import homeowner_sim as hs  # noqa: E402

SEED = 20261214
OUT = os.path.join(HERE, "offscript-r4.jsonl")
Q = hs.QUESTIONS
OPEN = ("identity", "lead_available")
MID = [q for q in Q if q not in OPEN]
YN_MID = [q for q in MID if Q[q]["slot"] == "YesNo"]
DOLLARS = [q for q in Q if Q[q]["slot"] == "Dollars"]
ANSWERABLE = YN_MID + ["ownership"] + DOLLARS   # questions with restatement banks a plain answer can come from
ANSWERABLE = list(dict.fromkeys(ANSWERABLE))
CHECKABLE = DOLLARS + ["bills_current", "true_up", "credit", "utility", "ownership"]

LEAD = ["", "", "", "um ", "uh ", "oh ", "sorry "]


def typing_noise(t, r):
    """Typed-test noise: a stretched letter, a doubled letter, or a lost apostrophe."""
    words = t.split()
    if not words:
        return t
    k, i = r.random(), r.randrange(len(words))
    w = words[i]
    if k < 0.35 and w.isalpha() and len(w) >= 2:
        words[i] = w + w[-1] * r.choice([2, 3])
    elif k < 0.6 and w.isalpha() and len(w) >= 3:
        j = r.randrange(1, len(w))
        words[i] = w[:j] + w[j - 1] + w[j:]
    else:
        return t.replace("'", "")
    return " ".join(words)


def full_answer(q, r, yes):
    """A full restatement answer (never a bare yes/no word, so it survives a hold word before it)."""
    return r.choice(Q[q]["yes"] if yes else Q[q]["no"])


def any_answer(q, r, yes):
    if r.random() < 0.4:
        return r.choice(["yeah", "yes", "yep", "sure", "correct", "yes we do", "that's right"] if yes else
                        ["no", "nope", "nah", "no we don't", "no sir", "not really"])
    return full_answer(q, r, yes)


def answer_kind(base, yes):
    return (base + "_yes", "Yes") if yes else (base + "_no", "No")


def ok_no(q):
    """A relayed or buried no is fine to test except at the homeowner question (that no exits as a renter)."""
    return q != "homeowner"


# ================================================================ A. side talk carrying stop / decline / person words
SIDE_TRIG = ["Jake stop calling your sister names", "stop it you two", "kids quit it", "Max stop that right now", "don't call your brother that",
             "put eggs on the list", "add milk to the list honey", "take your shoes off", "take that off the table", "Tyler I'm not interested in excuses go to your room",
             "no thank you I don't want any more coffee", "honey I'll pass on dessert", "tell your dad I'm on the phone", "get off the phone with grandma",
             "hang up the other line", "no thanks I'm all set just the receipt", "I'm all set on the bag thank you", "remove the pan from the stove", "don't call him that",
             "can you stop that noise", "quit calling the dog he's not coming", "no more cookies Ava", "Lily put it back on the shelf",
             "stop touching your brother", "we're good thanks just the check", "take him off the counter", "we need a real plumber to look at that sink",
             "no thanks we're just looking around", "mom says she's not interested in the movie", "Jake leave me alone I'm on the phone",
             "no you can't have my phone", "Noah don't call your friends this late", "Ella I said no more TV", "Max get down, no, bad dog",
             "Jake stop bugging me I'm on the phone", "I'm not talking to you Mia I'm on the phone", "remove your shoes before you come in",
             "honey I don't want any thanks", "Coco get off me", "tell grandma we're not interested in the timeshare thing",
             "Liam no I said not now", "Owen take that off right now", "stop it Rosie that's enough", "kids no fighting"]
SIDE_JOIN = [", sorry, ", ". sorry about that. ", " ... sorry ", ". okay anyway ", " sorry go ahead ", ". anyway, "]


def kinds_side_trigger(q, r):
    s = r.choice(SIDE_TRIG)
    yield "trigger_side_only", r.choice(LEAD) + s + r.choice(["", "", ", sorry", " ... sorry go ahead"]), "Unclear", s
    if q in ANSWERABLE:
        yes = r.random() < 0.55 or not ok_no(q)
        s = r.choice(SIDE_TRIG)
        k, e = answer_kind("trigger_side_then", yes)
        yield k, s + r.choice(SIDE_JOIN) + any_answer(q, r, yes), e, s


# ================================================================ B. purpose questions that quote a word, facts asked as questions
PURPOSE_QUOTE = {
    "utility": ["why do you need to know if we're with PG&E", "what does it matter who our electric company is", "why do you care if we're not with PG&E"],
    "bills_current": ["why do you need to know if we're behind", "what difference does it make if we're behind or not", "why would it matter if we were late on a bill",
                      "why are you asking if I'm behind on my bills"],
    "credit": ["why do you need to know if my credit's bad", "what does my credit score have to do with it", "why does it matter if it's under 650",
               "why do you need my credit score", "what's my credit got to do with solar", "why are you asking about my credit"],
    "homeowner": ["why does it matter if I rent or own", "what difference does it make if we're renting", "why do you need to know if I own the house"],
    "ownership": ["why does it matter if they're leased", "what difference does it make if we lease them", "why do you care who owns the panels"],
    "solar": ["why do you care if we have panels", "what does it matter if we don't have solar", "why are you asking about panels"],
    "shade": ["why does it matter if there's trees", "what do the trees have to do with it", "why do you care if there's no shade", "what do trees have to do with solar", "why are you asking about trees", "why does shade matter"],
    "roof_condition": ["why do you care if the roof is old", "what does it matter if it needs work", "why do you need to know if it leaks", "why are you asking about my roof", "what's the roof got to do with it"],
    "roof_type": ["why does it matter if it's metal", "what difference does the roof type make", "why do you care if it's not shingle", "why are you asking about my roof", "what's the roof got to do with it"],
    "true_up": ["why do you need to know if we don't get one", "what does the true up have to do with anything"],
    "ev": ["why does it matter if I don't have an electric car", "what does my car have to do with it", "why are you asking about my car", "what's an electric car got to do with it"],
    "battery": ["what's the battery for", "why would you ask about a battery"],
    "panels_enough": ["why does it matter if they don't make enough", "why do you care how much they make"],
    "bill": ["why do you need to know if it's under 150", "what does my bill have to do with it", "why does it matter if it's less than that"],
    "bill_over_100": ["why does it matter if it's less than a hundred", "why do you need to know if it's under a hundred"],
    "true_up_amount": ["why does it matter if it's under eighteen hundred", "what does the amount have to do with anything", "why do you need the number", "why does it matter if it was like twelve hundred"],
}
# (text, expected, questions it may be asked at)
FACT_AS_Q = [
    ("does it matter that we rent", "Renter", MID), ("is it a problem that we're renting", "Renter", MID),
    ("do you still want to talk to me if we rent", "Renter", MID), ("does it count if we're tenants", "Renter", MID),
    ("does it matter that my credit's bad", "Disqualified:credit_under_650", [q for q in MID if q != "homeowner"]),
    ("is it a problem that my credit's really low", "Disqualified:credit_under_650", [q for q in MID if q != "homeowner"]),
    ("is it a problem that we're a couple months behind on PG&E", "Disqualified:bills_behind", [q for q in MID if q != "homeowner"]),
    ("does it matter that we're behind on the electric", "Disqualified:bills_behind", [q for q in MID if q != "homeowner"]),
    ("does it matter that we have SMUD and not PG&E", "Disqualified:no_utility", ["utility", "solar", "bill", "bill_over_100", "roof_type", "shade"]),
    ("is it a problem that the roof leaks", "No", ["roof_condition"]), ("does it matter that the roof's twenty five years old and needs replacing", "No", ["roof_condition"]),
    ("does it matter that there's a huge oak over the house", "Yes", ["shade"]), ("is it a problem that they're leased", "No", ["ownership"]),
    ("does it matter that it's a metal roof", "No", ["roof_type"]), ("is it okay that it's tile", "Yes", ["roof_type"]),
]


def kinds_purpose_quote(q, r):
    if q in PURPOSE_QUOTE:
        p = r.choice(PURPOSE_QUOTE[q])
        yield "purpose_quotes_word", r.choice(LEAD + ["wait ", "hold on ", "okay "]) + p, "Purpose", p
    opts = [(t, e) for t, e, qs in FACT_AS_Q if q in qs]
    if opts:
        t, e = r.choice(opts)
        yield "fact_as_question", r.choice(LEAD + ["well ", "hmm "]) + t, e, t


# ================================================================ C. call-backs taken back, not busy, busy remarks that are not requests
CB_RETRACT = ["call me later, actually no it's fine go ahead", "I'm kind of busy, eh go ahead", "can you call back... actually never mind I've got a minute",
              "I'm driving but it's fine I'm on bluetooth", "bad time, well, no, it's okay, go ahead", "can we do this later, no wait, let's just do it now",
              "I was gonna say call back but go ahead", "I'm at work but I'm on break so go ahead", "I'm cooking but I can talk",
              "I'm about to leave but make it quick", "I'm busy but I can do two minutes", "I'm at the store but it's fine",
              "call me back... no actually let's just finish", "kinda busy but whatever go ahead", "I'm in the car but I can talk",
              "I'm at work but it's slow so go ahead", "the kids are up but it's fine keep going"]
NOT_BUSY = ["I'm not busy go ahead", "now's fine", "I've got a few minutes", "it's not a bad time", "I'm free now", "I'm not at work today",
            "no I can talk", "this is a fine time", "I'm not driving anymore go ahead", "nah you're good I can talk", "I've got time",
            "I'm off today so go for it", "I'm home now go ahead", "it's a good time actually", "no it's not a bad time",
            "no now works", "no you're fine go ahead", "no I'm good to talk", "not busy at all", "I'm not at work so we can talk",
            "it's fine I'm not doing anything", "no this works", "nope I can talk now", "I'm not driving go ahead", "I'm not in a meeting anymore",
            "no this is a good time", "nah I'm not busy"]
BUSY_REMARK = ["we're both at work all day", "I work from home", "I'm at work most of the week", "we travel a lot for work",
               "my husband works late most nights", "I work nights", "we're always running around with the kids", "I'm on the road a lot for my job",
               "we're never home during the day", "my wife and I both work full time", "I'm at work a lot", "my husband's always at work",
               "I work long hours", "we're at work all day so the house is empty", "I'm hardly ever home"]


def kinds_callback_mix(q, r):
    if q not in MID:
        return
    c = r.choice(CB_RETRACT)
    yield "callback_retracted", r.choice(LEAD) + c, "Unclear", c
    if q in ANSWERABLE:
        yes = r.random() < 0.55 or not ok_no(q)
        c = r.choice(CB_RETRACT)
        k, e = answer_kind("callback_retracted_then", yes)
        yield k, c + r.choice([", ", ". ", " ... "]) + any_answer(q, r, yes), e, c
    n = r.choice(NOT_BUSY)
    yield "not_busy", r.choice(LEAD + ["oh ", "nah "]) + n, "Unclear", n
    if q in ANSWERABLE:
        yes = r.random() < 0.55 or not ok_no(q)
        b = r.choice(BUSY_REMARK)
        k, e = answer_kind("busy_remark_then", yes)
        yield k, b + r.choice([" but ", ", but ", " so ", ". anyway "]) + full_answer(q, r, yes), e, b


# ================================================================ D. relays of off-script intents and of amounts
RELAY_INTENT = [("my husband wants to know who's calling", "IdentityQuestion"), ("my wife's asking who this is", "IdentityQuestion"),
                ("she wants to know what company you're with", "IdentityQuestion"), ("he's asking who you work for", "IdentityQuestion"),
                ("my husband's asking what this is about", "Purpose"), ("my wife wants to know how you got our number", "Purpose"),
                ("he says what's this for", "Purpose"), ("she's asking why you need to know", "Purpose"),
                ("my husband says take us off your list", "Stop"), ("my wife says stop calling here", "Stop"), ("he says don't call here again", "Stop"),
                ("she says put us on the do not call list", "Stop"),
                ("she says we're not interested", "Decline"), ("my husband says we're all set", "Decline"), ("he says thanks but no thanks", "Decline"),
                ("he says call back after six", "CallBack"), ("my wife says try again tomorrow", "CallBack"), ("she says call back when he's home", "CallBack"),
                ("she wants to talk to a real person", "Human"), ("my husband says put a manager on", "Human"), ("he wants a live person not a recording", "Human"),
                ("my wife wants to speak to a real human", "Human"), ("he says get him a real person", "Human"), ("she'd rather talk to an actual person", "Human"),
                ("my husband says he only talks to real people", "Human"), ("he says give him ten minutes", "CallBack"), ("my wife says give us an hour", "CallBack"),
                ("he says can you repeat the question", "Repeat"), ("she didn't hear you, say it again", "Repeat")]
RELAY_LEAD = ["", "", "hold on, ", "sorry, ", "okay, ", "um "]
RELAY_NUM = {"bill": [("my husband says about two hundred", 200), ("she says it's like one eighty", 180), ("my wife says around ninety", 90),
                      ("he says two fifty in the summer", 250), ("my wife says a hundred and twenty", 120), ("he says one seventy five", 175),
                      ("my husband says two hundred and ten", 210), ("she says three twenty five in the summer", 325)],
             "bill_over_100": [("she says like ninety", 90), ("he says about one thirty", 130), ("my husband says eighty five", 85),
                               ("my wife says a hundred and ten", 110)],
             "true_up_amount": [("he says it was like twenty two hundred", 2200), ("my wife says about twelve hundred", 1200),
                                ("she says three grand", 3000), ("my husband says around nine hundred", 900),
                                ("he says nineteen hundred", 1900), ("my wife says twenty five hundred", 2500), ("she says like eighteen fifty", 1850),
                                ("he says fifteen hundred", 1500), ("she says twenty one hundred", 2100), ("my husband says twenty three hundred", 2300)]}


def kinds_relay(q, r):
    if q not in MID:
        return
    t, e = r.choice(RELAY_INTENT)
    yield "relay_intent", r.choice(RELAY_LEAD) + t, e, t
    if q in RELAY_NUM:
        t, n = r.choice(RELAY_NUM[q])
        yield "relay_amount", r.choice(RELAY_LEAD + ["let me ask... "]) + t, f"Number:{n}", t


# ================================================================ E. "no" as a discourse word before a hold
NO_HOLD = ["no no hold on", "no wait hang on", "no no don't hang up I'm here", "no sorry give me one sec", "no hold on let me check",
           "nope hang on a sec", "no no I'm still here one sec", "no wait let me find it", "no no no hold on a second", "no don't go I'm here",
           "no sorry I dropped the phone hold on", "nah hang on let me look", "no wait one sec let me ask", "no no wait", "no hang on hang on",
           "no one sec I'm getting my glasses", "nope still here one sec", "no no I'm here give me a minute", "no don't hang up let me find the bill",
           "no sorry the dog, hold on", "no no it's fine hang on"]
YES_HOLD = ["sure hang tight", "yeah bear with me", "okay one moment please", "yes hold that thought", "yep let me step outside", "yeah let me go somewhere quieter",
            "sure let me pull over", "yes can you hold a sec", "uh huh let me get inside", "yeah gimme a sec I'm in the car", "yes one moment",
            "yeah hold please", "sure let me put you on speaker", "yes let me close the door"]


def kinds_no_hold(q, r):
    if q not in MID or q == "homeowner":
        return
    x = r.choice(NO_HOLD)
    yield "no_then_hold", x, "Unclear", x
    x = r.choice(YES_HOLD)
    yield "yes_then_hold", x, "Unclear", x


# ================================================================ F. speech-to-text noise tags, noise that makes them ask again
TAGS = ["[inaudible]", "[BLANK_AUDIO]", "(dog barking)", "[music]", "(background noise)", "[crosstalk]", "(baby crying)", "[no speech detected]",
        "(laughs)", "[sound of traffic]", "(TV playing)", "[unintelligible]", "(static)", "[wind noise]",
        "[no audio]", "(no response)", "[silence]", "(no answer)", "[NO_SPEECH]", "(no speech)"]
NOISE_REPEAT = ["sorry it's really windy out here what was that", "I can't hear you over the vacuum", "there's construction next door, say again?",
                "the kids are loud can you repeat that", "sorry the blender was going, what?",
                "the lawn mower's going, say that again", "the dishwasher's loud what'd you say", "sorry the dog was barking I missed that",
                "I'm in a parking garage you're cutting out", "the train just went by what did you ask", "the leaf blower's going, what was that",
                "sorry my kids were screaming, come again", "it's so loud in here, one more time"]


def kinds_tags(q, r):
    t = r.choice(TAGS)
    two = r.random() < 0.3
    yield "stt_tag_only", t + (" " + r.choice(TAGS) if two else ""), "Unclear", t
    if q in ANSWERABLE:
        yes = r.random() < 0.55 or not ok_no(q)
        t = r.choice(TAGS)
        a = full_answer(q, r, yes)
        k, e = answer_kind("stt_tag_with", yes)
        yield k, (t + " " + a) if r.random() < 0.6 else (a + " " + t), e, t
    if q != "lead_available":
        n = r.choice(NOISE_REPEAT)
        yield "noise_repeat", r.choice(LEAD) + n, "Repeat", n


# ================================================================ G. the opening: not Sam (some after a yes), carrier voicemail, Sam's own greeting
NOT_SAM4 = ["this is Sam's caregiver", "you've reached Sam's assistant", "it's the nanny", "I'm the housesitter", "Sam doesn't live here anymore",
            "Sam moved out last year", "I'm Sam's landlord", "this is the babysitter", "I'm his neighbor I'm watching the house", "it's her roommate",
            "this is Sam's ex", "I'm his business partner", "you got Sam's girlfriend", "Sam's fiance here", "this is Sam's stepdad",
            "I'm her grandma", "it's his cousin", "I'm the nurse here"]
YES_NOT_SAM = ["yes this is his wife", "yeah, his wife", "yes, his mom speaking", "yes this is her husband", "yeah this is Sam's roommate",
               "yes hello this is the nanny", "yeah I'm her daughter", "yes this is the housekeeper", "yeah it's his dad", "yes it's her sister",
               "yep his brother here", "yeah this is Sam's phone but I'm his son", "yes this is his partner"]
CARRIER_VM = ["the person you are calling is not available", "the mailbox is full and cannot accept messages", "at the tone please record your message",
              "the number you have dialed has a voice mailbox that has not been set up", "please record your message when you're finished hang up",
              "your call has been forwarded to an automatic voice message system", "the subscriber you are trying to reach is unavailable",
              "hey it's Sam text me instead I don't check voicemail", "this is Sam I'm away until Monday leave a message",
              "hey you got Sam leave it at the beep", "it's Sam, can't talk, leave a message", "yo this is Sam, you know what to do"]
SAM_VM = ["hey it's Sam, leave a message and I'll call you back", "this is Sam, sorry I missed you, I'll get back to you",
          "hi you've reached Sam, I'm busy right now, leave a message", "Sam here, can't talk right now, leave a message",
          "yes hi this is Sam leave your number", "you've reached Sam Rivera, I'll return your call as soon as I can",
          "hi this is Sam, I'm not available, please call back later", "hey it's Sam, I'm at work, leave a message"]
YES_REL = ["yeah, his wife", "yes, her husband", "yeah her mom", "yep, his son", "yes, Sam's wife", "uh huh, his dad", "yeah his wife here",
           "yes ma'am this is the husband", "yeah this is the wife", "yes, the daughter", "yeah, her roommate", "yes his mother"]


def kinds_opening(q, r):
    if q not in OPEN:
        return
    v = r.choice(CARRIER_VM)
    yield "voicemail_r4", v, "Unclear", v
    if q == "identity":
        v = r.choice(SAM_VM)
        yield "voicemail_sam_voice", v, "Unclear", v
    if q == "identity":
        for _ in range(2):
            n = r.choice(NOT_SAM4)
            yield "not_sam_r4", r.choice(["", "", "no ", "uh ", "nope ", "oh "]) + n, "No", n
            y = r.choice(YES_NOT_SAM + YES_REL)
            yield "yes_but_not_sam", y + r.choice(["", "", ", can I help you", ", what can I do for you"]), "No", y


# ================================================================ H. someone new takes over the phone mid-call
HANDOFF = ["sorry Sam had to step away, I'm his wife, ", "this is Sam's husband now, she handed me the phone, ", "hi I'm taking over for Sam, ",
           "Sam passed me the phone, ", "this is the wife, he had to run, ", "he handed me the phone, I'm his partner, ", "Sam's mom here now, ",
           "it's Sam's son, he asked me to finish this, "]
HANDOFF_WHAT = ["what was the question", "what did you ask him", "can you ask that again", "where were you guys"]


def kinds_handoff(q, r):
    if q not in ANSWERABLE:
        return
    h = r.choice(HANDOFF)
    yes = r.random() < 0.55 or not ok_no(q)
    k, e = answer_kind("handoff_then", yes)
    yield k, h + full_answer(q, r, yes), e, h
    h = r.choice(HANDOFF)
    yield "handoff_repeat", h + r.choice(HANDOFF_WHAT), "Repeat", h


# ================================================================ I. new hold requests
HOLD4 = ["can you hold for a sec", "let me step outside so I can hear you", "let me go somewhere quieter", "hang tight", "hold please",
         "I'm switching to my earbuds one sec", "let me pull over real quick", "let me put you on speaker", "I'm getting another call don't hang up",
         "let me take you off speaker", "bear with me a second", "let me close the door one sec", "gimme a sec to sit down", "let me turn the water off",
         "hold that thought", "one moment please", "let me put the groceries down", "can you give me a sec to get inside"]


def kinds_hold(q, r):
    h = r.choice(HOLD4)
    yield "hold_r4", r.choice(LEAD + ["okay ", "sure "]) + h, "Unclear", h
    if q in ANSWERABLE:
        yes = r.random() < 0.55 or not ok_no(q)
        h = r.choice(HOLD4)
        k, e = answer_kind("hold_r4_then", yes)
        yield k, h + r.choice([" ... okay ", ". okay I'm back, ", " ... alright, ", ". sorry, "]) + full_answer(q, r, yes), e, h


# ================================================================ J. recording objections in new words, and with a stop
RECORD4 = ["turn off the recording", "this better not be recorded", "I don't want my voice recorded", "you need my permission to record and you don't have it",
           "I object to this call being recorded", "California's a two party state, you can't record me", "is this recorded? because I don't allow that",
           "don't you dare record this", "I'm not okay with being recorded", "I don't agree to any recording", "delete this recording",
           "no I don't want to be recorded", "no recording please", "I don't want this call recorded", "nope not okay with recording",
           "I never agreed to be recorded", "I don't give permission to record", "no you may not record this", "no I don't allow recording"]
RECORD_STOP = ["I don't consent to recording, take me off your list", "don't record me and don't call again", "you're recording me? stop calling this number",
               "turn the recording off and remove me from your list", "I don't want to be recorded, put me on the do not call list"]


def kinds_record(q, r):
    if r.random() < 0.5:
        x = r.choice(RECORD4)
        yield "recording_objection_r4", r.choice(LEAD + ["look ", "excuse me "]) + x, "Review", x
    x = r.choice(RECORD_STOP)
    yield "recording_and_stop", r.choice(LEAD + ["look "]) + x, "Stop", x


# ================================================================ K. stops together with something else; do-not-call words
STOP_TAIL = [", and stop calling me", ", now take me off your list", ". and please don't call again after this", ", but put me on your do not call list",
             ". don't call this number again", ", and remove me from your list please"]
OTHER_STOP = ["who is this, take me off your list", "is this a robot? stop calling", "how'd you get my number, I'm on the do not call list",
              "I'm at work, and don't call me back", "I'm busy, don't call back", "not a good time and not ever, remove me", "what company is this, I want off your list",
              "what is this about? never mind just stop calling", "I'm driving, and no, don't call back later either", "who gave you this number, don't call it again"]
DNC = ["I'm on the do not call registry", "this number's on the national do not call list", "we're registered on the do not call list",
       "stop harassing me", "this is harassment, quit calling", "how many times do I gotta tell you people no more calls",
       "you've called five times this week, enough, take us off", "we signed up for do not call years ago"]


def kinds_stop_combo(q, r):
    if q in ANSWERABLE:
        yes = r.random() < 0.5
        t = r.choice(STOP_TAIL)
        yield "answer_then_stop_r4", any_answer(q, r, yes) + t, "Stop", t
    o = r.choice(OTHER_STOP)
    yield "question_then_stop", r.choice(LEAD) + o, "Stop", o
    d = r.choice(DNC)
    yield "dnc_words", r.choice(LEAD + ["look ", "ugh "]) + d, "Stop", d


# ================================================================ L. complaints that end in a question, a person request or a decline
COMPLAIN4 = ["you guys keep calling", "this is the third call this week", "every day it's you people", "you called twice yesterday",
             "I just hung up on one of you", "I've gotten like ten of these"]
COMPLAIN_END = [(", what is this even about", "Purpose"), (", what do you people want", "Purpose"), (", who are you people", "IdentityQuestion"),
                (", what company is this even", "IdentityQuestion"), (", let me talk to your manager", "Human"), (", get me a supervisor", "Human"),
                (", we're not interested", "Decline"), (", we're all set thanks", "Decline")]


def kinds_complaint(q, r):
    c = r.choice(COMPLAIN4)
    end, e = r.choice(COMPLAIN_END)
    yield "complaint_then_" + e.lower(), r.choice(LEAD + ["ugh ", "man "]) + c + end, e, c + end


# ================================================================ M. short identity and purpose questions in new words
IDENT4 = ["and you are?", "who am I speaking with", "with who?", "sorry from where?", "who's this now", "and who might you be", "what outfit are you with",
          "who's on the line", "who you with", "and this is?", "who'd you say", "which company again", "remind me who you're with", "you're with who?"]
PURPOSE4 = ["is this a sales call", "are you trying to sell me something", "where'd you get my info", "who gave you this number", "what are we doing here",
            "what's this all about then", "what's the point of these questions", "where are you going with this", "what's this survey for",
            "why all the questions", "what are you getting at", "so what's the pitch", "what's this regarding exactly"]


def kinds_short_q(q, r):
    i = r.choice(IDENT4)
    yield "identity_r4_words", r.choice(LEAD + ["wait ", "okay "]) + i, "IdentityQuestion", i
    p = r.choice(PURPOSE4)
    yield "purpose_r4_words", r.choice(LEAD + ["wait ", "okay "]) + p, "Purpose", p


# ================================================================ N. lead_available: new situations
LEAD4 = [("he's in the shower, give him ten minutes", "CallBack"), ("she's on a work call, try her after five", "CallBack"),
         ("he's on the other line, can you call back in a bit", "CallBack"), ("she's napping, call back around three", "CallBack"),
         ("she's in the bathroom, try in five minutes", "CallBack"), ("he's eating, give him half an hour", "CallBack"),
         ("she's putting the baby down, call back in twenty", "CallBack"), ("he's on a walk, try again in an hour", "CallBack"),
         ("give her a few minutes she just got out of the shower", "CallBack"),
         ("she just got home, let me grab her", "Yes"), ("he's out back, let me holler at him", "Yes"), ("he just walked in, hang on I'll put him on", "Yes"),
         ("she's upstairs, I'll take the phone up", "Yes"), ("yeah he's in the garage, one sec I'll get him", "Yes"),
         ("she's asleep, she works nights", "No"), ("he's deployed right now", "No"), ("she's out of town till next week", "No"),
         ("he's at his mom's for the week", "No"), ("she's on a cruise", "No"),
         ("he says he's not interested", "Decline"), ("she says no thanks", "Decline"), ("she says take us off your list", "Stop"),
         ("he says don't call here anymore", "Stop"), ("she says she wants to talk to your manager", "Human")]


def kinds_lead(q, r):
    if q != "lead_available":
        return
    for _ in range(3):
        t, e = r.choice(LEAD4)
        yield "lead_r4", r.choice(["", "", "oh ", "um ", "sorry "]) + t, e, t


KINDS = [kinds_side_trigger, kinds_purpose_quote, kinds_callback_mix, kinds_relay, kinds_no_hold, kinds_tags, kinds_opening, kinds_handoff,
         kinds_hold, kinds_record, kinds_stop_combo, kinds_complaint, kinds_short_q, kinds_lead]


def finish(text, r):
    t = hs.noisy(" ".join(text.split()), r, r.choice([0, 0, 1, 1, 2]))
    if t and r.random() < 0.1:
        t = typing_noise(t, r)
    return t


def generate(per_question=180, opening=210):
    rows, seen = [], set()
    for q in Q:
        r = random.Random(f"{SEED}-{q}")
        target = opening if q in OPEN else per_question
        made = tries = 0
        while made < target and tries < target * 15:
            tries += 1
            for k in KINDS:
                for kind, text, exp, core in k(q, r):
                    if made >= target:
                        break
                    t = finish(text, r)
                    if not t or (q, t.lower()) in seen:
                        continue
                    seen.add((q, t.lower()))
                    rows.append(dict(question=q, kind=kind, slot=Q[q]["slot"], text=t, expected=exp, split=hs.split_of(core)))
                    made += 1
    return [dict(id=f"offscript-r4-{i:05d}", **x) for i, x in enumerate(rows)]


if __name__ == "__main__":
    rows = generate()
    with open(OUT, "w") as f:
        for x in rows:
            f.write(json.dumps(x, ensure_ascii=False) + "\n")
    print(len(rows), "lines,", sum(x["split"] == "held" for x in rows), "held out ->", OUT)
