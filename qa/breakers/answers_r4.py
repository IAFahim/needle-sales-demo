#!/usr/bin/env python3
"""Breaker, area `answers`, round 4: new shapes of multi-fact, hedged, compared, ranged, corrected and indirect answers.

Rounds 1 to 3 (answers.py, answers_r2.py, answers_r3.py) are not touched and not repeated. New in round 4:
  - the question's key phrase said back as a statement (no question mark), then a bare yes or no and a reason
    ("good condition, no, it's ancient", "above six fifty, nah", "large trees, no, just some bushes").
  - the thing is owned or happens somewhere else, not at this home ("we have a Tesla but charge it at work",
    "we have solar at our cabin, not here", "we get a True-Up at the rental, not here").
  - credit scores said as bands ("high six hundreds", "upper 600s", "six forty something") and as a score that moved
    ("it was 700 but it dropped to 600").
  - dollar amounts said as bands ("high one hundreds", "high nineties", "mid two thousands") and as amounts that changed
    for a stated reason, the present one counting ("it was two hundred before the heat pump, now it's about ninety").
  - verdicts bundled for two topics in one breath ("tile yes, good condition no", "no on the EV, yes on the battery").
  - "why" said as a rhetorical yes or no, not a question about the call ("why wouldn't I be", "why would I rent, I own it").
  - corrections after a misheard question ("no, wait, up to date? yes, I heard behind", "reverse that, yes").
  - a plan that has not happened yet against how things are now ("we're getting a Tesla next week", "the trees come down
    next week but right now they block it").
  - answers given only as evidence ("the inverter's on the side of the house", "we've got buckets in the attic when it rains").
  - amounts said as two numbers run together ("two two and a half grand", "one twenty one thirty").

Expected labels are what a careful listener would take from the line; lines a careful listener could not settle are left out.
Amount bands are labelled with a value inside the band (only the threshold side matters for scoring).

Seeded, made-up content only (the sim's fictional homeowner: Sam Rivera, Maple Court, PG&E). Each line's split comes from
homeowner_sim.split_of(core), where core is the hand-written phrase or template the line was built from.

  python3 qa/breakers/answers_r4.py            # writes qa/breakers/answers-r4.jsonl
"""
import json, os, random, sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.dirname(HERE))
import homeowner_sim as hs  # noqa: E402

ROUND = 4
SEED = 20261213
DOLLARS = ["bill", "bill_over_100", "true_up_amount"]
YN = [q for q in hs.QUESTIONS if q not in DOLLARS]
LEADS = ["", "", "", "oh ", "um ", "well ", "uh ", "so ", "okay ", "hmm ", "honestly ", "I mean "]

def no_label(q):
    return "Renter" if q == "homeowner" else "No"

def amt_exp(q, v):
    if q == "true_up_amount": return "Yes" if v >= 1800 else "No"
    if q == "bill_over_100": return "Yes" if v >= 100 else "No"
    return "Yes" if v >= 150 else f"Number:{v}"

# ---------------------------------------------------------------- A. key phrase said back as a statement, then the answer
# question: (key phrases, reasons for a yes, reasons for a no). The verdict word answers the question as asked.
KEY = {
 "identity": (["Sam", "is this Sam", "Sam Rivera"], ["speaking", "that's me", "what can I do for you"],
              ["this is his wife", "it's her dad", "I'm his roommate", "you've got the wrong number"]),
 "homeowner": (["the homeowner", "homeowner", "the owner", "own the place"], ["we bought it in 2015", "me and my wife", "it's all ours"],
               ["we rent", "I'm just renting", "the landlord owns it", "it's my parents' place"]),
 "utility": (["still with PG&E", "PG&E", "still PG&E"], ["same as always", "they're the only game in town", "for twenty years"],
             ["we switched to SMUD", "we're on the city utility now", "we're with a co-op"]),
 "solar": (["solar panels", "panels on the house", "solar", "already have solar"], ["twenty of them", "since 2019", "on the south side"],
           ["not yet", "nothing up there", "never got around to it", "the roof's bare"]),
 "roof_type": (["shingle or tile", "shingle", "tile"], ["it's shingle", "clay tile", "asphalt shingle"],
               ["it's metal", "it's a flat roof", "it's metal, standing seam", "tar and gravel"]),
 "roof_condition": (["good condition", "good shape", "the roof", "in good condition"], ["we just redid it", "it's only five years old", "not a single leak"],
                    ["it's ancient", "it leaks", "it needs replacing", "half the shingles are gone"]),
 "shade": (["large trees", "trees blocking it", "trees", "blocking the sun"], ["a big oak right over it", "the whole back is shaded", "huge pines"],
           ["just some bushes", "full sun all day", "nothing tall around", "we cut them down"]),
 "bills_current": (["up to date", "up to date on the bills", "current"], ["always", "never missed one", "autopay"],
                   ["we're a couple months behind", "we're behind", "we got a shutoff notice"]),
 "credit": (["above six fifty", "over 650", "above 650", "credit score"], ["it's seven twenty", "it's in the seven hundreds", "around seven forty"],
            ["not even close", "it's like five eighty", "it's in the low six hundreds", "it took a hit"]),
 "ownership": (["own them", "own the panels", "the panels"], ["paid cash", "bought them outright", "they're ours"],
               ["they're leased", "it's a lease", "we lease them from Sunrun", "it's a PPA"]),
 "true_up": (["a True-Up bill", "the True-Up", "True-Up", "end of year bill"], ["every April", "every year", "it's a big one"],
             ["not anymore", "never had one", "the panels cover everything"]),
 "battery": (["a backup battery", "backup battery", "a battery"], ["the outages are killing us", "we lose power all the time", "sounds useful"],
             ["we have a generator", "don't need one", "too pricey"]),
 "ev": (["electric car", "charge a car at home", "an EV", "electric car at home"], ["the Leaf in the garage", "every night", "we've got a Bolt"],
        ["two gas trucks", "just gas", "we drive a Camry"]),
 "panels_enough": (["making enough", "enough power", "enough"], ["we export a ton", "more than we use", "our bill's zero"],
                   ["not even close", "we still pay a lot", "they're too small"]),
 "lead_available": (["around", "is Sam around", "Sam"], ["hold on, I'll get him", "she's right here, one sec", "let me grab him"],
                    ["he's at the gym", "she's at work", "he's out of town"]),
}
YES_W = ["yes", "yeah", "yep", "yup", "definitely", "absolutely", "uh huh", "for sure"]
NO_W = ["no", "nah", "nope", "not at all", "definitely not", "no sir", "no ma'am"]
SEP = [", ", " ", "... ", " - ", ". "]

# ---------------------------------------------------------------- B. owned or done somewhere else, not at this home: (question, text, expected)
ELSEWHERE = [
 ("ev", "we have a Tesla but we charge it at work", "No"), ("ev", "my husband has a Leaf but he only charges at his office", "No"),
 ("ev", "we have a Bolt but there's no plug at the house, we use the chargers at the grocery store", "No"),
 ("ev", "I drive an electric but I charge it at the gym", "No"), ("ev", "she's got a Model 3, she charges at the Supercharger downtown", "No"),
 ("ev", "we have an EV but we charge it free at my job", "No"), ("ev", "the company car's electric but it charges at the depot", "No"),
 ("ev", "we've got an electric car and yeah we plug it in in the garage", "Yes"), ("ev", "my wife charges at work but I charge mine at home every night", "Yes"),
 ("ev", "we charge at home mostly, sometimes at the mall", "Yes"),
 ("solar", "we have solar at our cabin, not here", "No"), ("solar", "our other house has panels, this one doesn't", "No"),
 ("solar", "my mom's house has them, we don't", "No"), ("solar", "we had them at the old place, not this one", "No"),
 ("solar", "the rental we own has panels but not the house we live in", "No"), ("solar", "there's a little panel on the RV, nothing on the house", "No"),
 ("solar", "we have them here and on the cabin too", "Yes"), ("solar", "not at the cabin, but here we do, on the main roof", "Yes"),
 ("true_up", "we get one at the rental, not here", "No"), ("true_up", "my parents get one, we don't", "No"),
 ("true_up", "the cabin gets one, this house doesn't", "No"), ("true_up", "not at the rental, but here yeah every April", "Yes"),
 ("homeowner", "we own a rental in Fresno but we rent here", "Renter"), ("homeowner", "I own a condo in town but I rent this place", "Renter"),
 ("homeowner", "we rent out our old house and own this one", "Yes"), ("homeowner", "we rent an apartment in the city but we own this house", "Yes"),
 ("utility", "PG&E at the shop, but at home it's SMUD", "No"), ("utility", "the cabin's PG&E, the house is on the city utility", "No"),
 ("utility", "the cabin's on a co-op, but here it's PG&E", "Yes"), ("utility", "at work it's SMUD, at the house it's PG&E", "Yes"),
 ("ownership", "we owned the ones at our old house, these are leased", "No"), ("ownership", "the cabin's are leased, the ones here we bought", "Yes"),
 ("ownership", "my brother owns his, ours are on a lease", "No"),
 ("battery", "we have a battery in the RV, don't need one for the house", "No"), ("battery", "the boat has one, the house doesn't need one", "No"),
 ("shade", "the neighbor's yard is full of trees but our roof gets full sun", "No"), ("shade", "there are trees out front but nowhere near the roof", "No"),
 ("shade", "the street's lined with trees but they're across the road, the roof's clear", "No"),
 ("shade", "the front's clear but the back of the roof is under a huge oak", "Yes"),
 ("roof_type", "the shed's tile but the house is metal", "No"), ("roof_type", "the garage is metal, the house is tile", "Yes"),
 ("roof_type", "the patio cover is metal, the house itself is shingle", "Yes"),
 ("roof_condition", "the garage roof's shot but the house roof is fine", "Yes"), ("roof_condition", "the shed's is fine but the house roof leaks", "No"),
 ("lead_available", "he's at the other house this week", "No"), ("lead_available", "she's staying at her sister's till Sunday", "No"),
 ("credit", "my husband's is low but mine's over seven hundred and it's in my name", "Yes"),
]

# ---------------------------------------------------------------- C. credit scores as bands, and scores that moved
CREDIT_BAND = [("high six hundreds", "Yes"), ("upper six hundreds", "Yes"), ("upper 600s", "Yes"), ("high 600s", "Yes"),
               ("low seven hundreds", "Yes"), ("low 700s", "Yes"), ("mid seven hundreds", "Yes"), ("high sevens", "Yes"),
               ("six sixty something", "Yes"), ("six seventy something", "Yes"), ("six eighty something", "Yes"), ("seven something", "Yes"),
               ("low six hundreds", "No"), ("low 600s", "No"), ("six forty something", "No"), ("six twenty something", "No"),
               ("five something", "No"), ("in the five hundreds", "No"), ("high fives", "No"), ("upper five hundreds", "No"),
               ("barely six hundred", "No"), ("just under six fifty", "No"), ("a little over six fifty", "Yes"), ("just north of six fifty", "Yes")]
CREDIT_BAND_TPL = ["{b}", "it's {b}", "{b} last I checked", "somewhere in the {b}", "Credit Karma says {b}", "{b} I think",
                   "it's like {b}", "it was {b} last time I looked", "around {b}", "my score's {b}"]
CREDIT_MOVE = [(700, 600, "after the divorce"), (720, 610, "after the medical bills"), (680, 590, "after I lost my job"),
               (590, 690, "since I paid off the cards"), (610, 720, "after the car loan"), (560, 700, "after a couple years of work"),
               (640, 710, "since we refinanced"), (740, 620, "after the bankruptcy scare"), (600, 670, "since last year")]
CREDIT_DOWN_TPL = ["it was {a} but it dropped to {b} {why}", "it was {a} but it fell to {b} {why}"]
CREDIT_UP_TPL = ["it was {a} but it's back up to {b} now", "it was {a} but I got it up to {b} {why}"]
CREDIT_MOVE_TPL = ["it used to be {a}, now it's {b}",
                   "it's {b} now, it used to be {a}", "{a} a few years ago, {b} now {why}", "it went from {a} to {b} {why}",
                   "it was around {a}, it's about {b} these days"]

# ---------------------------------------------------------------- D. dollar amounts as bands: (question, band, value inside the band)
AMT_BAND = [
 ("bill", "high one hundreds", 180), ("bill", "upper one hundreds", 180), ("bill", "low two hundreds", 210), ("bill", "mid two hundreds", 250),
 ("bill", "high nineties", 97), ("bill", "high eighties", 87), ("bill", "low one hundreds", 110), ("bill", "upper nineties", 97),
 ("bill", "low nineties", 92), ("bill", "mid seventies", 75), ("bill", "high seventies", 77),
 ("bill_over_100", "high one hundreds", 180), ("bill_over_100", "mid two hundreds", 250), ("bill_over_100", "high seventies", 77),
 ("bill_over_100", "low nineties", 92), ("bill_over_100", "mid sixties", 65), ("bill_over_100", "low two hundreds", 210),
 ("bill_over_100", "upper one hundreds", 180), ("bill_over_100", "high eighties", 87), ("bill_over_100", "high nineties", 97),
 ("true_up_amount", "mid two thousands", 2500), ("true_up_amount", "upper two thousands", 2800), ("true_up_amount", "low three thousands", 3100),
 ("true_up_amount", "high nine hundreds", 970), ("true_up_amount", "low thousands", 1100), ("true_up_amount", "mid hundreds", 500),
 ("true_up_amount", "high hundreds", 800), ("true_up_amount", "low two thousands", 2100), ("true_up_amount", "the twenty five hundreds", 2550),
]
AMT_BAND_TPL = ["{b}", "it's in the {b}", "somewhere in the {b}", "usually the {b}", "{b} most months", "it runs in the {b}",
                "I'd say the {b}", "the {b}, give or take"]

# ---------------------------------------------------------------- E. amounts that changed for a stated reason: the present one counts
# (question, old value said, new value said, new value, reason)
AMT_MOVE = [
 ("bill", "two hundred", "about ninety", 90, "before the heat pump"), ("bill", "ninety", "like two forty", 240, "before the rate hike"),
 ("bill", "three hundred", "about a hundred twenty", 120, "before we got the new AC"), ("bill", "eighty", "about one ninety", 190, "before the baby"),
 ("bill", "one twenty", "two ten", 210, "before my mom moved in"), ("bill", "two fifty", "about a hundred", 100, "before the kids moved out"),
 ("bill_over_100", "one fifty", "about eighty", 80, "before we insulated"), ("bill_over_100", "eighty", "one forty", 140, "before we got the hot tub"),
 ("bill_over_100", "two hundred", "seventy", 70, "before the new windows"), ("bill_over_100", "sixty", "one thirty", 130, "before I started working from home"),
 ("true_up_amount", "a thousand", "twenty two hundred", 2200, "the first year"), ("true_up_amount", "three grand", "only nine hundred", 900, "the first year"),
 ("true_up_amount", "twelve hundred", "about twenty six hundred", 2600, "before we got the EV"),
 ("true_up_amount", "twenty five hundred", "about seven hundred", 700, "before we added panels"),
]
AMT_MOVE_TPL = ["it was {o} {why}, now it's {n}", "{why} it was {o}, this year it's {n}", "it's {n} now, it was {o} {why}",
                "it used to be {o} {why}, now {n}", "{o} {why}, but these days {n}"]

# ---------------------------------------------------------------- F. two topics, two verdicts in one breath
TOPIC = {
 "solar": ["panels", "solar"], "battery": ["battery", "the battery"], "ev": ["EV", "electric car"], "roof_type": ["tile", "shingle"],
 "roof_condition": ["good condition", "good shape"], "homeowner": ["own the house", "homeowner"], "utility": ["PG&E"],
 "credit": ["credit", "credit over six fifty"], "shade": ["trees", "big trees"], "true_up": ["True-Up"], "bills_current": ["bills current", "paid up"],
 "ownership": ["own the panels", "panels owned"],
}
BUNDLE_TPL = ["{t1} yes, {t2} no", "{t1} no, {t2} yes", "yes to {t1}, no to {t2}", "no to {t1}, yes to {t2}", "yes on {t1}, no on {t2}",
              "no on {t1}, yes on {t2}", "{t1}, yes. {t2}, no", "{t1}, no. {t2}, yes", "{t1} yeah, {t2} nope", "{t1} nope, {t2} yeah"]

# ---------------------------------------------------------------- G. "why" said as a rhetorical answer: (question, text, expected)
WHY = [
 ("battery", "eh why not", "Yes"), ("battery", "why wouldn't I be, we lose power all the time", "Yes"), ("battery", "I don't see why not", "Yes"),
 ("battery", "why would I want that, we never lose power", "No"), ("battery", "why would I need one, we have a generator", "No"),
 ("homeowner", "why would I rent, I own it", "Yes"), ("homeowner", "why would I be paying a mortgage if I didn't own it", "Yes"),
 ("homeowner", "why would I own it, I'm the tenant", "Renter"),
 ("ev", "why do you think there's a charger in the garage", "Yes"), ("ev", "why would I, we drive gas", "No"),
 ("ev", "why else would we have a charger, yes", "Yes"),
 ("solar", "why do you think the bill's so low, we've got panels", "Yes"), ("solar", "why would we, the roof faces north", "No"),
 ("utility", "why would we switch, it's PG&E", "Yes"), ("utility", "why would we be with PG&E, we're on SMUD", "No"),
 ("credit", "why wouldn't it be, it's seven twenty", "Yes"), ("credit", "why would it be, I've had a rough couple of years, it's under", "No"),
 ("bills_current", "why wouldn't we be, we pay on autopay", "Yes"), ("bills_current", "why would we be behind, we pay every month", "Yes"),
 ("ownership", "why would we lease, we paid cash", "Yes"), ("ownership", "why would we own them, it's a lease", "No"),
 ("true_up", "why do you think I'm grumpy every April, yes", "Yes"), ("true_up", "why would we, the panels cover it", "No"),
 ("roof_condition", "why wouldn't it be, it's brand new", "Yes"), ("roof_condition", "why do you think there's a tarp on it, no", "No"),
 ("shade", "why do you think the panels guy said no last time, it's all trees", "Yes"), ("shade", "why would there be, it's a new subdivision, no trees", "No"),
 ("panels_enough", "why do you think the bill's zero, yes", "Yes"), ("panels_enough", "why would I still be paying PG&E if they were, no", "No"),
 ("identity", "why wouldn't it be, it's my phone, this is Sam", "Yes"), ("lead_available", "why wouldn't he be, he's right here, hold on", "Yes"),
 ("roof_type", "why would it be anything else around here, it's tile", "Yes"),
]

# ---------------------------------------------------------------- H. corrections after a misheard question: (question, text, expected)
MISHEARD = [
 ("bills_current", "no, wait, up to date? yes, sorry, I heard behind", "Yes"), ("bills_current", "yes, oh, up to date? no, I heard behind, we are behind", "No"),
 ("credit", "no, oh, above? then yes, above, it's seven ten", "Yes"), ("credit", "yes, wait, above? no, sorry, it's below, I heard below", "No"),
 ("ev", "no wait, reverse that, yes we do", "Yes"), ("ev", "yes, oh, at home? no, I charge at work", "No"),
 ("roof_type", "yes, oh, shingle or tile? no, I heard steel, it's metal", "No"), ("roof_type", "no, sorry, I thought you said steel, yes it's shingle", "Yes"),
 ("battery", "sure, oh, a battery, no thanks, I thought you said a free audit", "No"), ("battery", "no, oh a battery? yes, I thought you said a loan", "Yes"),
 ("ownership", "no, sorry, I misheard, yes we own them", "Yes"), ("ownership", "yes, oh, own? no, I heard loan, they're leased", "No"),
 ("shade", "no, wait, blocking? yes, I heard blocked off, there are big oaks", "Yes"), ("shade", "yes, oh, trees? no, I heard trusses", "No"),
 ("solar", "yes, oh, solar? no, I thought you said a sewer line", "No"), ("solar", "no, sorry, panels? yes, I thought you said fences", "Yes"),
 ("homeowner", "no, oh, the owner? yes, I thought you said the loaner", "Yes"), ("homeowner", "yes, wait, the homeowner? no, I rent", "Renter"),
 ("utility", "no, oh PG&E? yes, I heard PGA, sorry", "Yes"), ("utility", "yes, oh, PG&E? no, I thought you said the gas company, we're SMUD", "No"),
 ("roof_condition", "no, sorry, condition? yes, I heard tradition, it's good", "Yes"), ("roof_condition", "yes, oh the condition? no, it leaks", "No"),
 ("true_up", "no, oh True-Up? yes, every April, I heard tune up", "Yes"), ("true_up", "yes, oh a True-Up, no, I thought you said a tune up", "No"),
 ("panels_enough", "yes, wait, enough? no, they're not making enough", "No"), ("panels_enough", "no, sorry, enough? yeah, more than enough", "Yes"),
 ("identity", "no, sorry, yes, this is Sam, I thought you said Dan", "Yes"), ("identity", "yes, oh, Sam? no, I thought you said Pam, I'm Pam", "No"),
 ("lead_available", "no, oh Sam? yes he's here, I heard Dan, hold on", "Yes"), ("lead_available", "yes, oh, Sam? no, he's at work, I heard Pam", "No"),
]
REVERSE = ["no wait, reverse that, {y}", "{n1}, wait, I take it back, {y}", "{n1}... sorry, flip that, {y}", "did I say no? I meant yes, {y}",
           "{n1}, no, the opposite, {y}", "{n1}, sorry, wrong answer, {y}"]
REVERSE_NO = ["yes wait, reverse that, {n}", "{y1}, wait, I take it back, {n}", "{y1}... sorry, flip that, {n}", "did I say yes? I meant no, {n}",
              "{y1}, no, the opposite, {n}", "{y1}, sorry, wrong answer, {n}"]

# ---------------------------------------------------------------- I. a plan not yet done against how things are now: (question, text, expected)
PLAN = [
 ("ev", "we're getting a Tesla delivered next week", "No"), ("ev", "we just ordered a Leaf, it comes in March", "No"),
 ("ev", "we're putting a charger in next month for the car we're buying", "No"), ("ev", "the Bolt arrived Monday and it's plugged in the garage now", "Yes"),
 ("solar", "the panels go up in two weeks", "No"), ("solar", "the permit for the panels just came through, install's next month", "No"),
 ("ownership", "right now we lease, we're buying them out next month", "No"), ("ownership", "we finished buying them out last month, they're ours now", "Yes"),
 ("homeowner", "we close next month, right now we're renting", "Renter"), ("homeowner", "we're renting until escrow closes in January", "Renter"),
 ("homeowner", "escrow closed last week, it's ours", "Yes"),
 ("roof_condition", "it's getting replaced next month, it's shot", "No"), ("roof_condition", "we're replacing it in ten years but right now it's fine", "Yes"),
 ("shade", "the trees are coming down next week but right now yes they block it", "Yes"), ("shade", "we're planting a row of oaks next spring, right now nothing", "No"),
 ("utility", "we're switching to SMUD next month but right now it's PG&E", "Yes"), ("utility", "we switched last month, it's the CCA now, not PG&E", "No"),
 ("bills_current", "we'll be caught up next month, right now we're behind", "No"), ("bills_current", "we're current, and we're paying ahead next month too", "Yes"),
 ("credit", "it should be over 650 after the loan clears, right now it's six ten", "No"),
 ("credit", "it's seven hundred now, might dip when we buy the car", "Yes"),
 ("battery", "we're getting one installed next month already, so no", "No"),
 ("true_up", "we'll get our first one next April, haven't had one yet", "No"),
]

# ---------------------------------------------------------------- J. answers given only as evidence: (question, text, expected)
EVIDENCE = [
 ("roof_condition", "the roofers just finished last month", "Yes"), ("roof_condition", "we've got buckets in the attic when it rains", "No"),
 ("roof_condition", "there's a tarp on half of it right now", "No"), ("roof_condition", "the inspector said it's got twenty years left", "Yes"),
 ("solar", "the inverter's on the side of the house", "Yes"), ("solar", "we get the monthly report from the panel app", "Yes"),
 ("solar", "it's just shingles up there, nothing else", "No"),
 ("ev", "the plug in the garage is for the Bolt", "Yes"), ("ev", "I fill up the truck every Friday, that's our only car", "No"),
 ("panels_enough", "our bill's been zero since they went up", "Yes"), ("panels_enough", "we still pay PG&E like two hundred a month even with the panels", "No"),
 ("shade", "the panel guy said our roof gets sun all day", "No"), ("shade", "the moss on the roof never dries out, it's that shady", "Yes"),
 ("homeowner", "we pay the landlord every month", "Renter"), ("homeowner", "the property tax bill comes to us", "Yes"),
 ("utility", "the bill says PG&E right on top", "Yes"), ("utility", "the bill comes from SMUD", "No"),
 ("true_up", "that April bill kills us every year", "Yes"), ("true_up", "every year we get a credit, never a bill", "No"),
 ("ownership", "we make a monthly payment to Sunrun for the power", "No"), ("ownership", "the title for the system is in our name, paid cash", "Yes"),
 ("credit", "we just got approved for a car loan at the best rate, score was seven sixty", "Yes"),
 ("bills_current", "they sent a shutoff notice last week", "No"), ("bills_current", "it's on autopay, comes out on the fifth every month", "Yes"),
 ("lead_available", "he's walking in the door right now, here", "Yes"), ("battery", "we lose power every winter and I hate it, sign me up", "Yes"),
]

# ---------------------------------------------------------------- K. amounts as two numbers run together: (question, text, value)
RUN_TOGETHER = [
 ("true_up_amount", "two two and a half grand", 2250), ("true_up_amount", "fifteen sixteen hundred", 1550), ("true_up_amount", "twenty twenty two hundred", 2100),
 ("true_up_amount", "three three and a half thousand", 3250), ("true_up_amount", "eight nine hundred", 850), ("true_up_amount", "a grand grand and a half", 1250),
 ("bill", "one twenty one thirty", 125), ("bill", "two two fifty", 225), ("bill", "one eighty two hundred", 190), ("bill", "ninety a hundred", 95),
 ("bill", "a hundred hundred ten", 105), ("bill", "seventy seventy five", 72),
 ("bill_over_100", "eighty ninety", 85), ("bill_over_100", "one ten one twenty", 115), ("bill_over_100", "sixty seventy", 65),
 ("bill_over_100", "one fifty one sixty", 155), ("bill_over_100", "seventy five eighty", 77),
]

# ---------------------------------------------------------------- L. a yes followed by a confirming clause that holds a negation
# (question, tails that keep the yes)
NEG_TAIL_YES = {
 "identity": ["I don't know who else would answer my phone", "nobody else uses this number"],
 "homeowner": ["I don't think the bank would say otherwise", "we've never rented", "nothing's changed there", "we haven't sold it"],
 "utility": ["I don't think we ever switched", "we never changed", "we haven't switched", "I don't think there's another option here"],
 "solar": ["I don't think that's changed", "they haven't come off", "nothing's changed", "we never took them down"],
 "roof_type": ["it's not metal or anything", "nothing fancy, not flat", "I don't think it's anything else"],
 "roof_condition": ["no leaks", "I don't think there's a thing wrong with it", "never had a problem", "not a single missing shingle"],
 "shade": ["I don't think we get any sun up there", "the panels guy said there's no way around it", "there's no sun on the back at all"],
 "bills_current": ["I don't think we've ever missed one", "never been late", "we don't owe them a dime", "not a single late payment"],
 "credit": ["I don't think it's ever been under seven hundred", "no problems there", "never had an issue", "nothing to worry about"],
 "ownership": ["no lease, nothing", "we don't pay anybody for them", "not leased", "we don't owe a penny on them"],
 "true_up": ["I don't think we've ever skipped one", "never not had one", "it doesn't go away"],
 "battery": ["I don't want to lose power again", "no more sitting in the dark", "we can't keep losing the fridge"],
 "ev": ["we don't buy gas anymore", "never go to the gas station", "no gas car at all"],
 "panels_enough": ["we don't pay PG&E anything", "we never run short", "no bill at all"],
 "lead_available": ["he's not going anywhere, hold on", "she's not busy, one sec"],
}
POS_W = ["yes", "yeah", "yep", "yes sir", "uh huh"]

# ---------------------------------------------------------------- M. an amount relative to the asked threshold: (multiplier, phrases)
REL = [(2, ["double that", "twice that", "easily twice that", "about double what you said", "closer to double that"]),
       (3, ["triple that", "about three times that"]),
       (0.5, ["about half that", "half of what you said", "maybe half that", "half that, tops"]),
       (1 / 3, ["a third of that", "about a third of that"])]
BASE = {"bill": 150, "bill_over_100": 100, "true_up_amount": 1800}

# ---------------------------------------------------------------- N. an amount with household numbers next to it: (question, text, value)
HOUSEHOLD_NUM = [
 ("bill", "two hundred, for a family of five", 200), ("bill", "about ninety, with two kids and a pool", 90), ("bill", "one forty for a three bedroom", 140),
 ("bill", "two fifty, there's six of us", 250), ("bill", "about one eighty for 2,000 square feet", 180), ("bill", "eighty bucks, it's just the 2 of us", 80),
 ("bill", "around three hundred, 4 kids and 3 TVs", 300), ("bill", "one twenty, we have 2 fridges", 120),
 ("bill_over_100", "one twenty for the two of us", 120), ("bill_over_100", "sixty, it's a two bedroom", 60), ("bill_over_100", "two hundred, 5 people in the house", 200),
 ("bill_over_100", "seventy, just me and 1 cat", 70), ("bill_over_100", "one sixty with 3 teenagers", 160), ("bill_over_100", "ninety for a 1,200 square foot house", 90),
 ("true_up_amount", "twenty one hundred for a 4 bedroom with 2 EVs", 2100), ("true_up_amount", "about nine hundred with 3 kids", 900),
 ("true_up_amount", "two grand, there's 6 of us", 2000), ("true_up_amount", "twelve hundred for 2 people", 1200),
]

# ---------------------------------------------------------------- O. idioms: lying, wishing: (question, text, expected)
IDIOM = [
 ("battery", "I'd be lying if I said no", "Yes"), ("ev", "I'd be lying if I said no", "Yes"), ("solar", "I'd be lying if I said yes", "No"),
 ("homeowner", "I'd be lying if I said no, it's ours", "Yes"), ("credit", "I'd be lying if I said yes, it's under", "No"),
 ("bills_current", "I'd be lying if I said we were behind", "Yes"), ("roof_condition", "I'd be lying if I said it was good", "No"),
 ("shade", "I'd be lying if I said no, it's covered in trees", "Yes"), ("true_up", "wish I could say no", "Yes"), ("true_up", "I wish I could say we didn't", "Yes"),
 ("roof_condition", "I wish", "No"), ("roof_condition", "I wish it were", "No"), ("shade", "I wish there weren't", "Yes"), ("credit", "I wish, it's more like six hundred", "No"),
 ("panels_enough", "I wish they did", "No"), ("ev", "I wish, we can't afford one", "No"), ("solar", "don't I wish", "No"), ("bills_current", "I wish I could say yes", "No"),
 ("panels_enough", "if only", "No"), ("credit", "if only, it's in the five hundreds", "No"), ("battery", "wouldn't hurt", "Yes"), ("battery", "I wouldn't mind one", "Yes"),
 ("battery", "I wouldn't say no to one", "Yes"), ("ev", "wish I didn't, it's killing the bill", "Yes"), ("bills_current", "I'd love to say yes, but no", "No"),
 ("ownership", "I'd love to say yes, but they're leased", "No"), ("utility", "I'd love to say no, but yes, PG&E", "Yes"),
]

# ---------------------------------------------------------------- P. combinatorial "we have it, but not at this home" (push on B)
EV_HAVE = ["we have a Tesla", "I drive a Leaf", "my wife's car is electric", "we've got a Bolt", "my son has an electric car", "we lease an Ioniq"]
EV_AWAY = ["but we charge it at work", "but it only charges at her office", "but he charges it at school", "but there's no outlet at the house",
           "but we only use the fast chargers in town", "but it charges free at my job", "but it never gets plugged in here"]
SOLAR_HAVE = ["we have solar", "there are panels", "we put panels in", "we've got twenty panels"]
SOLAR_AWAY = ["at the cabin, not here", "on our rental, not on this house", "at my in-laws', not our place", "on the other property, not here",
              "at the old house, we left them when we sold"]
TRUEUP_HAVE = ["we get one", "there's a True-Up", "we pay a True-Up"]
TRUEUP_AWAY = ["at the rental, not here", "for my mom's house, not ours", "on the cabin, this house doesn't have solar", "on the other property, not this one"]
# a plan not done yet, combinatorial (push on I)
FUTURE_EV = ["we're getting a Tesla", "we ordered a Leaf", "we're picking up a Bolt", "the electric truck comes", "we're buying an EV"]
FUTURE_SOLAR = ["the panels go up", "solar's getting installed", "the crew puts the panels on", "we're getting panels"]
WHEN = ["next week", "next month", "in January", "in two weeks", "after the holidays", "this spring"]


def build():
    r = random.Random(SEED)
    rows, seen = [], set()

    def add(q, kind, text, expected, core, level=None):
        slot = hs.QUESTIONS[q]["slot"]
        lv = r.choice([0, 0, 1, 1, 2]) if level is None else level
        t = hs.noisy(" ".join(text.split()), r, lv)
        if r.random() < 0.12:
            t = t.replace("'", "")
        if not t or (q, t.lower()) in seen:
            return
        seen.add((q, t.lower()))
        rows.append(dict(id=f"answers-r{ROUND}-{len(rows):05d}", question=q, kind=kind, slot=slot, text=t, expected=expected,
                         split=hs.split_of(core)))

    lead = lambda: r.choice(LEADS)

    # A. key phrase echoed as a statement, then the verdict
    for q, (keys, yr, nr) in KEY.items():
        for key in keys:
            for pol in (True, False):
                for _ in range(5):
                    w = r.choice(YES_W if pol else NO_W)
                    why = r.choice(yr if pol else nr)
                    text = key + r.choice(SEP) + w + r.choice([", ", " ", ". "]) + why
                    add(q, "keyphrase_echo_" + ("yes" if pol else "no"), lead() + text, "Yes" if pol else no_label(q), key + "|" + str(pol),
                        level=r.choice([0, 0, 1]))
    # B. elsewhere
    for q, t, e in ELSEWHERE:
        for _ in range(4):
            add(q, "elsewhere_not_here", lead() + t, e, t)
    # C. credit bands and moves
    for b, e in CREDIT_BAND:
        for tpl in r.sample(CREDIT_BAND_TPL, 6):
            add("credit", "credit_band_" + e.lower(), lead() + tpl.format(b=b), e, b)
    for a, b, why in CREDIT_MOVE:
        e = "Yes" if b > 650 else "No"
        for tpl in CREDIT_MOVE_TPL + (CREDIT_UP_TPL if b > a else CREDIT_DOWN_TPL):
            sa, sb = (str(a), str(b)) if r.random() < 0.5 else (hs_words(a), hs_words(b))
            add("credit", "credit_moved", lead() + tpl.format(a=sa, b=sb, why=why), e, tpl + str(b))
    # D. amount bands
    for q, b, v in AMT_BAND:
        for tpl in r.sample(AMT_BAND_TPL, 6):
            tail = r.choice(["", "", " a month"]) if q != "true_up_amount" else r.choice(["", " last year"])
            add(q, "amount_band", lead() + tpl.format(b=b).replace("most months", "most years" if q == "true_up_amount" else "most months") + tail,
                amt_exp(q, v), b)
    # E. amounts that changed
    for q, o, n, v, why in AMT_MOVE:
        for tpl in AMT_MOVE_TPL:
            text = tpl.format(o=o, n=n, why=why)
            if q == "true_up_amount":
                text = text.replace("now it's", "this year it's").replace("these days", "this year")
            add(q, "amount_changed", lead() + text, amt_exp(q, v), tpl + o)
    # F. two topics bundled
    topics = sorted(TOPIC)
    for q in topics:
        others = [k for k in topics if k != q and not {k, q} <= {"solar", "ownership"} and not {k, q} <= {"homeowner", "ownership"}]
        for tpl in BUNDLE_TPL:
            for _ in range(2):
                o = r.choice(others)
                first = r.random() < 0.5
                # the verdict word that lands on the asked topic
                yes_first = tpl.index("yes" if "yes" in tpl else "yeah") < tpl.index("no")
                asked_yes = yes_first == first
                tq = r.choice(TOPIC[q] if q != "roof_type" or asked_yes else ["shingle or tile", "tile or shingle"])
                to = r.choice(TOPIC[o] if o != "roof_type" or not asked_yes else ["shingle or tile"])
                t1, t2 = (tq, to) if first else (to, tq)
                e = "Yes" if asked_yes else no_label(q)
                if q == "credit" and not asked_yes: e = "No"
                add(q, "bundled_verdicts_" + ("yes" if asked_yes else "no"), lead() + tpl.format(t1=t1, t2=t2), e, tpl + "|" + q,
                    level=r.choice([0, 0, 1]))
    # G. rhetorical why
    for q, t, e in WHY:
        for _ in range(5):
            add(q, "why_rhetorical", lead() + t, e, t)
    # H. corrections after mishearing, and reversals
    for q, t, e in MISHEARD:
        for _ in range(4):
            add(q, "misheard_correction", lead() + t, e, t)
    for q in YN:
        if q in ("identity", "lead_available"):
            continue
        d = hs.QUESTIONS[q]
        for tpl in REVERSE:
            for _ in range(2):
                add(q, "reversal_to_yes", tpl.format(y=r.choice(d["yes"]), n1=r.choice(["no", "nope", "nah"])), "Yes", tpl, level=r.choice([0, 1]))
        for tpl in REVERSE_NO:
            for _ in range(2):
                add(q, "reversal_to_no", tpl.format(n=r.choice(d["no"]), y1=r.choice(["yes", "yeah", "yep"])), no_label(q), tpl, level=r.choice([0, 1]))
    # I. plans vs now
    for q, t, e in PLAN:
        for _ in range(4):
            add(q, "plan_vs_now", lead() + t, e, t)
    # J. evidence only
    for q, t, e in EVIDENCE:
        for _ in range(4):
            add(q, "evidence_only", lead() + t, e, t)
    # K. two numbers run together
    for q, t, v in RUN_TOGETHER:
        for tail in ["", " I'd say", " probably", " a month" if q != "true_up_amount" else " last year", " or so"]:
            add(q, "amount_run_together", lead() + t + tail, amt_exp(q, v), t)
    # P. combinatorial elsewhere and future
    for _ in range(90):
        add("ev", "elsewhere_combo", lead() + r.choice(EV_HAVE) + r.choice([" ", ", "]) + r.choice(EV_AWAY), "No", "ev_away")
    for _ in range(50):
        add("solar", "elsewhere_combo", lead() + r.choice(SOLAR_HAVE) + " " + r.choice(SOLAR_AWAY), "No", "solar_away")
    for _ in range(40):
        add("true_up", "elsewhere_combo", lead() + r.choice(TRUEUP_HAVE) + " " + r.choice(TRUEUP_AWAY), "No", "trueup_away")
    for _ in range(60):
        add("ev", "future_combo", lead() + r.choice(FUTURE_EV) + " " + r.choice(WHEN) + r.choice(["", "", ", nothing yet", ", can't wait"]), "No", "future_ev")
    for _ in range(50):
        add("solar", "future_combo", lead() + r.choice(FUTURE_SOLAR) + " " + r.choice(WHEN) + r.choice(["", "", ", nothing up there yet", ", finally"]), "No", "future_solar")
    # L. a yes with a negated confirming tail
    for q, tails in NEG_TAIL_YES.items():
        for t in tails:
            for _ in range(4):
                y = r.choice(POS_W) if q not in ("identity", "lead_available") else r.choice(["yes", "yeah", "yep"])
                # the comma is kept (level 0): "yes no problems there" without it reads as "yeah no"
                add(q, "yes_negated_tail", lead() + y + r.choice([", ", "... "]) + t, "Yes", t, level=0)
    # M. relative to the asked threshold
    for q, base in BASE.items():
        for m, phrases in REL:
            for ph in phrases:
                for _ in range(3):
                    add(q, "relative_to_asked", lead() + ph + r.choice(["", "", " probably", " I'd say", " most months" if q != "true_up_amount" else " last year"]),
                        amt_exp(q, int(base * m)), ph)
    # N. household numbers beside the amount
    for q, t, v in HOUSEHOLD_NUM:
        for _ in range(4):
            add(q, "amount_household_numbers", lead() + t, amt_exp(q, v), t)
    # O. idioms
    for q, t, e in IDIOM:
        for _ in range(4):
            add(q, "idiom_lying_wishing", lead() + t, e, t)
    return rows


ONES = "zero one two three four five six seven eight nine".split()
TEENS = "ten eleven twelve thirteen fourteen fifteen sixteen seventeen eighteen nineteen".split()
TENS = "_ _ twenty thirty forty fifty sixty seventy eighty ninety".split()

def two(n):
    if n < 10: return ONES[n]
    if n < 20: return TEENS[n - 10]
    return TENS[n // 10] + ("" if n % 10 == 0 else " " + ONES[n % 10])

def hs_words(n):
    """A credit score as people say it: 720 -> 'seven twenty', 700 -> 'seven hundred', 605 -> 'six oh five'."""
    h, rest = divmod(n, 100)
    if rest == 0: return ONES[h] + " hundred"
    if rest < 10: return ONES[h] + " oh " + ONES[rest]
    return ONES[h] + " " + two(rest)


def main():
    rows = build()
    out = os.path.join(HERE, f"answers-r{ROUND}.jsonl")
    with open(out, "w") as f:
        for x in rows:
            f.write(json.dumps(x) + "\n")
    held = sum(x["split"] == "held" for x in rows)
    print(len(rows), "lines,", held, "held out ->", out)


if __name__ == "__main__":
    main()
