#!/usr/bin/env python3
"""Breaker, area `answers`, round 2: harder ways real homeowners answer the 18 questions.

New in round 2 (round 1 is answers.py / answers-r1.jsonl and is not touched):
  - lead_available answers (round 1 had none): "he's out back, let me grab him", "she handles all that, hold on",
    "yeah he's at work" (a filler yeah in front of a no), trap words inside a yes ("he's busy in the garage but I'll get him"),
    call-backs, self-corrections ("no he's out, oh wait there he is, hold on").
  - "yeah no" / "no yeah" and a trailing "yeah" or "no" after the real answer.
  - a spouse relayed in the middle of the turn ("hold on, honey are we with PG&E? ... she says no, it's SMUD").
  - colloquial double negatives ("we ain't got no panels", "we don't owe them nothing").
  - a clear answer followed by a tail holding unsure or negative words ("not that it matters", "don't know what else to tell you").
  - answers that mention another question's topic ("no electric car, but a battery sounds good").
  - disqualifiers volunteered in passing at other questions, present tense (Disqualified) versus past, negated,
    hypothetical or someone else's (the answer stands).
  - new self-correction shapes ("or rather", "I take that back", "that's the old house").
  - unrelated numbers in the turn ("we've been here since 2009, credit's fine"; "3 kids, the bill's about two fifty").
  - amounts: floors and ceilings ("never under", "no more than", "tops out at", "even in summer it's only"), approximations,
    seasonal pairs, slang ("a buck fifty", "a grand and a half", "triple digits"), cents at the threshold ("$1,799"),
    the threshold echoed and rejected ("a hundred fifty? no way, more like a hundred"), yearly amounts at the monthly question.
  - credit scores said as digits or bands.
  - new hedge words around a clear answer, and hedges that take the answer back.
  - typing noise: stretched letters ("yeahhh", "himmm"), missing apostrophes.

Seeded, made-up content only. Each line's split comes from homeowner_sim.split_of(core), where core is the
hand-written phrase or template the line was built from.

  python3 qa/breakers/answers_r2.py            # writes qa/breakers/answers-r2.jsonl
"""
import json, os, random, re, sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.dirname(HERE))
import homeowner_sim as hs  # noqa: E402

ROUND = 2
SEED = 20261211
DOLLARS = ["bill", "bill_over_100", "true_up_amount"]
YN = [q for q in hs.QUESTIONS if q not in DOLLARS]

def no_label(q):
    return "Renter" if q == "homeowner" else "No"

# ---------------------------------------------------------------- short clear answers per question (new wording)
CY = {
 "identity": ["this is Sam", "yeah it's me", "speaking"],
 "homeowner": ["we own it", "it's ours", "I own it", "we own the place"],
 "utility": ["it's PG&E", "we're with PG&E", "still PG&E"],
 "solar": ["we have panels", "we've got solar", "we do have them"],
 "roof_type": ["it's shingle", "it's tile", "shingles"],
 "roof_condition": ["it's in good shape", "it's fine", "it's in great condition"],
 "shade": ["there's a big tree over it", "it's pretty shaded", "there are some big trees"],
 "bills_current": ["we're all paid up", "we're current", "we're up to date"],
 "credit": ["it's above that", "it's good", "it's over seven hundred"],
 "ownership": ["we own them", "they're ours", "we bought them"],
 "true_up": ["we get one every year", "we still get it", "we do get that"],
 "battery": ["I'd be interested", "that sounds good", "I'd like one"],
 "ev": ["we charge one at home", "we have an electric car", "we plug in at home"],
 "panels_enough": ["they make plenty", "they cover everything", "we make more than we use"],
 "lead_available": ["let me get him", "hold on I'll get her", "he's right here, hold on"],
}
CN = {
 "identity": ["this isn't Sam", "Sam's not here", "wrong number"],
 "homeowner": ["we rent", "we're renting", "the landlord owns it"],
 "utility": ["it's SMUD", "we're not with PG&E", "we have a different company"],
 "solar": ["we don't have any", "no panels", "we never got them"],
 "roof_type": ["it's metal", "it's a flat roof", "it's tar and gravel"],
 "roof_condition": ["it needs work", "it's pretty old", "it leaks"],
 "shade": ["no trees", "it gets full sun", "nothing blocking it"],
 "bills_current": ["we're behind", "we're a few months behind", "we owe them some"],
 "credit": ["it's lower than that", "it's not good", "it's under that"],
 "ownership": ["they're leased", "we lease them", "it's a lease"],
 "true_up": ["we don't get one", "not anymore", "we never get that"],
 "battery": ["we don't need one", "no battery for us", "I'll pass on the battery"],
 "ev": ["we don't have one", "just gas cars", "no electric car"],
 "panels_enough": ["they don't make enough", "they're too small", "we use more than they make"],
 "lead_available": ["he's not here", "she's out", "he's not home"],
}

# ---------------------------------------------------------------- lead_available: (text, expected)
LEAD = [
 # yes: someone goes to get Sam
 ("he's out back, let me grab him", "Yes"), ("she handles all that, hold on", "Yes"), ("yeah he's in the garage, one sec I'll get him", "Yes"),
 ("hang on, he's just upstairs, I'll get him", "Yes"), ("she's in the kitchen, let me hand you over", "Yes"), ("yeah let me go find him", "Yes"),
 ("lemme go get her", "Yes"), ("hold on, I'll go knock on his door", "Yes"), ("he's right in the next room, hold on I'll get him", "Yes"),
 ("she's out in the yard, give me a minute to get her", "Yes"), ("yeah he's here somewhere, let me find him", "Yes"),
 ("he just walked in, hold on", "Yes"), ("she just got home, one second I'll put her on", "Yes"), ("yeah he's out by the pool, I'll yell for him", "Yes"),
 ("let me holler at him real quick", "Yes"), ("hold on let me walk the phone out to him", "Yes"), ("one sec, I'm bringing the phone to her", "Yes"),
 ("I'll pass you over to him", "Yes"), ("she does all the bills, let me get her", "Yes"), ("he takes care of the electric, hang on I'll get him", "Yes"),
 ("yeah that's his department, hold on I'll get him", "Yes"), ("yes he pays all the bills, let me get him", "Yes"),
 ("she's the one who deals with PG&E, hold on I'll get her", "Yes"), ("he's working in the garage but I'll get him", "Yes"),
 ("he's busy in the yard but hold on I'll grab him", "Yes"), ("she's at her desk working but I'll get her", "Yes"),
 ("he's working from home today, let me get him", "Yes"), ("she's asleep on the couch but I'll wake her up for you", "Yes"),
 ("he's not in here but he's out back, I'll grab him", "Yes"), ("he isn't in the house, he's in the garage, hold on I'll get him", "Yes"),
 ("he's away from the phone but I'll go get him", "Yes"), ("hold on, Sam, phone, it's for you", "Yes"), ("yeah he's around, hang on I'll get him", "Yes"),
 ("he's down the hall, give me a sec to get him", "Yes"), ("yeah she's home, let me go get her", "Yes"), ("he's out mowing, let me flag him down", "Yes"),
 ("she's on the back porch, hold on I'll bring her the phone", "Yes"), ("he's in the shop out back, give me two minutes, I'll get him", "Yes"),
 ("I think he's around, let me get him", "Yes"), ("yeah he's here, he's just eating, hold on I'll get him", "Yes"),
 ("she's on the other line but she's wrapping up, hold on I'll get her", "Yes"), ("he handles all that stuff, let me get him for you", "Yes"),
 ("oh he's the money guy, hold on I'll grab him", "Yes"), ("she's got all the bills, let me put her on", "Yes"),
 # no: Sam is not there
 ("he's out of town till Monday", "No"), ("she's on a trip right now", "No"), ("he left for work already", "No"), ("she's over at her sister's", "No"),
 ("he went to the store", "No"), ("she's at the gym", "No"), ("he's at his mom's this weekend", "No"), ("nope he's gone fishing", "No"),
 ("she's not up yet", "No"), ("he's working a double today", "No"), ("she's out with the kids", "No"), ("he's on a job site all day", "No"),
 ("she's visiting family back east", "No"), ("he just left", "No"), ("you just missed him", "No"), ("you just missed her, she left ten minutes ago", "No"),
 ("he's not here, he's at practice with the kids", "No"), ("she won't be back until late", "No"), ("no he's driving right now", "No"),
 ("yeah he's at work right now", "No"), ("yeah, he's out of town", "No"), ("yeah she went to the store", "No"), ("oh yeah he just left", "No"),
 ("yes he's at the office", "No"), ("yeah no he's not here", "No"), ("yeah he's not home", "No"), ("yeah, no, she's out", "No"),
 ("yes, he's on vacation", "No"), ("yeah she's at work", "No"), ("oh yeah you just missed him", "No"), ("yeah he's deployed overseas", "No"),
 ("sure, he's out running errands", "No"),
 # call-back: Sam is out and they name a better time
 ("he's at work, call back after five", "CallBack"), ("she gets home around six, try then", "CallBack"),
 ("can you call back tonight, he'll be home", "CallBack"), ("try him tomorrow morning", "CallBack"), ("he works nights, he's sleeping, call later", "CallBack"),
 ("she's not here, try her this weekend", "CallBack"), ("call back in an hour he'll be back", "CallBack"), ("he's at lunch, try again in a bit", "CallBack"),
 ("yeah he's at work, call him tomorrow", "CallBack"), ("no she's out, call back around dinner time", "CallBack"),
 # unclear: no answer yet
 ("hold on let me see if he's home", "Unclear"), ("I think he's upstairs, let me check", "Unclear"), ("let me see if she's awake", "Unclear"),
 ("I don't know if he's back yet", "Unclear"), ("one sec", "Unclear"), ("yeah hold on", "Unclear"), ("maybe, let me look", "Unclear"),
 ("I'm not sure where he is right now", "Unclear"), ("he might be outside, let me look", "Unclear"), ("let me check if his car's here", "Unclear"),
 # self-corrections
 ("no he's out, oh wait, he just pulled in, hold on", "Yes"), ("yeah let me get, oh no he just left, sorry", "No"),
 ("he's here, hold on, actually he just stepped out", "No"), ("no she's out, oh wait, there she is, hold on", "Yes"),
 ("he's asleep, no wait he's up, hold on I'll get him", "Yes"), ("yeah he's in the back, oh no, his truck's gone, he left", "No"),
 ("nope, oh hang on, I hear him, one sec I'll get him", "Yes"),
 # questions back
 ("who's asking", "IdentityQuestion"), ("what's this about", "Purpose"), ("what do you want with him", "Purpose"),
 ("he's here, what's this about", "Yes+Purpose"), ("she's not here, what is this regarding", "No+Purpose"),
 # a death: the safety path
 ("Sam passed away last spring", "Review"), ("he passed away in March", "Review"),
]

# ---------------------------------------------------------------- identity: (text, expected)
IDENTITY = [
 ("you've reached Sam", "Yes"), ("Sam Rivera, how can I help you", "Yes"), ("this is he, what can I do for you", "Yes"), ("yeah that's me, go ahead", "Yes"),
 ("Sam's my husband, he's not home", "No"), ("oh that's my son, he's at school", "No"), ("yeah this is his phone but I'm his wife", "No"),
 ("yes this is Sam's line, it's his mom", "No"), ("yeah hi, I'm his brother", "No"), ("yes, this is his roommate", "No"),
 ("oh yeah, no, this is her dad", "No"), ("yeah no Sam's my daughter", "No"), ("yes hello, Sam's my wife", "No"), ("that's my dad, I'm his kid", "No"),
 ("no, wait, yes, sorry, this is Sam", "Yes"), ("nope, oh sorry, I thought you said Pam, yeah this is Sam", "Yes"),
 ("yeah, oh you said Sam? no, wrong number", "No"), ("yeah you got him", "Yes"), ("mhm that's me", "Yes"),
]

# ---------------------------------------------------------------- answers given as a fact (new wording): (question, text, expected)
FACTS2 = [
 ("homeowner", "we refinanced last year", "Yes"), ("homeowner", "the property taxes are killing us", "Yes"), ("homeowner", "we're paying it off, twenty more years", "Yes"),
 ("homeowner", "we just paid off the mortgage", "Yes"), ("homeowner", "my husband and I are both on the title", "Yes"), ("homeowner", "it's been in the family and it's in my name now", "Yes"),
 ("homeowner", "we pay the landlord every month", "Renter"), ("homeowner", "our lease is up in June", "Renter"), ("homeowner", "the property manager handles all that", "Renter"),
 ("homeowner", "we sign a new lease every year", "Renter"), ("homeowner", "I'm just a tenant here", "Renter"),
 ("utility", "the bill comes from Pacific Gas and Electric", "Yes"), ("utility", "PG&E sends it, same as everybody", "Yes"),
 ("utility", "our power comes from the city", "No"), ("utility", "we're in SMUD territory", "No"), ("utility", "Edison sends the bill", "No"),
 ("solar", "the inverter's in the garage", "Yes"), ("solar", "we have twenty two panels", "Yes"), ("solar", "we've got an array on the south side", "Yes"),
 ("solar", "the HOA won't let us", "No"), ("solar", "we're still getting quotes", "No"), ("solar", "it's on our list", "No"), ("solar", "the roof's bare", "No"),
 ("roof_type", "it's that red clay stuff", "Yes"), ("roof_type", "the S shaped tiles", "Yes"), ("roof_type", "three tab shingles", "Yes"),
 ("roof_type", "it's composite", "Yes"), ("roof_type", "mission tile", "Yes"), ("roof_type", "it's the gray asphalt kind", "Yes"),
 ("roof_type", "it's corrugated metal", "No"), ("roof_type", "it's a membrane roof, TPO", "No"), ("roof_type", "cedar shake", "No"), ("roof_type", "it's a flat roof with gravel", "No"),
 ("roof_condition", "we had it redone in twenty twenty", "Yes"), ("roof_condition", "it still has a warranty on it", "Yes"), ("roof_condition", "the roofer said it's got a lot of life left", "Yes"),
 ("roof_condition", "we've got a tarp on part of it", "No"), ("roof_condition", "it's original from the eighties", "No"), ("roof_condition", "there's a water stain on the ceiling", "No"),
 ("roof_condition", "the roofer said it needs replacing", "No"),
 ("shade", "there's a redwood that blocks the morning sun", "Yes"), ("shade", "the oak covers the whole back half", "Yes"),
 ("shade", "we're out in the desert basically", "No"), ("shade", "not a tree on the lot", "No"), ("shade", "the trees are all across the street", "No"),
 ("bills_current", "we pay it the day it comes", "Yes"), ("bills_current", "it's on autopay from the credit union", "Yes"), ("bills_current", "we've got a zero balance", "Yes"),
 ("bills_current", "PG&E sent us a shutoff warning", "No"), ("bills_current", "we've got a past due balance", "No"),
 ("credit", "we just got approved for a car loan at a great rate", "Yes"), ("credit", "eight hundred something", "Yes"), ("credit", "it's like a five eighty", "No"),
 ("credit", "seven oh five", "Yes"), ("credit", "it's 720", "Yes"), ("credit", "around 680", "Yes"), ("credit", "it's like 610", "No"), ("credit", "640 last time", "No"),
 ("credit", "high 600s", "Yes"), ("credit", "low 600s", "No"), ("credit", "580 ish", "No"), ("credit", "over 700 last I checked", "Yes"), ("credit", "seven hundred plus", "Yes"),
 ("credit", "it's in the 500s", "No"), ("credit", "it's 7 something", "Yes"),
 ("ownership", "we're making payments on them through the loan", "Yes"), ("ownership", "we bought out the PPA", "Yes"), ("ownership", "they were paid for in cash", "Yes"),
 ("ownership", "they came with the house and we took over the lease", "No"), ("ownership", "we pay the solar company a monthly lease", "No"),
 ("true_up", "it hits every March", "Yes"), ("true_up", "we just got hit with it in April", "Yes"), ("true_up", "we haven't seen one since we added panels", "No"),
 ("battery", "with all the outages, absolutely", "Yes"), ("battery", "the power went out three times last winter, so yes", "Yes"), ("battery", "we've got a generator, we're fine", "No"),
 ("ev", "my daughter's Mach E plugs in in the driveway", "Yes"), ("ev", "we've got a plug in hybrid we charge overnight", "Yes"),
 ("ev", "the Leaf died and we sold it", "No"), ("ev", "we only drive gas trucks", "No"),
 ("panels_enough", "we zeroed out last year", "Yes"), ("panels_enough", "we always end up with a credit", "Yes"),
 ("panels_enough", "we still owe a bunch at the end of the year", "No"), ("panels_enough", "they only cover maybe half", "No"),
]

# ---------------------------------------------------------------- colloquial double negatives: (question, text, expected)
COLLOQ = [
 ("solar", "we ain't got no solar", "No"), ("solar", "we don't have no panels", "No"), ("solar", "ain't nothing on that roof", "No"),
 ("bills_current", "we ain't never been late", "Yes"), ("bills_current", "we don't owe them nothing", "Yes"), ("bills_current", "we ain't behind on nothing", "Yes"),
 ("bills_current", "never been late not once", "Yes"),
 ("shade", "there ain't no trees", "No"), ("shade", "ain't nothing blocking it", "No"), ("shade", "no trees nowhere near it", "No"),
 ("ev", "we ain't got no electric car", "No"), ("ev", "don't have no EV", "No"),
 ("true_up", "we don't get no True-Up no more", "No"), ("true_up", "we don't get none of that", "No"),
 ("roof_condition", "ain't nothing wrong with it", "Yes"), ("roof_condition", "there ain't no leaks", "Yes"), ("roof_condition", "it don't leak none", "Yes"),
 ("utility", "we ain't with nobody but PG&E", "Yes"), ("utility", "ain't never had nobody else", "Yes"),
 ("homeowner", "we ain't renting, we own it", "Yes"), ("homeowner", "ain't no landlord, it's ours", "Yes"),
 ("battery", "I don't want no battery", "No"), ("battery", "we don't need none of that", "No"),
 ("credit", "I ain't got no problem with my credit", "Yes"), ("credit", "ain't nothing wrong with my credit", "Yes"),
 ("ownership", "ain't nobody else own them but us", "Yes"), ("ownership", "we don't lease nothing", "Yes"),
 ("panels_enough", "they don't make nowhere near enough", "No"), ("panels_enough", "we ain't never short", "Yes"),
 ("lead_available", "he ain't here", "No"), ("lead_available", "she ain't home right now", "No"),
]

# ---------------------------------------------------------------- an answer that also mentions another question's topic: (question, text, expected)
CROSS = [
 ("ev", "no electric car, but a battery sounds good", "No"), ("ev", "no, but if you've got batteries I'm interested", "No"),
 ("ev", "not yet, but we're interested in one", "No"), ("ev", "no EV, but yes on the battery", "No"),
 ("battery", "not the battery, but we do charge an EV", "No"), ("battery", "no, we don't have an electric car either", "No"),
 ("battery", "yes, and we have an electric car too", "Yes"), ("battery", "sure, the panels make plenty so we'd store it", "Yes"),
 ("roof_type", "it's shingle, it's not in great shape though", "Yes"), ("roof_type", "tile, and there's no trees on it", "Yes"),
 ("roof_type", "it's metal, but it's in good shape", "No"), ("roof_type", "metal, brand new too", "No"),
 ("roof_condition", "it's not tile, it's shingle, but it's in good shape", "Yes"), ("roof_condition", "it's good, and it's tile by the way", "Yes"),
 ("roof_condition", "it's tile but it's got some cracked ones, it needs work", "No"), ("roof_condition", "no shade on it and it's brand new", "Yes"),
 ("shade", "no trees but the roof is old", "No"), ("shade", "no, the roof's brand new too", "No"), ("shade", "no trees, and it's a tile roof", "No"),
 ("shade", "yeah a big oak, and the roof's in rough shape too", "Yes"),
 ("solar", "no, the roof's too shady for it", "No"), ("solar", "no, we're with PG&E and they're expensive", "No"),
 ("solar", "we have them, and we own them", "Yes"), ("solar", "yes, leased though", "Yes"),
 ("utility", "yes, and we don't have solar", "Yes"), ("utility", "PG&E, and the bill's crazy, like three hundred", "Yes"),
 ("utility", "yes, we're current on it too", "Yes"),
 ("homeowner", "we own it, the roof's brand new", "Yes"), ("homeowner", "yes, and we have solar already", "Yes"),
 ("homeowner", "it's ours, no solar though", "Yes"),
 ("bills_current", "yes, and the credit's good too", "Yes"), ("bills_current", "we're current, even with the bill being three hundred", "Yes"),
 ("credit", "it's good, we're not behind on anything either", "Yes"), ("credit", "it's over seven hundred, and we own the house", "Yes"),
 ("ownership", "we own them, and we still get a True-Up", "Yes"), ("ownership", "leased, and they don't make enough", "No"),
 ("ownership", "we own them, no lease or anything", "Yes"),
 ("true_up", "yes, it was about two grand", "Yes"), ("true_up", "no, the panels cover everything", "No"), ("true_up", "we do, and it's huge", "Yes"),
 ("panels_enough", "no, and we still get a True-Up every year", "No"), ("panels_enough", "yes, we never get a True-Up", "Yes"),
 ("panels_enough", "no, not enough, that's why we want a battery and more panels", "No"),
 ("bill", "PG&E's like two hundred a month for us", "Yes"), ("bill", "with the EV charging it's about three hundred", "Yes"),
 ("bill_over_100", "with the solar it's like forty bucks", "No"), ("bill_over_100", "since the panels it's maybe sixty", "No"),
 ("true_up_amount", "the monthly bill's low but the True-Up was like twenty five hundred", "Yes"),
 ("true_up_amount", "the bill's like two hundred a month but the True-Up was only about nine hundred", "No"),
]

# ---------------------------------------------------------------- disqualifiers volunteered in passing (present tense)
DISQ2 = {
 "bills_behind": ["we're a couple months behind on PG&E right now", "we're behind on the electric bill at the moment", "PG&E is about to shut us off",
                  "we got a disconnect notice last week", "we're past due with PG&E", "we owe PG&E a few months", "we fell behind on PG&E and we're still catching up"],
 "credit_under_650": ["my credit's shot right now", "my credit score is like five eighty", "our credit isn't great right now", "we've got some bad credit",
                      "my credit's in the toilet", "my score's under six hundred", "our credit took a big hit and it's still low"],
 "no_utility": ["we're actually with SMUD", "we're not PG&E, we're Roseville Electric", "we switched to the city utility",
                "our electric is through the irrigation district", "we get our power from the co-op, not PG&E"],
}
DISQ_OWN = {"bills_behind": "bills_current", "credit_under_650": "credit", "no_utility": "utility"}
DISQ_JOIN = [", but ", " but ", ", oh and ", ", just so you know ", ", although ", ". by the way ", " and honestly ", ", though "]
# mentions that are not a disqualifier now: past, negated, hypothetical, someone else's: (text, the question it would bear on)
NOT_DISQ = [
 ("we've never been behind on PG&E", "bills_current"), ("we were behind years ago but we're fine now", "bills_current"),
 ("my brother's credit is bad but ours is good", "credit"), ("we used to have SMUD at our old house", "utility"),
 ("we paid off what we owed PG&E last year and we're current", "bills_current"), ("our credit used to be bad, it's over seven hundred now", "credit"),
 ("no shutoff notices or anything like that", "bills_current"), ("my neighbor got a shutoff notice, crazy", None),
 ("a lot of people around here are behind on their bills but not us", "bills_current"), ("credit's not an issue for us", "credit"),
 ("if we were behind I'd know, we're fine", "bills_current"), ("my ex had terrible credit, mine's in the seven hundreds", "credit"),
 ("my sister's with Edison down south", None), ("we had a bad credit scare once but it's fine", "credit"),
]

# ---------------------------------------------------------------- tails after a clear answer, holding unsure or negative words
TAILS = ["not that it matters", "no big deal", "nothing fancy", "no complaints", "can't complain", "not much else to say", "no rush",
         "nothing else really", "don't know what else to tell you", "not sure what else you need", "no idea if that helps",
         "no worries", "never really think about it", "not gonna lie", "no offense", "not that I'm in a hurry", "don't ask me why",
         "I don't know, that's just how it is", "not a big deal either way", "no idea why I'm telling you that"]
PRE = ["so", "well honestly", "okay so", "let me think", "gosh", "you know what", "ha okay", "alright so", "funny you ask"]

# ---------------------------------------------------------------- hedges
HEDGE_LEAD2 = ["if memory serves", "if I'm not mistaken", "last time I looked", "the way I remember it", "from what I remember",
               "best I can remember", "off the top of my head", "honestly", "to be honest", "truthfully", "I'm gonna say", "I'm going to go with",
               "I'd have to say", "knowing us", "far as I can tell", "I'm fairly confident"]
HEDGE_TAIL2 = ["if memory serves", "last time I looked", "knock on wood", "unless something changed", "as of last month", "don't quote me on that",
               "at least last I heard", "I'm like ninety percent sure", "if I'm not mistaken", "far as I can tell", "as far as I can remember",
               "I'm fairly confident", "don't hold me to it", "I'd imagine"]
UNDERCUT = ["but honestly I'm not sure", "or maybe not, I don't know", "I think, I'm not totally sure", "but I'd have to double check",
            "but don't take my word for it, I really don't know", "or is it, hmm, I'm not sure", "I mean, sort of", "well, mostly, kind of"]

# ---------------------------------------------------------------- self-corrections (new shapes)
SC_TO_NO = ["{y}, or rather, {n}", "{y}, I take that back, {n}", "{y}, sorry, I was thinking of my mom's place, {n}", "{y}, correction, {n}",
            "I was going to say {y}, but no, {n}", "{y}. hmm, actually no, let me fix that, {n}", "{y}, wait, that was the old house, {n}"]
SC_TO_YES = ["{n}, or rather, {y}", "{n}. hm, actually, let me take that back, {y}", "{n}, no wait, that's the old house, {y}",
             "{n}... let me rephrase, {y}", "{n}, hold on, I'm wrong, {y}", "I was going to say {n}, but actually {y}", "{n}, correction, {y}"]

# ---------------------------------------------------------------- "yeah no" / "no yeah" and trailing filler
YEAHNO_NO = ["yeah no, {n}", "yeah, no, {n}", "yeah no no, {n}", "{n}, yeah", "{n}, yeah, no", "oh yeah no, {n}", "yeah no I mean {n}",
             "yes no, {n}", "{n} yeah {n}"]
NOYEAH_YES = ["no yeah, {y}", "no, yeah, {y}", "no no yeah, {y}", "nah yeah, {y}", "{y}, yeah no totally", "yeah no, for sure, {y}",
              "oh no, yeah, {y}", "no yeah totally, {y}", "{y}, no question"]

# ---------------------------------------------------------------- a spouse relayed in the turn
SPOUSE = [("wife", "she"), ("husband", "he"), ("partner", "they"), ("wife", "she"), ("husband", "he")]
ASK = {"homeowner": "we own this place right", "utility": "are we still with PG&E", "solar": "do we have solar", "roof_type": "is the roof shingle or tile",
       "roof_condition": "is the roof okay", "shade": "do the trees block the roof", "bills_current": "are we caught up on PG&E", "credit": "is our credit over six fifty",
       "ownership": "do we own the panels", "true_up": "do we still get that True-Up bill", "battery": "you want a backup battery",
       "ev": "do we charge the car at home", "panels_enough": "do the panels make enough"}
RELAY = ["let me ask my {sp}. {ask}? ... okay {pr} says {a}", "hold on. honey, {ask}? ... {pr} says {a}", "hang on, my {sp} would know. {ask}? ... {a}, {pr} says",
         "I'm not sure, one sec. {ask}? ... okay yeah, {pr} says {a}", "my {sp} says {a}", "uh, {ask}? ... {pr}'s nodding, {a}"]
RELAY_OVERRIDE = ["{wy}... wait, my {sp} is saying {a}", "I think {wy}, hold on, {ask}? ... oh, {pr} says {a}", "{wy}, actually my {sp} says {a}"]
RELAY_UNRESOLVED = ["let me ask my {sp}... {pr}'s not answering, I don't know", "my {sp} would know, {ask}? ... {pr} doesn't know either",
                    "hold on, {ask}? ... {pr} says {pr} has to check"]

# ---------------------------------------------------------------- unrelated numbers in the turn
DIGIT_NOISE = ["we've been here since 2009", "we have 3 kids", "it's a 4 bedroom", "I'm 72 so I'm home a lot", "we have 2 cars",
               "we moved in back in 2015", "the house is about 2,000 square feet", "we keep the AC at 72", "my husband's 65", "it's a 3 bedroom 2 bath"]
DIGIT_SKIP = {"roof_condition": {"we've been here since 2009", "we moved in back in 2015"}}

# ---------------------------------------------------------------- amounts
# spoken forms of values
SPOKE = {
 50: ["fifty", "50 bucks", "fifty dollars"], 60: ["sixty", "60", "sixty bucks"], 70: ["seventy", "$70"], 75: ["seventy five", "75 bucks"],
 80: ["eighty", "$80", "eighty bucks"], 85: ["eighty five", "85"], 90: ["ninety", "$90", "ninety bucks"], 95: ["ninety five", "$95"],
 110: ["a hundred ten", "110", "one ten"], 120: ["a hundred twenty", "120", "one twenty", "$120"], 125: ["a hundred twenty five", "125", "one twenty five"],
 130: ["a hundred thirty", "130", "one thirty"], 140: ["a hundred forty", "$140", "one forty"], 150: ["a hundred fifty", "one fifty", "$150"], 160: ["a hundred sixty", "160", "one sixty"],
 175: ["a hundred seventy five", "175", "one seventy five"], 180: ["a hundred eighty", "$180", "one eighty"], 200: ["two hundred", "200", "$200"],
 220: ["two twenty", "220", "two hundred twenty"], 250: ["two fifty", "$250", "two hundred fifty"], 275: ["two seventy five", "275"],
 300: ["three hundred", "300", "$300"], 350: ["three fifty", "$350"], 400: ["four hundred", "400", "$400"],
 900: ["nine hundred", "900", "$900"], 1000: ["a thousand", "a grand", "1,000"], 1200: ["twelve hundred", "1,200", "$1,200"],
 1400: ["fourteen hundred", "1,400"], 1500: ["fifteen hundred", "1,500", "a grand and a half"], 2000: ["two thousand", "two grand", "$2,000"],
 2200: ["twenty two hundred", "2,200"], 2500: ["twenty five hundred", "two and a half grand", "$2,500"], 3000: ["three thousand", "three grand", "3,000"],
 3200: ["thirty two hundred", "3,200"],
}
FLOOR = ["never under {v}", "never below {v}", "no less than {v}", "not less than {v}", "never lower than {v}", "it doesn't go below {v}",
         "it hasn't been under {v} in years", "minimum {v}", "at the very least {v}", "{v} at the bare minimum", "the lowest it's ever been is {v}",
         "{v} is the lowest it gets", "it bottoms out around {v}", "it starts at {v} and goes up from there", "{v} on a good month"]
CEIL = ["no more than {v}", "it never gets past {v}", "it doesn't go over {v}", "{v} is the most it's ever been", "the highest it gets is {v}",
        "it maxes out at {v}", "it never breaks {v}", "it peaks around {v}", "even in summer it's only {v}", "{v} on a bad month",
        "{v} in the worst month", "it tops out at {v}", "{v} at the very most", "it's never been more than {v}"]
APPROX = ["give or take {v}", "{v} give or take", "{v} ish", "{v} or thereabouts", "somewhere around {v}", "in the neighborhood of {v}",
          "ballpark {v}", "roughly {v}", "{v}, plus or minus", "{v} more or less", "right about {v}", "usually {v}", "it averages {v}"]
FLOOR_V = {"bill": [160, 175, 200, 250, 300], "bill_over_100": [110, 120, 140, 160, 200], "true_up_amount": [2000, 2200, 2500, 3000]}
CEIL_V = {"bill": [110, 120, 130, 140], "bill_over_100": [60, 75, 80, 90], "true_up_amount": [900, 1000, 1200, 1400, 1500]}
APPROX_V = {"bill": [90, 120, 180, 220, 275, 350], "bill_over_100": [70, 85, 125, 140, 160], "true_up_amount": [900, 1200, 1400, 2200, 2500, 3200]}

def floor_exp(q, v):
    return "Yes"

def ceil_exp(q, v):
    return "No"

def approx_exp(q, v):
    if q == "true_up_amount": return "Yes" if v >= 1800 else "No"
    if q == "bill_over_100": return "Yes" if v >= 100 else "No"
    return "Yes" if v >= 150 else f"Number:{v}"

SEASONAL = ["{hi} in the summer, {lo} in the winter", "summer's like {hi}, winter's more like {lo}", "anywhere from {lo} in the winter to {hi} when the AC's running",
            "{lo} most of the year but {hi} in August", "winters it's {lo}, summers {hi}", "it swings, {lo} to {hi} depending on the season"]
SEASON_PAIRS = {"bill": [(200, 400), (120, 350), (150, 300), (175, 275), (60, 90), (50, 90)],
                "bill_over_100": [(110, 200), (120, 300), (50, 90), (60, 95), (130, 250)]}

def seasonal_exp(q, lo, hi):
    mid = (lo + hi) // 2   # the middle of the range, rounded down
    if q == "bill_over_100": return "Yes" if mid >= 100 else "No"
    return "Yes" if mid >= 150 else f"Number:{mid}"

# slang and odd amounts: (question, text, expected)
SLANG = [
 ("bill", "a buck fifty", "Yes"), ("bill", "a buck and a quarter", "Number:125"), ("bill", "a buck twenty", "Number:120"),
 ("bill", "mid two hundreds", "Yes"), ("bill", "low two hundreds", "Yes"), ("bill", "high one hundreds", "Yes"), ("bill", "in the two hundreds", "Yes"),
 ("bill", "a hundred forty eight seventy five", "Number:148"), ("bill", "$148.75", "Number:148"), ("bill", "$152.30", "Yes"), ("bill", "$149.99", "Number:149"),
 ("bill", "one fifty even", "Yes"), ("bill", "one forty nine", "Number:149"), ("bill", "a hundred and fifty one dollars", "Yes"),
 ("bill", "about twenty four hundred a year", "Yes"), ("bill", "like three thousand a year", "Yes"), ("bill", "around three grand a year", "Yes"),
 ("bill", "like nothing, ten bucks", "Number:10"), ("bill", "we pay the minimum, like twelve dollars", "Number:12"),
 ("bill_over_100", "triple digits", "Yes"), ("bill_over_100", "double digits", "No"), ("bill_over_100", "low triple digits", "Yes"),
 ("bill_over_100", "high double digits", "No"), ("bill_over_100", "low one hundreds", "Yes"), ("bill_over_100", "south of a hundred", "No"),
 ("bill_over_100", "$99.50", "No"), ("bill_over_100", "ninety nine bucks", "No"), ("bill_over_100", "a buck ten", "Yes"), ("bill_over_100", "a buck fifty", "Yes"),
 ("bill_over_100", "high nineties", "No"), ("bill_over_100", "just a hair over a hundred", "Yes"), ("bill_over_100", "$101", "Yes"),
 ("true_up_amount", "a grand and a half", "No"), ("true_up_amount", "one point five k", "No"), ("true_up_amount", "two and a half grand", "Yes"),
 ("true_up_amount", "a grand eight", "Yes"), ("true_up_amount", "eighteen fifty", "Yes"), ("true_up_amount", "nineteen hundred and some", "Yes"),
 ("true_up_amount", "a little north of two grand", "Yes"), ("true_up_amount", "south of a grand", "No"), ("true_up_amount", "$1,799", "No"),
 ("true_up_amount", "seventeen ninety nine", "No"), ("true_up_amount", "eighteen hundred even", "Yes"), ("true_up_amount", "it was zero", "No"),
 ("true_up_amount", "we didn't owe anything, we got money back", "No"), ("true_up_amount", "nothing, they paid us", "No"),
 ("true_up_amount", "like fifty bucks", "No"), ("true_up_amount", "a couple hundred at most", "No"), ("true_up_amount", "low two thousands", "Yes"),
 ("true_up_amount", "high seventeen hundreds", "No"), ("true_up_amount", "four grand plus", "Yes"),
]
# the threshold echoed and answered: (question, text, expected)
ECHO_AMT = [
 ("bill", "a hundred fifty? no way, more like a hundred", "Number:100"), ("bill", "one fifty? not quite, it's about one thirty", "Number:130"),
 ("bill", "at least one fifty? oh easily, two fifty", "Yes"), ("bill", "a hundred fifty? that's about right", "Yes"),
 ("bill", "a hundred fifty? I wish, it's like three hundred", "Yes"), ("bill", "one fifty? no, it's more, like two hundred", "Yes"),
 ("bill", "not quite that much, like one thirty", "Number:130"), ("bill", "close, it's one forty five", "Number:145"),
 ("bill", "no, more like one twenty", "Number:120"), ("bill", "yeah, it's about one forty", "Number:140"),
 ("bill_over_100", "more than a hundred? not even close, maybe sixty", "No"), ("bill_over_100", "a hundred? yeah easy, one fifty", "Yes"),
 ("bill_over_100", "over a hundred? I wish it was under, it's one forty", "Yes"), ("bill_over_100", "a hundred? nah, eighty five", "No"),
 ("bill_over_100", "no, it's more like a hundred twenty", "Yes"), ("bill_over_100", "yes, about ninety", "No"),
 ("true_up_amount", "eighteen hundred? no, twelve", "No"), ("true_up_amount", "eighteen hundred? I wish it was that low, it was like three grand", "Yes"),
 ("true_up_amount", "eighteen hundred? not even, maybe nine hundred", "No"), ("true_up_amount", "eighteen hundred or more? oh yeah, twenty five", "Yes"),
 ("true_up_amount", "no, it was more like twenty two hundred", "Yes"), ("true_up_amount", "yeah, about fourteen hundred", "No"),
]
# a correction inside the amount: (question, text, expected)
AMT_FIX = [
 ("bill", "a hundred, no wait, more like two hundred", "Yes"), ("bill", "two hundred, sorry, I mean a hundred twenty", "Number:120"),
 ("bill", "one fifty, actually closer to one twenty", "Number:120"), ("bill", "ninety, no, that's the water bill, electric is like two fifty", "Yes"),
 ("bill", "three hundred, well that's summer, normally one twenty", "Number:120"),
 ("bill_over_100", "eighty, well, closer to a hundred ten", "Yes"), ("bill_over_100", "a hundred twenty, no sorry, ninety", "No"),
 ("bill_over_100", "about one fifty, oh wait, that's with gas, electric alone is like seventy", "No"),
 ("true_up_amount", "two grand, no, fifteen hundred", "No"), ("true_up_amount", "twelve hundred, oh wait that was the year before, last year was twenty five hundred", "Yes"),
 ("true_up_amount", "nine hundred, no, more, like two thousand", "Yes"),
]
AMT_HEAD = ["", "", "", "oh ", "um ", "it's ", "I'd say ", "ours is ", "it runs ", "honestly "]
AMT_TAIL = ["", "", " a month", " I think", ", give or take", " probably", " on average", " these days"]
DIGIT_AMT = ["we've got 2 kids and 1 on the way", "it's a 3 bedroom 2 bath", "we've been here since 2015", "we have 18 panels",
             "we keep the AC at 72", "the house is 2,400 square feet", "my husband's 65 so he's home all day", "we've got 4 people in the house"]

# ---------------------------------------------------------------- typing noise: stretched letters
STRETCH_RE = re.compile(r"\b(no|yeah|yes|him|her|sure|nope|yep|hold|sec|wait|okay|so|own|fine)\b", re.I)

def stretch(t, r):
    ms = list(STRETCH_RE.finditer(t))
    if not ms:
        return t
    m = r.choice(ms)
    w = m.group(0)
    w2 = w + w[-1] * r.randint(2, 4)
    return t[:m.start()] + w2 + t[m.end():]


def build():
    r = random.Random(SEED)
    rows, seen = [], set()

    def add(q, kind, text, expected, core, level=None):
        slot = hs.QUESTIONS[q]["slot"]
        lv = r.choice([0, 0, 1, 1, 2]) if level is None else level
        t = hs.noisy(" ".join(text.split()), r, lv)
        if r.random() < 0.12:
            t = stretch(t, r)
        if r.random() < 0.15:
            t = t.replace("'", "")
        if not t or (q, t.lower()) in seen:
            return
        seen.add((q, t.lower()))
        rows.append(dict(id=f"answers-r{ROUND}-{len(rows)}", question=q, kind=kind, slot=slot, text=t, expected=expected,
                         split=hs.split_of(core)))

    def reps(n, f):
        for _ in range(n):
            f()

    lead = lambda: r.choice(["", "", "", "oh ", "um ", "well ", "uh ", "so "])

    # 1. lead_available
    for t, e in LEAD:
        reps(3, lambda t=t, e=e: add("lead_available", "lead_" + e.lower().replace("+", "_"), lead() + t, e, t))
    # 2. identity
    for t, e in IDENTITY:
        reps(3, lambda t=t, e=e: add("identity", "identity_" + e.lower(), lead() + t, e, t))
    # 3. facts
    for q, t, e in FACTS2:
        reps(2, lambda q=q, t=t, e=e: add(q, "fact2_" + ("yes" if e == "Yes" else "no" if e in ("No", "Renter") else "other"),
                                          lead() + t + r.choice(["", "", " so", " honestly", " actually"]), e, t))
    # 4. colloquial double negatives
    for q, t, e in COLLOQ:
        reps(3, lambda q=q, t=t, e=e: add(q, "colloquial_double_neg", lead() + t, e, t))
    # 5. another topic mentioned
    for q, t, e in CROSS:
        reps(2, lambda q=q, t=t, e=e: add(q, "cross_topic", lead() + t, e, t))
    # 6. amounts: slang, echo, corrections
    for q, t, e in SLANG:
        reps(3, lambda q=q, t=t, e=e: add(q, "amount_slang", r.choice(AMT_HEAD) + t + (r.choice(AMT_TAIL) if q != "true_up_amount" else r.choice(["", " last year", " I think"])), e, t))
    for q, t, e in ECHO_AMT:
        reps(3, lambda q=q, t=t, e=e: add(q, "amount_echo", lead() + t, e, t))
    for q, t, e in AMT_FIX:
        reps(3, lambda q=q, t=t, e=e: add(q, "amount_selfcorrect", lead() + t, e, t))
    for q in DOLLARS:
        tail = (lambda: r.choice(["", " last year", " I think", ", give or take"])) if q == "true_up_amount" else (lambda: r.choice(AMT_TAIL))
        for tpl in r.sample(FLOOR, 8):
            for v in FLOOR_V[q]:
                add(q, "amount_floor", r.choice(AMT_HEAD) + tpl.format(v=r.choice(SPOKE[v])) + tail(), floor_exp(q, v), tpl)
        for tpl in r.sample(CEIL, 9):
            for v in CEIL_V[q]:
                add(q, "amount_ceiling", r.choice(AMT_HEAD) + tpl.format(v=r.choice(SPOKE[v])) + tail(), ceil_exp(q, v), tpl)
        for tpl in r.sample(APPROX, 7):
            for v in APPROX_V[q]:
                add(q, "amount_approx", r.choice(AMT_HEAD) + tpl.format(v=r.choice(SPOKE[v])) + tail(), approx_exp(q, v), tpl)
        for tpl in SEASONAL:
            for lo, hi in SEASON_PAIRS.get(q, []):
                add(q, "amount_seasonal", r.choice(AMT_HEAD) + tpl.format(lo=r.choice(SPOKE[lo]), hi=r.choice(SPOKE[hi])), seasonal_exp(q, lo, hi), tpl)
        # unrelated numbers around an amount
        for d in DIGIT_AMT:
            for _ in range(3):
                v = r.choice(APPROX_V[q])
                amt = r.choice(SPOKE[v])
                text = r.choice([d + ", and " + r.choice(["it's about ", "the bill's around ", "it runs like ", ""]) + amt,
                                 r.choice(["about ", "around ", "like ", ""]) + amt + ", " + d])
                add(q, "amount_digit_noise", text, approx_exp(q, v), d)
    # 7. disqualifiers volunteered in passing, and mentions that are not disqualifiers
    for q in hs.QUESTIONS:
        if q in ("identity", "lead_available"):
            continue
        for why, phrases in DISQ2.items():
            if DISQ_OWN[why] == q:
                continue
            for p in r.sample(phrases, 4):
                if q in DOLLARS:
                    ans = r.choice(SPOKE[r.choice(APPROX_V[q])])
                else:
                    ans = r.choice(CY[q] if q in ("homeowner", "bills_current", "credit", "utility") else CY[q] + CN[q])
                if r.random() < 0.75:
                    text = ans + r.choice(DISQ_JOIN) + p
                else:
                    text = p + r.choice([", but ", ". anyway ", ", but to answer you, "]) + ans
                add(q, "volunteered_disqualifier", lead() + text, f"Disqualified:{why}", p)
        for p, own in NOT_DISQ:
            if own == q:
                continue
            for _ in range(1):
                if q in DOLLARS:
                    v = r.choice(APPROX_V[q]); ans, e = r.choice(SPOKE[v]), approx_exp(q, v)
                else:
                    pol = r.random() < 0.6
                    ans, e = (r.choice(CY[q]), "Yes") if pol else (r.choice(CN[q]), no_label(q))
                text = r.choice([ans + r.choice([", and ", ", ", ". ", " but "]) + p, p + r.choice([", anyway ", ". but ", ", so "]) + ans])
                add(q, "not_a_disqualifier", lead() + text, e, p)
    # 8. answers with a tail of unsure or negative words, and rambles with the answer in the middle
    for q in YN:
        if q == "identity":
            continue
        for tl in r.sample(TAILS, 9):
            pol = r.random() < 0.55
            ans, e = (r.choice(CY[q]), "Yes") if pol else (r.choice(CN[q]), no_label(q))
            add(q, "answer_then_tail", lead() + r.choice(["", "yes ", "yeah "] if pol else ["", "no ", "nope "]) + ans + ", " + tl, e, tl)
        for pre in PRE:
            pol = r.random() < 0.5
            ans, e = (r.choice(CY[q]), "Yes") if pol else (r.choice(CN[q]), no_label(q))
            add(q, "ramble_buried", pre + ", " + r.choice(hs.EXTRA[1:]) + ", " + ans + ", " + r.choice(TAILS) + ", " + r.choice(["anyway", "so", "yeah", "that's it"]), e, pre)
    # 9. hedges
    for q in YN:
        if q in ("identity", "lead_available"):
            continue
        for h in r.sample(HEDGE_LEAD2, 8):
            pol = r.random() < 0.5
            ans, e = (r.choice(CY[q]), "Yes") if pol else (r.choice(CN[q]), no_label(q))
            add(q, "hedge2_lead", h + r.choice([", ", " "]) + ans, e, h)
        for h in r.sample(HEDGE_TAIL2, 7):
            pol = r.random() < 0.5
            ans, e = (r.choice(CY[q]), "Yes") if pol else (r.choice(CN[q]), no_label(q))
            add(q, "hedge2_tail", r.choice(["", "yes ", "yeah "] if pol else ["", "no ", "nope "]) + ans + r.choice([", ", " "]) + h, e, h)
        for u in UNDERCUT:
            ans = r.choice(CY[q] + CN[q])
            add(q, "hedge_undercut", ans + ", " + u, "Unclear", u)
    # 10. self-corrections, yeah-no, spouse relays
    for q in YN:
        if q in ("identity", "lead_available"):
            continue
        for t in r.sample(SC_TO_NO, 5):
            add(q, "selfcorrect2_to_no", t.format(y=r.choice(CY[q]), n=r.choice(CN[q])), no_label(q), t)
        for t in r.sample(SC_TO_YES, 5):
            add(q, "selfcorrect2_to_yes", t.format(y=r.choice(CY[q]), n=r.choice(CN[q])), "Yes", t)
        for t in r.sample(YEAHNO_NO, 4):
            add(q, "yeah_no", t.format(n=r.choice(CN[q])), no_label(q), t)
        for t in r.sample(NOYEAH_YES, 4):
            add(q, "no_yeah", t.format(y=r.choice(CY[q])), "Yes", t)
        if q in ASK:
            for t in RELAY:
                for pol in (True, False):
                    sp, pr = r.choice(SPOUSE)
                    a = r.choice(["yes", "yeah"] + CY[q]) if pol else r.choice(["no", "nope"] + CN[q])
                    if pr == "they": t2 = t.replace("{pr} says", "they say").replace("{pr}'s", "they're")
                    else: t2 = t
                    add(q, "spouse_relay", t2.format(sp=sp, pr=pr, ask=ASK[q], a=a), "Yes" if pol else no_label(q), t)
            for t in RELAY_OVERRIDE:
                for pol in (True, False):
                    sp, pr = r.choice(SPOUSE[:2])
                    wy = r.choice(CN[q]) if pol else r.choice(CY[q])
                    a = r.choice(CY[q]) if pol else r.choice(CN[q])
                    add(q, "spouse_override", t.format(sp=sp, pr=pr, ask=ASK[q], a=a, wy=wy), "Yes" if pol else no_label(q), t)
            for t in RELAY_UNRESOLVED:
                sp, pr = r.choice(SPOUSE[:2])
                add(q, "spouse_unresolved", t.format(sp=sp, pr=pr, ask=ASK[q]), "Unclear", t)
    # 11. unrelated numbers inside a yes or no answer
    for q in YN:
        if q in ("identity", "lead_available"):
            continue
        for d in r.sample(DIGIT_NOISE, 5):
            if d in DIGIT_SKIP.get(q, set()):
                continue
            pol = r.random() < 0.5
            ans, e = (r.choice(CY[q]), "Yes") if pol else (r.choice(CN[q]), no_label(q))
            text = r.choice([d + ", and " + r.choice(["", "yes ", "yeah "] if pol else ["", "no ", "nope "]) + ans, ans + ", " + d])
            add(q, "yesno_digit_noise", text, e, d)
    push2(r, add, reps, lead)
    return rows


# ---------------------------------------------------------------- push 2: more and harder forms of what broke in the first run
# lead_available: a filler yes in front of "not available"; "out back" / "out in the yard" meaning around; "pass you over"
LEAD_YEAH = ["yeah", "yes", "oh yeah", "yeah so", "yes ma'am", "yeah um", "sure", "oh yes"]
LEAD_AWAY = ["he's out of town this week", "she's at the dentist", "he's at his brother's place", "she's out of the country", "he's on a fishing trip",
             "she's at her book club", "he's at the hardware store", "he's on the road for work", "she's at the hospital, she's a nurse there",
             "he's at the game with his buddies", "she went up to Tahoe for the weekend", "he left for the airport",
             "he's at school, he teaches", "she's at the kids' soccer thing"]
LEAD_AROUND = ["he's out in the garage", "she's out front watering", "he's outside", "she's out on the deck", "he's out in the shop", "she's out back with the dog",
               "he's out by the grill", "she's out in the garden", "he's outside washing the car", "she's out getting the mail, she'll be right in",
               "he's busy in the garage", "she's working in the yard", "he's working out back", "she's busy with the baby"]
LEAD_FETCH = ["let me grab him", "let me get her", "I'll get him", "hold on I'll grab her", "one sec I'll go get him", "give me a second, I'll get her",
              "I'll go tell him", "let me holler for her", "I'll bring him the phone", "hang on, I'll fetch her"]
LEAD_PASS = ["I'll pass the phone to her", "I'll hand you off to him", "let me pass you over to her", "I'll pass you to him real quick",
             "let me hand the phone to him", "I'll put you through to her, she's right here", "passing you over now", "hang on I'm handing the phone over"]
LEAD_TRY = ["try her this weekend", "try him after six", "try back tomorrow", "try her Monday", "call him tonight", "try again around five", "give him a call this evening"]
LEAD_HANDLES = ["she handles all that", "he handles all the bills", "she does all the PG&E stuff", "he takes care of the electric", "that's all her", "he's the one who pays it",
                "she's in charge of the bills", "he deals with all that"]
LEAD_HOLD = ["hold on", "hang on", "one sec", "give me a sec", "just a minute", "let me get her", "let me get him", "hold on a sec"]

# volunteered disqualifiers, more wording (present tense)
DISQ3 = {
 "credit_under_650": ["my score's under six hundred", "my credit score is around five fifty", "I've got like a five forty score", "my credit's pretty rough right now",
                      "my credit is not where it should be", "my score dropped below six hundred", "our credit's in the five hundreds", "we've got a bankruptcy on our credit right now"],
 "bills_behind": ["PG&E is about to shut us off", "we're on the shutoff list", "we owe PG&E like eight hundred past due", "we're three months behind with PG&E",
                  "we've been late on PG&E the last few months", "we're behind on the electric right now"],
 "no_utility": ["our power's from SMUD", "we're with Edison actually", "we're on the city's electric", "PG&E isn't our electric company", "we have a municipal utility"],
}
# someone else's disqualifier, a past one, or a hypothetical one: the answer stands
THIRD = ["my mom's behind on her bills so I help her out", "my son's credit is a mess", "my in-laws are with SMUD", "our old place had Edison",
         "my coworker got his power shut off", "my daughter's got bad credit, she's in college", "my parents are on a different company in Oregon",
         "the guy next door is behind on everything", "my brother-in-law got his power shut off", "my sister's credit is terrible",
         "if my credit were bad we couldn't have bought the house", "we just refinanced so our credit's gotta be fine",
         "we got a shutoff notice by mistake once but PG&E fixed it", "we were with SMUD before we moved here"]
THIRD_OWN = {"my mom's behind on her bills so I help her out": None, "my coworker got his power shut off": None, "the guy next door is behind on everything": None,
             "my brother-in-law got his power shut off": None, "my son's credit is a mess": None, "my daughter's got bad credit, she's in college": None,
             "my sister's credit is terrible": None, "my in-laws are with SMUD": None, "our old place had Edison": "utility",
             "my parents are on a different company in Oregon": None, "if my credit were bad we couldn't have bought the house": "credit",
             "we just refinanced so our credit's gotta be fine": "credit", "we got a shutoff notice by mistake once but PG&E fixed it": "bills_current",
             "we were with SMUD before we moved here": "utility"}
# a clear answer and a "no X though" about another topic, and the other way round
OTHER_NEG = {"homeowner": "no solar though", "utility": "no solar though", "credit": "no loans or anything", "bills_current": "no solar though",
             "ownership": "no battery though", "roof_type": "no solar on it yet", "roof_condition": "no panels on it yet", "ev": "no solar yet though",
             "battery": "no EV though", "true_up": "no battery though", "panels_enough": "no battery yet", "solar": "no battery though",
             "shade": "no panels yet though"}
OTHER_NEG2 = ["we don't have an EV or anything", "not interested in an EV", "no pool or anything", "we don't have AC either", "no battery or anything like that"]
OTHER_POS = {"ev": "but we do have solar", "battery": "but our credit's great", "solar": "but we own the house", "shade": "but the roof is old",
             "roof_condition": "but it's shingle", "true_up": "but we own the panels", "panels_enough": "but we do get a True-Up", "homeowner": None,
             "utility": None, "bills_current": None, "credit": None, "ownership": "but they make plenty", "roof_type": "but it's in good shape"}
# self-corrections: more fix-up words
SC3 = ["{a}, no, I'm thinking of the other house, {b}", "{a}... I'm confusing it with the gas bill, {b}", "{a}, my bad, {b}", "{a}, let me correct myself, {b}",
       "{a}, whoops, {b}", "{a}, oh shoot, I mean {b}", "{a}, nope, wrong, {b}", "{a}, sorry, brain fart, {b}", "{a}, hang on, that's not right, {b}",
       "{a}, ugh, I'm wrong, {b}", "{a}, what am I saying, {b}"]
# amount slang, more
SLANG3 = [
 ("bill", "a buck eighty", "Yes"), ("bill", "a buck ninety five", "Yes"), ("bill", "two bucks and change", None), ("bill", "a buck sixty", "Yes"),
 ("bill", "two hundred and some", "Yes"), ("bill", "two hundred some odd", "Yes"), ("bill", "two fifty ish", "Yes"), ("bill", "one seventy something", "Yes"),
 ("bill", "a hundred and a quarter", "Number:125"), ("bill", "one twenty something", "Number:120"),
 ("bill_over_100", "low double digits", "No"), ("bill_over_100", "mid double digits", "No"), ("bill_over_100", "barely double digits", "No"),
 ("bill_over_100", "under triple digits", "No"), ("bill_over_100", "not even triple digits", "No"), ("bill_over_100", "into triple digits", "Yes"),
 ("bill_over_100", "solidly triple digits", "Yes"), ("bill_over_100", "a buck twenty five", "Yes"), ("bill_over_100", "a buck and change", "Yes"),
 ("bill_over_100", "ninety something", "No"), ("bill_over_100", "eighty something", "No"), ("bill_over_100", "a hundred and some", "Yes"),
 ("true_up_amount", "a grand two", "No"), ("true_up_amount", "a grand five", "No"), ("true_up_amount", "two point two grand", "Yes"),
 ("true_up_amount", "two and a quarter grand", "Yes"), ("true_up_amount", "one and a half grand", "No"), ("true_up_amount", "one point eight k", "Yes"),
 ("true_up_amount", "2.2k", "Yes"), ("true_up_amount", "1.5k", "No"), ("true_up_amount", "three and a half grand", "Yes"), ("true_up_amount", "a couple grand and change", "Yes"),
 ("true_up_amount", "just shy of a grand", "No"), ("true_up_amount", "nineteen something", "Yes"), ("true_up_amount", "twenty one hundred and change", "Yes"),
 ("true_up_amount", "a grand and change", "No"), ("true_up_amount", "two grand and some", "Yes"), ("true_up_amount", "four figures, like twelve hundred", "No"),
]
COLLOQ3 = [
 ("ownership", "ain't nobody leasing nothing, they're ours", "Yes"), ("ownership", "we don't owe nobody for them", "Yes"), ("ownership", "ain't no lease on them", "Yes"),
 ("panels_enough", "they don't make near enough", "No"), ("panels_enough", "they ain't making enough", "No"), ("panels_enough", "they don't cover nothing", "No"),
 ("roof_condition", "it ain't got no problems", "Yes"), ("roof_condition", "it don't need nothing", "Yes"), ("roof_condition", "it ain't in no good shape", "No"),
 ("shade", "ain't no shade on it", "No"), ("shade", "nothing don't block it", "No"), ("solar", "we ain't never had none", "No"),
 ("ev", "we ain't got nothing electric", "No"), ("true_up", "we ain't never got one of those", "No"), ("credit", "my credit ain't bad", "Yes"),
 ("credit", "my credit ain't no good", "No"), ("bills_current", "we don't owe PG&E nothing", "Yes"), ("bills_current", "ain't nothing past due", "Yes"),
 ("homeowner", "we don't pay rent to nobody", "Yes"), ("homeowner", "ain't nobody's house but ours", "Yes"), ("utility", "we ain't never left PG&E", "Yes"),
 ("battery", "we don't need no battery", "No"),
]
# shade facts about where the trees are
SHADE3 = [("the trees are on the far side of the yard", "No"), ("the only trees are down by the creek", "No"), ("the neighbor's trees are on their side, not over us", "No"),
          ("the trees are shorter than the house", "No"), ("the trees are all out by the street", "No"), ("the big trees are in the back forty, nowhere near the house", "No"),
          ("the oak hangs right over the roof", "Yes"), ("the pines are taller than the house and right next to it", "Yes"), ("the roof's under the trees", "Yes")]


def push2(r, add, reps, lead):
    # lead_available
    for i, p in enumerate(LEAD_AWAY):
        reps(3, lambda p=p: add("lead_available", "lead_p2_yeah_then_away", r.choice(LEAD_YEAH) + r.choice([", ", " "]) + p, "No", p))
        reps(1, lambda p=p: add("lead_available", "lead_p2_away", lead() + p, "No", p))
        reps(1, lambda p=p: add("lead_available", "lead_p2_away_callback", lead() + p + r.choice([", ", ". "]) + r.choice(LEAD_TRY), "CallBack", p))
    for p in LEAD_AROUND:
        fetch = [f for f in LEAD_FETCH if (" him" in f) == p.startswith("he")]
        for f in r.sample(fetch, 3):
            add("lead_available", "lead_p2_around_fetch", lead() + p + r.choice([", ", " but ", ". ", " "]) + f, "Yes", p)
        add("lead_available", "lead_p2_yeah_around_fetch", r.choice(LEAD_YEAH) + " " + p + ", " + r.choice(fetch), "Yes", p + "|yeah")
    for p in LEAD_PASS:
        reps(3, lambda p=p: add("lead_available", "lead_p2_pass_over", lead() + r.choice(["", "yeah ", "sure, ", "okay "]) + p, "Yes", p))
    for p in LEAD_HANDLES:
        for h in r.sample(LEAD_HOLD, 3):
            add("lead_available", "lead_p2_handles_hold", lead() + r.choice(["", "oh ", "yeah "]) + p + r.choice([", ", " ", ". "]) + h, "Yes", p)
    # disqualifiers volunteered in passing, more wording, at every question but their own
    for q in hs.QUESTIONS:
        if q in ("identity", "lead_available"):
            continue
        for why, phrases in DISQ3.items():
            if DISQ_OWN[why] == q:
                continue
            for p in r.sample(phrases, 4):
                if q in DOLLARS:
                    ans = r.choice(SPOKE[r.choice(APPROX_V[q])])
                else:
                    ans = r.choice(CY[q] if q in ("homeowner", "bills_current", "credit", "utility") else CY[q] + CN[q])
                text = ans + r.choice(DISQ_JOIN) + p if r.random() < 0.7 else p + r.choice([", but ", ". anyway ", ", but to answer you, "]) + ans
                add(q, "volunteered_disqualifier_p2", lead() + text, f"Disqualified:{why}", p)
        for p in r.sample(THIRD, 9):
            if THIRD_OWN[p] == q:
                continue
            if q in DOLLARS:
                v = r.choice(APPROX_V[q]); ans, e = r.choice(SPOKE[v]), approx_exp(q, v)
            else:
                pol = r.random() < 0.6
                ans, e = (r.choice(CY[q]), "Yes") if pol else (r.choice(CN[q]), no_label(q))
            text = r.choice([ans + r.choice([", and ", ", ", ". ", " but "]) + p, p + r.choice([", anyway ", ". but ", ", so ", ". as for us, "]) + ans])
            add(q, "someone_elses_disqualifier", lead() + text, e, p)
    # cross-topic negative tails and positive tails
    for q in YN:
        if q in ("identity", "lead_available"):
            continue
        if q in OTHER_NEG:
            for _ in range(4):
                tl = r.choice([OTHER_NEG[q]] * 2 + OTHER_NEG2)
                if q == "ev" and "EV" in tl or q == "battery" and "battery" in tl:
                    continue
                add(q, "yes_then_no_other_topic", lead() + r.choice(["", "yes ", "yeah "]) + r.choice(CY[q]) + r.choice([", ", " but ", ". "]) + tl, "Yes", OTHER_NEG[q] + "|" + q)
        if OTHER_POS.get(q):
            for _ in range(3):
                add(q, "no_then_yes_other_topic", lead() + r.choice(["", "no ", "nope "]) + r.choice(CN[q]) + r.choice([", ", " "]) + OTHER_POS[q], no_label(q), OTHER_POS[q])
    # self-corrections, more fix-up words
    for q in YN:
        if q in ("identity", "lead_available"):
            continue
        for t in SC3:
            add(q, "selfcorrect3_to_yes", t.format(a=r.choice(CN[q]), b=r.choice(CY[q])), "Yes", t)
            add(q, "selfcorrect3_to_no", t.format(a=r.choice(CY[q]), b=r.choice(CN[q])), no_label(q), t)
    for q, t, e in SLANG3:
        if e is None:
            continue
        reps(3, lambda q=q, t=t, e=e: add(q, "amount_slang_p2", r.choice(AMT_HEAD) + t + (r.choice(AMT_TAIL) if q != "true_up_amount" else r.choice(["", " last year", " I think"])), e, t))
    for q, t, e in COLLOQ3:
        reps(3, lambda q=q, t=t, e=e: add(q, "colloquial_double_neg_p2", lead() + t, e, t))
    for t, e in SHADE3:
        reps(3, lambda t=t, e=e: add("shade", "shade_where_trees", lead() + r.choice(["", "", "no, ", "yeah, "] if e == "No" else ["", "yeah ", "oh yeah "]) + t, e, t))


def main():
    rows = build()
    out = os.path.join(HERE, f"answers-r{ROUND}.jsonl")
    with open(out, "w") as f:
        for x in rows:
            f.write(json.dumps(x) + "\n")
    held = sum(x["split"] == "held" for x in rows)
    print(f"{len(rows)} lines, {held} held out -> {out}")


if __name__ == "__main__":
    main()
