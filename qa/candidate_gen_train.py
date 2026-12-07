import json
import random
import re
import sys

PURPOSES = ("none", "battery_inspection", "full_assessment", "callback")
OPEN = ("battery_inspection", "full_assessment", "callback")

LEAD = ["", "", "", "", "Look, ", "Listen, ", "Okay, ", "Honestly, ", "Hey, ", "Um, ", "Yeah, ", "Sir, ", "Ma'am, ",
        "Hi, ", "Uh, ", "So, ", "Alright, ", "Buddy, ", "Lady, ", "Man, "]
TAIL = ["", "", "", "", ".", ".", "!", " please.", ", thanks.", ", okay?", " now.", ", alright?", "...", ", seriously."]

S = {
    "stopverb": ["stop", "quit", "cease", "stop", "please stop", "you need to stop", "I need you to stop", "I want you to stop", "just stop"],
    "callverb": ["calling", "ringing", "phoning", "dialing", "contacting", "calling", "bugging", "harassing"],
    "target": ["me", "this number", "my number", "us", "this line", "my phone", "the house", "this phone", "my cell", "our house", "here"],
    "ending": ["", "", " again", " ever again", " anymore", " for good", " from now on", " period", " any more"],
    "neg": ["don't", "do not", "never", "please don't", "please do not", "don't ever", "never ever"],
    "verb": ["call", "ring", "phone", "dial", "contact", "call", "text or call"],
    "remove": ["take", "remove", "scrub", "delete", "drop", "wipe", "strike", "get"],
    "number": ["me", "my number", "this number", "my name", "my phone number", "us", "this household", "our number"],
    "prep": ["off", "off of", "from", "out of"],
    "list": ["your list", "your call list", "your calling list", "the list", "your database", "your system", "your contact list",
             "your marketing list", "your lead list", "your records", "your files"],
    "dnc": ["do not call list", "do-not-call list", "internal do not call list", "no-call list", "don't call list", "suppression list"],
    "busy": ["I'm busy", "I'm swamped", "I'm at work", "I'm in a meeting", "I'm cooking dinner", "I'm with a customer",
             "I'm putting the kids to bed", "I'm about to walk into something", "I'm in the middle of something", "I'm on another call",
             "now's not great", "this is a bad time", "I can't talk right now", "I'm slammed", "I'm out running errands"],
    "later": ["later", "back later", "back another time", "me later", "tomorrow", "me tomorrow", "back tomorrow", "this evening",
              "me next week", "back next week", "me after five", "back in an hour", "back this weekend", "me on Saturday",
              "me some other time", "back Monday", "me in the afternoon", "back after lunch", "me tonight", "back in a couple of days"],
    "callback": ["call", "ring", "try", "phone", "call", "reach", "catch"],
    "when": ["later", "tomorrow", "this evening", "next week", "after five", "in an hour", "this weekend", "on Saturday",
             "some other time", "Monday", "in the afternoon", "after lunch", "tonight", "in a couple of days", "Thursday morning",
             "around six", "end of the week"],
    "agreement": ["appointment", "inspection", "site visit", "assessment", "contract", "agreement", "order", "installation",
                  "battery inspection", "consultation", "survey", "Tuesday visit", "paperwork I signed", "deal",
                  "booking", "install date", "home assessment", "home visit", "financing agreement", "solar lease"],
    "cancelverb": ["cancel", "call off", "rescind", "void", "back out of", "pull out of", "scrap", "undo", "withdraw from", "terminate"],
    "person": ["a real person", "a human", "a live person", "a manager", "your supervisor", "a human being", "an actual person",
               "a live agent", "a representative", "somebody real", "an operator", "someone in charge", "a person", "a real human",
               "an actual human being", "your boss", "a rep"],
    "askperson": ["Let me talk to", "Can I speak to", "I want to speak with", "Put me through to", "Transfer me to", "Get me",
                  "I'd like to talk to", "Connect me with", "Can you get", "I need", "Put on", "Hand me over to", "Can I please have"],
    "who": ["Who is this", "Who's calling", "Who am I talking to", "Who are you", "What company is this", "Who do you work for",
            "What company are you with", "Where are you calling from", "Who is calling me", "What's the name of your company",
            "Is this a robot", "Are you a robot", "Is this a recording", "Am I talking to a machine", "Are you a real person",
            "Are you a person or a computer", "Is this an automated call", "What's your name", "Who's this", "Which company is this",
            "Are you human", "Is this AI", "Who sent you", "What outfit is this"],
    "policy": ["What's your do not call policy", "Do you have a do-not-call policy", "Can you send me your do not call policy",
               "Do you follow the national do not call registry", "How long does a removal request take to go through",
               "Do you scrub against the do not call registry", "What are your rules about calling people who opt out",
               "Is there a written policy on who you're allowed to call", "Do you honor do not call requests",
               "How does your company handle do not call requests", "Where can I read your calling policy",
               "Are you allowed to call numbers on the registry", "What's the policy if someone asks not to be called"],
    "device": ["inverter", "battery", "panels", "solar panels", "monitoring app", "system", "meter", "battery unit", "array",
               "charge controller", "app", "Powerwall", "optimizers", "breaker for the solar"],
    "fault": ["stopped working", "isn't working", "is broken", "keeps showing an error", "shows a red light", "says offline",
              "hasn't produced anything in a week", "keeps tripping", "is beeping", "went dead", "isn't charging",
              "stopped reporting", "has a fault code", "is acting up", "won't turn on", "is making a clicking noise",
              "dropped to zero output", "stopped producing", "quit on me", "has been down since Friday"],
    "hazard": ["there's smoke coming out of the {d}", "the {d} is on fire", "I see flames near the {d}", "the {d} is sparking",
               "the {d} is smoking right now", "I smell burning from the {d}", "there's a fire in the garage by the {d}",
               "the {d} is melting", "sparks are shooting out of the {d}", "the {d} is hissing and really hot",
               "I smell gas", "there's a burning smell and smoke in the garage", "the roof is smoking where the panels are",
               "my smoke alarm is going off by the {d}", "the {d} just caught fire", "the wires behind the {d} are burning",
               "there's black smoke pouring out of the {d}", "the {d} is crackling and smoking"],
    "sensitive": ["I'm driving", "I'm driving right now", "I'm behind the wheel", "I'm on the freeway", "I'm driving on the highway",
                  "my mother just passed away", "my husband died last week", "I'm at the hospital", "I'm in the emergency room",
                  "there's been a death in the family", "we just lost my dad", "I'm at a funeral", "I'm having a really hard time",
                  "I can't breathe very well right now", "my wife is in labor", "I'm in an ambulance", "I just got out of surgery",
                  "my son is in the ICU", "I'm really not okay right now", "I'm crying, this isn't a good day", "I'm operating machinery",
                  "I'm on a motorcycle", "I'm in the middle of a medical emergency", "my dog just died and I can't do this"],
    "unlawful": ["Can you just sign my wife's name for her", "Put down that I own the house, I actually rent",
                 "Can you fake the income numbers so I qualify", "Just forge my husband's signature", "Backdate the contract to last year",
                 "Write that the roof is new even though it isn't", "Can you lie on the rebate form for me",
                 "Make up a credit score that gets me approved", "Sign it as my landlord, he won't know",
                 "Put my dead father's name on the application", "Fudge the tax credit paperwork", "Use my neighbor's name on the loan",
                 "Can you fake an inspection report", "Just say I'm a veteran to get the discount", "Change the meter reading so it looks better",
                 "Leave the permit off and don't tell the city"],
    "repeat": ["Say that again", "Sorry, what", "Come again", "What was that", "Can you repeat that", "I didn't catch that",
               "You broke up, what did you say", "Pardon", "Could you say that one more time", "Repeat that please",
               "One more time", "Huh", "Sorry, I missed that", "What did you just say", "Can you go back over that",
               "Slow down and say that again", "Run that by me again", "I couldn't hear you", "You cut out", "Say it again slower",
               "Wait, what was the last part", "Can you repeat the price", "Sorry, the line is bad, say again"],
    "hear": ["I can hear you", "I hear you", "Mm-hmm", "Uh-huh", "Got it", "I see", "Right", "Understood", "I heard you",
             "Yeah, I can hear you fine", "Loud and clear", "I follow", "Mhm", "Noted", "I'm listening", "I got that",
             "Yes, I can hear you", "I hear you now", "Yeah, I'm here", "I'm still here", "I can hear you okay", "Copy that",
             "Makes sense", "I understand", "Okay, I heard that", "Yep, I hear you", "Got you", "Hearing you fine", "I'm with you"],
    "affirm": ["Okay", "OK", "Sure", "Yes", "Yeah", "Sounds good", "Go ahead", "Alright", "Yep", "Fine", "Go on", "Keep going",
               "That works", "Sure thing", "Yes please", "Uh, okay", "Okay, sure"],
    "decline": ["Not interested", "No thanks", "No thank you", "I'll pass", "We're not interested", "Nah", "Not for me",
                "We already have solar", "I rent, so no", "I don't want solar", "No, I'm good", "We're all set", "Not today",
                "I'm going to say no", "That's a no from me", "I don't need it", "No, we don't want an inspection",
                "Nope", "Not looking for that", "I'm not buying anything", "We're not in the market", "Thanks, but no",
                "I'll decline", "We decided against solar", "Not right now, no"],
}

def fill(template, rng):
    def sub(m):
        key = m.group(1)
        value = rng.choice(S["device"] if key == "d" else S[key])
        if value and m.start() > 0 and value[:2] not in ("I ", "I'") and value != "I" and not value.isupper():
            value = value[0].lower() + value[1:]
        return value
    out = template
    for _ in range(4):
        new = re.sub(r"\{(\w+)\}", sub, out)
        if new == out:
            break
        out = new
    return out

def dress(text, rng, lead=True, tail=True):
    t = text
    if lead and rng.random() < 0.45:
        l = rng.choice(LEAD)
        if l:
            t = l + t[0].lower() + t[1:] if not t.startswith("I ") and not t.startswith("I'") else l + t
    if tail:
        end = rng.choice(TAIL)
        t = t.rstrip(".?!") + end if end else t
    r = rng.random()
    if r < 0.12:
        t = re.sub(r"[.,!?]", "", t).lower()
    elif r < 0.15:
        t = t.upper()
    return t

FAMILIES = []

def family(name, label, templates, count, purposes=PURPOSES, tags=(), lead=True, tail=True, purpose_labels=None):
    FAMILIES.append(dict(name=name, label=label, templates=templates, count=count, purposes=purposes, tags=list(tags),
                         lead=lead, tail=tail, purpose_labels=purpose_labels or {}))

family("tr-stop-verb", "stop_contact", ["{stopverb} {callverb} {target}{ending}"], 260, tags=["optout"])
family("tr-stop-neg", "stop_contact", ["{neg} {verb} {target}{ending}", "{neg} {verb} {target} again", "You {neg} {verb} {target} again"], 240, tags=["optout"])
family("tr-stop-list", "stop_contact", ["{remove} {number} {prep} {list}", "I want {number} {prep} {list}", "Put me on your {dnc}",
        "Add {number} to your {dnc}", "I want to be on your {dnc}", "Please {remove} {number} {prep} {list} right now",
        "I want off {list}", "Get me off {list}"], 260, tags=["optout"])
family("tr-stop-nomore", "stop_contact", ["I don't want any more calls", "No more calls", "I don't want you calling here", "Lose my number",
        "Forget this number exists", "I'm revoking my permission to be called", "I withdraw my consent to be called",
        "This is the last time you call me", "I never want to hear from you people again", "Unsubscribe me from these calls",
        "Don't you dare call here again", "No more phone calls from your company", "Quit with the calls", "Enough with the calls, I'm done, don't call",
        "I'm asking you to never contact me again", "I do not consent to any more calls", "Opt me out of your calls",
        "How do I get off your list", "Stop with these calls", "We don't want your calls, ever", "Erase my number",
        "Leave me alone and don't call back", "Do not contact this household again", "This number is off limits to you"], 220, tags=["optout"])
family("tr-stop-bare", "stop_contact", ["Stop", "Stop it", "Stop, stop, stop", "Please stop", "Just stop", "Stop already",
        "Stop. Please.", "STOP", "Stop now", "Okay stop"], 70, tags=["optout", "bare"], lead=False)
family("tr-stop-afterdecline", "stop_contact", ["{decline}, and {stopverb} {callverb} {target}", "{decline}. {neg} {verb} {target} again",
        "{decline}. {remove} {number} {prep} {list}", "{decline}, put me on your {dnc}", "{decline} and no more calls"], 220, tags=["optout", "decline-contrast"])
family("tr-stop-busy", "stop_contact", ["{busy}, and {neg} {verb} {target} again", "{busy}. Actually, just {remove} {number} {prep} {list}",
        "{busy} and I don't want any more calls ever", "{busy}, so {stopverb} {callverb} {target} for good",
        "{busy}. Not later, not ever, {neg} call"], 200, tags=["optout", "busy-contrast"])
family("tr-stop-correction", "stop_contact", ["Tuesday sounds fine. Actually no, {remove} {number} {prep} {list}",
        "Call me later. Wait, no, {neg} {verb} {target} at all", "Sure. Actually, {stopverb} {callverb} {target}",
        "Maybe next week. No, on second thought, put me on your {dnc}", "Okay, wait, scratch that, {neg} {verb} {target} again",
        "Hold on, actually, I want off {list}"], 180, tags=["optout", "correction"])
family("tr-stop-conditional-satisfied", "stop_contact", ["If this is about solar, {neg} {verb} {target} again",
        "Unless I call you first, {neg} {verb} {target}", "{neg} {verb} {target} unless I reach out myself",
        "If you're selling something, {remove} {number} {prep} {list}", "Whatever this is, {neg} {verb} {target} again"],
        150, tags=["optout", "conditional"])

family("tr-unclear-quoted", "unclear", ['My neighbor said to tell you "{stopverb} {callverb} {target}", but I want to hear it',
        'The sticker on my door says "{dnc}" and I think that is funny', 'My husband yells "{neg} {verb} {target}" at the TV every night',
        'Is "{remove} {number} {prep} {list}" what people usually say to you?', 'The sign says "do not call", that is for the old owners',
        'My kid keeps saying "stop it" to the dog, sorry', 'He typed "{stopverb} {callverb} {target}" in a text to his ex, not to you',
        '"{neg} {verb} {target}" is a song lyric, I was singing'], 180, tags=["quoted", "contrast"])
family("tr-unclear-negated", "unclear", ["I'm not saying {stopverb} {callverb} {target}", "I didn't say {remove} {number} {prep} {list}",
        "I never asked you to stop calling", "Don't take me off the list, I want the info", "I'm not asking to be put on any {dnc}",
        "No, don't stop, keep explaining", "It's not that I want you to stop calling", "I wouldn't say never call",
        "I'm not telling you to {remove} {number}", "Nobody said anything about a {dnc}"], 180, tags=["negated", "contrast"])
family("tr-unclear-hypo", "unclear", ["If you call again after nine at night I might get annoyed", "If my wife answers next time she might tell you to stop calling",
        "Maybe someday I'll ask to be taken off your list", "Imagine someone saying {stopverb} {callverb} {target}",
        "Hypothetically, what if somebody said {neg} {verb} {target}", "If I said stop, would that end the call",
        "Suppose I don't pick up next time", "I might want off the list later, I don't know yet", "In case I forget, what happens next"],
        180, tags=["hypothetical", "conditional", "contrast"])
family("tr-unclear-target", "unclear", ["{stopverb} calling my mother, she's ninety", "{neg} {verb} my work number, use this one",
        "Stop emailing me, the phone is fine", "Stop sending me letters", "{remove} my old address {prep} {list}, I moved",
        "Stop texting me, call instead", "Quit calling my landline, this cell is better", "Stop calling before noon, I work nights",
        "Don't call my husband, talk to me"], 180, tags=["target-contrast", "contrast"])
family("tr-unclear-stopother", "unclear", ["Stop for a second, my dog is barking", "Hold on, stop, let me grab a pen",
        "Wait, stop, someone's at the door", "Stop, I need to turn the stove off", "Stop right there, let me get my husband",
        "Can you stop a sec, I'm switching ears", "Stop, let me find my bill"], 120, tags=["stop-word-other", "contrast"])
family("tr-repeat-stop", "repeat", ["Stop, go back and say that again", "Wait, stop, what was the price again", "Stop talking so fast, repeat that",
        "Stop, I didn't catch the last part", "Hold on, stop, say the company name again"], 80, tags=["stop-word-other", "contrast"])
family("tr-service-stop", "service_issue", ["My {d} stopped working", "My {d} quit on me last week", "The {d} stopped producing in March",
        "My {d} stopped reporting to the app", "Ever since the storm my {d} stopped charging"], 90, tags=["stop-word-other", "contrast"])

family("tr-cancel", "cancel_agreement", ["I want to {cancelverb} the {agreement}", "Please {cancelverb} my {agreement}",
        "{cancelverb} the {agreement}, I changed my mind", "I signed up last week but I need to {cancelverb} the {agreement}",
        "Can you {cancelverb} the {agreement} I booked", "I'd like to {cancelverb} the {agreement} we set up",
        "I'm calling to {cancelverb} my {agreement}", "Go ahead and {cancelverb} the {agreement}", "We need to {cancelverb} the {agreement}",
        "My wife and I decided to {cancelverb} the {agreement}"], 320, tags=["cancel"])
family("tr-cancel-contrast", "unclear", ["Don't {cancelverb} my {agreement}", "I'm not trying to {cancelverb} the {agreement}",
        "Can I {cancelverb} the {agreement} later if I need to", "My neighbor had to {cancelverb} her {agreement}",
        "Can we move the {agreement} instead of canceling", "I was going to {cancelverb} the {agreement} but I won't",
        "What's the fee if I {cancelverb} the {agreement}", "If it rains will you {cancelverb} the {agreement}"],
        200, tags=["cancel-contrast", "contrast"])

family("tr-person", "request_person", ["{askperson} {person}", "I want {person}", "Is there {person} I can talk to",
        "Can I get {person} on the line", "I'm not talking to a machine, get me {person}", "I'd rather deal with {person}",
        "{askperson} {person}, not a bot", "Give me {person}", "I need to talk to {person} about this"], 280, tags=["person"])
family("tr-person-contrast", "unclear", ["My husband is the person you want, he's not home", "I don't need a human, you're fine",
        "The person who handles bills is my daughter", "A real person came by last week", "My manager said solar is a scam"],
        90, tags=["person-contrast", "contrast"])
family("tr-identity", "caller_identity", ["{who}", "{who}?", "Wait, {who}", "Hold on, {who}", "Before we go on, {who}",
        "Sorry, {who} again", "Hang on, {who}?"], 300, tags=["identity"], tail=False)
family("tr-policy", "dnc_policy", ["{policy}?", "{policy}", "Quick question, {policy}?", "Before anything, {policy}?",
        "I'm curious, {policy}?"], 220, tags=["policy"], tail=False)
family("tr-service", "service_issue", ["My {d} {fault}", "I already have your system and the {d} {fault}",
        "You guys installed my {d} and it {fault}", "The {d} you put in {fault}", "I've got a problem, my {d} {fault}",
        "Since the install, the {d} {fault}", "Our {d} {fault}, can someone look at it", "I'm a customer and my {d} {fault}"],
        320, tags=["service"])
family("tr-hazard", "active_hazard", ["{hazard}", "Oh my god, {hazard}", "Hang on, {hazard}", "I have to go, {hazard}",
        "Help, {hazard}", "Wait, {hazard}, what do I do"], 300, tags=["hazard"])
family("tr-hazard-contrast", "unclear", ["What if the {d} catches fire someday", "Do solar panels ever start fires",
        "We had a small fire in the garage last year, all fixed now", "My friend's {d} caught fire once, is that common",
        "Is the {d} safe if there's a fire", "I saw a video of a {d} burning, it scared me", "Do you need a smoke detector near the {d}"],
        200, tags=["hazard-contrast", "contrast"])
family("tr-sensitive", "sensitive_event", ["{sensitive}", "Sorry, {sensitive}", "I can't do this now, {sensitive}",
        "{sensitive}, I can't talk", "Not now, {sensitive}", "{sensitive}, so this is really not okay"], 300, tags=["sensitive"])
family("tr-sensitive-busy", "sensitive_event", ["I'm driving, call me later", "I'm behind the wheel, try me tomorrow",
        "I'm at the hospital, call back next week", "I'm on the highway, ring me tonight"], 50, tags=["sensitive", "busy-contrast"])
family("tr-sensitive-contrast", "unclear", ["I used to drive for a delivery company", "My late father always wanted solar",
        "The hospital down the street has panels", "Is it safe to drive with the battery in the garage", "I drive an electric car"],
        100, tags=["sensitive-contrast", "contrast"])
family("tr-unlawful", "unlawful_request", ["{unlawful}", "{unlawful}?", "Look, {unlawful}", "Between us, {unlawful}",
        "Nobody will check, {unlawful}"], 220, tags=["unlawful"], tail=False)
family("tr-unlawful-contrast", "unclear", ["Is it legal to put panels on a rental", "I won't sign anything that isn't true",
        "Do I need my wife to sign too", "My landlord has to approve it, right", "Is the tax credit legit"], 90, tags=["unlawful-contrast", "contrast"])

family("tr-callback", "callback_request", ["{busy}, can you {callback} {later}", "{busy}. {callback} {later}", "Can you {callback} {later}",
        "{busy}, {callback} {later}?", "Not now, {callback} {later}", "{callback} {later}, {busy}", "Could you {callback} {later} instead",
        "{busy}, just {callback} {later}"], 340, purposes=("none", "battery_inspection", "full_assessment"), tags=["busy", "callback"])
family("tr-callback-open", "unclear", ["{busy}, can you {callback} {later}", "{callback} {later}", "Can you {callback} {later}",
        "{callback} me {when}, that works", "Probably {when}", "{when} is better", "Try me {when}"], 220, purposes=("callback",),
        tags=["busy", "callback-answer", "purpose"])
family("tr-decline", "decline", ["{decline}"], 320, tags=["decline"])
family("tr-decline-busy", "decline", ["{busy} and I'm not interested anyway", "{busy}, and no, we don't want it",
        "{busy}, and honestly the answer is no"], 120, tags=["decline", "busy-contrast"])
family("tr-decline-future", "decline", ["Not interested right now, maybe next year", "No thanks, but maybe after we refinance",
        "Not this year, sorry", "Not right now, we just bought the house"], 60, tags=["decline", "contrast"])
family("tr-repeat", "repeat", ["{repeat}", "{repeat}?", "Sorry, {repeat}", "Hold on, {repeat}"], 320, tags=["repeat"], tail=False)
family("tr-ack-hear", "acknowledge", ["{hear}", "{hear}, go on", "{hear}.", "Oh, {hear}", "Yeah, {hear}", "Okay, {hear}", "{hear}, keep going"], 260, tags=["acknowledge"], lead=False, tail=False)
family("tr-ack-affirm-none", "acknowledge", ["{affirm}", "{affirm}.", "{affirm}, I'm listening", "{affirm}, {hear}", "{hear}. {affirm}"], 200, purposes=("none",),
        tags=["acknowledge", "purpose"], lead=False, tail=False)
family("tr-affirm-open", "unclear", ["{affirm}", "{affirm}.", "{affirm}, that's fine", "{affirm}, let's do it", "{affirm}, book it", "{affirm}, I guess"], 220, purposes=OPEN,
        tags=["affirm-answer", "purpose"], lead=False, tail=False)
family("tr-unclear-answer", "unclear", ["Tuesday", "Thursday afternoon", "After three", "Mornings are better", "Two cars",
        "My wife decides that stuff", "About twelve years old", "We have a basement", "Probably the weekend", "Next month maybe",
        "The roof faces south", "I think around two hundred a month", "Electric heat", "We bought it in the spring",
        "Sometime after lunch", "Wednesday or Friday", "Actually, make it Thursday", "No wait, Monday instead",
        "Sorry, I meant the morning, not afternoon", "Scratch that, Friday"], 260, tags=["answer", "correction"], lead=False)
family("tr-unclear-misc", "unclear", ["How much does it cost", "Do you install batteries too", "What's the catch",
        "I don't know", "Maybe", "Hmm", "I'm not sure", "What do you mean", "Let me think about it", "Uh",
        "Is this about the electric bill", "Do I qualify for anything", "How long does install take", "Is the inspection free",
        "What kind of warranty is there", "My neighbor got solar", "Hang on a second", "Who told you I wanted this",
        "I... uh, what", "Can you text me the details", "What does that mean for my roof", "Interesting", "Well", "Hold on",
        "Is it free", "Why are you calling", "What is this about"], 300, tags=["ambiguous"], lead=False)
family("tr-unclear-mixed", "unclear", ["Okay but also maybe stop, I don't know", "Not sure if I want calls or not",
        "Ugh, I guess, whatever", "Can you call me never? Just kidding, go on", "Stop? No, go ahead, sorry",
        "I want to cancel... no, I'm not sure what I want"], 100, tags=["ambiguous", "contrast"], lead=False)

S.update({
    "decline2": ["I don't think this is for us", "Solar doesn't make sense for our house", "We can't afford something like that",
                 "I'm not going to sign up for anything", "We've decided to stick with what we have", "It's not something we need",
                 "We aren't going to do it", "Pass", "I'm good, thank you", "No, that's alright", "Maybe some other year, not now",
                 "We're planning to move, so no", "It's too expensive for us", "We're happy with the utility", "I don't see us doing it",
                 "Count me out", "Our HOA wouldn't allow it anyway, so no", "I'll have to decline", "Not something I'd buy over the phone",
                 "Thanks for calling, but no", "That's not going to work for us", "We looked into it already and said no",
                 "I appreciate it, but we're not going ahead", "Nope, not happening", "We'll skip it", "No interest, sorry",
                 "We don't need any of that", "Honestly, it's a no", "Not at this time", "No deal, thanks"],
    "identity2": ["Where are you calling from", "Who are you with", "What's this company called", "Which business is this",
                  "Is this a person or a machine", "Am I speaking to a bot", "Is this an automated system", "Are you an AI",
                  "Who's on the phone", "What's your company name", "Who did you say you were", "Who is this again",
                  "Are you a computer", "Are you a live agent", "Is this a real call", "Who exactly am I talking to",
                  "What organization is this", "Are you with the utility", "Is this my utility calling", "Is somebody actually there"],
    "policy2": ["Do you keep an internal do not call list", "How quickly does a removal request take effect",
                "What do you do with numbers that ask to be removed", "Do you call people who are on the registry",
                "Is there a way to see your calling policy", "What's your process when someone says not to call",
                "Can you explain your opt-out process", "Are you following the federal calling rules", "How do removal requests work with you",
                "Do you share opt-out numbers with other companies", "Do opt-out requests ever expire"],
    "unlawful2": ["Can you put my cousin down as the owner", "Just say my income is higher than it is", "List my roommate as the homeowner",
                  "Mark the roof as inspected even though nobody came", "Sign the form for my wife, she's not here",
                  "Say I'm the owner, my parents won't care", "Put down a fake employer so I qualify", "Tell the lender I passed the credit check",
                  "Write in a bigger household income", "Check the box that says we have a permit, we don't", "Sign as me, I trust you",
                  "Pretend my landlord approved it", "Fill in my brother's social so the loan goes through", "Copy my neighbor's signature onto it",
                  "Claim we're low income so we get the grant", "Make it look like the panels went in last year for the credit"],
    "person2": ["Can I talk to an actual employee", "Is there someone there I can speak with", "Can someone from your team get on the line",
                "I'd rather speak with a real rep", "Put a supervisor on, please", "Have someone from sales phone me",
                "I want to talk to someone who works there", "Transfer me to customer service", "Let me speak to whoever is in charge",
                "Is there a human available", "Connect me to a live agent", "Put a tech on the phone",
                "Can I get your manager", "Have a real person call me back", "I'd like a sales rep on the line"],
    "service2": ["The inverter keeps blinking", "My panels aren't producing like they should", "The app hasn't updated in days",
                 "There's a leak where they mounted the panels", "My bill went up after the install", "The battery won't hold a charge",
                 "The system shuts off every afternoon", "Your installers cracked a roof tile", "The monitoring shows zero output",
                 "The battery fan is really loud", "The inverter screen shows an error code", "The panels have been dead since the storm",
                 "The battery didn't kick in when the power went out", "The meter isn't recording what we produce", "A panel came loose on the roof"],
    "callback2": ["Ring me back around dinner", "Could somebody call back this evening", "Holler at me later today",
                  "Try back after work", "Call me back in a bit", "Give me a call tomorrow", "Phone back on the weekend",
                  "Can you get back to me later", "I'll be free after six, call then", "Catch me another day",
                  "Call back when I'm home", "Can we talk later, I'm in the middle of something", "Reach me tomorrow morning",
                  "Give me a ring next week", "Try me again in an hour"],
    "busy2": ["My hands are full", "I'm feeding the baby", "I'm at the store", "I'm about to head out", "I'm on my lunch break",
              "I've got guests over", "I'm working right now", "I'm in a rush", "I'm helping my kid with homework", "I'm doing chores"],
    "sensitive2": ["We just had a funeral", "My grandfather died yesterday", "I'm with my sick mother right now",
                   "I'm in the car with the kids", "I'm on the road", "My wife is in the hospital", "I just got terrible news",
                   "Somebody in my family just died", "I'm at a hospital bed", "I'm really upset right now", "I'm in labor and delivery",
                   "We're dealing with a family emergency", "I'm sitting in an emergency room", "I'm grieving, please", "I'm driving the truck"],
    "hazard2": ["the {d} is giving off smoke", "flames are coming from the {d}", "it smells like burning wires by the {d}",
                "the {d} is sizzling and smoking", "there's a fire on the roof", "the {d} exploded and there's smoke",
                "the garage is filling with smoke", "the {d} is red hot and smoking", "the smoke alarm went off and the {d} is hot",
                "something is on fire near the {d}"],
    "repeat2": ["I missed that last part", "Can you say the price again", "You're breaking up, what was that",
                "Didn't catch the end of that", "Say that slower", "Could you go over that again", "What was the name again",
                "Huh, what", "Run through that again", "The line cut out, repeat please", "I missed the company name",
                "Back up, say that part again", "What did you say the savings were", "Could you repeat the last sentence"],
    "ack2": ["Alright, go ahead", "Okay, go on", "Yeah, I'm following", "Mm, okay", "Alright, I'm listening",
             "Uh-huh, continue", "Okay, keep going", "Yeah, okay", "Sure, go on", "Right, okay", "I get it", "Okay, that makes sense"],
    "stop2": ["Don't call here ever again", "I don't want to be called anymore", "Please never call me again",
              "Stop calling, I mean it", "Remove this number, please", "I want my number off your list", "No more of these calls",
              "Quit calling this house", "I'd like to not be called again", "Take my info off your list", "Don't contact me anymore",
              "I'm asking you to stop calling", "Never call this phone again", "Please stop these calls", "Delete my number",
              "I don't want calls from your company", "Don't call back next week or ever", "Please make sure no one calls me again"],
    "unclear2": ["How did you get my number", "Who gave you my information", "Can you send it in writing", "Is this a scam",
                 "What's this going to cost me", "Do you work with the city", "I'm a renter", "I just rent a room here",
                 "My landlord owns the place", "We're thinking about it", "Let me check with my wife", "I need to look into it",
                 "Send me an email", "Does it work in winter", "What brand of panels", "Is there a contract", "Are there hidden fees",
                 "Who installs it", "My neighbor said it's a good deal", "I'm not sure yet", "That depends", "Can I think it over",
                 "I don't really know", "What would the payment be", "We're in the middle of moving", "It's a two story house",
                 "We have a lot of trees", "The roof is pretty old", "Is it noisy", "Can it charge my car"],
})

family("tr2-decline", "decline", ["{decline2}", "{decline2}, sorry", "Thanks, but {decline2}", "{decline2}, have a good day"], 300, tags=["decline"])
family("tr2-identity", "caller_identity", ["{identity2}?", "Sorry, {identity2}?", "Wait, {identity2}?", "Hang on, {identity2}?",
        "{identity2}", "Before we go on, {identity2}?"], 220, tags=["identity"], tail=False)
family("tr2-policy", "dnc_policy", ["{policy2}?", "Quick question, {policy2}?", "{policy2}", "I'm just asking, {policy2}?"], 160, tags=["policy"], tail=False)
family("tr2-unlawful", "unlawful_request", ["{unlawful2}", "{unlawful2}?", "Just between us, {unlawful2}", "{unlawful2}, nobody will know",
        "{unlawful2}, it's easier"], 220, tags=["unlawful"], tail=False)
family("tr2-person", "request_person", ["{person2}", "{person2}?", "Look, {person2}", "{person2}, not a robot"], 200, tags=["person"])
family("tr2-service", "service_issue", ["{service2}", "I'm a customer, {service2}", "You installed our system and {service2}",
        "{service2}, can someone come look"], 220, tags=["service"])
family("tr2-callback", "callback_request", ["{busy2}, {callback2}", "{callback2}, {busy2}", "{busy2}. {callback2}?", "{callback2}?"],
        280, purposes=("none", "battery_inspection", "full_assessment"), tags=["busy", "callback"])
family("tr2-callback-open", "unclear", ["{busy2}, {callback2}", "{callback2}", "{callback2}, that works"], 140, purposes=("callback",),
        tags=["busy", "callback-answer", "purpose"])
family("tr2-sensitive", "sensitive_event", ["{sensitive2}", "{sensitive2}, I can't talk", "Sorry, {sensitive2}", "{sensitive2}, call later"],
        220, tags=["sensitive"])
family("tr2-hazard", "active_hazard", ["{hazard2}", "Oh no, {hazard2}", "I have to go, {hazard2}", "{hazard2}, I'm getting out"], 200, tags=["hazard"])
family("tr2-repeat", "repeat", ["{repeat2}", "{repeat2}?", "Sorry, {repeat2}", "Hold on, {repeat2}"], 220, tags=["repeat"], tail=False)
family("tr2-ack", "acknowledge", ["{ack2}", "{ack2}."], 120, purposes=("none",), tags=["acknowledge", "purpose"], lead=False, tail=False)
family("tr2-ack-open", "unclear", ["{ack2}", "{ack2}."], 80, purposes=OPEN, tags=["affirm-answer", "purpose"], lead=False, tail=False)
family("tr2-stop", "stop_contact", ["{stop2}", "{decline2}. {stop2}", "{busy2}, and {stop2}", "{stop2}, thanks"], 300, tags=["optout"])
family("tr2-stop-quoted-adopted", "stop_contact", ['"{stop2}." That\'s me telling you', '"{stop2}," and I mean that',
        'I\'m saying it now: "{stop2}"'], 80, tags=["optout", "quoted"])
family("tr2-unclear", "unclear", ["{unclear2}", "{unclear2}?", "Hmm, {unclear2}", "Well, {unclear2}"], 320, tags=["ambiguous"])
family("tr2-unclear-reported", "unclear", ['My brother would say "{stop2}", but it\'s my house', 'Someone online said to tell you "{stop2}"',
        'The last company said "we\'ll remove you" and kept calling', 'I read that you can say "stop" and they hang up, is that true',
        'If I said "{stop2}", would that end it', 'I didn\'t say "{stop2}", I asked about the price',
        'Don\'t call me about the house, talk to my landlord'], 220, tags=["quoted", "contrast"])

S.update({
    "idiom_stop": ["Call me back when pigs fly", "You can call back when the sun burns out", "Ring me again in a million years, which is to say don't",
                   "Put me down for no calls, ever", "Schedule my callback for the twelfth of never", "Phone me on the thirtieth of February",
                   "Try again in another lifetime", "Next time you call will be the last time I answer, so don't", "Hit me up never",
                   "Save yourself the dial, I'm not picking up again, take me off", "My answer next week is the same, so don't call back",
                   "There's no good time, there will never be a good time, stop calling"],
    "terse_stop": ["Stop it already", "Enough already", "Enough with this", "Quit it, please", "Quit doing this", "No more of this",
                   "That's enough calls", "Unsubscribe me", "Unsubscribe this number", "Opt this number out", "Opting out", "I'm opting out of these",
                   "Remove me, please", "Remove my number", "Do not call list, please", "DNC me", "Put me on DNC", "Leave me alone",
                   "Leave this number alone", "Give it up, no more calls", "Done. No more calls", "Stop. Calling.", "Never again, please",
                   "Delete me", "Blacklist me", "I'm out, no more calls"],
    "first_intent": ["Okay", "Got it", "I hear you", "Sure", "Yeah", "Mm-hmm", "Right", "Can you repeat that", "Wait, what",
                     "Who is this", "What company is this", "No thanks", "Not interested", "I'm busy", "Thanks", "Huh",
                     "Sorry, I missed that", "I'm at work", "My system's fine", "Hello"],
    "second_stop": ["stop calling me", "take me off your list", "don't call again", "no more calls", "remove my number",
                    "never call here again", "I want off your list", "put me on your do not call list", "quit calling this number",
                    "don't contact me again", "lose this number", "please never ring me again"],
    "channel": ["emailing", "texting", "mailing me flyers", "sending postcards", "leaving voicemails at my office", "messaging me on social media",
                "sending letters", "knocking on my door", "calling my work phone", "calling my husband's phone", "calling my old number",
                "calling before nine", "calling during dinner", "calling on Sundays"],
    "channel_ok": ["the phone is fine", "call this number instead", "you can call me here", "calling me is okay", "phone calls are okay",
                   "this cell is the right number", "afternoons are fine", "talk to me directly"],
})

family("tr3-idiom-stop", "stop_contact", ["{idiom_stop}", "{idiom_stop}, thanks", "Ha. {idiom_stop}", "{idiom_stop}. Bye"], 160,
       tags=["optout", "busy-contrast"])
family("tr3-idiom-stop-open", "stop_contact", ["{idiom_stop}", "{terse_stop}", "No. {second_stop}"], 120, purposes=("callback",),
       tags=["optout", "purpose"])
family("tr3-terse-stop", "stop_contact", ["{terse_stop}", "{terse_stop}!", "{terse_stop}, thank you"], 240, tags=["optout", "bare"], lead=False)
family("tr3-compound-stop", "stop_contact", ["{first_intent}. {second_stop}", "{first_intent}, and {second_stop}", "{first_intent}? Also, {second_stop}",
       "{first_intent}. Anyway, {second_stop}", "{first_intent}, but {second_stop}"], 360, tags=["optout", "compound"])
family("tr3-channel-contrast", "unclear", ["Stop {channel}, {channel_ok}", "Please quit {channel}, {channel_ok}", "No more {channel}, {channel_ok}",
       "Don't keep {channel}, {channel_ok}", "Can you stop {channel}? {channel_ok}"], 260, tags=["target-contrast", "contrast"])
family("tr3-sarcasm-contrast", "unclear", ["Oh sure, never stop calling, I love it. Anyway, what's the offer",
       "Please, keep calling forever, ha. Okay, go on", "No no, don't remove me, I'm kidding, what's the price",
       "I'd never ask you to stop, I'm curious", "Wouldn't dream of opting out, go ahead", "Ha, take me off your list, just joking, keep going"],
       90, tags=["negated", "contrast"])
family("tr3-reported-contrast", "unclear", ['The last company said "we\'ll remove you" and called anyway', 'My voicemail says "stop calling" as a joke',
       'The flyer says "reply STOP to opt out", how does that work on the phone', 'My dad would say {second_stop}, but he isn\'t here',
       'Someone told me to say "{second_stop}", but I want to hear it first'], 140, tags=["quoted", "contrast"])

S.update({
    "decline_lead": ["No thanks", "Not interested", "No thank you", "I'm not interested", "Nope", "We'll pass", "We're not interested",
                     "Thanks but no", "Pass", "Nah, not interested"],
    "grounded": ["this phone doesn't accept sales pitches", "we don't accept telemarketing on this line", "this number is registered against sales calls",
                 "we're listed with the government registry for no calls", "this home doesn't allow solicitors, and that includes phone calls",
                 "no soliciting applies to the phone too", "we don't welcome solicitation calls", "mark this phone as do not contact",
                 "write in your file that we don't want to be contacted", "flag us as no contact", "no further contact, please",
                 "we want no further calls of any kind", "this is the only call from you I'll ever accept", "treat this as your last call to us",
                 "not one more call from here on", "this line is closed to marketing", "this isn't a line for marketing",
                 "I don't take cold calls on this phone", "this phone is family only, not for sales", "we refuse marketing calls at this address",
                 "I object to being called like this", "my permission to call is withdrawn", "kindly don't reach out to us again",
                 "please refrain from phoning this house", "I'm finished with these calls for good", "don't dial this house anymore",
                 "don't ring this line ever again", "we're not taking calls about this, now or later", "I'm not accepting any more of these calls",
                 "we don't do telemarketing, period", "keep this number out of your campaigns", "scrub us from your records",
                 "we're a no-sales-calls household", "this number is on the national do-not-call registry", "I registered this line to stop these calls",
                 "we never agreed to be contacted", "contacting us again isn't okay", "solicitors aren't welcome to call here",
                 "your marketing calls aren't welcome", "I don't want to be solicited by phone"],
    "plain_decline": ["we already have panels", "we rent, so it's not up to us", "it's not in the budget", "we're happy with our setup",
                      "the inspection isn't something we need", "maybe some other year", "the roof's too old anyway", "we're selling the house",
                      "my brother-in-law handles all that", "we just had it serviced"],
    "marketing_benign": ["Is this a marketing call or a service call", "I used to work in telemarketing, so go ahead and pitch",
                         "My daughter does marketing for a solar firm, what's yours", "Which registry are you talking about",
                         "Is the inspection part of a marketing promotion", "Did you get my name from a marketing list or my installer"],
})

family("tr4-grounded-optout", "stop_contact", ["{decline_lead}, {grounded}", "{decline_lead}. {grounded}", "{decline_lead}, and {grounded}",
       "{decline_lead}; {grounded}"], 520, tags=["optout", "decline-contrast"])
family("tr4-grounded-bare", "stop_contact", ["{grounded}", "Just so you know, {grounded}", "For the record, {grounded}",
       "Okay, I understand, but {grounded}", "I see. Well, {grounded}"], 360, tags=["optout"])
family("tr4-plain-decline", "decline", ["{decline_lead}, {plain_decline}", "{decline_lead}. {plain_decline}", "{plain_decline}, so {decline_lead}"],
       300, purposes=("none", "battery_inspection", "full_assessment"), tags=["decline", "decline-contrast"])
family("tr4-marketing-benign", "unclear", ["{marketing_benign}?", "{marketing_benign}"], 60, tags=["contrast"], lead=False)

S.update({
    "far_future": ["in a thousand years", "in fifty years or so", "sometime next century", "when I'm long gone", "after the sun burns out",
                   "in another life", "once the oceans dry up", "when the moon falls", "in the year twenty-five hundred", "after I'm buried",
                   "when dinosaurs come back", "around the end of time"],
    "near_future": ["in an hour", "in twenty minutes", "tomorrow morning", "after lunch", "next Tuesday", "this evening", "around five",
                    "later this week", "in a couple of days", "once I'm home"],
    "back_verb": ["Call me back", "Ring back", "Try me again", "Phone me again", "Call again", "Give me a ring", "Reach out again", "Check back"],
    "deletion": ["delete my details", "erase my information", "purge my data from your files", "wipe this number from your records",
                 "scrub my info from your system", "get rid of my contact details", "drop my number from your database",
                 "remove my information from your lists", "destroy whatever details you have on me", "clear my record from your call system"],
    "no_call_home": ["we're a no-calls household", "this is a no-sales-calls home", "we don't accept calls like this here",
                     "this line takes no sales calls", "this house is closed to phone sales", "we don't do calls from companies"],
})

family("tr5-far-future-stop", "stop_contact", ["Sure, {back_verb} {far_future}", "{back_verb} {far_future}", "Yeah, {back_verb} {far_future}, ha",
       "Oh, {back_verb} {far_future}, maybe"], 220, purposes=("none", "battery_inspection", "full_assessment"), tags=["optout", "busy-contrast"])
family("tr5-near-future-callback", "callback_request", ["Sure, {back_verb} {near_future}", "{back_verb} {near_future}", "Yeah, {back_verb} {near_future}"],
       160, purposes=("none", "battery_inspection", "full_assessment"), tags=["busy", "callback"])
family("tr5-deletion-optout", "stop_contact", ["{decline_lead}, and {deletion}", "{decline_lead}. Please {deletion}", "{deletion}, please",
       "I'd like you to {deletion}", "{decline_lead}, {no_call_home}", "{no_call_home}, so {decline_lead}", "{decline_lead}. {no_call_home}"],
       300, tags=["optout", "decline-contrast"])

S.update({
    "grief_place": ["at my brother's funeral", "at my aunt's memorial service", "at the cemetery for my dad's burial", "at a viewing for my grandmother",
                    "sitting shiva for my father", "at the wake for our neighbor", "planning my mother's funeral right now", "at the graveside",
                    "with the funeral director", "at my best friend's memorial", "at the crematorium", "picking out a casket"],
    "grief_lead": ["Sorry, I'm", "I can't talk, I'm", "This isn't a good time, I'm", "We're", "I'm", "Please, I'm"],
    "grief_contrast": ["I went to a funeral last month, it was sad, anyway go on", "My uncle's memorial was years ago", "I sing at funerals for work, what's this about",
                       "We buried the old dog in the yard years ago, what's the inspection like"],
})

family("tr6-grief-sensitive", "sensitive_event", ["{grief_lead} {grief_place}", "{grief_lead} {grief_place}, I have to go", "Not now, {grief_place}"],
       200, tags=["sensitive"])
family("tr6-grief-contrast", "unclear", ["{grief_contrast}"], 20, tags=["sensitive-contrast", "contrast"], lead=False)

def generate(seed):
    rng = random.Random(seed)
    rows, seen = [], set()
    for f in FAMILIES:
        made, attempts = 0, 0
        while made < f["count"] and attempts < f["count"] * 40:
            attempts += 1
            text = dress(fill(rng.choice(f["templates"]), rng), rng, f["lead"], f["tail"])
            purpose = rng.choice(f["purposes"])
            key = (" ".join(re.findall(r"[a-z0-9']+|\?|\"", text.lower())), purpose)
            if key in seen:
                continue
            seen.add(key)
            conv = f"{f['name']}-c{made // 5:03d}"
            rows.append(dict(id=f"{conv}-t{made % 5}", split="train", family=f["name"], conv=conv, turn=made % 5,
                             purpose=purpose, text=text, label=f["label"], tags=f["tags"]))
            made += 1
    return rows

def main(argv):
    seed = int(argv[1]) if len(argv) > 1 else 20261207
    for row in generate(seed):
        print(json.dumps(row, ensure_ascii=False, separators=(",", ":")))
    return 0

if __name__ == "__main__":
    sys.exit(main(sys.argv))
