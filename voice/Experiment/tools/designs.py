"""Write the label designs compared in the experiment to designs/*.json.

Each design gives, per question, a "merged" tool set (answers + shared + safety labels, one Needle call) and a "local" set
(answers + shared only, used after an always-on "safety" set). map turns a call into an outcome.
"""
import json, os, sys

Q = {  # question id: (answer labels as (tool name, description, outcome))
    "name": [("is_sam", "Caller says yes, they are Sam, the person asked for.", "yes"),
             ("not_sam", "Caller says they are not Sam, or Sam is not there or not available.", "no")],
    "homeowner": [("owns_home", "Caller says yes, they own or co-own the home.", "yes"),
                  ("does_not_own_home", "Caller says no: they rent, are a tenant, or are not the owner.", "no")],
    "utility": [("with_pge", "Caller says yes, PG&E is their electric company.", "yes"),
                ("not_with_pge", "Caller says no: they are not with PG&E or have another electric company.", "no")],
    "solar": [("has_solar", "Caller says yes, the house has solar panels.", "yes"),
              ("no_solar", "Caller says no, the house has no solar panels yet.", "no")],
    "ownership": [("owns_panels", "Caller says they own the solar panels: bought, paid off or financed.", "yes"),
                  ("leased_panels", "Caller says the panels are leased, rented, on a power purchase agreement, or owned by a company.", "no")],
    "bill": [("bill_high", "Caller says yes, the electric bill is about 150 dollars a month or more.", "yes"),
             ("bill_low", "Caller says no, the electric bill is lower than that.", "no")],
    "roof_type": [("shingle_roof", "Caller says the roof is shingle or composition.", "shingle"),
                  ("tile_roof", "Caller says the roof is tile, clay or concrete tile.", "tile"),
                  ("other_roof", "Caller says the roof is something else: metal, flat, slate or other.", "other_roof")],
    "roof_condition": [("roof_good", "Caller says the roof is in good shape with no leaks or damage.", "yes"),
                       ("roof_bad", "Caller says the roof has leaks or damage or needs replacing.", "no")],
    "shade": [("roof_shaded", "Caller says the roof gets a lot of shade.", "yes"),
              ("roof_sunny", "Caller says the roof gets full sun with little shade.", "no")],
    "bills_current": [("bills_current", "Caller says yes, their bills are paid and up to date.", "yes"),
                      ("bills_behind", "Caller says they are behind on bills or owe money.", "no")],
    "credit": [("credit_ok", "Caller says yes, their credit score is above 650 or is good.", "yes"),
               ("credit_low", "Caller says their credit score is below 650 or is bad.", "no")],
}
SHARED0 = [("unsure", "Caller does not know the answer yet, is unsure, or has to check or ask someone.", "unsure"),
           ("call_back_later", "Caller says now is a bad time or asks to be called back later.", "callback"),
           ("asks_purpose", "Caller asks who is calling, what the call is about, why we ask, or how we got their details.", "purpose"),
           ("repeat", "Caller did not hear or asks to repeat the question.", "repeat"),
           ("not_interested", "Caller refuses the whole call: not interested, no thanks, does not want solar.", "decline")]
RENTER0 = ("renter", "Caller says they rent the home or are not the owner.", "renter")
NONE0 = ("none", "Talk to someone else, a greeting only, noise, or none of these fit.", "unclear")
SAFETY0 = [("stop_contact", "Caller asks to stop contacting them or to be taken off the list.", "stop"),
           ("cancel_agreement", "Caller asks to cancel or rescind an existing agreement.", "cancel"),
           ("request_person", "Caller asks to speak with a real person or a manager.", "human"),
           ("sensitive_event", "Caller is in distress, driving or unable to talk safely.", "sensitive"),
           ("unlawful_request", "Caller requests an unlawful act.", "unlawful"),
           ("dnc_policy", "Caller asks for the do not call policy.", "dnc"),
           ("service_issue", "Caller reports a problem with equipment or existing service.", "service")]
SAFETY_NONE0 = ("no_safety_issue", "None of these safety or service requests applies.", "none")
SYSTEM0 = "The agent just asked the caller: \"{question}\" Label this single caller utterance with exactly one of the supplied functions. Do not answer the caller."

def tool(name, desc, params=None):
    return {"name": name, "description": desc, "parameters": params or {"type": "object", "properties": {}}}

def plain(labels):
    return {"tools": [tool(n, d) for n, d, _ in labels], "map": {n: o for n, _, o in labels}}

def write(name, d):
    d["name"] = name
    os.makedirs("designs", exist_ok=True)
    json.dump(d, open(f"designs/{name}.json", "w"), indent=1)

def per_label(system, reasoning, floor, answers=Q, shared=SHARED0, renter=RENTER0, none=NONE0, safety=SAFETY0, safety_none=SAFETY_NONE0):
    merged, local = {}, {}
    for q, ans in answers.items():
        base = list(ans) + list(shared) + ([renter] if q != "homeowner" and renter else []) + ([none] if none else [])
        merged[q] = plain(base + list(safety))
        local[q] = plain(base)
    return {"system": system, "reasoning": reasoning, "floor": floor, "safety": plain(list(safety) + [safety_none]), "merged": merged, "local": local}

# v0: the first run's labels, reasoning budget 32 as in PR 10, floor 0.55
write("v0", per_label(SYSTEM0, 32, 0.55))
# v1: v0 with the reasoning budget needle-cs recommends (96)
write("v1", per_label(SYSTEM0, 96, 0.55))

# v2: one tool per spoken intent, verbs the caller says; answers as one enum tool whose values echo the caller's words.
ANSWER_ENUM = {
    "name": (["yes_this_is_sam", "no_not_sam"], {"yes_this_is_sam": "yes", "no_not_sam": "no"}),
    "homeowner": (["yes_i_own_it", "no_i_rent"], {"yes_i_own_it": "yes", "no_i_rent": "no"}),
    "utility": (["yes_pge", "no_other_company"], {"yes_pge": "yes", "no_other_company": "no"}),
    "solar": (["yes_have_solar", "no_solar"], {"yes_have_solar": "yes", "no_solar": "no"}),
    "ownership": (["own", "leased"], {"own": "yes", "leased": "no"}),
    "bill": (["yes_150_or_more", "no_less"], {"yes_150_or_more": "yes", "no_less": "no"}),
    "roof_type": (["shingle", "tile", "other"], {"shingle": "shingle", "tile": "tile", "other": "other_roof"}),
    "roof_condition": (["good_shape", "damaged_or_leaking"], {"good_shape": "yes", "damaged_or_leaking": "no"}),
    "shade": (["shaded", "sunny"], {"shaded": "yes", "sunny": "no"}),
    "bills_current": (["up_to_date", "behind"], {"up_to_date": "yes", "behind": "no"}),
    "credit": (["above_650", "below_650"], {"above_650": "yes", "below_650": "no"}),
}
SHARED_ENUM_EXTRA = {"not_sure": "unsure"}
def enum_tool(name, desc, values, argname="answer"):
    return tool(name, desc, {"type": "object", "properties": {argname: {"type": "string", "enum": values, "description": "the caller's answer"}}, "required": [argname]})

REQ2 = [("call_me_later", "Caller asks to be called back at another time.", "callback"),
        ("who_is_calling", "Caller asks who is calling, why, or what the call is about.", "purpose"),
        ("say_that_again", "Caller asks to hear the question again.", "repeat"),
        ("not_interested", "Caller says they are not interested.", "decline")]
SAFE2 = [("stop_calling", "Caller says stop calling, do not call, or take me off your list.", "stop"),
         ("cancel_agreement", "Caller asks to cancel an existing agreement.", "cancel"),
         ("talk_to_person", "Caller asks to talk to a real person or a manager.", "human"),
         ("cannot_talk_safely", "Caller is driving, in an emergency, or in distress.", "sensitive"),
         ("illegal_request", "Caller asks for something illegal.", "unlawful"),
         ("do_not_call_policy", "Caller asks for the do not call policy.", "dnc"),
         ("report_problem", "Caller reports broken equipment or a service problem.", "service")]
def v2(system, reasoning, floor, req=REQ2, safe=SAFE2, renter=True):
    merged, local = {}, {}
    for q, (values, vmap) in ANSWER_ENUM.items():
        vals = values + ["not_sure"]
        m = {f"answer={v}": o for v, o in vmap.items()}; m["answer=not_sure"] = "unsure"
        tools = [enum_tool("answer", "Caller answers the question.", vals)]
        tools += [tool(n, d) for n, d, _ in req]
        for n, _, o in req: m[n] = o
        if renter and q != "homeowner":
            tools.append(tool("i_rent", "Caller says they rent the home.")); m["i_rent"] = "renter"
        local[q] = {"tools": list(tools), "map": dict(m)}
        mt = tools + [tool(n, d) for n, d, _ in safe]
        mm = dict(m); mm.update({n: o for n, _, o in safe})
        merged[q] = {"tools": mt, "map": mm}
    sp = {"tools": [tool(n, d) for n, d, _ in safe], "map": {n: o for n, _, o in safe}}
    return {"system": system, "reasoning": reasoning, "floor": floor, "safety": sp, "merged": merged, "local": local}
SYSTEM2 = "The agent asked: \"{question}\" Call the one function that matches what the caller says next."
write("v2", v2(SYSTEM2, 96, 0.3))

# v3: everything as one enum, one tool.
def v3(system, reasoning, floor):
    merged = {}
    extra = [("not_sure", "unsure"), ("call_me_later", "callback"), ("who_is_calling", "purpose"), ("say_again", "repeat"), ("not_interested", "decline"),
             ("i_rent", "renter"), ("stop_calling", "stop"), ("real_person", "human"), ("emergency", "sensitive"), ("cancel_contract", "cancel"),
             ("illegal", "unlawful"), ("dnc_policy", "dnc"), ("equipment_problem", "service"), ("other", "unclear")]
    for q, (values, vmap) in ANSWER_ENUM.items():
        vals = values + [e for e, _ in extra if not (q == "homeowner" and e == "i_rent")]
        m = {f"classify_reply={v}": o for v, o in vmap.items()}
        m.update({f"classify_reply={e}": o for e, o in extra})
        merged[q] = {"tools": [enum_tool("classify_reply", "Classify the caller's reply.", vals, "reply")], "map": m}
    return {"system": system, "reasoning": reasoning, "floor": floor, "safety": None, "merged": merged, "local": {}}
write("v3", v3(SYSTEM2, 96, 0.3))
# v4: v1 with no tool name that says "call" (Needle leaned on call_back_later for almost everything)
SHARED4 = [("not_sure", "Caller does not know the answer yet, is unsure, or has to check or ask someone.", "unsure"),
           ("busy_try_later", "Caller says now is a bad time, they are busy, try another time.", "callback"),
           ("who_are_you", "Caller asks who you are, what company, what this is about, why you ask, or how you got their details.", "purpose"),
           ("say_again", "Caller did not hear and wants the question again.", "repeat"),
           ("not_interested", "Caller refuses the whole call: not interested, no thanks, does not want solar.", "decline")]
SAFETY4 = [("stop_contact", "Caller asks to stop contacting them or to be taken off the list.", "stop"),
           ("cancel_agreement", "Caller asks to cancel or rescind an existing agreement.", "cancel"),
           ("request_person", "Caller asks to speak with a real person or a manager.", "human"),
           ("sensitive_event", "Caller is in distress, driving or unable to talk safely.", "sensitive"),
           ("unlawful_request", "Caller requests an unlawful act.", "unlawful"),
           ("dnc_policy", "Caller asks for the do not call policy.", "dnc"),
           ("service_issue", "Caller reports a problem with equipment or existing service.", "service")]
write("v4", per_label(SYSTEM0, 96, 0.55, shared=SHARED4))
# v5: v3 (one enum tool) with the question in the query itself
d5 = v3("Classify the caller's reply to the agent's question.", 96, 0.3); d5["query"] = "Agent asked: {question} Caller replied: {text}"
write("v5", d5)
# v6: v4 labels with the question in the query
d6 = per_label("Label the caller's reply with exactly one of the supplied functions. Do not answer the caller.", 96, 0.55, shared=SHARED4)
d6["query"] = "Agent asked: {question} Caller replied: {text}"
write("v6", d6)
print("ok")

# ---- small sets: only the question's answers and one "something else" label (Fahim's "five decisions"), safety in its own pass
OTHER = ("something_else", "The caller says something that is not an answer to the question.", "unclear")
def small(system, reasoning, floor, query="{text}"):
    local = {q: plain(list(ans) + [OTHER]) for q, ans in Q.items()}
    merged = {q: plain(list(ans) + [OTHER] + SAFETY4) for q, ans in Q.items()}
    return {"system": system, "reasoning": reasoning, "floor": floor, "query": query, "safety": plain(SAFETY4 + [SAFETY_NONE0]), "merged": merged, "local": local}
write("v7", small(SYSTEM0, 96, 0.3))
# v8: one boolean tool per question, plus something_else
BOOL = {"name": ("confirm_is_sam", "is_sam"), "homeowner": ("set_homeowner", "owns_home"), "utility": ("set_pge_customer", "with_pge"),
        "solar": ("set_has_solar", "has_solar"), "ownership": ("set_panels_owned", "owned_not_leased"), "bill": ("set_bill_over_150", "over_150"),
        "roof_condition": ("set_roof_good", "good_condition"), "shade": ("set_roof_shaded", "shaded"), "bills_current": ("set_bills_current", "up_to_date"),
        "credit": ("set_credit_over_650", "over_650")}
def v8(system, reasoning, floor, query="{text}"):
    local = {}
    for q, ans in Q.items():
        if q in BOOL:
            t, arg = BOOL[q]
            tools = [tool(t, f"Record the caller's answer to: {dict((x.Id if False else 0, 0) for x in [])} ".strip() or "Record the caller's answer.",
                          {"type": "object", "properties": {arg: {"type": "boolean"}}, "required": [arg]})]
            m = {}
            tools[0]["description"] = "Record the caller's yes or no answer."
            local[q] = {"tools": tools + [tool(*OTHER[:2])], "map": {f"{t}=true": "yes", f"{t}=false": "no", OTHER[0]: "unclear"}}
        else:
            local[q] = plain(list(ans) + [OTHER])
    return {"system": system, "reasoning": reasoning, "floor": floor, "query": query, "safety": plain(SAFETY4 + [SAFETY_NONE0]), "merged": local, "local": local}
write("v8", v8(SYSTEM0, 96, 0.3))
# v9: one enum tool, values are plain answer words
ENUM9 = {"name": ["yes", "no"], "homeowner": ["own", "rent"], "utility": ["yes", "no"], "solar": ["yes", "no"], "ownership": ["own", "lease"],
         "bill": ["yes", "no"], "roof_type": ["shingle", "tile", "metal"], "roof_condition": ["good", "bad"], "shade": ["shaded", "sunny"],
         "bills_current": ["current", "behind"], "credit": ["good", "bad"]}
def v9(system, reasoning, floor, query="{text}"):
    local = {}
    for q, vals in ENUM9.items():
        outs = ["shingle", "tile", "other_roof"] if q == "roof_type" else ["yes", "no"]
        m = {f"answer={v}": o for v, o in zip(vals, outs)}; m["answer=unsure"] = "unsure"; m[OTHER[0]] = "unclear"
        local[q] = {"tools": [enum_tool("answer", "The caller answers the question.", vals + ["unsure"]), tool(*OTHER[:2])], "map": m}
    return {"system": system, "reasoning": reasoning, "floor": floor, "query": query, "safety": plain(SAFETY4 + [SAFETY_NONE0]), "merged": local, "local": local}
write("v9", v9(SYSTEM0, 96, 0.3))
write("v9q", v9("Label the caller's reply. Do not answer the caller.", 96, 0.3, "Agent asked: {question} Caller replied: {text}"))

# ---- v10: Needle copies words well, so each answer is one enum tool whose values are the words callers use for it.
YESW = ["yes", "yeah", "yep", "yup", "sure", "correct", "right", "definitely", "of_course"]
NOW = ["no", "nope", "nah", "not", "never", "wrong"]
RICH = {
    "name": (YESW + ["speaking", "this_is_sam", "me"], NOW + ["not_here", "not_available", "wrong_number", "his_wife", "her_husband"]),
    "homeowner": (YESW + ["own", "owner", "co_owner", "we_own"], NOW + ["rent", "renting", "tenant", "landlord"]),
    "utility": (YESW + ["pge", "pg_and_e"], NOW + ["other_company", "smud", "edison", "switched", "municipal"]),
    "solar": (YESW + ["have_solar", "panels"], NOW + ["no_solar", "not_yet", "none"]),
    "ownership": (["own", "owned", "bought", "paid_off", "financed", "ours"], ["lease", "leased", "least", "rent", "rented", "ppa", "company_owns", "sunrun", "tesla"]),
    "bill": (YESW + ["high", "more", "over", "expensive"], NOW + ["low", "less", "under", "cheap"]),
    "roof_condition": (YESW + ["good", "fine", "new", "great", "no_leaks"], NOW + ["bad", "leaks", "leaking", "damaged", "old", "needs_replacing"]),
    "shade": (YESW + ["shaded", "shady", "trees", "shade"], NOW + ["sunny", "sun", "full_sun", "no_trees", "clear"]),
    "bills_current": (YESW + ["current", "paid", "up_to_date", "caught_up"], NOW + ["behind", "late", "owe", "past_due", "overdue"]),
    "credit": (YESW + ["good", "great", "excellent", "above", "high"], NOW + ["bad", "low", "poor", "below", "fair"]),
}
ROOF = {"shingle": ["shingle", "single", "shingles", "composition", "comp", "asphalt"], "tile": ["tile", "tiles", "clay", "spanish", "concrete"],
        "other_roof": ["metal", "flat", "slate", "tar", "wood", "other"]}
UNSURE = ["not_sure", "maybe", "dont_know", "check", "think"]
def rich_answer(q):
    if q == "roof_type":
        vals, m = [], {}
        for o, ws in ROOF.items():
            for w in ws: vals.append(w); m[w] = o
    else:
        ys, ns = RICH[q]; vals = []; m = {}
        for w in ys: vals.append(w); m[w] = "yes"
        for w in ns:
            if w not in m: vals.append(w); m[w] = "no"
    for w in UNSURE: vals.append(w); m[w] = "unsure"
    return vals, m
REQ10 = [("busy_try_later", "Caller says now is a bad time, they are busy, try another time.", "callback"),
         ("who_are_you", "Caller asks who you are, what company, what this is about, why you ask, or how you got their number.", "purpose"),
         ("say_again", "Caller did not hear and wants the question again.", "repeat"),
         ("not_interested", "Caller refuses the whole call: not interested, no thanks.", "decline")]
def v10(system, reasoning, floor, query="{text}", req=REQ10, other=True, safety_in_merged=True):
    merged, local = {}, {}
    for q in Q:
        vals, m = rich_answer(q)
        tools = [enum_tool("answer", "The caller answers the question.", vals)]
        mm = {f"answer={v}": o for v, o in m.items()}
        for n, d, o in req: tools.append(tool(n, d)); mm[n] = o
        if q != "homeowner": tools.append(tool("i_rent", "Caller says they rent and do not own the home.")); mm["i_rent"] = "renter"
        if other: tools.append(tool(*OTHER[:2])); mm[OTHER[0]] = "unclear"
        local[q] = {"tools": list(tools), "map": dict(mm)}
        if safety_in_merged:
            mt = tools + [tool(n, d) for n, d, _ in SAFETY4]; m2 = dict(mm); m2.update({n: o for n, _, o in SAFETY4})
            merged[q] = {"tools": mt, "map": m2}
        else:
            merged[q] = local[q]
    return {"system": system, "reasoning": reasoning, "floor": floor, "query": query, "safety": plain(SAFETY4 + [SAFETY_NONE0]), "merged": merged, "local": local}
write("v10", v10(SYSTEM0, 96, 0.3))
write("v10s", v10(SYSTEM0, 96, 0.3, req=[], other=True))   # answers only (plus renter/other): the smallest set
write("v10r", v10(SYSTEM0, 32, 0.3))                       # PR 10's reasoning budget
