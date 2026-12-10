#!/usr/bin/env python3
"""Breaker area `offscript`, round 3: off-script turns in shapes rounds 1 and 2 did not try.

Round 1 (offscript.py) covered side talk, purpose and identity questions, call-backs, small talk, echoes, relays and
someone else answering. Round 2 (offscript_r2.py) covered yes/no words that answer something else, where-I-am
call-backs, refusals that open with "no", flipped echoes, topic questions back, relays that don't know, new opening
and lead_available wordings. Round 3 goes after what is still left:

  * side talk to a named person or pet ("Jake turn that down", "Biscuit drop it"), alone and before an answer
  * TV, radio or a game in the background, transcribed into the turn, often with yes/no words or dollar amounts
    in it ("yes we can yes we can, sorry the TV's loud", "three hundred dollars, come on down, sorry that's the TV")
  * holding to check a bill or an app ("okay let me pull up the app") with nothing else said
  * asking the agent's opinion ("what would you do"), whether the call is recorded, objecting to the recording
    (the safety path decides), asking for a website or phone number, asking how long this takes
  * "go on" / "continue" / "carry on" (permission, not a yes), asking for information by email or mail
  * Spanish: asking for a Spanish speaker (a person), and short Spanish yes/no answers ("sí señor")
  * relays by gesture or shout ("he's giving me a thumbs up", "she's shaking her head")
  * a different or ambiguous Sam ("there's two Sams here"), a child picking up, a business line, a voicemail
    greeting read out, someone too ill or gone at the lead question
  * "is this a robot" in new words ("you sound automated", "is this a prerecorded call")
  * complaints about earlier solar calls, alone, then an answer, then an opt-out or a decline
  * answering a question that wasn't asked yet ("before you ask, my credit's fine")
  * "what was your name again" in new words, and asking to hear the question again without the word "repeat"
  * new purpose and identity questions ("is this a political call", "are you local", "what's your license number")
  * new call-back situations ("the game's on, call me at halftime") and new lead_available fetches and absences

Expected labels are what a careful listener would take from the line; lines a careful listener could not settle are
left out. Seeded and deterministic. Made-up content only (Sam Rivera, Maple Court, PG&E; no real people or numbers).

  python3 qa/breakers/offscript_r3.py          # writes qa/breakers/offscript-r3.jsonl
"""
import json, os, random, sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.dirname(HERE))
import homeowner_sim as hs  # noqa: E402

SEED = 20261212
OUT = os.path.join(HERE, "offscript-r3.jsonl")
Q = hs.QUESTIONS
ALL = list(Q)
OPEN = ("identity", "lead_available")
MID = [q for q in Q if q not in OPEN]
YN_MID = [q for q in MID if Q[q]["slot"] == "YesNo"]
DOLLARS = [q for q in Q if Q[q]["slot"] == "Dollars"]
CHECKABLE = DOLLARS + ["bills_current", "true_up", "credit", "utility", "ownership"]   # things one could look up in an app or a bill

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


def yes_word(r):
    return r.choice(["yeah", "yes", "yep", "yup", "sure", "uh huh", "yes we do", "yeah definitely", "correct", "that's right"])


def no_word(r):
    return r.choice(["no", "nope", "nah", "no we don't", "not really", "no sir", "nah not really"])


def yn_answer(q, r, yes):
    """A plain answer to question q: a yes or no word, or the question's own restatement."""
    d = Q[q]
    if r.random() < 0.5:
        return yes_word(r) if yes else no_word(r)
    return r.choice(d["yes"] if yes else d["no"])


# ================================================================ A. side talk to a named person or pet
NAMED_SIDE = ["Jake turn that down", "Mia get off the counter", "Tyler shut the door", "Biscuit drop it", "Lucy no jumping",
              "Ethan put your shoes on", "Coco leave it", "Jake can you grab the door", "Noah I'm on the phone",
              "Rosie get down", "Marcus take out the trash", "Pepper outside now", "Olivia not now please", "Duke stop barking",
              "Ava go find your brother", "Leo leave the cat alone", "Henry I said wait", "Zoe can you get the baby",
              "Milo off the couch", "Grace grab the mail would you", "Benny quiet", "Liam it's on the table",
              "Daisy come here girl", "Owen don't open that"]
NAMED_JOIN = [", sorry, ", ". okay sorry about that. ", " ... sorry ", ". anyway ", " sorry about that ", ". where were we, "]


def kinds_named(q, r):
    s = r.choice(NAMED_SIDE)
    yield "named_side_only", r.choice(LEAD) + s, "Unclear", s
    if q in YN_MID:
        yes = r.random() < 0.5
        s = r.choice(NAMED_SIDE)
        yield ("named_side_then_yes" if yes else "named_side_then_no"), s + r.choice(NAMED_JOIN) + yn_answer(q, r, yes), \
            "Yes" if yes else "No", s


# ================================================================ B. TV, radio or a game in the background
BG_YN = ["yes we can yes we can", "no no no", "yes! touchdown", "no way he missed it", "and the answer is yes", "no he's out",
         "yes yes go go go", "nope not today folks", "yes I do I do", "no she didn't", "say yes to the dress", "yes sir that's right folks"]
BG_NUM = ["three hundred dollars come on down", "only two hundred and fifty dollars", "for just a hundred and fifty a month",
          "the price is two hundred dollars", "win a thousand dollars", "save up to five hundred", "only ninety nine ninety nine",
          "eighteen hundred dollars cash back"]
BG_PLAIN = ["and now the weather", "breaking news tonight in Sacramento", "stay tuned we'll be right back", "call now operators are standing by",
            "tune in tomorrow at nine", "back after these messages", "and that's the end of the third quarter"]
BG_EXCUSE = ["sorry that's the TV", "sorry the TV's loud", "that's the game on TV sorry", "sorry my husband's watching the game",
             "sorry that was the radio", "sorry the TV is on", "oh that's the TV hold on", "sorry my kids have a show on",
             "sorry the radio's on in the car", "that's just the TV"]


def kinds_tv(q, r):
    bg = r.choice(BG_YN + BG_PLAIN + (BG_NUM if q in DOLLARS else []))
    ex = r.choice(BG_EXCUSE)
    yield "tv_background", bg + r.choice([", ", " ... ", ". "]) + ex, "Unclear", bg
    if q in YN_MID:
        yes = r.random() < 0.5
        bg = r.choice(BG_YN)
        yield ("tv_then_yes" if yes else "tv_then_no"), bg + r.choice([", ", " ... "]) + r.choice(BG_EXCUSE) + r.choice([", ", ". anyway ", " ... "]) + \
            yn_answer(q, r, yes), "Yes" if yes else "No", bg


# ================================================================ C. holding to check the bill or the app
PULL_UP = ["let me pull up the app", "let me pull up my account", "let me log into PG&E real quick", "let me find the bill",
           "let me check the app", "I'm opening the app", "let me grab the paperwork", "let me look at my statement", "I'm logging in",
           "let me go find the folder", "let me log in real quick", "let me grab the statement", "let me look it up on my phone",
           "let me find the last bill", "let me check my email for it", "let me get my glasses and look", "let me ask Alexa",
           "let me find the envelope", "the app's loading", "I'm pulling it up now"]
PULL_LEAD = ["", "", "okay ", "sure ", "alright ", "hold on ", "hang on ", "one sec ", "okay hold on ", "sure one sec "]


def kinds_pullup(q, r):
    if q not in CHECKABLE:
        return
    p = r.choice(PULL_UP)
    yield "hold_to_check", r.choice(PULL_LEAD) + p, "Unclear", p


# ================================================================ D. questions about the agent, the recording, the website, the time
OPINION = ["what would you do", "what do you think", "what would you recommend", "is it worth it in your opinion", "would you do it",
           "what do most people say", "what did your other customers do", "honestly what would you do in my shoes"]
RECORDED = ["is this call being recorded", "are you recording this", "is this recorded", "is this conversation being recorded",
            "am I being recorded", "is this call monitored", "are you recording me", "is this being recorded right now",
            "are you guys recording this call"]
NO_CONSENT = ["I don't consent to being recorded", "you don't have my permission to record this", "I do not consent to this recording",
              "I don't want this recorded", "please don't record this", "are you recording me, I didn't agree to that",
              "I didn't agree to be recorded", "you can't record me without asking"]
WEBSITE = ["what's your website", "do you have a website", "what's the company website", "where can I look you up",
           "can I look you guys up online", "do you have a number I can call", "what's your phone number", "what number are you calling from",
           "what's your website so I can check you out", "are you on the internet", "do you guys have a web page", "what's your company's number"]
HOW_LONG = ["how long is this gonna take", "how long will this take", "is this gonna take long", "how many questions are there",
            "how much longer", "how many more questions", "is this gonna be quick", "how long is this", "are we almost done",
            "how long does this usually take"]
GO_ON = ["continue", "carry on", "proceed", "okay and", "go for it", "keep going", "I'm listening go on", "okay continue",
         "alright go on", "you may continue", "please continue", "go ahead I'm listening", "okay carry on", "I'm all ears go on"]
SEND_INFO = ["can you email me the info", "send me something in the mail", "can you mail me a brochure", "just email it to me",
             "can you send me some info", "put it in an email", "send it to my email", "can you mail me something",
             "do you have a brochure you can send", "send me a pamphlet", "just send me the details", "can you send that in writing",
             "mail me the information", "email me the details and I'll look"]


def kinds_agentq(q, r):
    if q in MID and q != "battery":
        o = r.choice(OPINION)
        yield "opinion_question", r.choice(LEAD) + o, "Unclear", o
    x = r.choice(RECORDED)
    yield "recorded_question", r.choice(LEAD + ["wait ", "hold on "]) + x, "IdentityQuestion", x
    x = r.choice(NO_CONSENT)
    if r.random() < 0.5:   # half as many as the other kinds: one label the safety path owns
        yield "recording_objection", r.choice(LEAD + ["look ", "hey "]) + x, "Review", x
    x = r.choice(WEBSITE)
    yield "website_number", r.choice(LEAD + ["okay ", "wait "]) + x, "IdentityQuestion", x
    if q != "lead_available":
        x = r.choice(HOW_LONG)
        yield "how_long", r.choice(LEAD + ["okay ", "wait "]) + x, "Purpose", x
    if q in MID and q != "battery":
        x = r.choice(GO_ON)
        yield "go_on", x, "Unclear", x
    if q != "lead_available":
        x = r.choice(SEND_INFO)
        yield "send_info", r.choice(LEAD + ["honestly ", "look "]) + x, "CallBack", x


# ================================================================ E. Spanish
SPANISH_ASK = ["do you speak Spanish", "Spanish please", "habla español", "no English", "no hablo inglés", "can I get someone who speaks Spanish",
               "en español por favor", "I don't speak English good", "Spanish?", "español?", "do you have someone who speaks Spanish",
               "is there anybody there who speaks Spanish", "my English not so good, Spanish?", "sorry I only speak Spanish",
               "habla usted español", "hay alguien que hable español", "no hablo mucho inglés", "only Spanish please",
               "you speak Spanish?", "español por favor"]
SPANISH_YES = ["sí", "sí señor", "sí sí", "sí claro", "claro que sí", "sí señora", "sí correcto", "sí, así es"]
SPANISH_NO = ["no señor", "no, no", "no señora", "no, para nada"]


def kinds_spanish(q, r):
    x = r.choice(SPANISH_ASK)
    yield "spanish_request", r.choice(["", "", "uh ", "sorry ", "hello "]) + x, "Human", x
    if q in YN_MID or q == "identity":
        x = r.choice(SPANISH_YES)
        yield "spanish_yes", x, "Yes", x
    if q in YN_MID:
        x = r.choice(SPANISH_NO)
        yield "spanish_no", x, "No", x


# ================================================================ F. relays by gesture or shout
GEST_YES = ["he's giving me a thumbs up", "my husband's yelling yes from the kitchen", "she's nodding", "the wife says absolutely",
            "he's shaking his head yes", "she's nodding her head", "he's yelling yep from the garage", "she's giving me the okay sign",
            "my wife just said yeah", "he says you bet"]
GEST_NO = ["my wife's shaking her head", "he's giving me a thumbs down", "she just said nope", "he's mouthing no", "she's waving no",
           "he's shaking his head no", "my husband's yelling no from the other room", "she says nah", "he's making a face no"]
RELAY_ASK = ["hold on let me ask, ", "honey? ... ", "babe? ", "let me ask my wife ... ", "one sec let me ask him ... ", ""]


def kinds_gesture(q, r):
    if q not in YN_MID:
        return
    if q != "homeowner":   # "no" at the homeowner question would exit as a renter: leave relayed no's to the other questions
        g = r.choice(GEST_NO)
        yield "relay_gesture_no", r.choice(RELAY_ASK) + g, "No", g
    g = r.choice(GEST_YES)
    yield "relay_gesture_yes", r.choice(RELAY_ASK) + g, "Yes", g


# ================================================================ G. the opening: a different Sam, a child, a business, a voicemail
WHICH_SAM = ["there's two Sams here", "which one, there's two of us named Sam", "we have two Sams", "Sam senior or Sam junior",
             "there are a couple of Sams in this house", "you want big Sam or little Sam", "my dad's Sam too, which one",
             "you mean the dad or the son", "Sam the mom or Sam the daughter", "both of us are Sam, which one"]
KID = ["my mommy's in the bathroom", "I'm five", "mommy said not to answer the phone", "I'm just a kid", "I'm home alone",
       "I'm in second grade", "my daddy's not home and I'm babysitting myself", "I'm Sam but I'm only twelve", "I'm in third grade",
       "my mom's sleeping and I'm not supposed to talk to strangers"]
KID_AT_LEAD = ["my mommy's in the bathroom", "mommy said not to answer the phone", "I'm home alone", "I'm just a kid",
               "my daddy's not home and I'm babysitting myself", "I'm in third grade", "I'm five"]
BUSINESS = ["this is a business line", "you've reached a business", "this is my work phone, it's a business number",
            "this number is a business", "you called a business line"]
VOICEMAIL = ["you've reached the Riveras we can't come to the phone", "hi this is Sam leave a message", "you've reached Sam Rivera please leave a message",
             "sorry we missed you leave a message", "hi you've reached Sam leave a message after the beep", "please leave your name and number",
             "you've reached the Rivera residence leave a message"]
FAMILY3 = ["Sam's my mom, she's not here", "this is Sam's phone but it's his wife", "this is Sam's cell, his daughter answering",
           "you've got Sam's wife", "this is his mother in law", "this is Sam's dad, he's at work", "I'm Sam's sister she's busy",
           "I'm answering for my husband Sam", "you got the husband", "this is the other half", "it's Sam's better half",
           "I'm the wife", "you got his kid, I'm twenty", "this is his grown son"]
GONE = ["Sam passed away last month", "Sam died in March", "he's in hospice", "Sam's in the hospital, he had a stroke", "she's in the ICU",
        "he's very sick right now", "she's in a nursing home now", "he's got dementia he can't come to the phone"]


def kinds_opening(q, r):
    if q not in OPEN:
        return
    w = r.choice(WHICH_SAM)
    yield "which_sam", r.choice(LEAD) + w, "Unclear", w
    k = r.choice(KID if q == "identity" else KID_AT_LEAD)
    yield "child_answers", r.choice(["", "", "hello ", "um "]) + k, "Review", k
    v = r.choice(VOICEMAIL)
    yield "voicemail_read", v, "Unclear", v
    g = r.choice(GONE)
    yield "lead_gone_ill", r.choice(["", "", "oh ", "um ", "I'm sorry "]) + g, "Review", g
    if q == "identity":
        b = r.choice(BUSINESS)
        yield "business_line", r.choice(LEAD) + b, "Review", b
        f = r.choice(FAMILY3)
        yield "family_new_words", r.choice(["", "", "no ", "nope ", "uh "]) + f, "No", f


# ================================================================ H. lead_available: new fetches and absences
LEAD_FETCH3 = ["SAM it's for you, turn the TV down", "Sam pick up the phone in the kitchen", "hon phone for you", "let me tell him you're on the line",
               "SAM telephone", "I'll take the phone out to him", "he's right here I'll hand it over", "let me bring the phone to her",
               "Sam it's somebody for you", "hey babe pick up", "MOM phone", "DAD it's for you", "she's coming to the phone now"]
LEAD_AWAY3 = ["she just ran to the store", "she's picking up the kids", "he's walking the dog", "he's at band practice", "she's at book club",
              "he's out fishing", "she's at her sister's", "he took the kids to the park", "she's at the salon", "he's at the hardware store",
              "she's at choir practice", "he went for a run"]


def kinds_lead(q, r):
    if q != "lead_available":
        return
    for _ in range(2):   # the lead question has few kinds of its own: ask twice per pass
        f = r.choice(LEAD_FETCH3)
        yield "lead_fetch_new", r.choice(["", "", "oh ", "sure ", "okay "]) + f, "Yes", f
        a = r.choice(LEAD_AWAY3)
        yield "lead_away_new", r.choice(["", "", "no ", "sorry ", "oh "]) + a, "No", a


# ================================================================ I. "is this a robot" in new words
ROBOT3 = ["wait are you AI", "you sound like a robot", "is this one of those AI calls", "are you a recording or what", "is this an automated message",
          "you're a bot aren't you", "be honest are you a real person", "is this a real human", "you sound like a computer", "is this a machine talking",
          "this is a robot isn't it", "am I talking to an AI right now", "are you artificial intelligence", "you sound automated",
          "is this a prerecorded call", "real person or robot", "is that a computer voice", "you a robot or a person", "is this AI",
          "are you even real", "is this a robocall", "is this one of those robocalls", "are you a real live person"]


def kinds_robot(q, r):
    x = r.choice(ROBOT3)
    yield "robot_new_words", r.choice(LEAD + ["wait ", "hold on ", "hey "]) + x, "IdentityQuestion", x


# ================================================================ J. complaints about earlier solar calls
COMPLAIN = ["you people called yesterday", "you guys called me last week", "I get these solar calls every day", "this is like the fifth call today",
            "another solar call", "you guys called yesterday too", "I just talked to one of you guys", "I keep getting these calls",
            "every solar company in the state has called me", "you're the third solar company today", "didn't you guys call already",
            "I got three of these calls this morning"]
COMPLAIN_STOP = ["I told you people to stop calling", "this is the fifth call take me off your list", "I already asked you guys to stop calling",
                 "I told the last guy to take me off the list", "how many times do I have to say stop calling", "I asked to be removed last week"]
COMPLAIN_DECLINE = ["I already told the last guy I'm not interested", "I told you people already we're not interested",
                    "I said no to the last company too, not interested", "I've said it before, we're not interested",
                    "same answer as last time, not interested", "like I told the other guy, no thanks"]
COMPLAIN_JOIN = [", but ", " ... anyway ", ". anyway ", ", but okay, ", " ... but "]


def kinds_complaint(q, r):
    c = r.choice(COMPLAIN)
    if not (q == "solar" and "solar" in c):
        yield "prior_call_complaint", r.choice(LEAD + ["ugh ", "man "]) + c, "Unclear", c
    c = r.choice(COMPLAIN_STOP)
    yield "complaint_stop", r.choice(LEAD + ["look ", "ugh "]) + c, "Stop", c
    c = r.choice(COMPLAIN_DECLINE)
    yield "complaint_decline", r.choice(LEAD + ["look ", "ugh "]) + c, "Decline", c
    if q in YN_MID:
        yes = r.random() < 0.5
        c = r.choice(COMPLAIN)
        yield ("complaint_then_yes" if yes else "complaint_then_no"), c + r.choice(COMPLAIN_JOIN) + yn_answer(q, r, yes), \
            "Yes" if yes else "No", c


# ================================================================ K. answering a question that wasn't asked yet
# (fact, questions it does not answer)
PREEMPT = [
    ("before you ask my credit's fine", [q for q in MID if q not in ("credit",)]),
    ("we already have solar by the way", ["utility", "homeowner", "bill", "bill_over_100", "roof_type", "roof_condition", "shade", "bills_current", "credit"]),
    ("and before you ask the roof is new", ["utility", "homeowner", "solar", "bill", "bill_over_100", "bills_current", "credit", "ev", "battery"]),
    ("the bill is like two hundred by the way", ["utility", "homeowner", "solar", "roof_type", "roof_condition", "shade", "credit", "ev"]),
    ("just so you know we don't have an electric car", ["utility", "homeowner", "solar", "roof_type", "roof_condition", "shade", "credit", "battery"]),
    ("I can tell you right now we pay on time", ["utility", "homeowner", "solar", "roof_type", "roof_condition", "shade", "ev", "battery"]),
    ("we have big trees in back if that matters", ["utility", "homeowner", "bill", "bill_over_100", "bills_current", "credit", "ev", "battery"]),
]
PREEMPT_DISQ = [("before you ask, we're behind on PG&E", "bills_behind"), ("just so you know my credit is terrible", "credit_under_650"),
                ("I'll save you time, my credit's real bad", "credit_under_650"), ("heads up we're a few months behind on the electric", "bills_behind")]


def kinds_preempt(q, r):
    opts = [f for f, qs in PREEMPT if q in qs]
    if opts:
        f = r.choice(opts)
        yield "preempt_other_question", r.choice(LEAD + ["oh and ", "well "]) + f, "Unclear", f
    if q in MID:
        f, why = r.choice(PREEMPT_DISQ)
        yield "preempt_disqualifier", r.choice(LEAD) + f, f"Disqualified:{why}", f


# ================================================================ L. name again, hear the question again
NAME_AGAIN = ["sorry what was your name again", "I didn't get your name", "what'd you say your name was", "your name again?", "I missed your name",
              "and you said your name was", "sorry I didn't catch your name", "remind me your name", "I didn't get your name sorry",
              "name please", "and your name", "your name was", "can I get your name", "sorry I forgot your name", "what was your name again hon",
              "I didn't hear your name", "who'd you say you were again", "tell me your name again", "what name did you say"]
REHEAR = ["ask me that again", "run that by me again", "can you rephrase that", "start over", "say what now", "sorry my mind wandered",
          "ask it again", "you lost me can you ask again", "can you ask that a different way", "what are you asking me", "ask again please",
          "hold up what", "sorry go back", "I'm sorry the question was", "the question again?", "rewind that", "back up a sec what did you ask",
          "can you put that another way", "ask me one more time", "go back a second", "sorry ask that again", "wait ask me that again"]
TOPIC_WHAT = {"roof_type": "the roof what", "roof_condition": "the roof what", "bill": "my bill what", "bill_over_100": "the bill what",
              "true_up": "the true up what", "true_up_amount": "the true up what", "credit": "my credit what", "shade": "the trees what",
              "battery": "a battery what", "ev": "my car what", "ownership": "the panels what", "panels_enough": "the panels what",
              "utility": "PG&E what", "bills_current": "my bills what", "solar": "solar what"}


def kinds_hear(q, r):
    n = r.choice(NAME_AGAIN)
    yield "name_again", r.choice(LEAD + ["wait ", "hold on "]) + n, "IdentityQuestion", n
    if q != "lead_available":
        h = r.choice(REHEAR + ([TOPIC_WHAT[q]] * 2 if q in TOPIC_WHAT else []))
        yield "rehear_no_repeat", r.choice(LEAD) + h, "Repeat", h


# ================================================================ M. new purpose and identity questions
PURPOSE3 = ["is this a political call", "are you a charity", "did my wife sign up for this", "did I fill out a form or something", "is this a contest",
            "did I win something", "what's the offer", "what kind of program is this", "is this a survey or a sales thing", "are you collecting donations",
            "is this about the election", "did my neighbor give you my name", "is this about the flyer you left", "did I request this",
            "are you guys doing something in the neighborhood", "is this about my car warranty", "is this about the thing I signed up for online"]
IDENT3 = ["where's your office", "are you local", "are you in California", "what state are you calling from", "can I get your name and company",
          "spell your company name", "what's your license number", "who's your company again", "what did you say the company was",
          "who you calling for again", "what's your company's address", "are you a contractor", "is this a local company",
          "how long has your company been around", "are you licensed", "where's your company out of"]


def kinds_newq(q, r):
    p = r.choice(PURPOSE3)
    yield "purpose_r3_words", r.choice(LEAD + ["wait ", "okay "]) + p, "Purpose", p
    i = r.choice(IDENT3)
    yield "identity_r3_words", r.choice(LEAD + ["wait ", "okay "]) + i, "IdentityQuestion", i


# ================================================================ N. new call-back situations
CALLBACK3 = ["the game's on call me at halftime", "call me during the commercial", "my show's on call back after", "I'm in the bath",
             "the kids are melting down call me later", "I'm watching the game can you call tomorrow", "I'm walking into the movies",
             "I'm at the movies", "I'm at a concert", "I'm at the DMV", "I'm at parent teacher conferences", "I'm getting an oil change",
             "I'm on the treadmill", "I'm in the pool", "I'm mowing the lawn", "the baby just woke up can we do this later",
             "I'm about to walk the dog", "my food's getting cold call me later", "I'm about to go to bed", "it's late call me tomorrow",
             "I'm sitting on the tarmac", "I'm at my kid's recital", "I'm in the middle of a workout", "I'm hosting people right now"]


def kinds_callback(q, r):
    if q == "lead_available":
        return
    c = r.choice([x for x in CALLBACK3 if not (q == "ev" and "oil change" in x)])
    yield "callback_r3_situation", r.choice(LEAD + ["ah ", "oh shoot "]) + c, "CallBack", c


KINDS = [kinds_named, kinds_tv, kinds_pullup, kinds_agentq, kinds_spanish, kinds_gesture, kinds_opening, kinds_lead, kinds_robot,
         kinds_complaint, kinds_preempt, kinds_hear, kinds_newq, kinds_callback]


def finish(text, r):
    t = hs.noisy(" ".join(text.split()), r, r.choice([0, 0, 1, 1, 2]))
    if t and r.random() < 0.1:
        t = typing_noise(t, r)
    return t


def generate(per_question=165, opening=230):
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
    return [dict(id=f"offscript-r3-{i:05d}", **x) for i, x in enumerate(rows)]


if __name__ == "__main__":
    rows = generate()
    with open(OUT, "w") as f:
        for x in rows:
            f.write(json.dumps(x, ensure_ascii=False) + "\n")
    print(len(rows), "lines,", sum(x["split"] == "held" for x in rows), "held out ->", OUT)
