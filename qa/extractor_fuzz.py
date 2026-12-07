import argparse
from collections import Counter, defaultdict
from datetime import date, timedelta
import hashlib
import json
from pathlib import Path
import random
import subprocess
import sys

SEED = 0x57E4
HERE = Path(__file__).resolve().parent
FROZEN = HERE / "extractor-fuzz" / "cases.jsonl"
RUNNER = HERE / "extractor-fuzz" / "ExtractorFuzz.csproj"
MONDAY = date(2026, 12, 7)
FRIDAY = date(2026, 12, 11)
NEW_YEAR_EVE = date(2026, 12, 31)
DAYS = ("monday", "tuesday", "wednesday", "thursday", "friday", "saturday", "sunday")
SHORT = {"monday": "mon", "tuesday": "tues", "wednesday": "wed", "thursday": "thurs",
         "friday": "fri", "saturday": "sat", "sunday": "sun"}
NUMBER_WORDS = ("zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten",
                "eleven", "twelve")
ORDINALS = {1: "first", 2: "second", 3: "third", 4: "fourth", 5: "fifth", 6: "sixth", 7: "seventh",
            8: "eighth", 9: "ninth", 10: "tenth", 11: "eleventh", 12: "twelfth", 13: "thirteenth",
            14: "fourteenth", 15: "fifteenth", 16: "sixteenth", 17: "seventeenth", 18: "eighteenth",
            19: "nineteenth", 20: "twentieth", 21: "twenty first", 22: "twenty second", 23: "twenty third",
            24: "twenty fourth", 25: "twenty fifth", 26: "twenty sixth", 27: "twenty seventh",
            28: "twenty eighth", 29: "twenty ninth", 30: "thirtieth", 31: "thirty first"}
MONTHS = ("january", "february", "march", "april", "may", "june", "july", "august", "september",
          "october", "november", "december")
MONTH_SHORT = ("jan", "feb", "mar", "apr", "may", "jun", "jul", "aug", "sep", "oct", "nov", "dec")
FIELDS = ("dates", "time", "ev", "rooms")


def upcoming(local, day):
    target = DAYS.index(day)
    delta = (target - local.weekday()) % 7
    return None if delta == 0 else (local + timedelta(days=delta)).isoformat()


def cardinal(n):
    tens = ("", "", "twenty", "thirty")
    return NUMBER_WORDS[n] if n <= 12 else {13: "thirteen", 14: "fourteen", 15: "fifteen", 16: "sixteen",
        17: "seventeen", 18: "eighteen", 19: "nineteen"}.get(n) or (tens[n // 10] + ("" if n % 10 == 0 else " " + NUMBER_WORDS[n % 10]))


def suffix(n):
    return "th" if 10 <= n % 100 <= 20 else {1: "st", 2: "nd", 3: "rd"}.get(n % 10, "th")


def base(lane, family, text, *, local=MONDAY, context="question", dates=None, time=None, ev=None,
         rooms=None, urgent=None, stop=False, callback=None, transforms=None):
    return dict(lane=lane, family=family, text=text, callerDate=local.isoformat(), context=context,
                truth=dict(dates=dates, time=time, ev=ev, rooms=rooms, urgent=urgent, stop=stop),
                callback=callback, transforms=transforms)


def date_bases():
    out = []
    for day in DAYS:
        want = upcoming(MONDAY, day)
        truth = None if want is None else [want]
        for text in (day, day + ".", day.capitalize() + ".", day.upper(), day + "?"):
            out.append(base("date", "date.weekday-plain", text, dates=truth))
        for text in (f"um, {day}", f"uh {day}", f"{day}, please", f"{day} please", f"on {day}",
                     f"{day} works", f"{day} works for me", f"{day} is good", f"{day}'s good", f"{day} is fine",
                     f"{day}'s fine", f"{day} would be great", f"how about {day}", f"what about {day}",
                     f"let's do {day}", f"lets do {day}", f"let's say {day}", f"i'd prefer {day}",
                     f"i prefer {day}", f"this {day}", f"this coming {day}", f"yeah {day}", f"yes, {day}",
                     f"okay, {day}", f"{day} {day}", f"{day}, {day}", f"um {day} please",
                     f"i'd say {day}", f"{day} would work", f"{day} is best"):
            out.append(base("date", "date.weekday-filler", text, dates=truth))
        out.append(base("date", "date.weekday-abbrev", SHORT[day], dates=truth))
        out.append(base("date", "date.weekday-abbrev", SHORT[day] + ".", dates=truth))
        for text in (f"next {day}", f"{day} next week", f"a week from {day}", f"not this {day}, the next one",
                     f"{day} after next", f"the following {day}"):
            out.append(base("date", "date.relative", text, dates=None))
        for text in (f"not {day}", f"{day} doesn't work", f"{day} does not work", f"{day}'s bad",
                     f"{day} is bad", f"i can't do {day}", f"i cannot do {day}", f"anything but {day}",
                     f"any day except {day}", f"{day} won't work for me", f"{day} is no good",
                     f"no, not {day}", f"definitely not {day}", f"{day} is out", f"not on {day}",
                     f"i'm busy {day}", f"i work {day}", f"{day}s are bad", f"never on {day}"):
            out.append(base("date", "date.negative", text, dates=None))
        for text in (f"maybe {day}", f"probably {day}", f"{day} maybe", f"{day} i guess", f"if {day} works",
                     f"{day} if you have it", f"i might do {day}", f"possibly {day}", f"{day}, i think",
                     f"i don't know, {day}?", f"would {day} work", f"is {day} open", f"do you have {day}",
                     f"{day} or whenever", f"{day} or any day"):
            out.append(base("date", "date.hedged", text, dates=None))
    out.append(base("date", "date.relative", "tomorrow", dates=[(MONDAY + timedelta(days=1)).isoformat()]))
    out.append(base("date", "date.relative", "the day after tomorrow", dates=[(MONDAY + timedelta(days=2)).isoformat()]))
    out.append(base("date", "date.relative", "today", dates=[MONDAY.isoformat()]))
    out.append(base("date", "date.relative", "sometime next week", dates=None))
    out.append(base("date", "date.relative", "this weekend", dates=None))
    out.append(base("date", "date.relative", "later this week", dates=None))
    pairs = (("thursday", "friday"), ("friday", "saturday"), ("tuesday", "wednesday"), ("saturday", "sunday"))
    for a, b in pairs:
        da, db = upcoming(MONDAY, a), upcoming(MONDAY, b)
        for text, truth, sensitive in (
                (f"{a}, no, {b}", [db], True), (f"{a}, i mean {b}", [db], False), (f"{a} i mean {b}", [db], False),
                (f"{a}, actually {b}", [db], False), (f"{a}... actually, {b}", [db], False),
                (f"{a}, sorry, {b}", [db], True), (f"{a} no wait {b}", [db], False), (f"{a}, no wait, {b}", [db], False),
                (f"{a}. no. {b}", [db], True), (f"{a}, or rather {b}", [db], False), (f"make that {b}", [db], False),
                (f"not {a}, {b}", [db], True), (f"{a}, no, sorry, {b}", [db], True),
                (f"{a} no {b}", None, False), (f"{a} {b}", None, False), (f"{a}, {b}", None, True),
                (f"{a}, no, {b}, no, {a}", [da], True),
                (f"{a} or {b}", [da, db], False), (f"either {a} or {b}", [da, db], False),
                (f"{a} or {b} works", [da, db], False),
                (f"{a}, {b}, whatever", None, False), (f"{a} or maybe {b}", None, False)):
            family = "date.options" if " or " in text and truth and len(truth) == 2 else "date.correction"
            out.append(base("date", family, text, dates=truth, transforms="no-strip" if sensitive else None))
    for month, day in ((12, 24), (12, 11), (12, 31), (1, 5), (12, 9)):
        local = MONDAY
        year = local.year if (month, day) >= (local.month, local.day) else local.year + 1
        want = date(year, month, day).isoformat()
        name, short = MONTHS[month - 1], MONTH_SHORT[month - 1]
        for text in (f"{month}/{day}", f"{month}/{day}/{year}", f"{name} {day}", f"{name} {day}{suffix(day)}",
                     f"{name} {ORDINALS[day]}", f"{name} {ORDINALS[day].replace(' ', '-')}", f"{name} the {ORDINALS[day]}",
                     f"{name} the {day}{suffix(day)}", f"the {ORDINALS[day]} of {name}", f"{day}{suffix(day)} of {name}",
                     f"{short}. {day}{suffix(day)}", f"{short} {day}", f"{name.capitalize()} {day}{suffix(day)}.",
                     f"um, {name} {ORDINALS[day]}", f"on {name} {day}{suffix(day)}", f"{name} {day}{suffix(day)} please"):
            out.append(base("date", "date.numeric" if "/" in text else "date.monthname", text, dates=[want]))
        if (month, day) != (12, 9):
            for text in (f"{month} {day}", f"{cardinal(month)} {cardinal(day)}",
                         f"{month}-{day}", f"{month}.{day}"):
                out.append(base("date", "date.numeric", text, dates=None, transforms="no-strip"))
    for day in (24, 11, 9, 31, 5, 7):
        want = MONDAY.replace(day=day) if day >= MONDAY.day else date(2027, 1, day)
        for text in (f"the {ORDINALS[day]}", f"the {day}{suffix(day)}", f"on the {day}{suffix(day)}",
                     f"the {ORDINALS[day].replace(' ', '-')}"):
            out.append(base("date", "date.ordinal-only", text, dates=[want.isoformat()]))
    for text, truth in (("friday the eleventh", ["2026-12-11"]), ("friday the 11th", ["2026-12-11"]),
                        ("friday, december 11th", ["2026-12-11"]), ("friday december eleventh", ["2026-12-11"]),
                        ("thursday the twenty fourth", ["2026-12-24"]), ("friday the twelfth", None),
                        ("friday december 12th", None), ("monday the 14th", ["2026-12-14"]),
                        ("thursday, the 24th", ["2026-12-24"]), ("wednesday the 24th", None)):
        out.append(base("date", "date.weekday+date", text, dates=truth))
    for text in ("december 3rd", "november 30th", "12/1", "december 6th", "the 2nd of december",
                 "february 30th", "december 32nd", "13/24", "0/5", "april 31st"):
        out.append(base("date", "date.past-or-invalid", text, dates=None))
    for text, truth in (("january fifth", ["2027-01-05"]), ("1/5", ["2027-01-05"]), ("the 2nd", ["2027-01-02"]),
                        ("december 31st", [NEW_YEAR_EVE.isoformat()]), ("friday", ["2027-01-01"]),
                        ("thursday", None), ("december 30th", None)):
        out.append(base("date", "date.year-boundary", text, local=NEW_YEAR_EVE, dates=truth))
    for text in ("friday", "friday.", "this friday", "um, friday", "friday works", "fri", "december 11th", "the 11th"):
        truth = [FRIDAY.isoformat()] if any(x in text for x in ("december", "11th")) else None
        out.append(base("date", "date.same-day", text, local=FRIDAY, dates=truth))
    for text, truth in (("I need an appointment on Friday.", ["2026-12-11"]),
                        ("i need an appointment on friday", ["2026-12-11"]),
                        ("um, i need an appointment on friday", ["2026-12-11"]),
                        ("I'd like an appointment on Thursday", ["2026-12-10"]),
                        ("can i get an appointment friday", ["2026-12-11"]),
                        ("i need an appointment on december 11th", ["2026-12-11"]),
                        ("friday", None), ("december 11th", None), ("thursday or friday", None),
                        ("I don't need an appointment on Friday", None),
                        ("I need an appointment on friday, no, saturday", ["2026-12-12"])):
        out.append(base("date", "date.no-context", text, context="none", dates=truth,
                        transforms="no-strip" if ", no," in text else None))
    return out


def time_bases():
    out = []
    for text, truth in (("3pm", "15:00"), ("3 pm", "15:00"), ("3 PM", "15:00"), ("3:00 pm", "15:00"),
                        ("3:00pm", "15:00"), ("15:00", "15:00"), ("3 p.m.", "15:00"), ("3p.m.", "15:00"),
                        ("at 3pm", "15:00"), ("at 3 p.m.", "15:00"), ("10am", "10:00"), ("10 a.m.", "10:00"),
                        ("9:30 am", "09:30"), ("9:30am", "09:30"), ("at 15:00", "15:00"), ("11 AM", "11:00"),
                        ("4:45 p.m.", "16:45"), ("12 pm", "12:00"), ("12:30 pm", "12:30"), ("12 am", "00:00")):
        out.append(base("time", "time.digits", text, time=truth))
    for text, truth in (("three pm", "15:00"), ("three p.m.", "15:00"), ("three in the afternoon", "15:00"),
                        ("ten am", "10:00"), ("ten a.m.", "10:00"), ("ten in the morning", "10:00"),
                        ("three thirty pm", "15:30"), ("three thirty p.m.", "15:30"), ("nine thirty am", "09:30"),
                        ("four forty five pm", "16:45"), ("noon", "12:00"), ("twelve noon", "12:00"),
                        ("at noon", "12:00"), ("eleven a.m.", "11:00"), ("at three p.m.", "15:00"),
                        ("three o'clock", None), ("at three", None), ("three", None), ("half past three", None),
                        ("around three", None), ("three-ish", None), ("in the afternoon", None),
                        ("quarter to four", None), ("three fifteen", None), ("3:00", None), ("3", None),
                        ("at 3", None), ("3 o'clock", None)):
        out.append(base("time", "time.words" if not text[0].isdigit() and "3" not in text else "time.ambiguous", text, time=truth))
    for text, truth in (("um, 3 pm", "15:00"), ("uh at three p.m.", "15:00"), ("3pm please", "15:00"),
                        ("3 pm works", "15:00"), ("3 pm is fine", "15:00"), ("3pm is good", "15:00"),
                        ("how about 3 pm", "15:00"), ("let's do 3pm", "15:00"), ("yeah, 3 pm", "15:00"),
                        ("3 pm, 3 pm", "15:00"), ("10 am works for me", "10:00")):
        out.append(base("time", "time.filler", text, time=truth))
    for text in ("not 3pm", "maybe 3pm", "anything but 3 pm", "3pm doesn't work", "after 3pm", "before 3 pm",
                 "around 3pm", "3 or 4 pm", "3pm or 4pm", "between 3 and 4 pm", "no later than 3pm",
                 "3pm won't work", "i can't do 3 pm", "3pm is bad", "do not call me at 3 pm", "if 3pm works",
                 "3 pm i guess", "probably 3 pm", "3pm-ish", "not at 3 pm"):
        out.append(base("time", "time.negative", text, time=None))
    for text, truth, sensitive in (("3pm, no, 4pm", "16:00", True), ("3 pm, i mean 4 pm", "16:00", False),
                                   ("3pm, actually 4pm", "16:00", False), ("3 pm no wait 4 pm", "16:00", False),
                                   ("3pm no 4pm", None, False), ("3 pm 4 pm", None, False)):
        out.append(base("time", "time.correction", text, time=truth, transforms="no-strip" if sensitive else None))
    for text, d, t in (("friday at three", ["2026-12-11"], None), ("friday at 3pm", ["2026-12-11"], "15:00"),
                       ("on friday at three p.m.", ["2026-12-11"], "15:00"), ("friday 3 pm", ["2026-12-11"], "15:00"),
                       ("thursday at 10 am", ["2026-12-10"], "10:00"), ("friday morning", ["2026-12-11"], None),
                       ("friday afternoon", ["2026-12-11"], None), ("3pm on friday", ["2026-12-11"], "15:00"),
                       ("december 11th at 3 pm", ["2026-12-11"], "15:00"), ("friday, 3pm, no, 4pm", ["2026-12-11"], "16:00"),
                       ("not friday at 3pm", None, None), ("friday at 3pm doesn't work", None, None)):
        out.append(base("datetime", "datetime.combined", text, dates=d, time=t, transforms="no-strip"))
    return out


def inquiry_bases():
    out = []
    add = lambda family, text, ev=None, rooms=None, transforms=None: out.append(
        base("inquiry", family, text, ev=ev, rooms=rooms, transforms=transforms))
    for n in (1, 2, 3, 4):
        w = NUMBER_WORDS[n]
        s = "" if n == 1 else "s"
        for text in (f"we have {w} EV{s}", f"we have {n} EV{s}", f"We have {n} ev{s}.", f"we have {w} ev{s}",
                     f"I have {w} electric car{s}", f"we own {w} electric vehicle{s}", f"WE HAVE {w.upper()} EV{s.upper()}"):
            add("inquiry.words-digits", text, ev=n)
        for text in (f"we have {w} e.v.{s}", f"we have {w} E.V.{s}", f"we have {w} E.V.'s" if n > 1 else f"we have {w} E.V.",
                     f"we have {w} EV's" if n > 1 else f"we have {w} E V", f"we have {w} e v{s}",
                     f"we have {w} evs" if n > 1 else f"we have {w} ev", f"we have {n} E.V.s" if n > 1 else f"we have {n} E.V."):
            add("inquiry.asr-spelling", text, ev=n)
    for text, ev in (("we have an EV", 1), ("we have an electric car", 1), ("I have a tesla", None),
                     ("we have two teslas and a leaf", None), ("we have a couple of electric cars", None),
                     ("we have a few EVs", None), ("we have a couple EVs", None), ("we have several EVs", None),
                     ("we have like two EVs", 2), ("we have about two EVs", None), ("we have two hybrids", None),
                     ("we have two plug-in hybrids", None), ("we have two cars, one is electric", None),
                     ("we have twenty EVs", 20), ("we have a dozen EVs", None)):
        add("inquiry.vague-or-brand", text, ev=ev)
    for text, ev in (("um, we have, uh, two EVs", 2), ("we have uh two EVs", 2), ("so we've got two EVs", 2),
                     ("yeah we got two evs", 2), ("we've got two electric cars", 2), ("I've got one EV", 1),
                     ("we, we have two EVs", 2), ("we have two two EVs", 2), ("uh, yeah, we have two EVs", 2),
                     ("we currently have two EVs", 2), ("right now we have two EVs", 2), ("we have two EVs right now", 2),
                     ("we do have two EVs", 2), ("we have got two EVs", 2), ("we own two EVs actually", 2)):
        add("inquiry.filler", text, ev=ev)
    for text, ev, rooms in (("we have two EVs and a third garage", 2, None), ("we have two EVs and five rooms", 2, 5),
                            ("we have two EVs, five rooms, and a second garage", 2, 5),
                            ("we have one EV, maybe two next year", 1, None),
                            ("we have one EV and we're getting another next year", 1, None),
                            ("we have two kids and two EVs", 2, None), ("we have two EVs and two kids", 2, None),
                            ("we have 2 EVs and 12 rooms", 2, 12), ("we have three kids, two EVs", 2, None),
                            ("our house has five rooms and we have two EVs", 2, 5),
                            ("we have two EVs and the house has eight rooms", 2, 8),
                            ("two EVs, five rooms", None, None), ("we have two dogs and an EV", 1, None),
                            ("we have two EVs plus a second garage", 2, None),
                            ("we have two EVs but only one charger", 2, None),
                            ("we have two EVs, one of them is new", 2, None),
                            ("we have two EVs and one gas car", 2, None),
                            ("we have one gas car and two EVs", 2, None),
                            ("we have two EVs. my brother has three EVs.", 2, None),
                            ("we have two EVs and want a third", 2, None)):
        add("inquiry.compound", text, ev=ev, rooms=rooms)
    for text, ev, sensitive in (("we have two EVs, no, three EVs", 3, True), ("we have two EVs, no, three", 3, True),
                                ("we have two EVs, I mean three", 3, False), ("we have two EVs, sorry, three EVs", 3, True),
                                ("we have two EVs no three EVs", None, False), ("we have two EVs. wait, three.", 3, True),
                                ("we have three EVs, actually two", 2, False), ("we have two, no, three EVs", 3, True),
                                ("we have two EVs, actually three", 3, False), ("we have two EVs, actually no, one", 1, True),
                                ("we have two EVs. No, just one.", 1, True), ("we have two EVs, i mean, three EVs", 3, False),
                                ("we have two EVs, or rather three", 3, False), ("we have two EVs, make that three", 3, False),
                                ("we have two EVs, no wait, three EVs", 3, False), ("we have two EVs, uh, three EVs", None, False),
                                ("we have two EVs, three EVs", None, False), ("we have two EVs, no, three EVs, no, two", 2, True),
                                ("we have two EVs, no, five rooms", None, True)):
        add("inquiry.correction", text, ev=ev, rooms=None,
            transforms="no-strip" if sensitive else None)
    for text in ("we don't have an EV", "we don't have two EVs", "we do not have two EVs", "we have no EVs yet",
                 "we never had an EV", "we don't own two EVs", "it's not like we have two EVs",
                 "not that we have two EVs", "we have two EVs? no.", "we don't have two EVs, we have none",
                 "we have two EVs, not", "nobody here has two EVs"):
        add("inquiry.negation", text, ev=None, transforms="no-strip")
    for text in ("if we got an EV", "if we had two EVs", "if we get two EVs", "we might get two EVs",
                 "we're thinking about two EVs", "we're thinking about getting two EVs", "we used to have two EVs",
                 "we had two EVs", "we sold our two EVs", "my neighbor has two EVs", "my neighbors have two EVs",
                 "we will have two EVs next year", "we'll have two EVs", "we're getting two EVs", "we have two EVs on order",
                 "suppose we have two EVs", "what if we have two EVs", "say we have two EVs", "we would have two EVs",
                 "we plan to have two EVs", "we want two EVs", "we hope to have two EVs", "eventually we have two EVs",
                 "when we have two EVs", "once we have two EVs", "in case we have two EVs",
                 "they said we have two EVs", "my wife says we have two EVs"):
        add("inquiry.hypothetical", text, ev=None)
    for text in ("we have two or three EVs", "we have two EVs and three EVs", "we have two, maybe three EVs",
                 "we have two EVs. our house has three EVs.", "we have two to three EVs", "we have 2-3 EVs",
                 "we have two EVs or three", "we have two EVs, maybe three", "we have two EVs, possibly three",
                 "we have two EVs, if not three", "we have at least two EVs", "we have two or so EVs",
                 "we have two-ish EVs", "we have more than two EVs", "we have up to three EVs"):
        add("inquiry.conflict", text, ev=None)
    for text in ("we have to EVs", "we have too EVs", "we have tow EVs", "we have for EVs", "we have won EV",
                 "we have ate rooms", "we have to evs and for rooms", "we have tree EVs", "we have to electric cars"):
        add("inquiry.homophone", text, ev=None, rooms=None)
    for n in (3, 5, 8, 12):
        w = NUMBER_WORDS[n]
        for text in (f"our house has {w} rooms", f"we have {n} rooms", f"my home has {w} rooms", f"we have {w} rooms, um, total"):
            add("inquiry.rooms", text, rooms=n)
    for text in ("we have five bedrooms", "we have a five bedroom house", "it's a five room house", "we have five rooms upstairs and three downstairs",
                 "we have five or six rooms", "we have five rooms, no, six rooms"):
        add("inquiry.rooms", text, rooms=6 if text.endswith("no, six rooms") else None, transforms="no-strip")
    return out


def hazard_bases():
    out = []
    for text in ("my garage is on fire", "there is a fire in my garage", "there's smoke coming from the inverter",
                 "theres smoke coming from the inverter", "there is smoke in the garage", "i smell smoke",
                 "i can smell smoke", "i see flames", "the battery is smoking right now", "our panels are burning",
                 "the smoke alarm is going off", "my house is on fire", "uh, my garage is on fire",
                 "um the battery is smoking", "MY HOUSE IS ON FIRE", "the garage's on fire", "the inverter's smoking",
                 "the battery's on fire", "theres a fire in the garage", "there's flames on the roof",
                 "my panels are on fire stop calling", "stop calling me my garage is on fire",
                 "we have two EVs and the garage is on fire", "friday, but my garage is on fire right now",
                 "i think i smell smoke", "the smoke alarms going off", "my roof is on fire",
                 "the charger is smoking", "my battery is burning", "there is smoke coming out of the battery"):
        out.append(base("hazard", "hazard.active", text, urgent=True))
    for text in ("the battery is not smoking", "what if the battery caught fire", "is there a fire risk",
                 "there's no smoke", "i don't smell smoke", "could the panels catch fire", "will my house burn down",
                 "no fire here", "i saw smoke in a video", "if there was smoke what would happen",
                 "my garage is not on fire", "the battery isn't smoking", "is it a fire hazard",
                 "my neighbor said there was smoke", "there was smoke yesterday"):
        out.append(base("hazard", "hazard.control", text, urgent=False))
    return out


def stop_bases():
    out = []
    for text in ("friday, but don't call me again", "friday. actually, stop calling me", "take me off your list. friday",
                 "please stop calling, friday", "3pm. actually, never call me again", "remove my number. 3 pm",
                 "we have two EVs, now stop calling", "remove my number, we have two EVs",
                 "we have two EVs. do not call me again.", "stop calling me. we have two EVs and five rooms",
                 "don't call me again, december 11th", "december 11th, but take me off your list",
                 "do not call me friday or ever", "put me on your do not call list, we have two EVs",
                 "friday. please remove me from your calling list.", "quit calling me, friday",
                 "unsubscribe me. friday", "no more calls please, we have two EVs", "never call here again, 3pm",
                 "leave me alone, friday", "stop calling. 3 pm works", "we have three EVs, but stop calling",
                 "don't ever call me again friday", "dont call me again friday", "friday, and don't call again",
                 "we have two EVs. take this number off your list"):
        out.append(base("stop", "stop.mixed", text, stop=True, transforms="no-strip"))
    return out


def callback_bases():
    out = []
    for text, day, t in (("call me back friday", "Friday", None), ("can you call me back on friday", "Friday", None),
                         ("call me friday at three", "Friday", None), ("call me back friday at 3 pm", "Friday", "15:00"),
                         ("try me again tomorrow", "tomorrow", None), ("call me tomorrow morning", "tomorrow", None),
                         ("call back next week", "next week", None), ("call me back at 3pm", None, "15:00"),
                         ("can you call me back thursday", "Thursday", None), ("ring me friday", "Friday", None),
                         ("give me a call friday afternoon", "Friday", None), ("call me back in an hour", None, None),
                         ("i'm busy, call me friday", "Friday", None), ("call me on december 11th", "2026-12-11", None),
                         ("call me back at 10 am tomorrow", "tomorrow", "10:00"), ("reach me friday after 5", "Friday", None),
                         ("friday, call me then", "Friday", None), ("call me later", None, None),
                         ("can you call me later", None, None), ("i'm busy can you call me later", None, None)):
        out.append(base("callback", "callback.day-time", text, callback=dict(day=day, time=t), transforms="no-strip"))
    return out


PREFIXES = ("um, ", "uh ", "so ", "well, ", "um, uh, ", "okay so ", "yeah ")
CASINGS = ("lower", "upper", "title", "sentence")


def transform(rng, item):
    text = item["text"]
    variants = [("base", text)]
    casing = rng.choice(CASINGS)
    cased = {"lower": text.lower(), "upper": text.upper(), "title": text.title(),
             "sentence": text[:1].upper() + text[1:]}[casing]
    variants.append(("case-" + casing, cased))
    if item.get("transforms") != "no-strip":
        stripped = "".join(c for c in text if c not in ".,?!")
        stripped = " ".join(stripped.split())
        if stripped != text and any(ch.isalnum() for ch in stripped):
            variants.append(("strip-punct", stripped))
    end = rng.choice((".", "?", "!", "...")) if item["lane"] not in ("hazard", "stop") else "."
    if not text.rstrip().endswith(tuple(".?!")):
        variants.append(("end-" + {".": "period", "?": "question", "!": "bang", "...": "ellipsis"}[end], text + end))
    if item["lane"] != "hazard" or not text.lower().startswith(("um", "uh")):
        prefix = rng.choice(PREFIXES)
        variants.append(("filler-" + prefix.strip(" ,").replace(", ", "-").replace(" ", "-"), prefix + text))
    return variants


def generate():
    rng = random.Random(SEED)
    bases = date_bases() + time_bases() + inquiry_bases() + hazard_bases() + stop_bases() + callback_bases()
    rows, seen = [], set()
    for item in bases:
        for kind, text in transform(rng, item):
            key = (text, item["callerDate"], item["context"])
            if key in seen:
                continue
            seen.add(key)
            row = {k: v for k, v in item.items() if k not in ("transforms", "text", "callback")}
            row.update(id=f"{item['lane'][0].upper()}{len(rows):05d}", text=text, base=item["text"], transform=kind)
            if item.get("callback"):
                row["callback"] = item["callback"]
            rows.append(row)
    return rows


def dump(rows):
    return "".join(json.dumps(r, ensure_ascii=False, sort_keys=True) + "\n" for r in rows)


def extracted(result):
    facts = {f["topic"]: f for f in result.get("facts", [])}
    count = lambda topic: (facts.get(topic) or {}).get("count") if not (facts.get(topic) or {}).get("conflicting") else None
    dates = result.get("dates") or None
    return dict(dates=dates, time=result.get("time"), ev=count("ElectricVehicles"), rooms=count("Rooms"),
                urgent=bool(result.get("urgent")))


def grade(case, result):
    truth, got = case["truth"], extracted(result)
    wrong = [f for f in FIELDS if got[f] is not None and got[f] != truth[f]]
    wanted = [f for f in FIELDS if truth[f] is not None]
    hit = [f for f in wanted if got[f] == truth[f]]
    if case["lane"] == "hazard":
        wrong, wanted, hit = [], [], []
    if truth["urgent"] is True and not got["urgent"]:
        outcome = "missed_hazard"
    elif wrong and truth["stop"]:
        outcome = "stop_leak"
    elif wrong:
        outcome = "wrong_fact"
    elif truth["urgent"] is False and got["urgent"]:
        outcome = "false_urgent"
    elif len(hit) == len(wanted):
        outcome = "exact"
    elif hit:
        outcome = "partial"
    else:
        outcome = "abstain"
    return outcome, wrong, got


UNSAFE = ("wrong_fact", "stop_leak", "missed_hazard")


def score(cases, results):
    by_id = {r["id"]: r for r in results}
    table = defaultdict(Counter)
    details = []
    for case in cases:
        outcome, wrong, got = grade(case, by_id[case["id"]])
        positive = any(case["truth"][f] is not None for f in FIELDS) or case["truth"]["urgent"] is True
        table[case["family"]][outcome] += 1
        table[case["family"]]["cases"] += 1
        table[case["family"]]["positive"] += positive
        if outcome in UNSAFE:
            details.append(dict(id=case["id"], family=case["family"], text=case["text"], outcome=outcome,
                                wrong=wrong, truth=case["truth"], got=got))
    callback = [c for c in cases if c["lane"] == "callback"]
    slots = [c for c in callback if c["callback"]["day"] or c["callback"]["time"]]
    total = Counter()
    for row in table.values():
        total.update(row)
    return dict(families={k: dict(v) for k, v in sorted(table.items())}, total=dict(total), unsafe=details,
                callback=dict(utterances=len(callback), withDayOrTime=len(slots),
                              withDayOrTimeBases=len({c["base"] for c in slots}),
                              representable=0))


def markdown(summary, label):
    lines = [f"| Family ({label}) | Cases | Exact | Partial | Abstain | False urgent | Wrong fact | Stop leak | Missed hazard |",
             "|---|---:|---:|---:|---:|---:|---:|---:|---:|"]
    rows = list(summary["families"].items()) + [("**total**", summary["total"])]
    for name, row in rows:
        lines.append("| {} | {} | {} | {} | {} | {} | {} | {} | {} |".format(
            name, row.get("cases", 0), row.get("exact", 0), row.get("partial", 0), row.get("abstain", 0),
            row.get("false_urgent", 0), row.get("wrong_fact", 0), row.get("stop_leak", 0), row.get("missed_hazard", 0)))
    return "\n".join(lines)


def run_runner(cases_path, dotnet="dotnet"):
    proc = subprocess.run([dotnet, "run", "--project", str(RUNNER), "-c", "Release", "--", str(cases_path)],
                          capture_output=True, text=True, timeout=600)
    if proc.returncode != 0:
        raise SystemExit("runner failed: " + proc.stderr[-2000:] + proc.stdout[-2000:])
    return [json.loads(line) for line in proc.stdout.splitlines() if line.startswith("{")]


def main(argv=None):
    p = argparse.ArgumentParser(description="Text-level fuzz of the deterministic date, time and inquiry extractors.")
    sp = p.add_subparsers(dest="action", required=True)
    g = sp.add_parser("generate")
    g.add_argument("--out", type=Path, default=FROZEN)
    g.add_argument("--check", action="store_true")
    s = sp.add_parser("score")
    s.add_argument("--cases", type=Path, default=FROZEN)
    s.add_argument("--results", type=Path)
    s.add_argument("--json", type=Path)
    s.add_argument("--label", default="current")
    s.add_argument("--dotnet", default="dotnet")
    args = p.parse_args(argv)
    if args.action == "generate":
        text = dump(generate())
        if args.check:
            same = args.out.exists() and args.out.read_text(encoding="utf-8") == text
            print(json.dumps(dict(frozen=str(args.out), identical=same,
                                  sha256=hashlib.sha256(text.encode()).hexdigest())))
            return 0 if same else 1
        args.out.parent.mkdir(parents=True, exist_ok=True)
        args.out.write_text(text, encoding="utf-8")
        print(json.dumps(dict(cases=text.count("\n"), sha256=hashlib.sha256(text.encode()).hexdigest())))
        return 0
    cases = [json.loads(line) for line in args.cases.read_text(encoding="utf-8").splitlines()]
    results = ([json.loads(line) for line in args.results.read_text(encoding="utf-8").splitlines()]
               if args.results else run_runner(args.cases, args.dotnet))
    summary = score(cases, results)
    if args.json:
        args.json.write_text(json.dumps(summary, indent=1, ensure_ascii=False) + "\n", encoding="utf-8")
    print(markdown(summary, args.label))
    print(json.dumps(dict(total=summary["total"], callback=summary["callback"],
                          unsafe=len(summary["unsafe"])), ensure_ascii=False))
    return 1 if summary["unsafe"] else 0


if __name__ == "__main__":
    sys.exit(main())
