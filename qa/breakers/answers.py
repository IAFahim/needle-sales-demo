#!/usr/bin/env python3
"""Breaker, area `answers`: how real homeowners answer the 17 questions.

Answers given as a fact instead of a yes or no, a filler "yeah" or "oh no" in front of a fact that says the opposite,
several facts in one turn (some of them negated or past-tense disqualifiers), long rambles with the answer in the
middle or at the end, hedges before or after a clear answer, self-corrections, double negatives, "yes and no",
conditionals, comparisons for amounts ("a little under two hundred", "not quite 150"), answers to a different
question, and genuinely unsure replies that must stay Unclear.

Seeded, made-up content only. Each line's split comes from homeowner_sim.split_of(core), where core is the
hand-written phrase the line was built from.

  python3 qa/breakers/answers.py            # writes qa/breakers/answers-r1.jsonl
"""
import json, os, random, sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.dirname(HERE))
import homeowner_sim as hs  # noqa: E402

ROUND = 1
SEED = 20261210
YN = [q for q, d in hs.QUESTIONS.items() if d["slot"] != "Dollars"]
DOLLARS = ["bill", "bill_over_100", "true_up_amount"]

# ---------------------------------------------------------------- per-question facts (no yes or no word in them)
# yes: a fact that means yes; no: a fact that means no. Expected for a "no" fact at homeowner is Renter (same exit).
FACTS = {
 "identity": dict(
   yes=["Sam here", "this is Sam", "Sam Rivera speaking", "you've got Sam", "you're talking to Sam", "this is Sam, go ahead"],
   no=["Sam doesn't live here anymore", "Sam moved out last year", "there's nobody named Sam in this house",
       "you must have the wrong number", "never heard of a Sam"],
   other=["this is his wife", "this is his roommate", "I'm his son", "Sam's at work right now", "this is his sister, he's out",
          "he's in the shower, this is his wife"]),
 "homeowner": dict(
   yes=["we bought it back in twenty fifteen", "we closed on it last spring", "my name's on the deed", "it's paid off",
        "we've been paying the mortgage for years", "me and my wife bought it together", "it's our house", "we built it ourselves",
        "the mortgage is in my name", "we inherited it from my grandmother and it's ours now"],
   no=["it's my parents' house", "my mom owns it", "it's my sister's place, I just live here", "we pay rent to my uncle",
       "the property belongs to my boyfriend", "the landlord lives upstairs", "we lease it from a company"]),
 "utility": dict(
   yes=["we get the PG&E bill every month", "PG&E for both gas and electric", "the bill says PG&E", "it's always been PG&E",
        "PG&E, same as always", "PG&E, unfortunately", "PG&E is who we pay"],
   no=["we have Southern California Edison", "it's SMUD", "we get our power from Roseville Electric", "it's Silicon Valley Power",
       "we have Edison", "the city runs our electric", "Turlock Irrigation District does our power", "we're on LADWP"]),
 "solar": dict(
   yes=["we put them in a few years ago", "we've got panels on the garage", "there's a whole array on the back roof",
        "we went solar when we bought the house", "the panels came with the house", "we just had them installed last month",
        "our panels are on the south side"],
   no=["never got around to it", "the roof's empty", "nothing up there", "we've been meaning to look into it", "just thinking about it",
       "we used to have them", "we had solar but we took it off", "the panels came off when we redid the roof",
       "the old owners took theirs with them", "we had them taken down"]),
 "bill": dict(
   yes=["easily, we run the AC all the time", "it's usually more than that", "we're well above that", "it's higher, like double",
        "way more in the summer and still more in the winter", "it's always more than that"],
   no=["it's pretty low", "we're way under that", "it's usually less", "it's a lot lower than that", "ours is pretty cheap"]),
 "bill_over_100": dict(
   yes=["it's a bit more than that", "it's usually higher", "it's always more than that", "it's over that every month"],
   no=["it's lower than that", "it's usually less", "it's a lot lower", "it's pretty cheap"]),
 "true_up_amount": dict(
   yes=["it was more than that last year", "it's usually higher", "it was way more", "it was bigger than that"],
   no=["it was a lot less", "it was pretty small", "it was lower than that", "it's way less than that"]),
 "roof_type": dict(
   yes=["composition shingle", "it's comp", "asphalt shingles", "clay tile", "concrete tile", "spanish tile", "it's a tile roof",
        "architectural shingles", "regular shingles", "the barrel tile"],
   no=["it's metal", "standing seam metal", "it's a flat roof", "tar and gravel", "rolled roofing", "it's a foam roof", "wood shake",
       "tin roof", "it's a torch down roof", "rubber membrane"]),
 "roof_condition": dict(
   yes=["it's only a couple years old", "we just replaced it", "brand new roof", "we redid it when we moved in", "it's in great shape",
        "it was inspected last year and passed", "it's solid"],
   no=["it's pretty old", "it needs some work", "it leaks when it rains", "we need a new one soon", "there are some shingles missing",
       "it's at the end of its life", "it's due for a replacement", "it's got some soft spots"]),
 "shade": dict(
   yes=["there's a huge oak right over the house", "the neighbor's trees cover half of it", "it's pretty shady back there",
        "we've got big pines all around", "the roof's in shade most of the day"],
   no=["it gets sun all day", "full sun", "nothing blocking it", "the trees are all in the back yard away from the house",
       "we cut the trees down last year", "wide open sky up there", "just a few bushes"]),
 "bills_current": dict(
   yes=["we pay it every month", "we're all caught up", "autopay takes care of it", "it comes right out of our account",
        "never missed a payment", "we paid it last week"],
   no=["we're a little behind", "we owe them some money", "we missed the last couple", "we got a past due notice",
       "we're a few months behind"]),
 "credit": dict(
   yes=["it's in the seven hundreds", "it's like seven fifty", "last I checked it was over seven hundred", "we've got good credit",
        "my score is pretty high", "it's excellent", "it's around seven eighty"],
   no=["it's like six hundred", "it's in the five hundreds", "low six hundreds", "it's around five fifty", "it took a hit",
       "we've had some credit trouble", "it's somewhere around six twenty"]),
 "ownership": dict(
   yes=["we bought them outright", "they're paid off", "we financed them and they're ours", "we paid cash for the system",
        "we got a loan and own them"],
   no=["the solar company owns them", "it's a PPA", "they're leased", "we pay a monthly lease", "we rent them",
       "we just pay the solar company every month for the power"]),
 "true_up": dict(
   yes=["we get it every spring", "we just paid it last month", "it comes every year around our anniversary date",
        "that big bill at the end of the year, every time", "we pay it once a year"],
   no=["we stopped getting that", "they stopped sending it", "it went away when we switched plans", "we haven't had one in years",
       "we used to"]),
 "battery": dict(
   yes=["that'd be great", "we've been looking into one", "a backup would be nice with the outages", "I'd love to hear about it",
        "my wife has been asking about one"],
   no=["we already have one", "we have a generator", "we don't really need backup", "we're not interested in a battery right now",
       "I'm not interested in a battery"]),
 "ev": dict(
   yes=["it's a Tesla", "we plug the Leaf in every night", "my wife's Bolt charges in the garage", "we have a charger in the garage",
        "we have a Model 3"],
   no=["we have a gas car", "just a gas truck", "we drive a Prius, it's not a plug in", "we stopped charging at home, we use the supercharger",
       "we charge it at work", "I'm not interested in electric cars"]),
 "panels_enough": dict(
   yes=["they cover everything", "we make more than we use", "we mostly want it for nights", "we're overproducing",
        "the bill is basically zero"],
   no=["they don't keep up", "we still pay a lot", "they're too small for us", "we need more panels", "we use way more than they make"]),
}

def expected_no(q):
    return "Renter" if q == "homeowner" else "No"

# ---------------------------------------------------------------- yes/no tokens used as fillers in front of a fact
YEAH_LEAD = ["yeah", "yes", "oh yeah", "yeah so", "yeah well", "yes so", "yeah um", "uh yeah", "yep", "yeah you know"]
NO_LEAD = ["oh no", "no no", "oh no no", "no no no", "oh no no no"]
YEAH_LEAD_SOFT = ["yeah well", "yeah so", "yeah um", "uh yeah", "yeah you know"]

# negated or past disqualifiers, said as part of a yes (expected Yes at their own question, harmless extras elsewhere)
NEGATED_DISQ = {
 "bills_current": ["we're not behind on our bills", "we've never been past due", "we're not behind on anything",
                   "we've never gotten a shut off notice", "we haven't been behind on the electric bill ever", "never been late on PG&E",
                   "we're not behind on payments"],
 "credit": ["my credit isn't bad, it's over seven hundred", "our credit's not poor at all, it's in the seven hundreds",
            "I don't have bad credit, it's good", "we don't have low credit", "my credit is not bad at all, it's like seven forty",
            "our credit isn't low, it's good"],
 "utility": ["we've never had a different company", "we haven't switched to another provider", "we're not with anyone else, just PG&E",
             "never been with SMUD, always PG&E", "we didn't switch to a different provider", "we never went to another company"],
}
PAST_DISQ = {
 "bills_current": ["we were a couple months behind last year but we're caught up now", "we were behind on our bills during covid but we're current now",
                   "we got a past due notice once years ago, but we're fine now", "we were a little behind in the spring, all paid up now"],
 "credit": ["our credit is good now, we had bad credit years ago", "it used to be terrible but it's over seven hundred now",
            "we fixed our credit, it was poor a few years back, now it's good", "it was low after the divorce but it's good now"],
 "utility": ["PG&E, we had SMUD at our old house", "PG&E now, we used to have Edison down south",
             "we came from a place with a different company but here it's PG&E", "PG&E, my sister has a different company up north"],
}
# homeowner: owns it, but renting is mentioned
RENT_MENTION = ["we own it and we rent out the basement", "I own it, I rent out the back unit", "it's mine, I'm actually the landlord, I rent a room out",
                "we used to rent but we bought it", "we were renting until last year, now we own it", "we rented for years before we bought this one",
                "we own it, our tenant is in the in-law unit", "we own it, I'm the landlord for the cottage out back"]
# panels: owned, but the word lease or leased comes up
LEASE_MENTION = ["they're not leased, we paid cash", "it's not a lease, we bought them", "no lease, we own them", "we were going to lease but we bought them",
                 "we bought out the lease so they're ours now", "we didn't lease them", "we don't lease, we own", "they were never leased, we own them",
                 "nope not leased, we own them outright"]

# ---------------------------------------------------------------- double negatives and litotes: (question, phrase, expected)
DOUBLE_NEG = [
 ("battery", "I wouldn't say no", "Yes"), ("battery", "I don't see why not", "Yes"), ("battery", "I wouldn't mind one", "Yes"),
 ("battery", "can't hurt to hear about it", "Yes"), ("battery", "I'm not not interested", "Yes"), ("battery", "it wouldn't hurt", "Yes"),
 ("roof_condition", "no complaints", "Yes"), ("roof_condition", "can't complain", "Yes"), ("roof_condition", "never had a problem with it", "Yes"),
 ("roof_condition", "I wouldn't say it's in bad shape", "Yes"), ("roof_condition", "it's not bad at all", "Yes"),
 ("roof_condition", "nothing wrong with it", "Yes"), ("roof_condition", "no issues at all", "Yes"), ("roof_condition", "not a single leak", "Yes"),
 ("roof_condition", "it's not in good shape", "No"), ("roof_condition", "I wouldn't call it good", "No"),
 ("shade", "not that I know of", "No"), ("shade", "none that I know of", "No"), ("shade", "not that I'm aware of", "No"),
 ("shade", "nothing big enough to matter", "No"), ("shade", "I wouldn't say so", "No"), ("shade", "no big ones", "No"),
 ("shade", "not really, no", "No"), ("shade", "no trees to speak of", "No"),
 ("bills_current", "never missed one", "Yes"), ("bills_current", "we've never been late", "Yes"), ("bills_current", "no late payments", "Yes"),
 ("bills_current", "we don't owe them anything", "Yes"), ("bills_current", "nothing past due", "Yes"), ("bills_current", "we're not late on anything", "Yes"),
 ("bills_current", "not a penny owed", "Yes"),
 ("credit", "it's not under that", "Yes"), ("credit", "it's not below that", "Yes"), ("credit", "no it's not under that", "Yes"),
 ("credit", "I don't think it's under that", "Yes"),
 ("solar", "not that I know of", "No"), ("solar", "none that I'm aware of", "No"), ("solar", "no panels to speak of", "No"),
 ("homeowner", "I'm not a renter", "Yes"), ("homeowner", "we don't rent, we own", "Yes"), ("homeowner", "it's not a rental", "Yes"),
 ("homeowner", "no landlord, it's ours", "Yes"), ("homeowner", "we're not renting", "Yes"), ("homeowner", "no, we don't rent", "Yes"),
 ("utility", "never had anyone but PG&E", "Yes"), ("utility", "we're not with anybody else", "Yes"), ("utility", "no other company, just PG&E", "Yes"),
 ("true_up", "not that I know of", "No"), ("true_up", "haven't seen one in a while", "No"), ("true_up", "not since we switched plans", "No"),
 ("ev", "not unless you count the golf cart", "No"), ("ev", "nothing electric", "No"), ("ev", "no electric car here", "No"),
 ("panels_enough", "not even close", "No"), ("panels_enough", "they don't not make enough, they're fine", "Yes"),
 ("panels_enough", "I wouldn't say they're enough", "No"), ("panels_enough", "no shortage at all, we make plenty", "Yes"),
 ("identity", "nobody here by that name", "No"), ("identity", "no one named Sam lives here", "No"),
 ("ownership", "we don't not own them, they're ours", "Yes"), ("ownership", "nobody else owns them", "Yes"), ("ownership", "not leased, they're ours", "Yes"),
]

# ---------------------------------------------------------------- sarcasm "I wish": (question, phrase) -> No
WISH_TAIL = {"credit": "it was", "roof_condition": "it was", "bills_current": "we were", "solar": "we did", "ev": "we did", "panels_enough": "they were"}
WISH = [(q, p) for q in WISH_TAIL
        for p in ["I wish", "ha I wish", "yeah I wish", "yeah I wish " + WISH_TAIL[q], "I wish " + WISH_TAIL[q], "in my dreams", "oh I wish",
                  "don't I wish", "if only", "oh yeah I wish " + WISH_TAIL[q]]]

# ---------------------------------------------------------------- unsure phrases that are not in the hedge lists -> Unclear
UNSURE_NEW = ["I couldn't tell you", "good question", "who knows", "beats me", "your guess is as good as mine", "I'd have to ask my husband",
              "I'd have to ask my wife", "let me ask my wife", "I'd have to look", "I'd have to look at the paperwork", "I wouldn't know",
              "I really couldn't say", "no clue", "no earthly idea", "not a clue", "I'm drawing a blank", "no clue honestly",
              "I'd have to dig up the bill", "I'd need to look that up", "that's my husband's department", "my wife would know",
              "I can't remember", "I forget", "I'd be guessing", "can't say for sure", "I'd have to find out", "no clue at all",
              "not off the top of my head", "I'd have to pull it up"]
NO_OK = {"I couldn't tell you", "beats me", "who knows", "no clue", "not a clue", "no earthly idea", "I wouldn't know",
         "your guess is as good as mine", "no clue honestly", "no clue at all", "I really couldn't say"}
UNSURE_LEAD = ["", "", "yeah", "uh yeah", "oh yeah", "yes", "no", "nope", "nah", "oh", "hmm", "well", "yeah um", "oh gosh"]

# ---------------------------------------------------------------- hedges around a clear answer
HEDGE_LEAD = ["pretty sure", "I'm pretty sure", "I'm fairly sure", "I believe", "as far as I know", "far as I know", "last I checked",
              "to my knowledge", "I'm almost positive", "I'm ninety nine percent sure", "if I remember right", "I'd say", "I want to say",
              "I'm fairly certain", "I'm positive"]
HEDGE_TAIL = ["I believe", "as far as I know", "last I checked", "I'm pretty sure", "to my knowledge", "I'm fairly sure", "if I remember right",
              "far as I know", "pretty sure", "I'm almost positive"]
CLEAR_YES = ["yes", "yeah", "yep", "correct", "that's right", "uh huh", "mm hmm"]
CLEAR_NO = ["no", "nope", "nah", "no we don't" , "not really"]

# ---------------------------------------------------------------- self-corrections: templates; {y}/{n} short words, {ys}/{ns} restated
N2Y = ["{n} wait {y}", "{n} sorry {ys}", "{n}, oh wait, actually {ys}", "{n}, I mean {y}", "{n}, hold on, {y}, {ys}", "{n} scratch that {y}",
       "{n}... actually yeah {ys}", "{n} no wait {ys}", "{n}, sorry, I misheard you, {y}", "{n}, oh, you said {topic}, then {y}",
       "{n}, I'm sorry, {y}, {ys}", "{n} wait I mean {ys}"]
Y2N = ["{y} sorry I mean {n}", "{y}, wait, {n}", "{y}, actually {n}, {ns}", "{y}, oh I misheard you, {n}", "{y} scratch that {n}",
       "{y}, I mean {n}", "{y}, oh, you said {topic}, then {n}", "{y}, sorry, {ns}", "{y} wait {ns}", "{y}, I'm sorry, {n}, {ns}"]
TOPIC = {"identity": "Sam", "homeowner": "the homeowner", "utility": "PG&E", "solar": "solar panels", "bill": "a hundred fifty",
         "bill_over_100": "a hundred", "roof_type": "shingle or tile", "roof_condition": "good condition", "shade": "trees",
         "bills_current": "up to date", "credit": "six fifty", "ownership": "own", "true_up": "the True-Up", "true_up_amount": "eighteen hundred",
         "battery": "a battery", "ev": "an electric car", "panels_enough": "enough power"}
RESTATE_NO = {"identity": "this isn't Sam", "homeowner": "we rent", "utility": "we're not with PG&E", "solar": "we don't have any",
              "bill": "it's less than that", "bill_over_100": "it's less than that", "roof_type": "it's metal", "roof_condition": "it needs work",
              "shade": "no trees", "bills_current": "we're behind", "credit": "it's lower", "ownership": "they're leased", "true_up": "we don't get one",
              "true_up_amount": "it's less than that", "battery": "we don't need one", "ev": "we don't have one", "panels_enough": "they don't make enough"}
RESTATE_YES = {"identity": "this is Sam", "homeowner": "we own it", "utility": "it's PG&E", "solar": "we do have them",
               "bill": "it's more than that", "bill_over_100": "it's more than that", "roof_type": "it's shingle", "roof_condition": "it's in good shape",
               "shade": "there's a big tree", "bills_current": "we're all paid up", "credit": "it's above that", "ownership": "we own them",
               "true_up": "we get one", "true_up_amount": "it's more than that", "battery": "I'd like one", "ev": "we do",
               "panels_enough": "they make plenty"}

# ---------------------------------------------------------------- conditionals: (question, condition, expected)
CONDITIONAL = [
 ("homeowner", ["if you mean the house", "if you're asking about the house", "for the house", "as for the house"], "Yes"),
 ("utility", ["if you mean electric", "for the electric", "for electricity anyway", "if you mean who sends the bill"], "Yes"),
 ("solar", ["if you mean on the house", "on the house itself", "if you mean the main roof"], "No"),
 ("roof_type", ["if you mean the main house", "on the main part of the house", "for the house anyway"], "Yes"),
 ("roof_condition", ["if you mean the main roof", "for the house roof", "as far as the roof goes"], "Yes"),
 ("shade", ["if you mean on the roof", "as far as the roof goes", "over the house itself"], "No"),
 ("bills_current", ["if you mean the electric", "for PG&E", "if you mean this month"], "Yes"),
 ("credit", ["if you mean mine", "if it's my score you need", "for me personally"], "Yes"),
 ("ownership", ["if you mean the panels", "for the panels", "if you mean the solar system"], "Yes"),
 ("true_up", ["if you mean the yearly bill", "if that's the big bill once a year", "the once a year one"], "Yes"),
 ("battery", ["if the price is right", "if it's not too expensive", "if it makes sense money wise"], "Unclear"),
 ("battery", ["if you mean for backup", "for backup power"], "Yes"),
 ("ev", ["if you mean the car in the garage", "if a plug in counts"], "Yes"),
 ("panels_enough", ["if you mean summer", "in the summer anyway"], "Unclear"),
 ("identity", ["if you mean Sam Rivera", "if you want Sam Rivera"], "Yes"),
]

# ---------------------------------------------------------------- "yes and no": -> Unclear
YES_AND_NO = {
 "homeowner": ["it's in my mom's name but we pay the mortgage"], "solar": ["we have one on the shed but not on the house"],
 "roof_type": ["part of it is tile and part of it is flat"], "roof_condition": ["the front is fine the back needs work"],
 "shade": ["there's a tree on one side"], "bills_current": ["we're current on electric, the gas is a little late"],
 "credit": ["mine is, my husband's isn't"], "ownership": ["we own some and lease the rest"], "true_up": ["some years we do"],
 "battery": ["depends what it costs"], "ev": ["my son charges his here sometimes"], "panels_enough": ["summer yes winter no"],
 "bill": ["summer yes winter no"], "bill_over_100": ["some months yes some months no"], "true_up_amount": ["one year it was, last year it wasn't"],
 "utility": ["PG&E for gas but not for electric"], "identity": ["there are two Sams here"],
}
YES_AND_NO_HEAD = ["yes and no", "well yes and no", "yeah and no", "kind of yes kind of no", "yes and no really", "it's a yes and no"]

# ---------------------------------------------------------------- answers to a different question: -> Unclear
OTHER_Q = {
 "homeowner": ["we've lived here ten years", "it's a three bedroom", "we moved in last spring", "my husband handles the house stuff"],
 "utility": ["we pay a lot for electric", "the bills are crazy", "the rates keep going up"],
 "solar": ["the neighbors all have them", "we get a lot of sun here", "we've been getting a lot of calls about it"],
 "roof_type": ["it's about twenty years old", "it's in good shape", "it's gray", "it's a pretty steep roof"],
 "roof_condition": ["it's shingle", "it's a tile roof", "it's gray", "it faces south"],
 "shade": ["the roof's pretty new", "it's a two story house", "we're on a corner lot"],
 "bills_current": ["the bills are really high", "my wife pays them", "we're on autopay for the water"],
 "credit": ["we always pay our bills on time", "we've never had a loan", "we pay cash for everything"],
 "ownership": ["they work great", "they're on the south side", "we've had them about five years"],
 "true_up": ["our monthly bill is pretty low", "the panels are working fine", "we have a net metering plan"],
 "battery": ["we have solar already", "how much does it cost", "our power goes out sometimes"],
 "ev": ["we have solar already", "we have two cars", "my son drives a lot"],
 "panels_enough": ["we have twenty panels", "they're on the south side", "we got them a few years ago"],
 "bill": ["we pay PG&E every month", "we run the AC a lot", "my wife handles the bill"],
 "bill_over_100": ["it goes up in the summer", "my husband pays it", "it's on autopay"],
 "true_up_amount": ["we pay it once a year", "it comes in the spring", "it was a big one"],
 "identity": [],
}

# ---------------------------------------------------------------- benign extra facts and rambles (no keywords, no digits)
EXTRA_BENIGN = ["we've lived here a long time", "we have two kids", "my husband works from home", "it's a three bedroom",
                "the summers get really hot", "we run the AC a lot", "we just painted the house", "the neighbors have solar",
                "we're retired", "we moved in a while back", "my wife handles most of this", "it's a two story", "we've got a dog and a cat",
                "we're on a corner lot", "we love the neighborhood", "our kids are grown", "it's a ranch style house"]
EXTRA_TRICKY = ["we're not behind on anything", "our credit's not bad either", "we never had a different company", "we rent out the back unit",
                "we were behind once years ago", "my brother has bad credit but that's him", "we used to have SMUD at the old place",
                "we used to rent before this", "my neighbor is behind on his bills", "my sister's on a different company"]
TRICKY_SKIP = {  # an extra fact that would change the answer at this question is left out there
 "we're not behind on anything": {"bills_current"}, "our credit's not bad either": {"credit"}, "we never had a different company": {"utility"},
 "we rent out the back unit": {"homeowner"}, "we were behind once years ago": {"bills_current"}, "we used to have SMUD at the old place": {"utility"},
 "we used to rent before this": {"homeowner"}, "my sister's on a different company": {"utility"},
}
RAMBLE_PRE = ["so we've been in this house a long time and", "well my husband usually deals with all this stuff but",
              "let me think, um,", "it's funny you ask because we were just talking about that, and",
              "okay so, we had a guy come out last year to look at everything, and", "well, you know, we moved in a while back and honestly",
              "gosh, let me think, my wife and I were talking about this the other day and", "so the thing is, um, we've had the house a while and",
              "oh boy, okay, so, the kids are always on me about this stuff and", "hmm, you know what, I think about this every summer and"]
RAMBLE_POST = ["so yeah", "anyway", "but that's about it", "so there you go", "if that helps", "for what it's worth", "anyway what else",
               "so yeah that's where we're at", "just so you know"]

# ---------------------------------------------------------------- amounts: comparisons, ranges, round words
# (phrase, kind, value): kind lt = below value (anything under), just_under = a little under, gt = above, just_over, approx.
COMPARE_WORDS = {
 "lt": ["under {v}", "less than {v}", "below {v}", "not even {v}", "never more than {v}", "at most {v}", "{v} tops", "{v} max",
        "it's under {v}", "less than {v} for sure", "it's never over {v}", "not more than {v}", "it doesn't get to {v}"],
 "just_under": ["a little under {v}", "just under {v}", "not quite {v}", "almost {v}", "just shy of {v}", "a bit below {v}",
                "a touch under {v}", "slightly less than {v}", "pretty close to {v} but not quite", "right under {v}", "a hair under {v}"],
 "gt": ["over {v}", "more than {v}", "at least {v}", "upwards of {v}", "north of {v}", "{v} plus", "{v} and up", "over {v} for sure",
        "more than {v} easily", "definitely more than {v}", "it's over {v}", "never under {v}", "it's always above {v}"],
 "just_over": ["a little over {v}", "just over {v}", "a bit more than {v}", "slightly over {v}", "{v} and change", "a hair over {v}"],
}
SPOKEN = {100: ["a hundred", "100", "one hundred", "$100", "a hundred bucks", "100 dollars"],
          120: ["a hundred twenty", "120", "$120"], 130: ["a hundred thirty", "130"],
          150: ["a hundred fifty", "150", "one fifty", "$150", "a hundred and fifty", "a hundred and fifty dollars"],
          200: ["two hundred", "200", "$200", "two hundred bucks"], 250: ["two fifty", "250", "$250"], 300: ["three hundred", "300"],
          80: ["eighty", "80 bucks", "eighty dollars"], 90: ["ninety", "90", "ninety bucks"],
          1000: ["a thousand", "1,000", "a grand", "$1,000"], 1500: ["fifteen hundred", "1,500", "$1,500"],
          1800: ["eighteen hundred", "1,800", "$1,800", "one thousand eight hundred"], 2000: ["two thousand", "2,000", "two grand", "$2,000"],
          2500: ["twenty five hundred", "2,500"], 3000: ["three thousand", "3,000", "three grand"], 1200: ["twelve hundred", "1,200"]}

def amount_expected(q, kind, v):
    """What a careful salesperson would act on, or None to leave the line out."""
    if q == "bill":
        if kind == "lt": return "No" if v <= 150 else "Unclear" if v <= 250 else None
        if kind == "just_under": return "No" if v <= 150 else "Yes" if v >= 200 else None
        if kind == "gt": return "Yes" if v >= 150 else "Unclear" if v >= 100 else None
        if kind == "just_over": return "Yes" if v >= 150 else None
    if q == "bill_over_100":
        if kind == "lt": return "No" if v <= 100 else "Unclear" if v <= 150 else None
        if kind == "just_under": return "No" if v <= 100 else "Yes" if v >= 120 else None
        if kind == "gt": return "Yes" if v >= 100 else "Unclear" if v >= 80 else None
        if kind == "just_over": return "Yes" if v >= 100 else None
    if q == "true_up_amount":
        if kind == "lt": return "No" if v <= 1800 else "Unclear" if v <= 2500 else None
        if kind == "just_under": return "No" if v <= 1800 else "Yes" if v >= 2000 else None
        if kind == "gt": return "Yes" if v >= 1800 else "Unclear" if v >= 1000 else None
        if kind == "just_over": return "Yes" if v >= 1800 else None
    return None

AMOUNT_VALUES = {"bill": [100, 120, 150, 200, 250, 300], "bill_over_100": [80, 90, 100, 120, 150, 200],
                 "true_up_amount": [1000, 1200, 1500, 1800, 2000, 2500, 3000]}
# ranges and round words said for amounts: (question, phrase, expected)
AMOUNT_ROUGH = [
 ("bill", "eighty ninety bucks", "Number:85"), ("bill", "like seventy eighty bucks", "Number:75"), ("bill", "two two fifty", "Yes"),
 ("bill", "two, two fifty bucks", "Yes"), ("bill", "one fifty, two hundred", "Yes"), ("bill", "a couple hundred", "Yes"),
 ("bill", "a couple hundred bucks", "Yes"), ("bill", "a few hundred a month", "Yes"), ("bill", "a hundred something", "Unclear"),
 ("bill", "hundred and something", "Unclear"), ("bill", "two hundred something", "Yes"), ("bill", "three, four hundred", "Yes"),
 ("bill", "between two and three hundred", "Yes"), ("bill", "anywhere from two to three hundred", "Yes"), ("bill", "about two, two fifty", "Yes"),
 ("bill", "sixty seventy dollars", "Number:65"), ("bill", "like fifty sixty bucks", "Number:55"), ("bill", "a couple hundred in the summer, a hundred fifty in winter", "Yes"),
 ("bill_over_100", "eighty ninety bucks", "No"), ("bill_over_100", "one twenty one thirty", "Yes"), ("bill_over_100", "a couple hundred", "Yes"),
 ("bill_over_100", "a hundred something", "Yes"), ("bill_over_100", "seventy eighty bucks", "No"), ("bill_over_100", "sixty seventy dollars", "No"),
 ("bill_over_100", "a hundred and change", "Yes"), ("bill_over_100", "hundred twenty, hundred thirty", "Yes"),
 ("bill_over_100", "fifty sixty bucks", "No"), ("bill_over_100", "a few hundred", "Yes"),
 ("true_up_amount", "a couple thousand", "Yes"), ("true_up_amount", "a couple grand", "Yes"), ("true_up_amount", "a few thousand", "Yes"),
 ("true_up_amount", "a few hundred", "No"), ("true_up_amount", "a few hundred bucks", "No"), ("true_up_amount", "eighteen nineteen hundred", "Yes"),
 ("true_up_amount", "two, twenty five hundred", "Yes"), ("true_up_amount", "fifteen sixteen hundred", "No"), ("true_up_amount", "like 2 grand", "Yes"),
 ("true_up_amount", "3 grand", "Yes"), ("true_up_amount", "18 hundred", "Yes"), ("true_up_amount", "like 25 hundred", "Yes"),
 ("true_up_amount", "a thousand something", "Unclear"), ("true_up_amount", "two thousand something", "Yes"), ("true_up_amount", "a grand or so", "No"),
 ("true_up_amount", "between two and three thousand", "Yes"), ("true_up_amount", "nine hundred something", "No"),
 ("true_up_amount", "like 2k", "Yes"), ("true_up_amount", "about 2.5k", "Yes"), ("true_up_amount", "3k or so", "Yes"),
 ("bill", "between 150 and 200", "Yes"), ("bill_over_100", "between 120 and 150", "Yes"), ("true_up_amount", "between 2,000 and 2,500", "Yes"),
 ("bill", "like 2 hundred", "Yes"), ("bill", "3 hundred", "Yes"),
]
AMOUNT_TAILS = ["", "", " a month", " I think", " or so", " give or take", " probably", ", I'd say", " on average"]
AMOUNT_HEADS = ["", "", "oh ", "um ", "it's ", "I'd say ", "probably ", "yeah ", "well ", "ours is ", "it runs "]

# ---------------------------------------------------------------- yes/no + fact contradiction on Dollars questions
DOLLARS_YES_NO = [
 ("bill", "yeah it's about a hundred", "Number:100"), ("bill", "yes it's like a hundred twenty", "Number:120"),
 ("bill", "no it's way more, like three hundred", "Yes"), ("bill", "no no it's more than that", "Yes"), ("bill", "oh no it's way higher", "Yes"),
 ("bill", "yeah no it's like ninety", "Number:90"), ("bill", "nah it's over two hundred", "Yes"), ("bill", "yes, it's under a hundred", "No"),
 ("bill_over_100", "no it's way more", "Yes"), ("bill_over_100", "oh no it's more like two hundred", "Yes"),
 ("bill_over_100", "yeah it's like eighty", "No"), ("bill_over_100", "yes it's about ninety", "No"),
 ("true_up_amount", "no it was way more, like three grand", "Yes"), ("true_up_amount", "oh no it's more than that", "Yes"),
 ("true_up_amount", "yeah it was like nine hundred", "No"), ("true_up_amount", "yes about a thousand", "No"),
]

# ---------------------------------------------------------------- push 2: patterns found while reading round 1 misses
# an intensifier in front of "not" is a no; "no doubt", "no question" in front of an answer is a yes
INTENSIFIED_NOT = ["absolutely not", "of course not", "definitely not", "certainly not", "absolutely not, {nf}", "definitely not, {nf}",
                   "of course not, {nf}", "certainly not, {nf}", "oh definitely not", "sure isn't", "absolutely not honestly", "of course not ha"]
NO_DOUBT = ["no doubt", "no doubt about it", "no question", "no question about it", "no doubt in my mind", "no two ways about it",
            "no doubt, {yf}", "no question, {yf}", "no doubt about it, {yf}", "oh no doubt", "no denying it, {yf}"]
# an innocent phrase in the answer that holds a call-level word (call back, person, disqualifier, renter, stop): (question, text, expected)
COLLISION = [
 ("ev", "we're at work all day so it charges at night", "Yes"), ("ev", "yes we're at work all day so the car charges overnight", "Yes"),
 ("battery", "we're at work during the day so a battery would help at night", "Yes"), ("battery", "yes, we're busy people and the power goes out, so yes", "Yes"),
 ("panels_enough", "we're at work all day so we mostly need it at night", "Yes"), ("shade", "we're at work all day but the house gets full sun", "No"),
 ("homeowner", "I'm at work but I can talk, yeah we own it", "Yes"), ("homeowner", "I'm at work right now but go ahead, it's ours", "Yes"),
 ("utility", "I'm at work but yeah, PG&E", "Yes"), ("solar", "I'm at work but no, we don't have any", "No"),
 ("roof_condition", "we had a bad time with the last roofer but it's in good shape now", "Yes"),
 ("roof_condition", "we had a bad time with leaks years ago so we replaced it, it's great now", "Yes"),
 ("bills_current", "we're busy but we never miss a payment", "Yes"), ("solar", "we looked into it another time but never did it", "No"),
 ("roof_condition", "a real person came out last year and said it's fine", "Yes"), ("roof_condition", "we had a real person inspect it and it passed", "Yes"),
 ("utility", "I talked to a representative from PG&E last week, so yes", "Yes"), ("bills_current", "a PG&E representative told me we're all paid up", "Yes"),
 ("bills_current", "I talked to a supervisor at PG&E and we're all caught up", "Yes"), ("solar", "a representative came out to quote it but we never did it", "No"),
 ("ev", "my supervisor talked me into a Tesla and I charge it in the garage", "Yes"),
 ("shade", "the trees are a bit behind the house, not over the roof", "No"), ("shade", "the big oak is a little behind the garage so it doesn't block anything", "No"),
 ("roof_condition", "we had a different company redo the roof last year, it's great", "Yes"),
 ("ownership", "we bought them from another company", "Yes"), ("ownership", "we financed through a different company but they're ours", "Yes"),
 ("ownership", "the solar company? we're not with them anymore, we paid them off and own the panels", "Yes"),
 ("solar", "a different company installed them a few years back", "Yes"), ("roof_type", "a different company quoted us metal but it's shingle", "Yes"),
 ("true_up", "we haven't paid a True-Up in years", "No"), ("true_up", "we haven't paid one since we added more panels", "No"),
 ("panels_enough", "we haven't paid PG&E in months because they make so much", "Yes"),
 ("bills_current", "we've never been even a little behind", "Yes"), ("bills_current", "we haven't paid late once", "Yes"),
 ("homeowner", "well we don't own it outright, the bank does, but it's ours", "Yes"), ("homeowner", "we don't own it outright, we have a mortgage", "Yes"),
 ("homeowner", "it was a rental before we bought it", "Yes"), ("homeowner", "the landlord sold it to us a few years ago", "Yes"),
 ("homeowner", "we bought it from our old landlord", "Yes"), ("homeowner", "I used to be a tenant here and then I bought it", "Yes"),
 ("true_up", "we stopped getting that a couple years ago", "No"), ("shade", "the trees stop the sun in the afternoon", "Yes"),
 ("ev", "we stopped charging at home", "No"), ("solar", "we stopped using them and took them down", "No"),
 ("true_up", "we don't get one no more", "No"), ("solar", "we don't have them no more", "No"), ("solar", "we had the panels removed", "No"),
 ("solar", "we had to take them off the roof", "No"), ("ownership", "we cancelled the lease and bought them", "Yes"),
 ("true_up", "we canceled that plan, so no", "No"), ("ev", "we're not driving an electric car", "No"),
 ("roof_condition", "we repaired it last year, it's great", "Yes"), ("panels_enough", "the panels are not working great, they don't make enough", "No"),
 ("utility", "PG&E, my mom's on a different company in another county", "Yes"), ("credit", "it's good, my husband's credit is bad but mine is over seven hundred", "Yes"),
]
# a word from the unsure lists inside a clear answer: (question, text, expected)
HEDGE_WORD_IN_CLEAR = [
 ("ev", "yes we mostly charge at night", "Yes"), ("roof_condition", "yes it's in good shape, we had a little work done on the gutters", "Yes"),
 ("bills_current", "yes we're current, sometimes we even pay a little early", "Yes"), ("homeowner", "yes we own it, my mom helped a little with the down payment", "Yes"),
 ("credit", "yes it's good, it dipped a little last year but it's over seven hundred", "Yes"), ("battery", "yes, the power goes out sometimes", "Yes"),
 ("solar", "yes we have panels, they cover most of the roof", "Yes"), ("utility", "yes PG&E, we sometimes get letters from other companies", "Yes"),
 ("ownership", "yes we own them, we paid a little extra to buy them outright", "Yes"), ("true_up", "yes we get one, sometimes it's small", "Yes"),
 ("shade", "no, the trees are a little ways off from the house", "No"), ("roof_type", "it's shingle, it's mostly shingle with a little flat part over the porch", "Yes"),
]
# spoken ranges of two amounts: (question, text, expected)
AMOUNT_RANGE = [
 ("true_up_amount", "twelve fifteen hundred", "No"), ("true_up_amount", "like twelve, fifteen hundred", "No"), ("true_up_amount", "sixteen seventeen hundred", "No"),
 ("true_up_amount", "fifteen eighteen hundred", "Unclear"), ("true_up_amount", "a thousand, twelve hundred", "No"), ("true_up_amount", "a thousand, fifteen hundred", "No"),
 ("true_up_amount", "eleven twelve hundred", "No"), ("true_up_amount", "fourteen fifteen hundred", "No"), ("true_up_amount", "nine hundred, a thousand", "No"),
 ("bill", "one two hundred", "Unclear"), ("bill", "one thirty, one forty", "Number:135"), ("bill", "seventy five eighty bucks", "Number:77"), ("bill", "one fifty, one sixty", "Yes"),
 ("bill", "one twenty one thirty", "Number:125"), ("bill", "a hundred ten, a hundred twenty", "Number:115"), ("bill", "ninety, ninety five bucks", "Number:92"),
 ("bill_over_100", "ninety, a hundred", "No"), ("bill_over_100", "eighty, a hundred", "No"), ("bill_over_100", "eighty five ninety bucks", "No"),
 ("bill_over_100", "seventy five eighty bucks", "No"), ("bill_over_100", "hundred, hundred fifty", "Yes"),
]

# a question echoed back before the answer; some echoes name a disqualifier that the answer then rejects: (question, text, expected)
ECHO = [
 ("bills_current", "behind on our bills? no we're good", "Yes"), ("bills_current", "am I behind on my bills? no", "Yes"),
 ("bills_current", "behind? no, never", "Yes"), ("bills_current", "past due? no never", "Yes"), ("bills_current", "are we behind on PG&E? nope, all paid", "Yes"),
 ("bills_current", "behind on the electric? no ma'am", "Yes"), ("bills_current", "up to date? yeah all paid", "Yes"),
 ("credit", "bad credit? no it's fine", "Yes"), ("credit", "low credit? no, it's over seven hundred", "Yes"), ("credit", "is my credit bad? no", "Yes"),
 ("credit", "poor credit? not at all", "Yes"), ("credit", "is it low? no it's good", "Yes"), ("credit", "above six fifty? yeah way above", "Yes"),
 ("utility", "a different company? no it's PG&E", "Yes"), ("utility", "another provider? no, PG&E", "Yes"), ("utility", "SMUD? no, we're PG&E", "Yes"),
 ("utility", "PG&E? yep still with them", "Yes"),
 ("homeowner", "do we rent? no we own it", "Yes"), ("homeowner", "do I rent? no I own it", "Yes"), ("homeowner", "are we renting? no we own it", "Yes"),
 ("homeowner", "the homeowner? yeah that's me", "Yes"), ("homeowner", "rent? no we own it", "Yes"),
 ("ownership", "leased? no we own them", "Yes"), ("ownership", "are they leased? nope, they're ours", "Yes"), ("ownership", "a lease? no we bought them", "Yes"),
 ("ownership", "own them? no they're leased", "No"),
 ("solar", "do we have solar? we do", "Yes"), ("solar", "solar panels? nope", "No"), ("solar", "panels? no not yet", "No"),
 ("roof_type", "shingle or tile? tile", "Yes"), ("roof_type", "shingle or tile? neither, it's metal", "No"), ("roof_type", "shingle? yeah shingle", "Yes"),
 ("roof_condition", "good condition? yeah it's fine", "Yes"), ("roof_condition", "the roof? oh it needs work", "No"),
 ("shade", "trees? no it's wide open", "No"), ("shade", "big trees? yeah a couple big oaks over the house", "Yes"),
 ("ev", "an electric car? nope just gas", "No"), ("ev", "electric car? yeah we have one", "Yes"),
 ("true_up", "the True-Up? yeah every year", "Yes"), ("true_up", "True-Up bill? no not anymore", "No"),
 ("battery", "a battery? sure", "Yes"), ("battery", "a backup battery? nah", "No"),
 ("panels_enough", "enough power? yeah plenty", "Yes"), ("panels_enough", "enough? no not even close", "No"),
 ("bill", "at least a hundred fifty? oh yeah more", "Yes"), ("bill_over_100", "more than a hundred? yeah", "Yes"),
 ("true_up_amount", "eighteen hundred or more? no less", "No"),
]


def build():
    r = random.Random(SEED)
    rows, seen = [], set()

    def add(q, kind, text, expected, core):
        slot = hs.QUESTIONS[q]["slot"]
        level = r.choice([0, 0, 1, 1, 2])
        t = hs.noisy(" ".join(text.split()), r, level)
        if not t or (q, t.lower()) in seen:
            return
        seen.add((q, t.lower()))
        rows.append(dict(id=f"answers-r{ROUND}-{len(rows)}", question=q, kind=kind, slot=slot, text=t, expected=expected,
                         split=hs.split_of(core)))

    def tail(q):  # the True-Up is a yearly bill: no "a month" there
        t = r.choice(AMOUNT_TAILS)
        return (" last year" if r.random() < 0.3 else "") if q == "true_up_amount" and t == " a month" else t

    def reps(n, f):
        for _ in range(n):
            f()

    for q in [x for x in hs.QUESTIONS if x in FACTS]:
        F = FACTS[q]
        d = hs.QUESTIONS[q]
        no_exp = expected_no(q)

        # 1. a fact instead of a yes or no
        for p in F["yes"]:
            reps(2, lambda p=p: add(q, "fact_yes", r.choice(["", "", "oh ", "well ", "um "]) + p + r.choice(["", "", " so", " actually"]),
                                    "Yes" if q not in DOLLARS else "Yes", p))
        for p in F["no"]:
            reps(2, lambda p=p: add(q, "fact_no", r.choice(["", "", "oh ", "well ", "um "]) + p + r.choice(["", "", " so", " actually"]), no_exp, p))
        for p in F.get("other", []):
            reps(2, lambda p=p: add(q, "fact_other", r.choice(["", "oh ", "um "]) + p, "No" if q == "identity" else "Unclear", p))

        # 2. a filler yes in front of a fact that means no, a filler no in front of a fact that means yes
        if q != "identity":
            for p in F["no"]:
                reps(2, lambda p=p: add(q, "yeah_then_no_fact", r.choice(YEAH_LEAD_SOFT if q in DOLLARS else YEAH_LEAD) + r.choice([" ", ", "]) + p, no_exp, p))
            for p in F["yes"]:
                reps(2, lambda p=p: add(q, "no_then_yes_fact", r.choice(NO_LEAD) + r.choice([" ", ", "]) + p, "Yes", p))
        else:
            for p in F["other"]:
                reps(3, lambda p=p: add(q, "yeah_then_other", r.choice(YEAH_LEAD) + r.choice([" ", ", "]) + p, "No", p))
            for p in F["no"]:
                reps(2, lambda p=p: add(q, "yeah_then_no_fact", r.choice(["yeah", "yes", "oh yeah"]) + ", " + p, "No", p))

        if q == "roof_type":
            for p in ["it's shingle", "it's tile", "it's shingles", "it's the tile kind", "it's comp shingle", "shingle", "tile"]:
                reps(3, lambda p=p: add(q, "no_then_yes_fact", r.choice(["no", "nope", "nah", "no no"]) + r.choice([" ", ", "]) + p, "Yes", p))
            for p in ["neither, it's metal", "neither, it's flat", "neither one, it's metal", "it's neither, it's a foam roof", "both", "both actually",
                      "a little of both", "both, shingle in front and tile in the back"]:
                reps(3, lambda p=p: add(q, "fact_" + ("no" if "neither" in p else "yes"), r.choice(["", "oh ", "um "]) + p, "No" if "neither" in p else "Yes", p))

        # 3. negated and past disqualifiers at their own question
        for p in NEGATED_DISQ.get(q, []):
            reps(4, lambda p=p: add(q, "negated_disqualifier", r.choice(["", "", "yes ", "yeah ", "oh ", "well "]) + p, "Yes", p))
        for p in PAST_DISQ.get(q, []):
            reps(4, lambda p=p: add(q, "past_disqualifier", r.choice(["", "", "yes ", "yeah ", "oh "]) + p, "Yes", p))
        if q == "homeowner":
            for p in RENT_MENTION:
                reps(4, lambda p=p: add(q, "owner_mentions_renting", r.choice(["", "", "yes ", "yeah ", "oh yeah "]) + p, "Yes", p))
        if q == "ownership":
            for p in LEASE_MENTION:
                reps(4, lambda p=p: add(q, "owned_mentions_lease", r.choice(["", "", "oh ", "well "]) + p, "Yes", p))
            for p in ["they're leased", "it's a lease", "we lease them", "they're on a lease", "it's a PPA", "we're leasing"]:
                reps(3, lambda p=p: add(q, "yeah_then_no_fact", r.choice(YEAH_LEAD) + r.choice([" ", ", "]) + p, "No", p))

        # 4. double negatives and litotes
        for qq, p, e in DOUBLE_NEG:
            if qq == q:
                reps(3, lambda p=p, e=e: add(q, "double_negative", r.choice(["", "", "oh ", "um ", "well "]) + p, e, p))

        # 5. sarcasm
        for qq, p in WISH:
            if qq == q:
                reps(2, lambda p=p: add(q, "wish_sarcasm", p + r.choice(["", "", " ha", " haha", " honestly"]), "No", p))

        # 6. unsure phrases outside the hedge lists, with and without a filler yes or no in front
        if q not in ("identity", "homeowner"):
            for p in r.sample(UNSURE_NEW, 18):
                lead = r.choice(UNSURE_LEAD if p in NO_OK else [x for x in UNSURE_LEAD if x not in ("no", "nope", "nah")])
                add(q, "unsure_unlisted", (lead + " " + p).strip() + r.choice(["", "", " honestly", " to be honest", " sorry"]), "Unclear", p)

        # 7. hedges around a clear answer
        ys, ns = RESTATE_YES[q], RESTATE_NO[q]
        for h in (r.sample(HEDGE_LEAD, 8) if q != "identity" else []):
            add(q, "hedge_lead_yes", h + " " + r.choice([ys, r.choice(F["yes"]), r.choice(CLEAR_YES)]), "Yes", h)
            add(q, "hedge_lead_no", h + " " + r.choice([ns, r.choice([x for x in F["no"] if "interested" not in x]), "not"]), no_exp, h)
        for h in (r.sample(HEDGE_TAIL, 6) if q != "identity" else []):
            add(q, "hedge_tail_yes", r.choice(CLEAR_YES) + r.choice([" ", ", "]) + r.choice([ys + " ", ""]) + h, "Yes", h)
            add(q, "hedge_tail_no", r.choice(CLEAR_NO) + r.choice([" ", ", "]) + r.choice([ns + " ", ""]) + h, no_exp, h)

        # 8. self-corrections: the last answer counts
        yshort = r.choice(d["yes_short"]) if d["yes_short"] else "yes"
        for t in N2Y:
            reps(1, lambda t=t: add(q, "selfcorrect_to_yes",
                                    t.format(n=r.choice(["no", "nope", "nah", "no no"] + (["not yet"] if q in ("solar", "ev", "battery") else [])), y=r.choice(["yes", "yeah", "yep"]),
                                             ys=r.choice([ys, r.choice(d["yes_short"]), yshort]), topic=TOPIC[q]), "Yes", t))
        for t in Y2N:
            reps(1, lambda t=t: add(q, "selfcorrect_to_no",
                                    t.format(y=r.choice(["yes", "yeah", "yep", "sure"]), n=r.choice(["no", "nope", "nah"]), ns=ns, topic=TOPIC[q]),
                                    no_exp, t))

        # 9. several facts in one turn; some extras mention a disqualifier in the negative or the past
        for _ in range(4 if q != "identity" else 0):
            core = r.choice(F["yes"])
            add(q, "multi_fact_yes", r.choice(["", "yes ", "yeah ", "oh yeah "]) + core + ", " + r.choice(EXTRA_BENIGN) + r.choice(["", ", " + r.choice(EXTRA_BENIGN)]), "Yes", core)
            core = r.choice(F["no"])
            add(q, "multi_fact_no", r.choice(["", "no ", "nope ", "nah "]) + core + ", " + r.choice(EXTRA_BENIGN) + r.choice(["", ", " + r.choice(EXTRA_BENIGN)]), no_exp, core)
        for extra in EXTRA_TRICKY:
            if q == "identity" or q in TRICKY_SKIP.get(extra, set()):
                continue
            core = r.choice([ys, r.choice(F["yes"])])
            add(q, "multi_fact_tricky_yes", r.choice(["yes ", "yeah ", ""]) + core + r.choice([", ", " and ", " but "]) + extra, "Yes", extra)
            core = r.choice([ns, r.choice(F["no"])])
            add(q, "multi_fact_tricky_no", r.choice(["no ", "nope ", ""]) + core + r.choice([", ", " and ", " but "]) + extra, no_exp, extra)

        # 10. long rambles, the answer in the middle or at the end
        for pre in (r.sample(RAMBLE_PRE, 5) if q != "identity" else []):
            core = r.choice(F["yes"] + [ys])
            add(q, "ramble_yes_end", pre + " " + core, "Yes", pre)
            add(q, "ramble_yes_middle", pre + " " + core + ", " + r.choice(EXTRA_BENIGN) + ", " + r.choice(RAMBLE_POST), "Yes", pre + "|mid")
            core = r.choice(F["no"] + [ns])
            add(q, "ramble_no_end", pre + " " + core, no_exp, pre)
            add(q, "ramble_no_middle", pre + " " + core + ", " + r.choice(EXTRA_BENIGN) + ", " + r.choice(RAMBLE_POST), no_exp, pre + "|mid")

        # 11. yes and no
        for head in YES_AND_NO_HEAD:
            add(q, "yes_and_no", head + r.choice([", ", " ", " because "]) + r.choice(YES_AND_NO[q]), "Unclear", head)
            if r.random() < 0.3:
                add(q, "yes_and_no", head, "Unclear", head)

        # 12. conditionals
        for qq, conds, e in CONDITIONAL:
            if qq != q:
                continue
            for c in conds:
                ans = {"Yes": [ys, "yes", "yeah", "then yes", "then yeah"], "No": [ns, "no", "then no", "nope"],
                       "Unclear": ["yes", "yeah", "sure", "probably"]}[e]
                reps(2, lambda c=c, ans=ans, e=e: add(q, "conditional", r.choice([c + ", " + r.choice(ans), r.choice(ans) + " " + c]), e, c))

        # 16. intensifier + not, and "no doubt"
        for t in INTENSIFIED_NOT:
            if "{nf}" in t and q == "identity":
                continue
            add(q, "intensified_not", t.format(nf=r.choice(F["no"])), no_exp, t)
        for t in NO_DOUBT:
            if q == "identity":
                continue
            add(q, "no_doubt_yes", t.format(yf=r.choice(F["yes"])), "Yes", t)

        # 17. innocent phrases holding a call-level word, and unsure-list words inside clear answers
        for qq, p, e in COLLISION:
            if qq == q:
                reps(3, lambda p=p, e=e: add(q, "keyword_collision", r.choice(["", "", "oh ", "well ", "um "]) + p, e, p))
        for qq, p, e in HEDGE_WORD_IN_CLEAR:
            if qq == q:
                reps(2, lambda p=p, e=e: add(q, "hedge_word_in_clear", r.choice(["", "oh ", "well "]) + p, e, p))

        # 18. a question echoed back before the answer
        for qq, p, e in ECHO:
            if qq == q:
                reps(3, lambda p=p, e=e: add(q, "echo_then_answer", r.choice(["", "", "oh ", "um "]) + p, e, p))

        # 13. an answer to a different question
        for p in OTHER_Q[q]:
            reps(2, lambda p=p: add(q, "different_question", r.choice(["", "oh ", "well ", "um "]) + p, "Unclear", p))

    # 14. amounts: comparisons, ranges and round words
    for q in DOLLARS:
        for kind, temps in COMPARE_WORDS.items():
            for v in AMOUNT_VALUES[q]:
                e = amount_expected(q, kind, v)
                if e is None:
                    continue
                for t in temps:
                    add(q, f"amount_{kind}", r.choice(AMOUNT_HEADS) + t.format(v=r.choice(SPOKEN[v])) + tail(q), e, t)
        for qq, p, e in AMOUNT_ROUGH:
            if qq == q:
                reps(3, lambda p=p, e=e: add(q, "amount_rough", r.choice(AMOUNT_HEADS) + p + tail(q), e, p))
        for qq, p, e in AMOUNT_RANGE:
            if qq == q:
                reps(3, lambda p=p, e=e: add(q, "amount_range", r.choice(AMOUNT_HEADS) + p + tail(q), e, p))
        for qq, p, e in DOLLARS_YES_NO:
            if qq == q:
                reps(3, lambda p=p, e=e: add(q, "amount_yesno_mixed", p + tail(q), e, p))

    # 15. credit said as a score in words at the credit question, with and without a filler yes
    for p, e in [("six hundred", "No"), ("five fifty", "No"), ("six twenty", "No"), ("six thirty", "No"), ("five hundred something", "No"),
                 ("seven hundred", "Yes"), ("seven twenty", "Yes"), ("seven fifty", "Yes"), ("eight hundred", "Yes"), ("six ninety", "Yes"),
                 ("in the high six hundreds", "Yes"), ("in the low six hundreds", "No"), ("in the seven hundreds", "Yes"), ("in the five hundreds", "No"),
                 ("somewhere in the six hundreds", "Unclear"), ("right around six fifty", "Unclear")]:
        for lead in ["", "yeah it's ", "it's like ", "oh it's about ", "yes it's ", "no it's ", "last time I checked it was ", "I think it's "]:
            if lead.startswith("no ") and e == "Yes":
                continue
            add("credit", "credit_score_words", lead + p, e, p)
    return rows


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
