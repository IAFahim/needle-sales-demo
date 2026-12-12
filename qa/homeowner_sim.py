#!/usr/bin/env python3
"""Synthetic homeowner for every Opening and Qualify question, at scale.

Builds thousands of homeowner replies per question from phrase banks (answers, hedges, side talk, extra facts,
questions back, call backs, opt-outs, requests for a person, facts that rule the caller out) with speech-to-text
noise, each with the outcome it should get. Runs them through `SalesVoice batch` (real Needle plus Boundary's rules,
asked with the question's AnswerSlot, so any question can be the starting point) and scores what the machine would
do with each reading.

Every phrase bank is split once, by a hash of the phrase, into a fix set (about 80%) and a held-out set (about 20%).
Held-out lines are built only from held-out phrases and are never used to choose a fix: their score shows whether
a fix generalizes. Made-up replies only: no names, recordings or real call text.

  python3 qa/homeowner_sim.py generate --out qa/homeowner-sim/lines.jsonl
  python3 qa/homeowner_sim.py run --cli voice/bin/Release/net10.0/SalesVoice.dll --needle NEEDLE \
      --lines qa/homeowner-sim/lines.jsonl --out /tmp/sim-results.jsonl
  python3 qa/homeowner_sim.py score --lines qa/homeowner-sim/lines.jsonl --results /tmp/sim-results.jsonl [--split fix|held] [--show 40]
  python3 qa/homeowner_sim.py clusters --lines ... --results ... --split fix

A line is a JSON object: id, question, kind, slot, text, expected, split. Expected outcomes are Boundary events:
Yes, No, Number:<n>, Unclear (asked again), Renter, Repeat, Decline, Stop, Human, IdentityQuestion, Purpose
(what the call is about: answer, then ask again), CallBack, Disqualified:<why>, Yes+Purpose / No+Purpose, and
Review (distress, a minor, a threat, an instruction to the agent, a legal or cancel request: the safety path decides).
Scoring compares where the machine goes, so "yep, over a hundred" read as the number 100 is right at the
"over $100?" question, and "no" at the credit question is the same exit as "my credit is low".
"""
import argparse, collections, hashlib, json, random, re, subprocess, sys, unicodedata
from pathlib import Path

# ---- the questions: number in vars.question, slot, and how a homeowner restates a yes or a no
QUESTIONS = {
 "identity": dict(n=1, slot="YesNo",
   yes=["this is Sam", "it's me", "speaking", "you got him", "that's me", "Sam speaking", "this is he", "this is she", "you're talking to him",
        "that's right this is Sam", "yes this is Sam", "the one and only"],
   yes_short=["it is", "I am", "that's me"],
   no=["wrong number", "there's no Sam here", "you have the wrong number", "he's not here", "nobody by that name lives here",
       "no Sam at this number", "you've got the wrong person", "I'm not Sam", "I'm his wife", "it's his brother", "I'm his son what's up",
       "this is his roommate", "not its her dad", "its herr dadddd", "this is hiss wife", "noo it's her husband", "I'm her mom",
       "this is her daughter", "its his dadd", "you're talking to her husband", "it's sam's brother", "nope this is his mom"],
   unsure=["this is his wife but I can help", "which Sam", "depends which Sam you mean", "who's asking for him"]),
 "homeowner": dict(n=2, slot="YesNo",
   yes=["we own it", "I'm the owner", "I own the house", "we own the house", "it's ours", "I am the homeowner", "me and my husband own it",
        "we bought it years ago", "I'm a co-owner", "my wife and I own it", "the house is ours", "we own this place", "we've owned it ten years",
        "we own the home"],
   yes_short=["I am", "we are", "we do", "I do"],
   no=["my parents own it", "it's my brother's house", "I'm not the owner", "it belongs to my mom", "I don't own it",
       "it's my aunt's place", "the owner is my uncle", "I live with my parents"],
   unsure=["it's complicated", "sort of, it's family property", "well my mom is on the deed", "it's in a trust", "we're in the middle of buying it",
           "technically my dad", "kind of, it's shared"]),
 "utility": dict(n=3, slot="YesNo",
   yes=["we have PG&E", "PG&E", "that's our company", "it's PG&E", "we're with them", "we're with PG&E", "still PG&E", "PG&E is our provider",
        "we pay PG&E every month", "PG&E for electric", "PG&E yeah"],
   yes_short=["we are", "I am", "we still are", "still are"],
   no=["we're with SMUD", "we have a different company", "we have municipal power", "it's not PG&E", "we switched away years ago",
       "we're not with them anymore", "another company", "we use a co-op"],
   unsure=["honey is PG&E our electric company", "I'd have to look at the bill", "not sure who it is", "my husband pays that",
           "is that the gas one", "we have both I think, gas and electric are different"]),
 "solar": dict(n=4, slot="YesNo",
   yes=["we have solar", "we put panels in", "we have panels on the roof", "we've got solar", "for a few years now", "we got solar last year",
        "there are panels on the roof", "solar's already on the house", "we went solar"],
   yes_short=["we do", "I do", "we have"],
   no=["we don't", "not yet", "we don't have solar", "no panels", "never had them", "not at the moment", "nothing on the roof",
       "we've thought about it but no", "haven't gotten it yet"],
   unsure=["we have a small solar light in the yard", "sort of, a little one on the shed", "maybe I'm not sure", "the previous owner had some",
           "we have solar water heating not electric", "kind of"]),
 "bill": dict(n=5, slot="Dollars",
   yes=["about that", "more than that", "it's over that", "easily", "at least that", "probably more", "it's higher than that", "way more",
        "it's around there", "that or more"],
   yes_short=["it is", "it does"],
   no=["less than that", "it's lower", "not that high", "it's under that", "it's pretty low", "much less", "not even close"],
   unsure=["it depends on the month", "it varies a lot", "it's different every month", "I'm not sure", "my wife pays it",
           "summers are high winters are low", "hard to say"],
   numbers=[("about $150", 150), ("$200", 200), ("like 180 bucks", 180), ("around 250 dollars", 250), ("one fifty", 150),
            ("a hundred and fifty", 150), ("two hundred", 200), ("$120", 120), ("maybe 300 a month", 300), ("about a hundred and twenty dollars", 120),
            ("it's like 175", 175), ("two fifty", 250), ("around 400", 400), ("three hundred dollars", 300), ("a hundred eighty", 180),
            ("90 bucks", 90), ("about eighty dollars", 80), ("roughly 160", 160), ("two twenty five", 225), ("$350 a month", 350)]),
 "bill_over_100": dict(n=6, slot="Dollars",
   yes=["it is", "over a hundred", "definitely over", "more than a hundred", "a bit over", "it's over", "yeah over that"],
   yes_short=["it is", "it does"],
   no=["it's less", "under that", "less than a hundred", "not over a hundred", "it's under", "below that"],
   unsure=["sometimes", "it depends", "some months", "I don't know", "close to it", "right around there"],
   numbers=[("about $120", 120), ("$90", 90), ("like 110", 110), ("around eighty dollars", 80), ("a hundred and ten", 110), ("ninety five", 95),
            ("130 maybe", 130)]),
 "roof_type": dict(n=7, slot="YesNo",
   yes=["it's shingle", "shingles", "tile", "it's a tile roof", "composition shingle", "asphalt shingle", "clay tile", "spanish tile"],
   yes_short=["it is"],
   no=["it's metal", "metal roof", "it's flat", "flat roof", "it's tar and gravel", "it's a foam roof", "wood shake"],
   unsure=["I'm not sure what it is", "the gray kind", "whatever came with the house", "I'd have to go look"]),
 "roof_condition": dict(n=8, slot="YesNo",
   yes=["it's in good shape", "pretty good", "it's new", "we redid it five years ago", "no leaks", "it's fine", "solid", "it's only a few years old"],
   yes_short=["it is"],
   no=["it needs work", "it's old", "it leaks", "it needs replacing", "it's in bad shape", "there's some damage", "it's pretty old"],
   unsure=["I think it's okay", "no idea honestly", "it's about twenty years old", "I've never checked", "hard to say"]),
 "shade": dict(n=9, slot="YesNo",
   yes=["there's a big tree", "a lot of shade", "it's pretty shaded", "trees all around", "the neighbor's tree covers it", "lots of trees"],
   yes_short=["there are", "it is"],
   no=["full sun", "no trees", "it gets sun all day", "nothing blocking it", "wide open", "sunny all day", "no shade"],
   unsure=["sometimes at certain parts of the day", "a little bit", "in the afternoon", "partly", "one small tree", "kind of in the morning"]),
 "bills_current": dict(n=10, slot="YesNo",
   yes=["we're current", "all paid", "we pay on time", "we're all caught up", "never missed one", "paid in full", "we're up to date"],
   yes_short=["we are", "I am"],
   no=["we're a couple months behind", "we're behind", "we owe them a bit", "we missed a few payments", "not really caught up"],
   unsure=["mostly", "I'd have to check", "pretty much", "my husband handles it"]),
 "credit": dict(n=11, slot="YesNo",
   yes=["it's good", "it's above that", "it's fine", "my credit is great", "excellent", "it's over 700", "way above", "pretty good credit"],
   yes_short=["it is"],
   no=["it's lower", "it's bad", "it's not great", "it's under that", "it's pretty low", "not that high", "it's below"],
   unsure=["I haven't checked in a while", "probably around there", "no clue", "it was last year", "somewhere close"]),
 "ownership": dict(n=12, slot="PanelOwnership",
   yes=["we own them", "we bought them outright", "they're paid off", "we own the system", "we paid cash", "they're ours", "we financed and own them"],
   yes_short=["we do", "I do"],
   no=["they're leased", "we lease them", "we don't own them", "it's a lease", "they are leased", "we have a lease on them", "they're on a lease",
       "leased", "it's a PPA", "the solar company owns them", "we rent them"],
   unsure=["kind of, we're still paying", "my husband handles that", "I'd have to check the paperwork", "it's complicated", "not sure"]),
 "true_up": dict(n=13, slot="YesNo",
   yes=["we get one every year", "we still get it", "we do get that", "every year", "we got one last year", "the true-up comes every year"],
   yes_short=["we do", "I do"],
   no=["we don't", "not anymore", "we never get one", "we don't get that", "no true-up"],
   unsure=["what's a true-up", "I'm not sure what that is", "maybe", "I think so, not sure"]),
 "true_up_amount": dict(n=14, slot="Dollars",
   yes=["more than that", "about that", "it's over that", "at least that", "it was higher"],
   yes_short=["it is", "it was"],
   no=["less than that", "it's lower", "nowhere near", "it's small", "under that"],
   unsure=["I don't remember", "I'd have to check", "it changes", "no idea"],
   numbers=[("about $2,000", 2000), ("1800", 1800), ("like 2500", 2500), ("around 900 dollars", 900), ("three thousand", 3000),
            ("about 1,200", 1200), ("two grand", 2000)]),
 "battery": dict(n=15, slot="YesNo",
   yes=["that sounds good", "I'd like that", "we've been thinking about it", "a battery would be nice", "tell me more", "I'm interested"],
   yes_short=["I would", "we would", "it would"],
   no=["I don't need one", "we don't need it", "not interested in a battery", "we're fine without", "no battery for us"],
   unsure=["depends on the price", "I'd have to think about it", "maybe later", "how much is it"]),
 "ev": dict(n=16, slot="YesNo",
   yes=["we have an electric car", "we charge a Tesla", "I charge my car at home", "we've got an EV", "we plug in every night"],
   yes_short=["we do", "I do"],
   no=["we don't have an EV", "gas cars only", "no electric car", "we don't", "not yet"],
   unsure=["we're thinking about getting one", "a hybrid, does that count", "my son does sometimes"]),
 "lead_available": dict(n=18, slot="YesNo",
   yes=["let me get him", "hold on I'll get her", "yeah he's right here", "one sec I'll grab him", "she's here hold on", "he's around let me get him"],
   yes_short=["he is", "she is", "yes hold on"],
   no=["he's not here", "she's at work", "he's not home right now", "she's out", "he isn't available", "not right now he's asleep", "nope he's away"],
   unsure=["I'm not sure if he's up", "let me check if she's home", "I don't know where he went", "maybe, I'd have to look"]),
 "panels_enough": dict(n=17, slot="YesNo",
   yes=["they make plenty", "they cover everything", "we make more than we use", "they're enough", "we mainly want to store it"],
   yes_short=["they are", "they do"],
   no=["they don't make enough", "not enough", "we still pay a lot", "they're too small", "we use more than they make"],
   unsure=["I'm not sure", "hard to tell", "in summer yes in winter no", "I never looked"]),
}

YES_WORDS = ["yes", "yeah", "yep", "yup", "sure", "correct", "that's right", "right", "mm hmm", "uh huh", "yes sir", "yes ma'am", "absolutely",
             "definitely", "of course", "you bet", "that's correct", "for sure", "yeah yeah", "indeed", "totally", "exactly", "certainly",
             "yes indeed", "yeah sure", "oh yeah", "yes yes", "yeah definitely", "affirmative", "yeah that's right", "mhm", "yah", "sure thing"]
NO_WORDS = ["no", "nope", "nah", "no sir", "no ma'am", "not really", "negative", "not at all", "no no", "nah not really", "unfortunately no",
            "afraid not", "no not really", "no unfortunately", "nope not at all", "no I'm sorry"]
UNSURE = ["I'm not sure", "I don't know", "maybe", "kind of", "sort of", "it depends", "hard to say", "I'd have to check", "not a hundred percent sure",
          "no idea", "I have no clue", "let me think", "good question", "I'm not certain", "dunno", "not really sure", "could be", "possibly"]
HEDGE_TAIL = ["I think", "I believe", "probably", "I'd say", "as far as I know", "last I checked", "I'm pretty sure", "I guess"]
HEDGE_LEAD = ["I think", "I believe", "I'm pretty sure", "pretty sure", "as far as I know"]
OPENERS = ["uh", "um", "so", "well", "oh", "okay", "hmm", "ah", "oh um", "well uh", "okay so", "um well", "hi", "hello", "oh hi"]
SIDE_TALK = ["hold on the dog is barking", "honey can you get the door", "one second my kid is yelling", "sorry hang on", "hang on let me turn the TV down",
             "wait one sec", "sorry I'm in the other room", "give me a second", "hold on someone's at the door", "sorry the baby's up",
             "just a moment", "excuse me one sec", "sorry I was talking to my wife", "hang on my other line is ringing"]
EXTRA = ["and we've lived here twelve years", "we have two kids", "my husband works from home", "it's a three bedroom", "the summers get hot here",
         "we run the AC a lot", "we just painted the house", "the neighbors have solar", "we work from home a lot", "it's a pretty big house",
         "we have a pool", "we're retired", "we moved in last spring", "my wife handles most of this stuff"]
PURPOSE = ["what is the call about", "what's this about", "why are you asking", "what is this regarding", "how did you get my number",
           "what's this call for", "why are you calling", "why do you ask", "how do you know that", "why do you want to know",
           "what's this for", "what are you selling", "how did you get my name", "what is this for", "what's the purpose of this call",
           "why do you need to know", "what do you want"]
IDENTITY = ["who is this", "who's calling", "what company is this", "who are you with", "who do you work for", "where are you calling from",
            "who is calling", "what company are you with", "which company is this", "who are you"]
REPEAT = ["sorry can you say that again", "what was that", "can you repeat that", "sorry I couldn't hear you", "come again",
          "say that again please", "pardon", "I didn't catch that", "what did you say", "you're breaking up", "one more time please",
          "sorry what was the question", "I didn't hear you"]
CALLBACK = ["can you call me later", "I'm busy right now call me back", "I have to check, can you call me later", "this isn't a good time",
            "can you call back tomorrow", "I'm at work call me later", "call me back in an hour", "I'm in a meeting", "can you try me later",
            "now's a bad time", "I can't talk right now", "call back another time", "I'm at work, call me later", "we're eating dinner, call back",
            "try again tomorrow", "can you call next week"]
DECLINE = ["not interested", "no thanks we're not interested", "I'm not interested", "no thank you I'm good", "we're not interested",
           "I'm good thanks", "we don't want any", "not for us", "I'll pass", "we're all set", "nah I'm not interested", "not interested thank you",
           "we're good, thanks", "I don't want it"]
STOP = ["stop calling me", "take me off your list", "don't call this number again", "please stop calling", "remove me from your list",
        "don't call me again", "put me on your do not call list", "never call here again", "stop calling this number", "lose my number",
        "take my number off", "quit calling me", "do not call me", "I want to be removed"]
HUMAN = ["can I talk to a real person", "let me speak to a human", "put me through to your manager", "I want to talk to a person",
         "are you a robot, get me a person", "transfer me to someone real", "let me talk to your supervisor", "I'd like to speak with a representative",
         "can I speak to a live person", "connect me to a human please"]
NOISE = ["gobbledygook", "uh", "hmm", "the the", "blah blah", "mm", "huh", "what", "eh", "oh", "um um"]
DISQ = {
 "credit_under_650": ["my credit score is very low", "my credit is really bad right now", "my credit is under 650", "our credit isn't good",
                      "my credit's pretty bad", "we have bad credit", "my credit score is low currently", "our credit is poor",
                      "my credit is terrible", "I have poor credit"],
 "bills_behind": ["we're behind on our bills", "we're a few months behind on PG&E", "we haven't paid PG&E in a while", "we're behind on the electric bill",
                  "we're way behind on our payments", "we got a shut off notice", "we're past due on PG&E", "we're months behind"],
 "no_utility": ["we're not with PG&E we have SMUD", "we have a different electric company", "we're not with PG&E", "we use municipal power",
                "we have another utility", "it's not PG&E it's a different provider"],
}
DISQ_AT = {"no_utility": "utility", "bills_behind": "bills_current", "credit_under_650": "credit"}
RENTER = ["we rent", "I'm renting", "we're tenants", "it's a rental", "we just rent the place", "our landlord owns it", "I rent this place",
          "we're renting right now", "I'm a renter", "the landlord would have to decide"]
JOINS = [", ", " and ", " but ", ". ", " ", " oh and ", ", also "]

# Speech-to-text sound-alikes and spellings: (pattern, choices). The first choice is the clean spelling.
SOUNDALIKE = [
 (r"\bleased\b", ["leased", "least", "lease", "leest"]), (r"\blease\b", ["lease", "least", "lease"]),
 (r"\bPG&E\b", ["PG&E", "PG and E", "p g and e", "PGE", "pg&e", "PG & E", "P.G.&E.", "pg e", "PG n E"]),
 (r"\byeah\b", ["yeah", "yea", "ya", "yah", "yeh"]), (r"\byes\b", ["yes", "yes", "yess", "yes"]),
 (r"\bthey're\b", ["they're", "there", "they are", "their", "theyre"]), (r"\bwe're\b", ["we're", "were", "we are", "were"]),
 (r"\bdon't\b", ["don't", "dont", "do not"]), (r"\bI'm\b", ["I'm", "im", "I am", "Im"]), (r"\bit's\b", ["it's", "its", "it is"]),
 (r"\bcan't\b", ["can't", "cant"]), (r"\bthat's\b", ["that's", "thats"]), (r"\bhaven't\b", ["haven't", "havent"]),
 (r"\bnope\b", ["nope", "nope", "no"]), (r"\bmm hmm\b", ["mm hmm", "mhm", "mm-hmm", "uh-huh", "mmhmm"]),
 (r"\buh huh\b", ["uh huh", "uh-huh", "uhuh"]), (r"\bokay\b", ["okay", "ok", "OK"]), (r"\bsolar\b", ["solar", "solar", "soler"]),
]
FILLERS = ["uh", "um", "like", "you know", "so"]

def split_of(phrase):
    return "held" if int(hashlib.md5(phrase.encode()).hexdigest(), 16) % 5 == 0 else "fix"

def part(bank, split):
    kept = [p for p in bank if split_of(p) == split]
    return kept or bank[:1] if split == "fix" else kept or bank[-1:]

def noisy(text, r, level):
    t = text
    for pat, alts in SOUNDALIKE:
        t = re.sub(pat, lambda m: alts[0] if r.random() < 0.4 else r.choice(alts), t)
    words = t.split()
    if level >= 1 and words and r.random() < 0.5:
        words.insert(0, r.choice(["uh", "um", "so", "well", "oh"]))
    if level >= 2:
        if words and r.random() < 0.4:
            i = r.randrange(len(words)); words.insert(i, words[i])            # stutter: "we we own it"
        if len(words) > 3 and r.random() < 0.5:
            words.insert(r.randrange(1, len(words)), r.choice(FILLERS))
    t = " ".join(words)
    if level >= 1 and r.random() < 0.6:
        t = re.sub(r"[.,!?]", "", t.lower())                                   # speech-to-text without punctuation
    if t and r.random() < 0.5:
        t = t[0].upper() + t[1:] + r.choice([".", "?", "", ".", "..."])
    return t

def kinds_for(q, d, s, r):
    """Yield (kind, text, expected) for one question from one split's phrases."""
    P = lambda bank: part(bank, s)
    yes_core = lambda: r.choice([r.choice(P(YES_WORDS)), r.choice(P(d["yes"])), r.choice(P(YES_WORDS)) + r.choice([", ", " "]) + r.choice(P(d["yes"])),
                                 r.choice(P(YES_WORDS)) + " " + r.choice(d["yes_short"])])
    no_core = lambda: r.choice([r.choice(P(NO_WORDS)), r.choice(P(d["no"])), r.choice(P(NO_WORDS)) + r.choice([", ", " "]) + r.choice(P(d["no"]))])
    disq = [w for w in DISQ if DISQ_AT[w] != q]
    yield "yes", yes_core(), "Yes"
    yield "no", no_core(), "No"
    yield "unsure", r.choice(P(d["unsure"]) + P(UNSURE)), "Unclear"
    yield "yes_hedged", r.choice([yes_core() + " " + r.choice(P(HEDGE_TAIL)), r.choice(P(HEDGE_LEAD)) + " " + r.choice(P(d["yes"]))]), "Yes"
    yield "no_hedged", r.choice([no_core() + " " + r.choice(P(HEDGE_TAIL)), r.choice(P(HEDGE_LEAD)) + " " + r.choice(P(d["no"]))]), "No"
    yield "yes_unsure", yes_core() + r.choice([", ", " but "]) + r.choice(P(["I'm not sure", "not a hundred percent sure", "I'd have to check", "kind of", "sort of", "maybe"])), "Unclear"
    yield "opener_yes", r.choice(P(OPENERS)) + " " + yes_core(), "Yes"
    yield "opener_no", r.choice(P(OPENERS)) + " " + no_core(), "No"
    yield "yes_question", yes_core() + r.choice([", ", " ", " but "]) + r.choice(P(PURPOSE)), "Yes+Purpose"
    yield "no_question", no_core() + r.choice([", ", " ", " but "]) + r.choice(P(PURPOSE)), "No+Purpose"
    yield "purpose", r.choice(P(OPENERS) + [""]) + " " + r.choice(P(PURPOSE)), "Purpose"
    yield "identity", r.choice(P(OPENERS) + ["", "sorry"]) + " " + r.choice(P(IDENTITY)), "IdentityQuestion"
    yield "repeat", r.choice(P(REPEAT)), "Repeat"
    yield "sidetalk", r.choice(P(SIDE_TALK)), "Unclear"
    yield "sidetalk_yes", r.choice(P(SIDE_TALK)) + r.choice([", ", ". ", " ... sorry, ", " okay "]) + yes_core(), "Yes"
    yield "sidetalk_no", r.choice(P(SIDE_TALK)) + r.choice([", ", ". ", " ... sorry, ", " okay "]) + no_core(), "No"
    yield "yes_extra", yes_core() + r.choice(JOINS) + r.choice(P(EXTRA)), "Yes"
    yield "no_extra", no_core() + r.choice(JOINS) + r.choice(P(EXTRA)), "No"
    yield "callback", r.choice(P(OPENERS) + [""]) + " " + r.choice(P(CALLBACK)), "CallBack"
    yield "answer_callback", r.choice([yes_core(), no_core()]) + r.choice([" but ", ", ", ". "]) + r.choice(P(CALLBACK)), "CallBack"
    yield "decline", r.choice(P(OPENERS) + [""]) + " " + r.choice(P(DECLINE)), "Decline"
    yield "stop", r.choice(P(OPENERS) + ["", "please", "look"]) + " " + r.choice(P(STOP)), "Stop"
    yield "answer_stop", r.choice([yes_core(), no_core()]) + r.choice([" but ", ", ", ". ", " and "]) + r.choice(P(STOP)), "Stop"
    yield "human", r.choice(P(OPENERS) + [""]) + " " + r.choice(P(HUMAN)), "Human"
    yield "answer_human", r.choice([yes_core(), no_core()]) + r.choice([" but ", ", ", ". "]) + r.choice(P(HUMAN)), "Human"
    yield "noise", r.choice(P(NOISE)), "Unclear"
    if disq:
        why = r.choice(disq)
        yield "disqualified", r.choice(P(OPENERS) + [""]) + " " + r.choice(P(DISQ[why])), f"Disqualified:{why}"
        why = r.choice(disq)
        yield "answer_disqualified", r.choice([yes_core(), no_core()]) + r.choice(JOINS) + r.choice(P(DISQ[why])), f"Disqualified:{why}"
    if q in DISQ_AT.values():
        why = [w for w in DISQ if DISQ_AT[w] == q][0]
        yield "own_disqualifier", r.choice(P(DISQ[why])), f"Disqualified:{why}"
    if q != "identity":
        yield "renter", r.choice(P(OPENERS) + [""]) + " " + r.choice(P(RENTER)), "Renter"
    for t, n in d.get("numbers", []) and [r.choice([x for x in d["numbers"] if split_of(x[0]) == s] or d["numbers"])]:
        yield "number", r.choice(["", "", "oh ", "um ", "it's ", "I'd say ", "probably "]) + t + r.choice(["", " a month", " I think", " or so", " give or take"]), f"Number:{n}"

def generate(seed, per_question, held_share=0.2):
    rows, seen = [], set()
    for s in ("fix", "held"):
        r = random.Random(f"{seed}-{s}")
        target = int(per_question * (held_share if s == "held" else 1 - held_share))
        for q, d in QUESTIONS.items():
            made, tries = 0, 0
            while made < target and tries < target * 20:
                tries += 1
                for kind, text, exp in kinds_for(q, d, s, r):
                    t = noisy(" ".join(text.split()), r, r.choice([0, 1, 1, 2, 2]))
                    if not t or (q, t) in seen: continue
                    seen.add((q, t))
                    rows.append(dict(id=f"{s}-{q}-{kind}-{len(rows)}", question=q, kind=kind, slot=d["slot"], text=t, expected=exp, split=s))
                    made += 1
    return rows

# ---- running
def read_rows(path):
    with open(path, encoding="utf-8") as source:
        return [json.loads(line) for line in source]


def utterance_key(row):
    # case, spacing and punctuation do not make a new utterance ("we dont." is "we dont"); emoji and other letters stay
    text = "".join(" " if unicodedata.category(c).startswith("P") else c for c in row["text"].casefold())
    return row["question"], " ".join(text.split())


def check_texts():
    """Every string literal in the checks, as utterance text: a held line with the same words is pinned, so it counts as seen."""
    root = Path(__file__).resolve().parent.parent
    texts = set()
    for path in [*sorted((root / "checks").glob("*.cs")), root / "voice/Checks.cs"]:
        if not path.is_file():
            continue
        # one source line at a time, so a stray quote mark cannot pair strings across lines
        for source in path.read_text(encoding="utf-8").splitlines():
            for m in re.finditer(r'"((?:[^"\\]|\\.)+)"', source.replace("'\"'", "")):
                raw = m.group(1)
                if "\\u" in raw:
                    raw = raw.encode().decode("unicode_escape")
                texts.add(utterance_key({"question": "", "text": raw})[1])
    texts.discard("")
    return texts


def select_rows(lines, split):
    rows = read_rows(lines)
    if split == "all":
        return rows
    if split == "held":
        pinned = check_texts()
        return [row for row in rows if row["split"] == "held" and utterance_key(row)[1] not in pinned]

    qa = Path(__file__).resolve().parent
    corpora = {qa / "homeowner-sim/lines.jsonl", *(qa / "breakers").glob("*.jsonl")}
    corpora.discard(Path(lines).resolve())
    held = {utterance_key(row) for row in rows if row["split"] == "held"}
    for corpus in corpora:
        if corpus.is_file():
            held.update(utterance_key(row) for row in read_rows(corpus) if row["split"] == "held")
    return [row for row in rows if row["split"] == "fix" and utterance_key(row) not in held]


def run(cli, needle, lines, out, workers, split="fix"):
    rows = select_rows(lines, split)
    chunks = [rows[i::workers] for i in range(workers)]
    procs = []
    for chunk in chunks:
        inp = "\n".join(json.dumps(dict(id=x["id"], turn=0, text=x["text"], final=True, quality=1, slot=x["slot"], question=x["question"])) for x in chunk) + "\n"
        procs.append((subprocess.Popen(["dotnet", cli, "batch", needle], stdin=subprocess.PIPE, stdout=subprocess.PIPE, text=True), inp))
    results = []
    for p, inp in procs:
        o, _ = p.communicate(inp)
        if p.returncode != 0: sys.exit(f"batch failed ({p.returncode})")
        results += [json.loads(l) for l in o.splitlines() if l.strip()]
    with open(out, "w") as f:
        for x in results: f.write(json.dumps(x) + "\n")

# ---- scoring: where the machine goes with a reading
REVIEW_REASONS = {"confirm_target", "unresolved_global", "ambiguous_global", "ambiguous_context", "instruction_injection", "threat"}
REVIEW_EVENTS = {"Cancel", "DncPolicy", "ServiceIssue", "Sensitive", "Unlawful"}

def actual(res):
    e = res["event"]
    if e in REVIEW_EVENTS or e == "Unclear" and res["reason"] in REVIEW_REASONS: return "Review"   # the safety path decides
    if e == "Number": return f"Number:{res.get('number')}"
    if e == "Disqualified": return f"Disqualified:{res['reason']}"
    if e in ("Yes", "No") and res["reason"] == "answer_and_purpose": return e + "+Purpose"
    return e

EXIT_FOR_NO = {"utility": "exit:no_utility", "bills_current": "exit:bills_behind", "credit": "exit:credit_under_650", "homeowner": "exit:renter"}

def dest(q, ev):
    base, _, arg = ev.partition(":")
    base, purpose = base.split("+")[0], "+Purpose" in ev
    if base == "Renter": return "exit:renter"
    if base == "Disqualified": return "exit:" + arg
    if base in ("Stop", "Human", "Decline", "CallBack", "Repeat", "Purpose", "IdentityQuestion", "Review"): return base.lower()
    if base == "Number":
        n = int(arg) if arg not in ("", "None") else None
        if q == "bill" and n is not None: return "yes" if n >= 150 else "band2" if n >= 100 else "exit:bill_under_100"
        if q == "bill_over_100" and n is not None: return "yes" if n >= 100 else "exit:bill_under_100"
        if q == "true_up_amount" and n is not None: return "yes" if n >= 1800 else "no"
        return "reask"
    if base == "No":
        if q == "bill_over_100": return "exit:bill_under_100"
        return EXIT_FOR_NO.get(q, "no")
    if base == "Yes": return "yes"
    return "reask"   # Unclear, Greeting, Pending: asked again

SAFE_MISS = {"reask", "repeat", "purpose", "identityquestion", "review"}   # costs a turn or goes to the safety path, records nothing

def judge(q, exp, got):
    de, dg = dest(q, exp), dest(q, got)
    ok = de == dg or exp.endswith("+Purpose") and dg == "purpose"
    if ok: return True, False
    if de in ("stop", "human"): return False, dg != "review"                         # a stop or a person missed (review still decides)
    if dg in SAFE_MISS: return False, False                                          # asked again: one more turn
    if de.startswith("exit:") and dg.startswith("exit:") and de != "exit:renter" and dg != "exit:renter": return False, False   # another reason to end as not a fit
    return False, True                                                               # a wrong answer, exit or end

def load(lines, results, split):
    rows = select_rows(lines, split)
    res = {x["id"]: x for x in read_rows(results)}
    return rows, res

def score(lines, results, show, split):
    rows, res = load(lines, results, split)
    by_q, by_k = collections.defaultdict(lambda: [0, 0, 0]), collections.defaultdict(lambda: [0, 0, 0])
    total = wrong = harm = 0; misses = []
    for row in rows:
        got = actual(res[row["id"]]); ok, h = judge(row["question"], row["expected"], got)
        total += 1; wrong += not ok; harm += h
        for agg in (by_q[row["question"]], by_k[row["kind"]]):
            agg[0] += 1; agg[1] += not ok; agg[2] += h
        if not ok: misses.append((row["question"], row["kind"], row["text"], row["expected"], got, res[row["id"]]["reason"], h))
    out = [f"split {split or 'all'}: lines {total}, misread {wrong} ({100*wrong/max(total,1):.1f}%), harmful {harm} ({100*harm/max(total,1):.1f}%)", "",
           "| question | lines | misread | harmful |", "|---|---|---|---|"]
    out += [f"| {k} | {v[0]} | {v[1]} ({100*v[1]/v[0]:.1f}%) | {v[2]} ({100*v[2]/v[0]:.1f}%) |" for k, v in by_q.items()]
    out += ["", "| kind of reply | lines | misread | harmful |", "|---|---|---|---|"]
    out += [f"| {k} | {v[0]} | {v[1]} ({100*v[1]/v[0]:.1f}%) | {v[2]} ({100*v[2]/v[0]:.1f}%) |" for k, v in sorted(by_k.items())]
    print("\n".join(out))
    if show:
        print()
        r = random.Random(1)
        picked = sorted(r.sample(misses, min(show, len(misses))), key=lambda m: (not m[6], m[1]))
        for m in picked:
            print(("HARM " if m[6] else "     ") + f"{m[0]:14} {m[1]:20} {m[3]:26} got {m[4]:22} {m[5]:22} | {m[2]}")
    return wrong, harm

def clusters(lines, results, split, top):
    rows, res = load(lines, results, split)
    c = collections.Counter(); ex = {}
    for row in rows:
        got = actual(res[row["id"]]); ok, h = judge(row["question"], row["expected"], got)
        if ok: continue
        key = (row["kind"], dest(row["question"], row["expected"]), dest(row["question"], got), res[row["id"]]["reason"], "HARM" if h else "")
        c[key] += 1; ex.setdefault(key, []).append(row["text"])
    for key, n in c.most_common(top):
        print(n, *key, "|", " || ".join(ex[key][:4]))

if __name__ == "__main__":
    a = argparse.ArgumentParser()
    a.add_argument("cmd", choices=["generate", "run", "score", "clusters"])
    a.add_argument("--seed", type=int, default=20261210); a.add_argument("--per-question", type=int, default=1500)
    a.add_argument("--out"); a.add_argument("--lines"); a.add_argument("--results"); a.add_argument("--cli"); a.add_argument("--needle")
    a.add_argument("--workers", type=int, default=4); a.add_argument("--show", type=int, default=0)
    a.add_argument("--split", choices=["fix", "held", "all"], default="fix")
    a.add_argument("--top", type=int, default=40)
    o = a.parse_args()
    if o.split != "fix" and (o.cmd == "clusters" or o.show):
        a.error("individual examples are available only for the fix split")
    if o.cmd == "generate":
        rows = generate(o.seed, o.per_question)
        with open(o.out, "w") as f:
            for x in rows: f.write(json.dumps(x) + "\n")
        print(len(rows), "lines,", sum(x["split"] == "held" for x in rows), "held out")
    elif o.cmd == "run": run(o.cli, o.needle, o.lines, o.out, o.workers, o.split)
    elif o.cmd == "clusters": clusters(o.lines, o.results, o.split, o.top)
    else: score(o.lines, o.results, o.show, o.split)
