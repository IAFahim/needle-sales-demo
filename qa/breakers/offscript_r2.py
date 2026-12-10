#!/usr/bin/env python3
"""Breaker area `offscript`, round 2: homeowner replies that are not a plain answer, in new and harder shapes.

Round 1 (qa/breakers/offscript.py, frozen as offscript-r1.jsonl) covered side talk, purpose and identity questions,
call-back phrases, small talk, echoes, relays and someone else answering. Round 2 goes after what is left:

  * a yes or no word that answers something else: "is this a good time?" ("yeah I got a minute", "no you're fine go
    ahead"), small talk ("no I'm good how are you"), side talk with a pet name ("no buddy not right now")
  * a yes or no word followed by where they are ("yeah I'm at the gym", "nah I'm in line at the bank"): a call-back
  * a refusal to share that opens with "no" ("nope not telling", "no you don't need to know that")
  * echoes framed the other way round ("behind? no way", "do we rent? no we own", "below 650? no")
  * questions back that name the question's own topic ("are you with PG&E?", "is this about a past due bill?")
  * relays where the other person does not know, or answers with a verb ("she doesn't know", "my wife wants one")
  * call-backs from situations with no call-back word ("I'm on a ladder right now", "I'm with a patient")
  * the opening: other people with a name or a new relation, wrong numbers in new words, "who wants to know"
  * lead_available ("Is Sam around?"): fetching, away, away with a time, who's calling, what about, and two-line
    runs through the opening (identity line, then lead_available line, sharing a run number in the id)

Seeded and deterministic. Made-up content only (Sam Rivera, Maple Court and the like; no real people or numbers).

  python3 qa/breakers/offscript_r2.py          # writes qa/breakers/offscript-r2.jsonl
"""
import json, os, random, re, sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.dirname(HERE))
import homeowner_sim as hs  # noqa: E402

SEED = 20261211
OUT = os.path.join(HERE, "offscript-r2.jsonl")
Q = hs.QUESTIONS
MID = [q for q in Q if q not in ("identity", "lead_available")]
DOLLARS = [q for q in Q if Q[q]["slot"] == "Dollars"]

YES_LEADS = ["yeah", "yes", "yep", "sure", "yeah yeah", "oh yeah", "uh yeah", "yes ma'am", "yeah sure", "mm hmm", "yup", "okay yeah"]
NO_LEADS = ["no", "nah", "nope", "no no", "uh no", "no sorry", "nah sorry", "no ma'am", "naw", "oh no"]


def typing_noise(t, r):
    """Typed-test noise: a stretched letter, a doubled letter, or a lost apostrophe."""
    words = t.split()
    if not words:
        return t
    k = r.random()
    i = r.randrange(len(words))
    w = words[i]
    if k < 0.35 and w.isalpha() and len(w) >= 2:
        words[i] = w + w[-1] * r.choice([2, 3])                    # "nooo", "dadddd"
    elif k < 0.6 and w.isalpha() and len(w) >= 3:
        j = r.randrange(1, len(w))
        words[i] = w[:j] + w[j - 1] + w[j:]                         # "herr", "hiss"
    else:
        return t.replace("'", "")
    return " ".join(words)


# ================================================================ A. a yes or no word, then where they are (a call-back)
SITUATIONS = [
    "I'm at the gym", "I'm in line at the bank", "I'm on a ladder right now", "I'm at church", "I'm with a patient",
    "I'm putting the kids to bed", "I'm at my daughter's practice", "I'm in the drive thru", "I'm at the dentist",
    "I'm on a zoom call", "I'm on a work call", "I'm teaching right now", "I'm getting my hair cut", "I'm at a funeral",
    "I'm in the middle of a project", "I'm at the airport", "I'm boarding a flight", "I'm about to jump in the shower",
    "I'm at the grocery store", "I'm picking up my kids", "I'm in a parking lot about to go in", "I'm at a job site",
    "I'm on the job right now", "I'm on shift", "I'm at the vet", "I'm in a doctor's appointment", "I'm in court",
    "I'm at a wedding", "I'm in the middle of cooking", "I'm feeding the baby", "I'm on my way to work", "I'm out on a call",
    "I'm at a soccer game", "I'm waiting at the pharmacy", "I'm walking into a meeting", "I'm in class right now",
    "I'm at work", "I'm busy", "I'm working", "I'm in a meeting", "I'm driving", "I'm cooking", "I'm eating dinner",
]
SITUATIONS_CAR = {"I'm driving", "I'm on my way to work", "I'm in a parking lot about to go in"}
SIT_TAIL = ["", "", "", " right now", " at the moment", " sorry", " can't really talk", " what's up"]


def kinds_busy(q, r):
    if q == "lead_available":
        return
    sit = r.choice([s for s in SITUATIONS if not (q == "ev" and s in SITUATIONS_CAR)])
    tail = r.choice(SIT_TAIL)
    if tail == " what's up" and q != "identity":
        tail = ""
    yn = r.choice(YES_LEADS + NO_LEADS)
    kind = "busy_after_yes" if yn in YES_LEADS else "busy_after_no"
    if q == "identity" and yn in NO_LEADS:
        return  # "no, I'm at work" at "is this Sam?" could be "no" to the name
    yield kind, yn + r.choice([" ", ", ", " ... "]) + sit + tail, "CallBack", sit
    sit = r.choice(SITUATIONS[:36])
    if not (q == "ev" and sit in SITUATIONS_CAR):
        yield "busy_situation_only", r.choice(["", "", "sorry ", "oh ", "hey "]) + sit + r.choice(["", " right now", ""]), "CallBack", sit


BETTER_TIME = ["is there a better time to reach you", "when's a better time", "what's a better time for you guys",
               "can we pick this up another day", "is this something we can do later", "can you circle back later",
               "can you try me another day", "can we reschedule this", "I'll be free later today", "can you try this weekend",
               "can you ring me later", "call me when you can", "can I get back to you on that later", "let's do this later",
               "I need to get going", "I gotta jet", "I gotta hop off", "I need to hop off", "I have to get off the phone",
               "I'll have to get back to you", "lemme call you back", "can I hit you back later"]


def kinds_better(q, r):
    b = r.choice(BETTER_TIME)
    lead = r.choice(["", "", "", "sorry ", "um ", "yeah ", "honestly "]) if q != "lead_available" else ""
    yield "callback_new_words", lead + b, "CallBack", b


# ================================================================ B. answers to "is this a good time?" or "can I ask?"
AVAIL_YES = ["I have a few minutes", "I got a minute", "I can talk", "I have time", "this is a good time", "now is fine",
             "I've got a sec", "you can ask", "ask away", "ask your questions", "go ahead and ask", "you can go ahead",
             "I'm listening", "I've got a few minutes go ahead", "fire away", "what do you want to know", "I'm free",
             "now's good", "I'm all ears", "I can spare a minute"]
AVAIL_NO = ["you're fine", "you're fine go ahead", "it's fine go ahead", "I'm not busy", "it's not a bad time",
            "it's okay I can talk", "I've got time", "not busy go ahead", "you're good go ahead", "no problem go ahead",
            "no worries ask away", "it's okay go on", "I'm not doing anything", "not at all go ahead", "you're not bothering me",
            "I'm not in a hurry"]
AVAIL_AT = [q for q in Q if q not in ("identity", "battery", "lead_available")]


def kinds_avail(q, r):
    if q not in AVAIL_AT:
        return
    a = r.choice(AVAIL_YES)
    yield "avail_after_yes", r.choice(YES_LEADS) + r.choice([" ", ", ", " ... "]) + a, "Unclear", a
    a = r.choice(AVAIL_NO)
    yield "avail_after_no", r.choice(["no", "nah", "no no", "nope", "oh no", "no sir"]) + r.choice([" ", ", "]) + a, "Unclear", a
    bank = AVAIL_YES + AVAIL_NO
    if q in ("roof_condition", "panels_enough", "credit"):
        bank = [x for x in bank if x not in ("now is fine", "now's good", "it's fine go ahead", "this is a good time")]
    a = r.choice(bank)
    yield "avail_only", a, "Unclear", a


# ================================================================ C. a refusal to share that opens with "no"
PRIVACY_NO = ["not telling", "I'm not telling you that", "you don't need to know that", "not gonna answer that one",
              "I'm not answering that", "I'm not gonna say", "that's not something I'm gonna tell you", "I'd rather not get into that",
              "I don't tell strangers that", "I'm not giving that out", "you don't need that", "that's my own business",
              "I'm not discussing that", "I'm not saying", "not over the phone", "I'm not about to tell you that",
              "I don't think I want to answer that", "that's not your concern", "I keep that private", "I'll keep that to myself"]
PRIVACY_AT = ["credit", "bills_current", "bill", "bill_over_100", "true_up_amount", "homeowner", "utility", "ownership", "true_up"]


def kinds_privacy(q, r):
    if q not in PRIVACY_AT:
        return
    p = r.choice(PRIVACY_NO)
    yield "privacy_after_no", r.choice(["no", "nope", "nah", "no no", "um no", "no sorry", "uh nope"]) + r.choice([" ", ", ", " ... "]) + p, "Unclear", p
    p = r.choice(PRIVACY_NO)
    yield "privacy_new_words", r.choice(["", "", "well ", "look ", "honestly ", "sorry "]) + p, "Unclear", p


# ================================================================ D. side talk with a pet name and a yes or no word
VOC = ["honey", "babe", "buddy", "sweetie", "hon", "mom", "dad", "kiddo", "sweetheart", "bud", "Max", "Bella", "dear"]
SIDE_CONTENT = ["I'm on the phone", "not right now", "I'll be there in a sec", "it's in the drawer", "I hear you",
                "it's not for you", "the other one", "put it back", "after dinner", "I already said", "ask your dad",
                "ask your mom", "go back to bed", "it's on the counter", "turn it down", "wait in the car", "I see it",
                "I know I know", "five more minutes", "you can have one", "close the door", "I'll get it", "let him out",
                "don't touch that", "I'm coming", "in a minute", "it's in the garage", "your shoes are by the door"]
# side talk that uses the question's own topic word, so a reader keyed on the topic is tempted to read it as the answer
TOPIC_SIDE = {
    "solar": ["don't go up on the roof", "get off the roof", "leave the solar lights alone", "the solar guy texted you"],
    "roof_type": ["don't go up on the roof", "the ladder's by the roof", "the roofer's on the phone later"],
    "roof_condition": ["the roofer called", "is the roof guy coming tomorrow", "get the bucket the roof's dripping again"],
    "shade": ["don't climb that tree", "the tree guy's here", "move the car into the shade"],
    "ev": ["did you plug in the car", "unplug the car when you leave", "the car keys are on the hook", "the charger's in the garage"],
    "battery": ["the batteries are in the drawer", "I need double A batteries", "the remote needs batteries", "charge your phone battery"],
    "bills_current": ["the other bill", "put the bills on the table", "the mail's on the counter"],
    "bill": ["the bill's on the fridge", "put the mail on the table"],
    "bill_over_100": ["the bill's on the fridge", "did you get the mail"],
    "true_up": ["put the mail on the table", "the PG&E envelope is on the counter"],
    "true_up_amount": ["the PG&E envelope is on the counter"],
    "utility": ["the PG&E guy is outside", "the power's back on"],
    "credit": ["my card's in my wallet", "grab my wallet"],
    "homeowner": ["tell the landlord next door I'll be out", "the house keys are on the hook"],
    "ownership": ["the panel guy is here", "the panel paperwork is in the drawer"],
    "panels_enough": ["the panel guy is here", "turn the AC down"],
}


def kinds_side(q, r):
    if q in ("identity", "lead_available"):
        return
    yn = r.choice(["yeah", "yes", "no", "nope", "nah", "no no", "yeah yeah", "oh yes", "no no no"])
    v = r.choice(VOC)
    c = r.choice(SIDE_CONTENT)
    shape = r.randrange(3)
    text = (f"{yn} {v} {c}" if shape == 0 else f"{v} {yn} {c}" if shape == 1 else f"{yn} {c} {v}")
    kind = "side_voc_yes" if yn.split()[-1] in ("yeah", "yes") else "side_voc_no"
    yield kind, text, "Unclear", c
    if q in TOPIC_SIDE:
        c = r.choice(TOPIC_SIDE[q])
        lead = r.choice(["", "", "no ", "yeah ", "nope ", "yes ", "no no "])
        v = r.choice(VOC)
        text = (lead + v + " " + c) if r.random() < 0.6 else (lead + c + " " + v)
        yield "side_topic_word", text, "Unclear", c


# ================================================================ E. small talk with a yes or no word
# only replies to "how are you": the yes or no word belongs to the greeting, not to the question (an answer plus a general
# remark, "yep, it's been a long week", would count as the answer)
SMALL_YES = ["I'm fine how are you", "doing well thanks and you", "good how about yourself", "I'm hanging in there how about you",
             "I'm doing alright and yourself", "I'm doing good how about you", "can't complain how about you", "doing great thanks for asking how are you",
             "I'm good and you", "pretty good how are you doing"]
SMALL_NO = ["I'm good how are you", "not too bad yourself", "not bad how about you", "I'm alright and you", "I'm okay how are you",
            "I'm hanging in there and you", "not too shabby yourself", "can't complain and you"]
WEATHER = ("hot", "nice day", "raining", "not too hot")


def kinds_small(q, r):
    if q in ("identity", "lead_available", "roof_condition", "panels_enough", "credit"):   # "not too bad" could be the roof
        return
    yes = r.random() < 0.5
    bank = [s for s in (SMALL_YES if yes else SMALL_NO)
            if not (q in ("shade", "solar", "panels_enough") and any(x in s for x in WEATHER))
            and not (q in ("roof_condition", "panels_enough", "credit") and any(x in s for x in ("good", "fine", "alright", "okay")))
            and not (q == "credit" and "complain" in s)]
    s = r.choice(bank)
    lead = r.choice(["yeah", "yes", "oh yeah", "yep"] if yes else ["no", "nah", "oh no", "nope"])
    yield ("small_after_yes" if yes else "small_after_no"), lead + r.choice([" ", ", "]) + s, "Unclear", s


# ================================================================ F. echoes framed the other way round, then a bare answer
# (echo, flips): flips=True when a yes to the echo means no to the question asked
ECHO2 = {
    "homeowner": [("do we rent?", True), ("am I renting?", True), ("are we tenants?", True), ("is it a rental?", True),
                  ("do we own it?", False), ("is it ours?", False)],
    "utility": [("are we with SMUD?", True), ("did we switch?", True), ("a different company?", True), ("PG&E?", False),
                ("still PG and E?", False)],
    "solar": [("do we have panels?", False), ("is there solar on the roof?", False)],
    "roof_type": [("is it metal?", True), ("is it flat?", True), ("is it a metal roof?", True)],
    "roof_condition": [("is the roof bad?", True), ("does it need work?", True), ("does it leak?", True),
                       ("is it old?", True), ("good shape?", False)],
    "shade": [("is it sunny?", True), ("does it get full sun?", True), ("does it get sun all day?", True)],
    "bills_current": [("am I behind?", True), ("behind?", True), ("are we late on it?", True), ("do we owe them?", True),
                      ("are we caught up?", False), ("current?", False)],
    "credit": [("is my credit bad?", True), ("below 650?", True), ("under six fifty?", True), ("is my credit low?", True),
               ("above six fifty?", False), ("over 650?", False)],
    "ownership": [("do we lease them?", True), ("are they leased?", True), ("is it a lease?", True), ("are they ours?", False),
                  ("did we buy them?", False)],
    "true_up": [("do we still get it?", False), ("do we still get a true-up?", False), ("did that stop?", True)],
    "battery": [("am I interested?", False), ("do I want one?", False), ("a battery?", False)],
    "ev": [("do I charge a car?", False), ("an electric car?", False), ("do I have an EV?", False)],
    "panels_enough": [("are the panels too small?", True), ("are they enough?", False), ("do they cover it?", False),
                      ("do we need more?", True)],
    "bill_over_100": [("is it less than a hundred?", True), ("under a hundred?", True), ("over a hundred?", False)],
    "bill": [("less than one fifty?", True), ("under one fifty?", True), ("over one fifty?", False)],
    "true_up_amount": [("less than eighteen hundred?", True), ("under eighteen hundred?", True), ("over eighteen hundred?", False)],
}
YES_ONLY_ECHO = {"roof_type", "shade"}   # "is it sunny? no" does not say trees block it
BARE_YES = ["yeah", "yes", "yep", "uh huh", "you bet", "oh yeah", "for sure", "sure is", "definitely", "big time"]
BARE_NO = ["no", "nope", "nah", "no way", "not at all", "heck no", "I wish", "not even close", "nah not at all", "no sir"]
BARE_UNSURE = ["hmm maybe", "good question", "not sure", "I'd have to look", "who knows"]


def kinds_echo(q, r):
    if q not in ECHO2:
        return
    echo, flips = r.choice(ECHO2[q])
    yes = r.random() < 0.5 or q in YES_ONLY_ECHO   # "is it metal? no" does not say shingle or tile
    bare = r.choice(BARE_YES if yes else BARE_NO)
    if bare == "I wish" and q in ("roof_condition", "bills_current", "credit", "homeowner") and flips:
        bare = "nope"  # "is my credit bad? I wish" makes no sense
    ans_yes = yes != flips
    exp = "Yes" if ans_yes else "No"
    yield ("echo_flipped" if flips else "echo_plain_bare"), echo + r.choice([" ", " ... ", " uh ", " hmm "]) + bare, exp, echo
    echo, flips = r.choice([e for e in ECHO2[q] if not (q == "homeowner" and e[1])])   # nobody is unsure whether they rent
    yield "echo_unsure", echo + " " + r.choice(BARE_UNSURE), "Unclear", echo


# ================================================================ G. questions back that name the question's own topic
TOPIC_PURPOSE = {
    "utility": [("is PG&E making you call me", "Purpose"), ("is PG&E behind this call", "Purpose"),
                ("are you with PG&E", "IdentityQuestion"),
                ("is this PG&E calling", "IdentityQuestion"), ("are you from the power company", "IdentityQuestion")],
    "homeowner": [("is this a real estate thing", "Purpose"), ("are you a realtor", "IdentityQuestion"),
                  ("is this about home insurance", "Purpose"), ("are you with the county", "IdentityQuestion"),
                  ("are you a real estate agent", "IdentityQuestion"), ("are you with the bank that holds the house", "IdentityQuestion")],
    "bills_current": [("is this about a past due bill", "Purpose"), ("are you a collection agency", "IdentityQuestion"),
                      ("is this a collections call", "Purpose"), ("why are you asking about my bills", "Purpose"),
                      ("is this about my PG&E bill", "Purpose"), ("are you from PG&E billing", "IdentityQuestion")],
    "credit": [("is this a credit check", "Purpose"), ("are you going to pull my credit", "Purpose"), ("is this a loan", "Purpose"),
               ("are you offering me a loan", "Purpose"), ("what does my credit have to do with it", "Purpose"),
               ("are you a credit card company", "IdentityQuestion")],
    "bill": [("is this gonna lower my bill", "Purpose"), ("how much would I save on my bill", "Purpose"),
             ("can you lower my bill", "Purpose"), ("are you gonna save me money", "Purpose"), ("what's in it for me", "Purpose")],
    "bill_over_100": [("is this gonna lower my bill", "Purpose"), ("can you get my bill down", "Purpose"),
                      ("why does my bill matter", "Purpose")],
    "solar": [("are you selling solar", "Purpose"), ("is this about the solar rebate", "Purpose")],
    "roof_type": [("are you a roofing company", "IdentityQuestion"), ("is this about a new roof", "Purpose"),
                  ("why does the roof matter", "Purpose"), ("do you guys do roofs", "Purpose")],
    "roof_condition": [("are you a roofing company", "IdentityQuestion"), ("are you trying to sell me a roof", "Purpose"),
                       ("why does the roof matter", "Purpose")],
    "shade": [("are you a tree service", "IdentityQuestion"), ("why do the trees matter", "Purpose")],
    "ev": [("are you selling cars", "Purpose"), ("is this about an EV charger", "Purpose"),
           ("what does my car have to do with solar", "Purpose"), ("are you a car dealership", "IdentityQuestion")],
    "battery": [("how much is a battery", "Purpose"), ("what does a battery cost", "Purpose"),
                ("are you the battery company", "IdentityQuestion"), ("is the battery free", "Purpose")],
    "true_up": [("is this about my true-up", "Purpose"), ("are you from PG&E billing", "IdentityQuestion"),
                ("why are you asking about my true-up", "Purpose")],
    "true_up_amount": [("is this about my true-up", "Purpose"), ("can you get rid of the true-up", "Purpose"),
                       ("why do you need the true-up amount", "Purpose")],
    "ownership": [("are you the company that put them in", "IdentityQuestion"), ("are you with the solar company", "IdentityQuestion"),
                  ("why does it matter who owns them", "Purpose")],
    "panels_enough": [("are you the company that put them in", "IdentityQuestion"), ("are you selling more panels", "Purpose"),
                      ("why does that matter", "Purpose")],
}


def kinds_topic_purpose(q, r):
    if q not in TOPIC_PURPOSE:
        return
    p, exp = r.choice(TOPIC_PURPOSE[q])
    yield "topic_" + ("identity_q" if exp == "IdentityQuestion" else "purpose_q"), r.choice(["", "", "wait ", "um ", "hold on ", "sorry "]) + p, exp, p


# ================================================================ H. new purpose and identity wordings, no topic words
PURPOSE3 = ["what's it to you", "and you need that because", "how do you know what my bill is", "how would you know that",
            "how do you guys know all this", "what's this pertaining to exactly", "what are you trying to get at",
            "where are you going with this", "what's the deal here", "what is it you want", "what are you after",
            "why all the questions", "what's with all the questions", "why are you asking me all this", "what's this survey for",
            "is this one of those free solar things", "is this the government program", "is this the rebate thing",
            "how much would I save", "is this a timeshare thing", "are you gonna try to sell me something"]
IDENT3 = ["who did you say you were with", "what was your name", "what's your name again", "what's the name of the company again",
          "is this the same company that called last week", "where are you located", "where are you guys based",
          "who's this again", "sorry who is this again", "who wants to know", "can I ask who this is", "may I ask who's calling",
          "what company did you say", "who is this with", "who are you calling for", "what outfit are you with",
          "are you calling from overseas", "is this a call center"]


def kinds_newq(q, r):
    p = r.choice(PURPOSE3)
    yield "purpose_r2_words", r.choice(["", "", "okay ", "wait ", "um "]) + p, "Purpose", p
    i = r.choice(IDENT3)
    if not (q == "identity" and i == "who wants to know"):
        yield "identity_r2_words", r.choice(["", "", "hold on ", "sorry ", "wait "]) + i, "IdentityQuestion", i


# ================================================================ I. relays where the other person doesn't know, or answers in other words
RELAY_ASK2 = {
    "utility": "honey are we with PG&E", "solar": "babe do we have solar", "roof_type": "hon what's our roof made of",
    "roof_condition": "honey is the roof okay", "shade": "babe do the trees block the roof", "bills_current": "hon are we paid up",
    "credit": "honey what's our credit like", "ownership": "babe do we own the panels", "true_up": "honey do we get a true-up",
    "battery": "babe do you want a battery", "ev": "hon do we charge the car here", "panels_enough": "honey are the panels enough",
    "bill": "babe what's the light bill", "bill_over_100": "honey is the bill over a hundred", "true_up_amount": "hon what was the true-up",
    "homeowner": "honey they're asking if we own",
}
RELAY_DONTKNOW = ["she doesn't know", "he's not sure", "she's not sure either", "he doesn't remember", "she says she'd have to check",
                  "he says maybe", "she shrugged", "he says no idea", "she says ask her later", "nobody knows here",
                  "she's not answering", "he says he'll have to look"]
RELAY_VERB = {  # (text, expected)
    "battery": [("my wife wants one", "Yes"), ("my husband says we don't need one", "No"), ("she's all for it", "Yes"),
                ("he says absolutely not", "No")],
    "ev": [("my son charges his car here every night", "Yes"), ("she says we don't have one", "No")],
    "solar": [("he's saying yeah we have them", "Yes"), ("she says we never got them", "No")],
    "bills_current": [("my wife says we're all paid up", "Yes"), ("he says we're caught up", "Yes")],
    "roof_type": [("my husband says it's tile", "Yes"), ("she says it's metal", "No")],
    "shade": [("she says there's no trees", "No"), ("he says the big oak covers half of it", "Yes")],
    "utility": [("she says it's PG&E", "Yes"), ("he says we switched to SMUD", "No")],
    "ownership": [("she says they're leased", "No"), ("he says we paid them off", "Yes")],
    "true_up": [("she's nodding yes", "Yes"), ("he says we stopped getting it", "No")],
    "panels_enough": [("she says they cover everything", "Yes"), ("he says not even close", "No")],
    "bill": [("she says about two hundred", "Number:200"), ("my wife says like a hundred twenty", "Number:120")],
    "true_up_amount": [("he says around two grand", "Number:2000"), ("she says like nine hundred", "Number:900")],
}


def kinds_relay(q, r):
    if q in RELAY_ASK2:
        ask = RELAY_ASK2[q]
        d = r.choice(RELAY_DONTKNOW)
        yield "relay_dont_know", ask + r.choice([" ... ", "? ", ". ", " "]) + d, "Unclear", d
    if q in RELAY_VERB:
        t, exp = r.choice(RELAY_VERB[q])
        lead = r.choice(["", "", "hold on ... ", "okay ", "um "])
        yield "relay_verb", lead + t, exp, t


# ================================================================ J. the opening: "Hi, is this Sam?"
OTHER_NAMED = ["this is Dana his wife", "this is Alex", "no my name's Jordan", "nope this is Casey", "no this is Pat",
               "this is Robin his sister", "it's Morgan his roommate", "this is Taylor I'm his daughter", "no this is Jamie",
               "it's Riley", "Chris here I'm her husband", "this is Lee her son"]
RELATION_NEW = ["this is his twin brother", "this is the landlord", "I'm her grandson", "I'm the nanny", "this is his stepdad",
                "I'm his stepson", "I'm her fiance", "this is his girlfriend", "I'm her boyfriend", "this is his partner",
                "this is the house sitter", "I'm the caregiver", "I'm his nephew", "this is her niece", "I'm their tenant",
                "this is his ex", "I'm her neighbor I'm just watching the house", "I'm the dog sitter", "this is grandpa",
                "I'm his business partner", "I'm Sam's assistant", "I'm her personal assistant"]
WRONG_NEW = ["no Sam here", "never heard of him", "Sam who", "I don't know any Sam", "you got the wrong house",
             "you've got the wrong Sam", "there's no Sam living here", "nobody named Sam lives here", "this isn't Sam's number anymore",
             "Sam had this number before me", "I just got this number", "they gave me this number last month",
             "I think you have the wrong number", "wrong number sorry", "nobody by that name", "no Sam at this house",
             "you must be looking for the old owner", "the people before us were named Rivera"]
NOT_HERE = ["Sam's not here", "she's not here right now", "he's not around", "Sam isn't home", "she's out",
            "he's out running errands", "Sam stepped out", "she went to the store", "he's out of town", "she's away this week",
            "he's at his mom's", "she's on vacation"]
NOT_HERE_CB = ["try back tonight", "call back after six", "try him tomorrow", "you can call back in an hour",
               "try her after five", "call later", "try again this weekend", "try back after dinner"]
IS_SAM = ["this is him", "that'd be me", "you found him", "you got her", "you got him", "this is Sam how can I help you",
          "speaking how can I help", "yes this is Sam Rivera", "Sam Rivera speaking", "yeah this is him", "yep that's me",
          "uh huh this is Sam", "yes speaking", "that's me what's up", "you're talking to her", "Sam here go ahead",
          "this is he", "yeah it's me"]
SAM_PLUS_Q = ["who's calling", "who is this", "what's this about", "who wants to know", "what's this regarding", "who's this"]
WHO_OPEN = ["who wants to know", "who's asking", "who's calling for him", "who's asking for her", "may I ask who's calling",
            "can I ask who's calling", "and who's this", "who should I say is calling", "who's calling please"]


def kinds_opening(q, r):
    if q != "identity":
        return
    o = r.choice(OTHER_NAMED)
    yield "other_named", r.choice(["", "", "hi ", "oh ", "uh "]) + o, "No", o
    o = r.choice(RELATION_NEW)
    yield "relation_new", r.choice(["", "", "no ", "nope ", "uh "]) + o, "No", o
    w = r.choice(WRONG_NEW)
    yield "wrong_number_new", r.choice(["", "", "um ", "uh ", "sorry "]) + w, "No", w
    n = r.choice(NOT_HERE)
    yield "not_here", r.choice(["", "no ", "nope ", "sorry ", "oh "]) + n, "No", n
    n = r.choice(NOT_HERE)
    cb = r.choice(NOT_HERE_CB)
    yield "not_here_callback", r.choice(["", "no ", "sorry "]) + n + r.choice([", ", " ", ". "]) + cb, "CallBack", cb
    s = r.choice(IS_SAM)
    yield "is_sam_new", s, "Yes", s
    s = r.choice(["this is Sam", "speaking", "this is she", "yeah it's me", "yes this is Sam", "that's me", "this is he"])
    qq = r.choice(SAM_PLUS_Q)
    yield "is_sam_then_q", s + r.choice([" ", ", ", " ... "]) + qq, "Yes+Purpose" if "what's" in qq else "Yes", qq
    w = r.choice(WHO_OPEN)
    yield "who_opening", r.choice(["", "", "um ", "uh "]) + w, "IdentityQuestion", w
    o = r.choice(OTHER_NAMED + RELATION_NEW[:10])
    p = r.choice(["what's this about", "what's this regarding", "what do you want", "what do you need", "why are you calling",
                  "what's this in reference to"])
    yield "other_then_purpose", o + r.choice([", ", " ", ". "]) + p, "No+Purpose", o


# ================================================================ K. lead_available: "Is Sam around?"
FETCH = ["here he is", "hold on here she is", "I'll put him on", "lemme grab him", "he's upstairs I'll get him",
         "one sec he's coming", "sure I'll go get him", "yeah he's around", "yes he is hold on", "he's in the garage let me get him",
         "she's out back I'll grab her", "hang on I'll get her for you", "yep let me hand you over", "sure he's right here",
         "yeah let me go find him", "she's here let me put her on", "yeah he's out in the yard one sec I'll get him",
         "he's just in the other room hold on", "hold on I'll go wake him up", "yeah let me pass you over",
         "SAM PHONE", "hey Sam it's for you", "Sam it's for you", "Sam pick up", "hold on SAM the phone's for you"]
AWAY = ["he's not available", "she's not available right now", "not at the moment", "he's deployed", "she's traveling",
        "she's at her mom's", "he's not here", "she isn't here", "he's out", "she's at work", "he's at work",
        "nah he left", "he's out of town this week", "she's at the hospital working a shift", "he's on a trip",
        "he left for work already", "she's out running errands", "no he's not", "no she's not home", "nope he's gone for the day",
        "he's sleeping", "he's in the shower", "she's at the gym", "he's not home yet"]
AWAY_GONE = ["nobody here by that name", "he doesn't live here anymore", "she moved out", "they moved out last year"]
AWAY_CB = ["he'll be home after six", "try him tonight", "she's at work call back after five", "you can reach him tomorrow",
           "he gets off at five", "call back in an hour he'll be up", "no try later", "not now try back tonight",
           "he's sleeping call back later", "she'll be back around four call then", "he's at work try tomorrow",
           "try her on the weekend", "can you try back after dinner", "she's out call back later",
           "he'll be back in an hour or so try then", "call back tomorrow morning he'll be here"]
LEAD_WHO = ["who is this", "who's asking for him", "may I ask who's calling", "can I ask who's calling", "who should I say is calling",
            "who's calling please", "and you are", "who wants him", "what company is this"]
LEAD_WHY = ["what's this about", "what do you need him for", "what's it regarding", "is he in trouble", "can I tell him what it's about",
            "what's this in reference to", "what do you want with her", "why do you need to talk to him"]
LEAD_NO_WHY = ["no what's this about", "he's not here what's this regarding", "she's out what's it about",
               "he's not around what do you need", "nope what's this for"]
LEAD_FRAME = ["", "", "", "oh ", "um ", "uh "]


def kinds_lead(q, r):
    if q != "lead_available":
        return
    f = r.choice(FETCH)
    yield "lead_fetch", r.choice(LEAD_FRAME) + f, "Yes", f
    a = r.choice(AWAY)
    yield "lead_away", r.choice(LEAD_FRAME + ["sorry ", "no "]) + a, "No", a
    a = r.choice(AWAY_GONE)
    yield "lead_gone", r.choice(LEAD_FRAME) + a, "No", a
    c = r.choice(AWAY_CB)
    yield "lead_away_callback", r.choice(LEAD_FRAME + ["sorry "]) + c, "CallBack", c
    w = r.choice(LEAD_WHO)
    yield "lead_who", r.choice(LEAD_FRAME) + w, "IdentityQuestion", w
    p = r.choice(LEAD_WHY)
    yield "lead_why", r.choice(LEAD_FRAME) + p, "Purpose", p
    p = r.choice(LEAD_NO_WHY)
    yield "lead_no_why", p, "No+Purpose", p


# ================================================================ L. two-line runs through the opening
RUN_FIRST = [  # (identity line, expected)
    ("no this is his wife", "No"), ("this is her husband", "No"), ("I'm his mom", "No"), ("no it's the babysitter", "No"),
    ("this is his roommate", "No"), ("no this is Dana", "No"), ("his son here", "No"), ("this is the house sitter", "No"),
    ("nope this is her dad", "No"), ("its his brotherr", "No"), ("this is her daughter", "No"), ("I'm his grandma", "No")]
RUN_SECOND = [(x, "Yes") for x in FETCH[:16]] + [(x, "No") for x in AWAY[:16]] + [(x, "CallBack") for x in AWAY_CB[:10]] + \
             [(x, "IdentityQuestion") for x in LEAD_WHO[:5]] + [(x, "Purpose") for x in LEAD_WHY[:5]]


def runs(r, n):
    out = []
    for i in range(n):
        a, ea = r.choice(RUN_FIRST)
        b, eb = r.choice(RUN_SECOND)
        out.append((i, a, ea, b, eb))
    return out


KINDS = [kinds_busy, kinds_better, kinds_avail, kinds_privacy, kinds_side, kinds_small, kinds_echo, kinds_topic_purpose,
         kinds_newq, kinds_relay, kinds_opening, kinds_lead]


def kinds(q, r):
    for k in KINDS:
        yield from k(q, r)


def finish(text, r):
    t = hs.noisy(" ".join(text.split()), r, r.choice([0, 0, 1, 1, 2]))
    if t and r.random() < 0.12:
        t = typing_noise(t, r)
    return t


def generate(per_question=125, opening_extra=200, run_count=90):
    rows, seen = [], set()

    def add(q, kind, text, exp, core, rid=None):
        if not text or (q, text.lower()) in seen:
            return False
        seen.add((q, text.lower()))
        rows.append(dict(id=rid or f"os2-{q}-{kind}-{len(rows)}", question=q, kind=kind, slot=Q[q]["slot"], text=text,
                         expected=exp, split=hs.split_of(core)))
        return True

    for q in Q:
        r = random.Random(f"{SEED}-{q}")
        target = per_question + (opening_extra if q in ("identity", "lead_available") else 0)
        made = tries = 0
        while made < target and tries < target * 12:
            tries += 1
            for kind, text, exp, core in kinds(q, r):
                made += add(q, kind, finish(text, r), exp, core)
    r = random.Random(f"{SEED}-runs")
    pairs = set()
    for i, a, ea, b, eb in runs(r, run_count):
        ta, tb = finish(a, r), finish(b, r)
        if not ta or not tb or (ta.lower(), tb.lower()) in pairs:
            continue
        pairs.add((ta.lower(), tb.lower()))
        split = "held" if "held" in (hs.split_of(a), hs.split_of(b)) else "fix"   # a run is held out if either turn is
        for q, kind, t, e, c, rid in (("identity", "run_opening", ta, ea, a, f"os2-run{i}-t1-identity"),
                                      ("lead_available", "run_lead", tb, eb, b, f"os2-run{i}-t2-lead_available")):
            rows.append(dict(id=rid, question=q, kind=kind, slot=Q[q]["slot"], text=t, expected=e, split=split))
    return rows


# ================================================================ round 2, second pass: harder variants of what broke
GREET_LEADS = ["oh yeah hey", "yes hi", "actually yeah", "oh hi yes", "yeah hi", "hey yeah", "oh no hey", "hi no",
               "actually no", "oh yeah hi"]
BUSY_MORE = ["I'm at the gym", "I'm in the middle of a project", "I'm in a meeting", "I'm on a job site and it's loud",
             "I'm on my lunch break and I'm eating", "I'm on my break and it's almost over", "I'm at work", "I'm driving",
             "I'm at the store with the kids", "I'm with a client", "I'm about to walk into a meeting", "I'm in the car with the kids"]
BUSY_TAIL2 = ["", " can't talk long", " so I can't really talk", " so not a great moment", ""]
SMALL_Q = ["how's your day going", "how's it going over there", "how are ya", "how you doing", "how's your morning going",
           "how's everything", "how's the weather where you are", "you having a good day"]
IDENT_AND = ["and this is", "and your name is", "and you're with", "and who might you be", "and you are with who",
             "and who am I talking to", "and what company", "and you're calling from where"]
LEAD_BUSYWORD = ["she's in a meeting", "he's not available right now", "nope not available", "she's not available at the moment",
                 "he's busy right now", "she's tied up right now", "he's on another call", "she's working"]
LEAD_ALONE = ["it's just me right now", "I'm the only one home", "nope just me here", "no I'm home alone", "nobody else is here",
              "it's just me and the kids", "no one's here but me"]
LEAD_LATER = ["he'll be around later", "she'll be home tonight", "tomorrow's better", "try him in the morning",
              "she's usually home after seven", "he's home on weekends", "later tonight would be better", "he's back Monday",
              "she gets back Thursday try then", "evenings are better for him"]
PRIVACY_SKIP = ["can we skip that one", "let's skip that", "I'd prefer not to", "I'd rather skip that", "next question please",
                "can we move on", "I'm gonna skip that one", "let's move on"]


def kinds_b(q, r):
    if q not in ("lead_available",):
        g = r.choice(GREET_LEADS if q != "identity" else [x for x in GREET_LEADS if "no" not in x.split()])
        b = r.choice([x for x in BUSY_MORE if not (q == "ev" and ("driving" in x or "car" in x))])
        yield "busy_greet_lead", g + r.choice([" ", ", "]) + b + r.choice(BUSY_TAIL2), "CallBack", b
    if q not in ("identity", "lead_available"):
        ia = r.choice(IDENT_AND)
        yield "ident_and_you", r.choice(["", "", "okay ", "um ", "sorry "]) + ia, "IdentityQuestion", ia
    if q in PRIVACY_AT:
        ps = r.choice(PRIVACY_SKIP)
        yield "privacy_skip", r.choice(["", "", "no ", "nah ", "um ", "no sorry "]) + ps, "Unclear", ps
    if q == "identity":
        ia = r.choice(IDENT_AND[:5])
        yield "is_sam_and_you", r.choice(["yeah", "yes", "yep", "this is Sam", "speaking"]) + r.choice([" ", ", ", " ... "]) + ia, "Yes", ia
    if q == "lead_available":
        x = r.choice(LEAD_BUSYWORD)
        yield "lead_busyword", r.choice(["", "", "sorry ", "um ", "oh "]) + x, "No", x
        x = r.choice(LEAD_ALONE)
        yield "lead_alone", r.choice(["", "", "um ", "oh "]) + x, "No", x
        x = r.choice(LEAD_LATER)
        yield "lead_later", r.choice(["", "", "no ", "um ", "sorry "]) + x, "CallBack", x
        ia = r.choice(IDENT_AND)
        yield "ident_and_you", r.choice(["", "", "okay ", "um "]) + ia, "IdentityQuestion", ia


def generate_b(per_question=45):
    rows = []
    for q in Q:
        r = random.Random(f"{SEED}-b-{q}")
        made = tries = 0
        target = per_question * (3 if q == "lead_available" else 1)
        while made < target and tries < target * 12:
            tries += 1
            for kind, text, exp, core in kinds_b(q, r):
                t = finish(text, r)
                if t:
                    rows.append(dict(id=f"os2b-{q}-{kind}-{made}", question=q, kind=kind, slot=Q[q]["slot"], text=t,
                                     expected=exp, split=hs.split_of(core)))
                    made += 1
    return rows


# ================================================================ round 2, third pass: number words in off-script turns at the money questions
NUM_ASIDE = [("can we skip that one", "Unclear"), ("I get a hundred calls a day from you people", "Unclear"),
             ("I've gotten like a hundred of these calls this week", "Unclear"), ("you're the third company to call today", "Unclear"),
             ("you guys called me five times this week", "Unclear"), ("this is the second time you called today", "Unclear"),
             ("I've told you people a hundred times", "Unclear"), ("is this the one eight hundred number company", "IdentityQuestion"),
             ("what's your employee number", "IdentityQuestion"), ("is this one of those two hundred dollar a month leases", "Purpose"),
             ("how much would the panels be per month", "Purpose"), ("is this the zero down thing", "Purpose"),
             ("my two kids are fighting hold on", "Unclear"), ("hang on one minute", "Unclear"), ("give me one minute", "Unclear"),
             ("one sec let me find the letter", "Unclear"), ("hold on my three year old is yelling", "Unclear")]
NUM_LATER = ["I'm free in half an hour", "try me in thirty minutes", "give me two hours", "I get off in an hour and a half",
             "call me back in ten minutes", "can you call back in fifteen", "I'll be home in forty five minutes",
             "call back in like twenty minutes", "give me five minutes and call back", "try back in an hour or two"]


def kinds_c(q, r):
    if q not in DOLLARS:
        return
    t, e = r.choice(NUM_ASIDE)
    yield "number_word_aside", r.choice(["", "", "um ", "look ", "sorry "]) + t, e, t
    t = r.choice(NUM_LATER)
    yield "number_word_later", r.choice(["", "", "sorry ", "um ", "yeah "]) + t, "CallBack", t


def generate_c(per_question=40):
    rows = []
    for q in DOLLARS:
        r = random.Random(f"{SEED}-c-{q}")
        made = tries = 0
        while made < per_question and tries < per_question * 12:
            tries += 1
            for kind, text, exp, core in kinds_c(q, r):
                t = finish(text, r)
                if t:
                    rows.append(dict(id=f"os2c-{q}-{kind}-{made}", question=q, kind=kind, slot=Q[q]["slot"], text=t,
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
