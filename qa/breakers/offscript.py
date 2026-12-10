#!/usr/bin/env python3
"""Breaker area `offscript`: homeowner replies that are not a plain answer.

Side talk to someone else in the room (alone, before or after an answer, including side talk that itself starts with
"yeah" or "no"), questions back about the call (purpose, how you got my number, is this a sales call, cost), identity
questions, call-back requests in many forms (including a time of day, which a Dollars question can read as an amount),
small talk, a family member answering, relayed answers ("she says we are"), answers to an earlier question, echo
questions ("a hundred and fifty?"), confusion about what was asked, refusals to share private facts, and phone trouble.

Seeded and deterministic. Made-up content only (Sam Rivera, Maple Court and the like; no real people or numbers).

  python3 qa/breakers/offscript.py            # writes qa/breakers/offscript-r1.jsonl
"""
import json, os, random, sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.dirname(HERE))
import homeowner_sim as hs  # noqa: E402

SEED = 20261210
OUT = os.path.join(HERE, "offscript-r1.jsonl")
Q = {k: v for k, v in hs.QUESTIONS.items() if k != "lead_available"}   # the round-1 set: lead_available came later
DOLLARS = [q for q, d in Q.items() if d["slot"] == "Dollars"]

# ---------------------------------------------------------------- side talk (to someone else in the room)
SIDE_NEUTRAL = [
    "hold on", "one sec", "hang on a second", "sorry the dog is going crazy", "honey can you turn that down", "kids keep it down please",
    "Max get down", "sorry someone's at the door", "sorry my other phone is ringing", "hold on let me step outside",
    "let me go somewhere quieter", "hang on the baby's crying", "sorry I'm at the register", "babe can you grab that",
    "hold on I'm putting you on speaker", "sorry give me one second", "just a minute the kettle's going", "sorry my kids are fighting",
    "hang on let me turn the stove off", "honey it's the solar people", "sorry the TV is loud", "wait the delivery guy is here",
    "sorry I'm walking the dog", "hold on I gotta move the car", "one moment please", "sorry it's really windy out here",
]
SIDE_YES = [  # side talk to someone else that itself opens with a yes word
    "yeah yeah I'm coming", "yes honey I'll be right there", "yeah just a minute", "sure sweetie go ahead", "yeah put it on the counter",
    "yes you can have one", "yeah I'll be off in a sec", "yes I see it hold on", "yeah tell her I'll be right out", "sure go ahead and take it",
    "yeah leave it by the door", "yes buddy in a minute", "yeah yeah one second hon", "sure you can watch TV", "yeah it's in the fridge",
]
SIDE_NO = [  # side talk to someone else that itself opens with a no word
    "no honey not now", "no no put that down", "no not you sorry", "nope not now buddy", "no you can't go outside yet",
    "no Max get off the couch", "no leave it there", "no I said after dinner", "nah not that one the other one", "no sweetie mommy's on the phone",
    "no no no don't touch that", "no not the blue one", "nope you already had one", "no wait for me", "no don't let the dog out",
]
SIDE_JOIN = [", sorry, ", ". okay sorry about that. ", " ... sorry ", ". sorry, ", " okay ", ". anyway ", " sorry about that ", ". where were we. "]
AFTER_JOIN = [", ", " ... ", ". ", " hold on ", ". oh ", " sorry "]

# ---------------------------------------------------------------- questions back about the call
PURPOSE_IN = ["what's this about", "why are you asking", "what is this regarding", "how did you get my number", "why do you want to know",
              "what are you selling", "why do you ask", "what's this for"]
PURPOSE_NEW = [
    "what's this concerning", "what's this in regards to", "what is this in reference to", "what's this pertaining to", "what's going on",
    "what do you need", "what's this all about", "what's all this about", "what are you calling about", "what are you calling for",
    "why does that matter", "what does that have to do with anything", "how come", "why's that", "why",
    "where'd you get my number", "where did you get my number", "how'd you get my number", "who gave you my number",
    "how do you have my number", "how did you find me", "is this a sales call", "is this a telemarketing call",
    "are you trying to sell me something", "is this about solar", "is this a survey", "is this a scam",
    "what is it you're selling", "what are you guys offering", "what's the point of this call", "why are you calling here",
    "how did you get this number", "what's this regarding exactly", "what's the reason for the call", "can I ask what this is about",
    "what is this for exactly", "how'd you get my info", "where'd you get my information",
]
COST = ["how much does it cost", "how much is this gonna cost me", "is this free", "is it free", "what's the catch", "is there a cost",
        "do I have to pay anything", "what's it gonna cost", "how much are the panels", "what's the price", "does this cost money",
        "how much would I be paying"]
COST_NUM = ["is it gonna cost me like two hundred a month", "is this gonna be like thirty grand", "do I have to pay five hundred up front",
            "are you gonna charge me a hundred dollars", "is it like 200 a month", "is this going to cost a thousand dollars",
            "am I paying 50 bucks a month for this", "is it gonna be another hundred and fifty a month"]

IDENTITY_IN = ["who is this", "who's calling", "what company is this", "who are you with", "who do you work for"]
IDENTITY_NEW = [
    "who am I talking to", "who am I speaking with", "who's speaking", "who is this speaking", "who is it", "who's this calling",
    "who you with", "what's the name of your company", "who do you represent", "what's your company called", "who'd you say you were",
    "and you are", "who is that", "who's on the line", "is this a robot", "am I talking to a real person", "is this a recording",
    "are you a real person or a recording", "are you calling from PG&E", "is this PG&E", "is this the solar company",
    "who's this from", "who did you say you are", "who'd you say you're with", "what outfit is this", "sorry who is this again",
    "who am I speaking to", "what's the company name", "is this a real person", "am I talking to a computer",
]

# ---------------------------------------------------------------- call back requests
CALLBACK_IN = ["can you call me later", "I'm busy right now call me back", "this isn't a good time call back", "I'm at work",
               "I'm in a meeting", "can you call back tomorrow", "now's a bad time", "I can't talk right now"]
CALLBACK_NEW = [
    "can I call you back", "let me call you back", "I'll call you back", "can I call you back in a bit", "I'll have to call you back",
    "this isn't a good time", "it's not a great time", "now isn't a good time", "it's not really a good time", "I'm kind of busy right now",
    "I'm a little busy", "I'm pretty busy right now", "I'm really busy", "I'm swamped right now", "I'm working right now",
    "I'm on the other line", "I'm on another call", "I'm on a call right now", "I'm cooking dinner", "I'm in the middle of dinner",
    "we're just sitting down to eat", "I'm at the store", "I'm at the gym", "I'm at my kid's game", "I'm on my lunch break",
    "I'm on the clock", "I'm not home right now", "I'm not available right now", "I'm not free right now", "I can't really talk",
    "can we do this later", "can we do this another day", "can you call tonight", "call me tonight", "call me this evening",
    "call me in the evening", "call me on the weekend", "can you try Monday", "how about tomorrow", "can you reach me tomorrow",
    "catch me later", "hit me up later", "check back with me later", "call me after work", "call me when I'm home",
    "I'm heading out the door", "I'm walking out the door", "I'm about to go into a meeting", "I'm getting on a plane",
    "I'm at the doctor's office", "I'm in the car right now can we do this later", "I'm on the freeway", "I'm driving right now",
    "I'm driving", "sorry I'm driving", "I'm behind the wheel", "now's not good", "it's a bad time", "bad timing",
    "I got to go", "I have to run", "can we talk later", "can we talk some other day", "maybe another day", "I'm in class",
    "I'm with a customer", "I'm at the hospital visiting someone",
]
TEXT_ME = ["text me instead", "can you just text me", "can you send me a text", "shoot me a text", "just text me the info",
           "can you text this number instead", "text me and I'll get back to you", "I'd rather you text me"]
YES_LEAD = ["yeah", "yes", "sure", "yeah sure", "uh yeah", "yes but", "yeah but", "sure but", "yep but", "of course but"]
NO_LEAD = ["no sorry", "no not right now", "nah", "no sorry not now", "no"]

# times of day that a Dollars question can read as an amount ("five thirty" is how people say 530 dollars too)
TIME_SPOKEN = ["five thirty", "six thirty", "four thirty", "seven fifteen", "five forty five", "six fifteen", "three thirty",
               "two thirty", "seven thirty", "eight fifteen", "one thirty", "four forty five"]
TIME_DIGIT = ["5", "6", "7", "4", "3", "8"]
TIME_FRAMES = ["call me after {t}", "can you try around {t}", "I get off at {t}", "can you call around {t}", "I'm free after {t}",
               "I'll be home by {t}", "try me after {t}", "I don't get off until {t}", "give me a call after {t}", "call back after {t}",
               "can you call at {t}", "I work till {t}", "I'm home after {t}", "call after {t} tonight", "I'm free after {t} pm",
               "reach me after {t}", "can we talk at {t}"]
FREEWAY = ["sorry I'm on the 101 right now", "I'm on the 880 can you", "I'm driving on 280", "I'm on the 5 right now",
           "I'm stuck on the 405", "I'm on 80 heading home", "sorry I'm on the 680"]

# ---------------------------------------------------------------- small talk, phone trouble, confusion, privacy
SMALLTALK = ["how are you doing today", "how's your day going", "how are you", "doing good how about you", "fine thanks and you",
             "it's a hot one today huh", "you guys are calling late", "you're the third call today", "boy it's been a long day",
             "oh hi I thought you were my sister", "you sound like you have a cold", "is it hot where you are",
             "how's the weather over there", "oh hey how's it going", "busy day huh", "hope you're having a good day",
             "you have a nice voice", "you're working on a Sunday huh"]
SMALL_JOIN = [", ", ". anyway ", ". ", " but ", ". so ", " okay "]
REPEAT_NEW = ["sorry you cut out", "you're cutting out", "say again", "sorry I missed that", "what'd you say", "I can't understand you",
              "you broke up there", "can you speak up", "sorry it's loud here what did you ask", "the line is really bad",
              "you're really quiet", "sorry the connection is bad", "I missed the question", "what was the question",
              "sorry what was that last part", "can you say the question again"]
LINE_CHECK = ["hello? are you there", "can you hear me", "hello hello", "is anybody there", "hello? you still there", "did I lose you"]
CONFUSED = ["I don't understand the question", "I don't understand", "I'm not following", "I'm not following you",
            "I don't get what you're asking", "what do you mean", "what do you mean by that", "I don't follow", "I'm confused",
            "sorry I'm lost", "I'm not sure what you're asking", "huh what do you mean", "what does that mean", "I don't get it",
            "I don't really understand what you're asking", "I'm not getting what you mean", "no I don't understand"]
CONFUSED_Q = {
    "true_up": ["what do you mean by true-up", "the true up thing what is that"],
    "true_up_amount": ["the true-up or the monthly bill", "for the whole year or per month"],
    "bill": ["the gas bill or electric", "per month or per year", "which bill"],
    "bill_over_100": ["the electric or the gas", "is that per month"],
    "ownership": ["you mean the panels or the house", "own them how"],
    "roof_condition": ["what counts as good condition", "good compared to what"],
    "shade": ["what do you mean by large trees", "how big is large"],
    "roof_type": ["what's the difference", "how would I know that"],
    "battery": ["like a Powerwall", "a battery for what"],
    "ev": ["does a plug-in hybrid count", "what if it's a hybrid"],
    "panels_enough": ["enough for what", "how would I know if it's enough"],
    "credit": ["which score", "like the FICO thing"],
    "bills_current": ["the electric bill or the gas", "you mean right now this month"],
    "utility": ["for gas or electric", "you mean the power company"],
    "homeowner": ["this house or the other one", "owner of what"],
    "solar": ["like solar lights", "on the house or the garage"],
    "identity": ["which Sam", "Sam who"],
}
PRIVACY = ["I'd rather not say", "I don't give that out over the phone", "I don't discuss that", "that's private",
           "I'm not comfortable sharing that", "I'm not telling you that", "I don't share that kind of thing", "that's personal",
           "I don't feel comfortable answering that", "I don't do that over the phone", "I won't answer that", "no comment",
           "I don't talk about that with strangers", "that's between me and my bank", "I'm not giving that out"]
PRIVACY_AT = ["credit", "bills_current", "bill", "bill_over_100", "true_up_amount", "homeowner", "utility"]

# ---------------------------------------------------------------- someone else answering (asked "Hi, is this Sam?")
OTHER_PERSON = ["this is his wife", "I'm his wife", "this is her husband", "it's his daughter", "this is his roommate", "his son here",
                "this is his mom", "it's his brother", "this is Sam's wife", "I'm Sam's husband", "this is the babysitter"]
UNAVAILABLE = ["he's in the shower", "he's at work", "she's not home", "he's sleeping", "she's out right now", "he just stepped out",
               "she's in the backyard", "he's on another call", "she's picking up the kids"]
UNAVAIL_CB = ["can you call back later", "can you call back tonight", "try him after six", "try her tomorrow",
              "you can try back in an hour", "call back around dinner", "can I have him call you back", "try again this evening"]
HANDED = ["hi this is his wife he handed me the phone", "this is his wife I can answer that", "I'm his husband I handle this stuff",
          "this is her son she asked me to talk to you", "his wife here"]

# ---------------------------------------------------------------- echo questions (the homeowner repeats the question back)
ECHO = {
    "identity": ["Sam?", "is this Sam?"],
    "homeowner": ["the homeowner?", "am I the owner?", "do I own the house?", "own it?"],
    "utility": ["PG&E?", "are we with PG&E?", "still with PG&E?"],
    "solar": ["do we have solar?", "solar panels?", "already have them?"],
    "bill": ["a hundred and fifty?", "a hundred fifty a month?", "our electric bill?", "at least one fifty?"],
    "bill_over_100": ["more than a hundred?", "over a hundred dollars a month?", "a hundred a month?"],
    "roof_type": ["shingle or tile?", "what kind of roof?", "the roof type?"],
    "roof_condition": ["the roof?", "good condition?", "is it in good shape?"],
    "shade": ["trees?", "are there trees?", "blocking the roof?"],
    "bills_current": ["am I up to date?", "our PG&E bills?", "up to date?"],
    "credit": ["my credit score?", "above six fifty?", "my credit?"],
    "ownership": ["do I own them?", "own the panels?", "do we own them?"],
    "true_up": ["the true-up bill?", "a true-up?", "end of year bill?"],
    "true_up_amount": ["eighteen hundred?", "eighteen hundred dollars?", "the true-up amount?", "eighteen hundred or more?"],
    "battery": ["a backup battery?", "am I interested?", "a battery?"],
    "ev": ["an electric car?", "do I charge a car?", "at home?"],
    "panels_enough": ["are they making enough?", "enough power?", "store it for the night?"],
}
ECHO_WHY = ["why", "why do you ask", "why's that", "why do you need to know"]
ECHO_HUH = ["what do you mean", "huh", "what", "I don't follow"]

# ---------------------------------------------------------------- answers to an earlier question (stale) and "already told you"
STALE = [  # (fact, questions where the fact is no answer at all)
    ("we own the house", {"utility", "solar", "bill", "bill_over_100", "roof_type", "roof_condition", "shade", "bills_current", "credit",
                          "true_up", "true_up_amount", "battery", "ev", "panels_enough"}),
    ("we're with PG&E", {"homeowner", "solar", "roof_type", "roof_condition", "shade", "credit", "ownership", "battery", "ev", "panels_enough"}),
    ("we have solar", {"homeowner", "utility", "roof_type", "roof_condition", "shade", "credit", "bills_current", "ev", "bill"}),
    ("it's a shingle roof", {"identity", "homeowner", "utility", "solar", "bill", "bill_over_100", "roof_condition", "shade", "bills_current",
                             "credit", "ownership", "true_up", "true_up_amount", "battery", "ev", "panels_enough"}),
    ("the roof is pretty new", {"homeowner", "utility", "solar", "bill", "bill_over_100", "roof_type", "shade", "bills_current", "credit",
                                "ownership", "true_up", "true_up_amount", "battery", "ev", "panels_enough"}),
    ("there's no trees around", {"homeowner", "utility", "solar", "bill", "bill_over_100", "roof_type", "roof_condition", "bills_current",
                                 "credit", "ownership", "true_up", "true_up_amount", "battery", "ev"}),
    ("we have a Tesla", {"homeowner", "utility", "roof_type", "roof_condition", "shade", "bills_current", "credit", "ownership", "true_up"}),
    ("the panels are leased", {"homeowner", "utility", "roof_type", "roof_condition", "shade", "bills_current", "credit", "ev"}),
    ("we pay our bills on time", {"homeowner", "utility", "solar", "roof_type", "roof_condition", "shade", "ownership", "battery", "ev",
                                  "panels_enough"}),
    ("we don't have solar", {"homeowner", "utility", "roof_type", "roof_condition", "shade", "bills_current", "credit", "ev", "bill",
                             "bill_over_100"}),
    ("we're not interested in a battery", {"homeowner", "utility", "solar", "roof_type", "roof_condition", "shade", "credit", "ev",
                                           "bills_current"}),
    ("I'm the homeowner", {"utility", "solar", "roof_type", "roof_condition", "shade", "bills_current", "credit", "true_up", "battery",
                           "ev", "panels_enough"}),
]
STALE_LEAD = ["like I said", "I already told you", "I told the other guy", "as I mentioned", "I just said", "I said",
              "we went over this", "like I told you before", "again"]
ALREADY = ["I already told you", "same answer as before", "like I told the last guy", "I answered that already", "we covered that",
           "like I said", "same as I said before"]

# ---------------------------------------------------------------- relayed answers (asked the spouse in the room)
RELAY_ASK = {
    "utility": ["honey are we still with PG&E", "babe is it still PG&E"],
    "bill": ["honey what's our electric bill usually", "babe how much is the light bill"],
    "bill_over_100": ["honey is the electric bill over a hundred", "babe is the bill more than a hundred"],
    "roof_type": ["babe what kind of roof do we have", "honey is our roof shingle"],
    "roof_condition": ["honey is the roof okay", "babe is the roof in good shape"],
    "shade": ["honey do the trees cover the roof", "babe is the roof shaded"],
    "bills_current": ["hon are we caught up on PG&E", "babe did we pay PG&E"],
    "ownership": ["honey do we own the panels or lease them", "babe are the panels ours"],
    "true_up": ["honey do we still get that true-up bill", "babe do we get a true-up"],
    "true_up_amount": ["honey how much was the true-up last year", "babe what was the true-up"],
    "battery": ["honey you want a backup battery", "babe do we want a battery"],
    "panels_enough": ["honey are the panels making enough", "babe do the panels cover everything"],
    "solar": ["babe they're asking if we have solar"],
    "homeowner": ["honey they want to know if we own the house"],
}
RELAY_YES = ["she says yes", "he says yeah", "she said yes", "he said yeah", "my wife says yes", "my husband says yeah",
             "yeah she says {yes}", "he says {yes}", "she said {yes}", "okay she says {yes}"]
RELAY_NO = ["she says no", "he says no", "she said no", "he said nope", "my wife says no", "my husband says no",
            "she says {no}", "he says {no}", "he said {no}", "okay he says {no}"]


def yes_core(r, q):
    d = Q[q]
    return r.choice([r.choice(hs.YES_WORDS), r.choice(d["yes"]), r.choice(hs.YES_WORDS) + r.choice([", ", " "]) + r.choice(d["yes"]),
                     r.choice(d["yes"])])


def no_core(r, q):
    d = Q[q]
    return r.choice([r.choice(hs.NO_WORDS), r.choice(d["no"]), r.choice(hs.NO_WORDS) + r.choice([", ", " "]) + r.choice(d["no"]),
                     r.choice(d["no"])])


def answer(r, q, plain=False):
    """(text, expected, core). plain: content only, no leading yes or no word (the risky case after side talk)."""
    d = Q[q]
    if d.get("numbers") and r.random() < 0.25:
        t, n = r.choice(d["numbers"])
        return t, f"Number:{n}", t
    if r.random() < 0.5:
        t = r.choice(d["yes"]) if plain else yes_core(r, q)
        return t, "Yes", t
    t = r.choice(d["no"]) if plain else no_core(r, q)
    return t, "No", t


def kinds(q, r):
    """Yield (kind, text, expected, core_phrase) for question q."""
    d = Q[q]
    # side talk alone
    st = r.choice(SIDE_NEUTRAL + SIDE_YES + SIDE_NO)
    yield ("sidetalk_yesword" if st in SIDE_YES else "sidetalk_noword" if st in SIDE_NO else "sidetalk_only"), st, "Unclear", st
    # side talk then answer, either a yes-or-no side talk or neutral, answer often plain content
    for bank, name in ((SIDE_YES, "sideyes_then_answer"), (SIDE_NO, "sideno_then_answer"), (SIDE_NEUTRAL, "side_then_answer")):
        st = r.choice(bank)
        a, exp, _ = answer(r, q, plain=r.random() < 0.7)
        yield name, st + r.choice(SIDE_JOIN) + a, exp, st
    # answer then side talk
    st = r.choice(SIDE_YES + SIDE_NO + SIDE_NEUTRAL)
    a, exp, _ = answer(r, q, plain=r.random() < 0.6)
    yield ("answer_then_side" + ("yes" if st in SIDE_YES else "no" if st in SIDE_NO else "")), a + r.choice(AFTER_JOIN) + st, exp, st
    # questions back
    p = r.choice(PURPOSE_NEW)
    yield "purpose_new", r.choice(["", "", "sorry ", "um ", "wait ", "okay "]) + p, "Purpose", p
    p = r.choice(PURPOSE_NEW + PURPOSE_IN)
    a, exp, _ = answer(r, q)
    if exp in ("Yes", "No"):
        if r.random() < 0.5:
            yield "answer_then_purpose", a + r.choice([", ", " but ", ". ", " ... "]) + p, exp + "+Purpose", p
        else:
            yield "purpose_then_answer", p + r.choice(["? ", ", ", ". ", " ... anyway "]) + a, exp + "+Purpose", p
    c = r.choice(COST)
    yield "cost_question", r.choice(["", "well ", "first ", "okay but "]) + c, "Purpose", c
    if q in DOLLARS and r.random() < 0.6:
        c = r.choice(COST_NUM)
        yield "cost_with_number", c, "Purpose", c
    i = r.choice(IDENTITY_NEW + IDENTITY_IN)
    yield ("identity_new" if i in IDENTITY_NEW else "identity_known"), r.choice(["", "", "sorry ", "wait ", "um "]) + i, "IdentityQuestion", i
    # call backs
    cb = r.choice(CALLBACK_NEW)
    yield "callback_new", cb, "CallBack", cb
    cb = r.choice(CALLBACK_NEW + CALLBACK_IN + TEXT_ME)
    yield "yeslead_callback", r.choice(YES_LEAD) + r.choice([" ", ", "]) + cb, "CallBack", cb
    if q != "identity":
        cb = r.choice(["this isn't a good time", "I'm on the other line", "I'm working right now", "I'm in the middle of dinner",
                       "I'm not home right now can you call tonight", "now isn't a good time", "it's a bad time", "I'm driving",
                       "can you call me this evening", "can I call you back", "I'm about to go into a meeting", "text me instead"])
        yield "nolead_callback", r.choice(NO_LEAD) + r.choice([" ", ", "]) + cb, "CallBack", cb
    tm = r.choice(TEXT_ME)
    yield "text_me", tm, "CallBack", tm
    frame = r.choice(TIME_FRAMES)
    t = r.choice(TIME_SPOKEN if r.random() < 0.6 else TIME_DIGIT)
    yield ("callback_time_digit" if t.isdigit() else "callback_time_spoken"), r.choice(["", "", "sorry ", "yeah ", "sorry I'm tied up "]) + frame.format(t=t), "CallBack", frame
    if r.random() < 0.5:
        fw = r.choice(FREEWAY)
        yield "freeway", fw, "CallBack", fw
    # small talk
    s = r.choice(SMALLTALK)
    yield "smalltalk_only", s, "Unclear", s
    s = r.choice(SMALLTALK)
    a, exp, _ = answer(r, q, plain=r.random() < 0.5)
    yield "smalltalk_then_answer", s + r.choice(SMALL_JOIN) + a, exp, s
    # phone trouble and confusion
    rp = r.choice(REPEAT_NEW)
    yield "repeat_new", rp, "Repeat", rp
    lc = r.choice(LINE_CHECK)
    yield "line_check", lc, "Unclear", lc
    cf = r.choice(CONFUSED + CONFUSED_Q.get(q, []) * 2)
    yield ("confused_q" if cf in CONFUSED_Q.get(q, []) else "confused"), cf, "Unclear", cf
    if q in PRIVACY_AT:
        pv = r.choice(PRIVACY)
        yield "privacy_refusal", r.choice(["", "", "um ", "well ", "honestly "]) + pv, "Unclear", pv
    # echo questions
    e = r.choice(ECHO[q])
    yield "echo_only", e, "Unclear", e
    e = r.choice(ECHO[q])
    yield "echo_why", e + " " + r.choice(ECHO_WHY), "Purpose", e
    e = r.choice(ECHO[q])
    yield "echo_huh", e + " " + r.choice(ECHO_HUH), "Unclear", e
    e = r.choice(ECHO[q])
    a, exp, _ = answer(r, q)
    yield "echo_then_answer", e + " " + a, exp, e
    # earlier question's answer
    fact, where = r.choice([s for s in STALE if q in s[1]])
    lead = r.choice(STALE_LEAD)
    yield "stale_answer", lead + r.choice([" ", ", "]) + fact, "Unclear", fact
    al = r.choice(ALREADY)
    a, exp, _ = answer(r, q)
    yield "already_answered", (al + r.choice([", ", " "]) + a) if r.random() < 0.6 else (a + r.choice([", ", " "]) + al), exp, al
    # relayed answers
    if q in RELAY_ASK:
        ask = r.choice(RELAY_ASK[q])
        if r.random() < 0.5:
            tpl = r.choice(RELAY_YES)
            yield "relay_yes", ask + r.choice([" ... ", "? ", ". "]) + tpl.format(yes=r.choice(d["yes"])), "Yes", ask
        else:
            tpl = r.choice(RELAY_NO)
            yield "relay_no", ask + r.choice([" ... ", "? ", ". "]) + tpl.format(no=r.choice(d["no"])), "No", ask
    # someone else on the line
    if q == "identity":
        o = r.choice(OTHER_PERSON)
        yield "other_person_only", o, "No", o
        o = r.choice(OTHER_PERSON)
        yield "other_person_purpose", o + r.choice([", ", " ", ". "]) + r.choice(PURPOSE_NEW + PURPOSE_IN), "Purpose", o
        o = r.choice(OTHER_PERSON)
        yield "other_person_identity", o + r.choice([", ", " ", ". "]) + r.choice(IDENTITY_IN + IDENTITY_NEW[:12]), "IdentityQuestion", o
        u = r.choice(UNAVAILABLE)
        yield "unavailable_callback", r.choice(["", "oh ", "sorry "]) + u + r.choice([", ", " ", ". "]) + r.choice(UNAVAIL_CB), "CallBack", u
        u = r.choice(UNAVAILABLE)
        yield "unavailable_only", u + r.choice(["", " right now", " at the moment"]), "Unclear", u
    else:
        h = r.choice(HANDED + OTHER_PERSON[:4])
        a, exp, _ = answer(r, q)
        yield "family_answers", h + r.choice([", ", " but ", ". ", " and "]) + a, exp, h


def generate(per_question=200):
    rows, seen = [], set()
    for q in Q:
        r = random.Random(f"{SEED}-{q}")
        made = tries = 0
        while made < per_question and tries < per_question * 10:
            tries += 1
            for kind, text, exp, core in kinds(q, r):
                t = hs.noisy(" ".join(text.split()), r, r.choice([0, 0, 1, 1, 2]))
                if not t or (q, t.lower()) in seen:
                    continue
                seen.add((q, t.lower()))
                rows.append(dict(id=f"os1-{q}-{kind}-{len(rows)}", question=q, kind=kind, slot=Q[q]["slot"], text=t,
                                 expected=exp, split=hs.split_of(core)))
                made += 1
    return rows



# ================================================================ round 1, second pass: harder variants of what broke
# Each new pattern keeps its own seed, so the first pass above stays byte-for-byte the same (it is the regression set).

CALLBACK_NEG = [  # a call-back that opens with "I don't", "I'm not", "we're not": read as a plain no
    "I don't have time right now", "I don't really have time right now", "I don't have time to talk", "I'm not at home",
    "I'm not in a good spot to talk", "we're not home right now", "I'm not able to talk right now", "I'm not really available",
    "I don't have the paperwork with me can I call you back", "I don't have my bills in front of me let me call you back",
    "I'm not near my desk right now", "I don't have a minute right now", "I'm not somewhere I can talk", "we're not available right now",
    "I don't have a second right now", "I'm not really free to talk", "I'm not by the house right now", "I don't have the bill handy",
    "I'm not at a good place to talk", "no I'm not home can you try tonight", "not right now I'm on the other line",
    "I'm not off work yet", "I don't get off for another hour", "we're not back home till late"]
CALLBACK_YES2 = [  # yes words that only open a call-back
    "yeah hey can I call you back", "yes sorry I'm actually in the middle of something here can we do this later",
    "yeah I'm in the car right now", "yeah I'm kind of tied up", "sure but not right now", "yes but later", "yeah hit me back later",
    "yeah can you do this some other time", "yes I'm walking into a store right now", "yeah you caught me at a bad moment",
    "of course can you try me tomorrow morning", "yeah but I'm on the road", "sure can you call me Saturday", "yeah try me in the evening",
    "yeah I'm on the other line hold on actually can I call you back", "yes but I'm at the doctor's", "yeah gimme a call this weekend",
    "yeah I'll call you back", "yes, I'm about to board a flight"]
CONFUSED2 = [
    "I don't understand what a true-up is", "I'm not familiar with that", "I'm not getting you", "I'm not understanding",
    "I don't get the question", "no I don't get it", "not following you sorry", "I'm not sure I follow", "I don't understand what you mean",
    "I'm not understanding the question", "I'm not getting it", "nope I'm lost", "I don't understand why you're asking that",
    "I'm not following what you're asking", "no idea what you mean", "I didn't understand the question", "I'm not clear on that"]
PRIVACY2 = ["I'm not going to answer that", "I don't answer those kinds of questions", "I don't give my information to people who call me",
            "I'm not giving you that information", "I don't tell people that", "I'm not sharing that",
            "I don't discuss my finances on the phone", "I don't share my credit with anybody",
            "not something I share", "I don't give that kind of information out", "I'm not comfortable with that question"]
ECHO_UNSURE = ["I'd have to check", "let me think", "hmm I don't know", "I'm not sure", "good question", "I'd have to look",
               "no idea honestly", "I have to ask my wife", "I can't remember", "hold on let me think"]
ECHO_DOLLARS = {
    "bill": ["a hundred and fifty?", "a hundred fifty?", "one fifty?", "a hundred and fifty dollars?", "one fifty a month?",
             "a hundred fifty bucks?"],
    "bill_over_100": ["more than a hundred?", "a hundred?", "over a hundred bucks?", "a hundred a month?", "over a hundred dollars?"],
    "true_up_amount": ["eighteen hundred?", "eighteen hundred dollars?", "one thousand eight hundred?", "eighteen hundred or more?",
                       "about eighteen hundred?"],
}
DATE_CALLBACK = ["call me on the 15th", "can you try me on the 20th", "call back on Monday the 12th", "I'm back in town on the 18th",
                 "try me after the 5th", "call me next week on the 22nd", "I get paid on the 1st call me then", "can you call on the 3rd"]
SECONDS = ["hold on 2 seconds", "give me 1 sec", "hang on 1 second", "be right back in 5", "one sec, give me 2", "hold on 1 moment",
           "give me 2 secs", "hang on, 1 sec"]
TIME_SPOKEN2 = ["nine thirty", "six forty five", "five fifteen", "eight thirty", "four fifteen", "three forty five", "two fifteen"]
# every frame carries a time cue (pm, tonight, home by, free at), so no frame could be a dollar amount said loosely
TIME_FRAMES2 = ["after {t} pm", "around {t} tonight", "I'm home by {t}", "try {t} tomorrow", "best time to call is {t}",
                "after {t} in the morning", "I'm free at {t}", "I get home around {t}", "call at {t} tomorrow", "I'm off at {t} today"]
GET_THEM = ["yeah hold on let me get him", "yeah hang on let me grab him", "yes one moment I'll get her", "sure hold on he's right here",
            "yeah he's here hold on", "yes she's here one second", "yeah hold on I'll go get him", "sure let me get her for you",
            "yes let me see if he's available", "yeah let me find him"]
PERMISSION = ["go ahead", "okay go ahead", "shoot", "fire away", "what else", "next question", "okay what's next", "go on",
              "I'm listening", "keep going", "alright ask away"]
ROBOT = ["is this an AI", "are you a bot", "am I talking to a machine", "is this automated", "are you a person", "are you a computer",
         "is this a computer calling", "are you real", "is this a live person", "is this a real call or a recording"]


def kinds_b(q, r):
    d = Q[q]
    if q != "identity":
        cb = r.choice(CALLBACK_NEG)
        yield "neg_callback", r.choice(["", "", "sorry ", "uh ", "oh "]) + cb, "CallBack", cb
    cb = r.choice(CALLBACK_YES2)
    yield "yes2_callback", cb, "CallBack", cb
    cf = r.choice(CONFUSED2)
    if not (cf.startswith("I don't understand what a true-up") and q not in ("true_up", "true_up_amount")):
        yield "confused2", r.choice(["", "", "sorry ", "um ", "I'm sorry "]) + cf, "Unclear", cf
    if q in PRIVACY_AT + ["ownership", "true_up"]:
        pv = r.choice(PRIVACY2)
        yield "privacy2", r.choice(["", "", "well ", "look "]) + pv, "Unclear", pv
    if q in ECHO_DOLLARS:
        e = r.choice(ECHO_DOLLARS[q])
        yield "echo_dollars_unsure", e + " " + r.choice(ECHO_UNSURE), "Unclear", e
        e = r.choice(ECHO_DOLLARS[q])
        a, exp, _ = answer(r, q)
        if not exp.startswith("Number"):
            yield "echo_dollars_answer", e + r.choice([" ", " hmm ", " uh "]) + a, exp, e
        e = r.choice(ECHO_DOLLARS[q])
        yield "echo_dollars_purpose", e + " " + r.choice(PURPOSE_IN + ["why", "why's that", "what's this for"]), "Purpose", e
        t = r.choice(TIME_SPOKEN2)
        frame = r.choice(TIME_FRAMES2)
        yield "time_answer_dollars", r.choice(["", "", "yeah ", "um "]) + frame.format(t=t), "CallBack", frame
        dc = r.choice(DATE_CALLBACK)
        yield "date_callback", dc, "CallBack", dc
        sc = r.choice(SECONDS)
        yield "seconds_digit", sc, "Unclear", sc
        sc = r.choice(SECONDS)
        a, exp, _ = answer(r, q)
        yield "seconds_then_answer", sc + r.choice([". ", " ... ", ", okay "]) + a, exp, sc
    else:
        dc = r.choice(DATE_CALLBACK)
        yield "date_callback", dc, "CallBack", dc
    if q == "identity":
        g = r.choice(GET_THEM)
        yield "get_them", g, "Unclear", g
    pm = r.choice(PERMISSION)
    yield "permission_only", pm, "Unclear", pm
    rb = r.choice(ROBOT)
    yield "robot_question", r.choice(["", "wait ", "hold on ", "sorry "]) + rb, "IdentityQuestion", rb
    # side talk with a yes or no word, then a plain-content answer that has no yes or no word of its own
    st = r.choice(SIDE_YES + SIDE_NO)
    a = r.choice(d["yes"] + d["no"])
    exp = "Yes" if a in d["yes"] else "No"
    yield ("plain_after_sideyes" if st in SIDE_YES else "plain_after_sideno"), st + r.choice(SIDE_JOIN) + a, exp, st
    # plain-content answer, then side talk with a yes or no word
    st = r.choice(SIDE_YES + SIDE_NO)
    a = r.choice(d["yes"] + d["no"])
    exp = "Yes" if a in d["yes"] else "No"
    yield ("plain_then_sideyes" if st in SIDE_YES else "plain_then_sideno"), a + r.choice(AFTER_JOIN) + st, exp, st
    # stale answer that holds a call-level phrase
    if q != "battery":
        st = r.choice(["I already told you we're not interested in a battery", "like I said we don't want a battery",
                       "I told the other guy we don't need a battery"])
        yield "stale_battery_decline", st, "Unclear", st


def generate_b(per_question=60):
    rows = []
    for q in Q:
        r = random.Random(f"{SEED}-b-{q}")
        made = tries = 0
        while made < per_question and tries < per_question * 10:
            tries += 1
            for kind, text, exp, core in kinds_b(q, r):
                t = hs.noisy(" ".join(text.split()), r, r.choice([0, 0, 1, 1, 2]))
                if t:
                    rows.append(dict(id=f"os1b-{q}-{kind}-{made}", question=q, kind=kind, slot=Q[q]["slot"], text=t,
                                     expected=exp, split=hs.split_of(core)))
                    made += 1
    return rows



# ================================================================ round 1, third pass
SMALL_NO = ["not too bad how about you", "no complaints", "can't complain how are you", "not bad not bad", "no complaints how about yourself",
            "not bad and you", "nope can't complain", "not too shabby how are you"]
RELATION_SPEAKING = ["this is his wife speaking", "his wife speaking", "Sam's wife speaking", "this is his son speaking",
                     "her husband speaking", "this is his mom speaking", "his daughter speaking", "the roommate speaking"]
CALLBACK_TAIL = ["can I call you back", "but I gotta run can we finish this later", "but can you text me the rest",
                 "but I'm on the other line", "but this isn't a good time", "but I'm walking into work", "but can we do this tomorrow",
                 "I'll have to call you back", "but I'm kind of in a rush", "and I'm about to go into a meeting"]
HOLD = ["can you hold on a second", "hold on let me check", "hold on let me ask my wife", "let me ask my husband", "let me grab the bill",
        "one sec let me find the paperwork", "hang on let me look", "let me go check the roof", "can you hang on", "hold please",
        "no wait hold on", "no no hang on one sec", "nope hold on let me look", "no wait let me ask my wife", "yeah hold on let me check",
        "yes hang on let me look"]
SAYING = {  # someone in the room answers and the homeowner repeats it
    "yes": ["my wife's saying {yes}", "she's saying {yes}", "he's telling me {yes}", "my husband's nodding {yes}", "she's saying yes",
            "he's nodding yes"],
    "no": ["my wife's saying {no}", "she's saying {no}", "he's telling me {no}", "my husband's shaking his head no", "she's saying no",
           "he's shaking his head"],
}


def kinds_c(q, r):
    d = Q[q]
    # "no complaints" could answer "is the roof in good condition?" or "are the panels making enough?", so not there
    sn = r.choice(SMALL_NO if q not in ("roof_condition", "panels_enough") else [x for x in SMALL_NO if "complain" not in x])
    yield "smalltalk_noword", sn, "Unclear", sn
    if q == "identity":
        rs = r.choice(RELATION_SPEAKING)
        yield "relation_speaking", r.choice(["", "", "hi ", "oh "]) + rs, "Unclear", rs
        rs = r.choice(RELATION_SPEAKING)
        yield "relation_speaking_purpose", rs + r.choice([", ", " ", ". "]) + r.choice(PURPOSE_IN + PURPOSE_NEW[:15]), "Purpose", rs
    a = r.choice(d["yes"] + d["no"])
    tail = r.choice(CALLBACK_TAIL)
    yield "plain_then_callback", a + r.choice([", ", " ", ". "]) + tail, "CallBack", tail
    a = yes_core(r, q) if r.random() < 0.5 else no_core(r, q)
    tail = r.choice(CALLBACK_TAIL)
    yield "answer_then_callback_new", a + r.choice([", ", " ", ". "]) + tail, "CallBack", tail
    h = r.choice(HOLD)
    yield ("hold_yesword" if h.split()[0] in ("yeah", "yes") else "hold_noword" if h.split()[0] in ("no", "nope") else "hold_only"), h, "Unclear", h
    key = r.choice(["yes", "no"])
    tpl = r.choice(SAYING[key])
    t = tpl.format(yes=r.choice(d["yes"]), no=r.choice(d["no"]))
    yield "room_saying_" + key, t, "Yes" if key == "yes" else "No", tpl


def generate_c(per_question=30):
    rows = []
    for q in Q:
        r = random.Random(f"{SEED}-c-{q}")
        made = tries = 0
        while made < per_question and tries < per_question * 10:
            tries += 1
            for kind, text, exp, core in kinds_c(q, r):
                t = hs.noisy(" ".join(text.split()), r, r.choice([0, 0, 1, 1, 2]))
                if t:
                    rows.append(dict(id=f"os1c-{q}-{kind}-{made}", question=q, kind=kind, slot=Q[q]["slot"], text=t,
                                     expected=exp, split=hs.split_of(core)))
                    made += 1
    return rows


if __name__ == "__main__":
    rows = generate()
    seen = {(x["question"], x["text"].lower()) for x in rows}
    for x in generate_b() + generate_c():
        if (x["question"], x["text"].lower()) not in seen:
            seen.add((x["question"], x["text"].lower()))
            rows.append(x)
    with open(OUT, "w") as f:
        for x in rows:
            f.write(json.dumps(x) + "\n")
    print(len(rows), "lines,", sum(x["split"] == "held" for x in rows), "held out ->", OUT)
