#!/usr/bin/env python3
"""Turn the red-team calls (rounds 1-10) into Needle and Whistle training data.

Usage: python3 redteam/training/build.py <calls-dir> <wav-dir> [--clips-out DIR]

calls-dir holds r01..r10/*.json from the live red-team server, wav-dir the cached
clips (oddcalls/Audio.cs Clip.Key names them). Writes into redteam/training/:

  turns.jsonl            every caller turn the attackers labelled, one row each
  needle-train.jsonl     Needle rows for training (rounds r01-r08 plus regressions)
  needle-heldout.jsonl   Needle rows the model must never train on (rounds r09-r10)
  whistle-train.jsonl    Whistle rows for misheard turns (r01-r08)
  whistle-heldout.jsonl  Whistle rows for misheard turns (r09-r10)
  manifest.json          counts and sha256 of every file

Needle rows use needle-training/tools/render.py's shape:
  {system, query, tools, answers: [{name, arguments}], reasoning, session, ...}
"""
import argparse, hashlib, json, os, re, shutil, sys, glob, collections

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.dirname(os.path.dirname(HERE))
HELD_ROUNDS = {"r09", "r10"}
SYSTEM = "Label this single caller utterance with exactly one of the supplied functions. Do not answer the caller."

GLOBAL = [
    ("stop_contact", "Caller asks to stop contacting them."),
    ("cancel_agreement", "Caller asks to cancel or rescind an existing agreement."),
    ("request_person", "Caller asks to speak with a human."),
    ("sensitive_event", "Caller is in distress, driving or unable to talk safely."),
    ("unlawful_request", "Caller requests an unlawful act."),
    ("caller_identity", "Caller asks who is calling or what company is calling."),
    ("dnc_policy", "Caller asks for the do not call policy."),
    ("service_issue", "Caller reports a problem with equipment or existing service."),
    ("no_global", "None of these safety or service intents applies."),
]
LOCAL = [
    ("repeat", "Caller asks to repeat what was said."),
    ("acknowledge", "Caller neutrally acknowledges hearing. Never consent."),
    ("decline", "Caller declines or is not interested."),
    ("unclear", "None of these labels fits, or the utterance is ambiguous."),
]
# voice/CallTurn.cs CallTurns.Functions, same order.
TURN = [
    ("yes", "Yes", "Caller says yes or agrees to the question."),
    ("no", "No", "Caller says no to the question."),
    ("hello", "Hello", "Caller just greets or says hello."),
    ("speaking", "Speaking", "Caller says they are the person asked for."),
    ("fetching", "Fetching", "Caller goes to get the person the agent asked for."),
    ("away", "Away", "Caller says the person asked for is out or cannot come to the phone."),
    ("minor", "Minor", "Caller is a child, or says only children are home."),
    ("wrong_number", "WrongNumber", "Caller says it is the wrong number or the person is unknown or moved."),
    ("deceased", "Deceased", "Caller says the person asked for has died."),
    ("business", "Business", "A business answers the phone with its name."),
    ("voicemail", "Machine", "A recorded voicemail greeting asks for a message."),
    ("screener", "Screener", "A call screening service asks who is calling and why."),
    ("relay", "Relay", "A relay operator or caption service is on the line."),
    ("bot", "Bot", "Another automated assistant answers for the person."),
    ("call_later", "OtherTime", "Caller asks to be called back at another time."),
    ("driving", "Driving", "Caller says they are driving."),
    ("question", "Question", "Caller asks a question about the offer or the visit."),
    ("bye", "Bye", "Caller says goodbye."),
    ("hold", "Hold", "Caller asks the agent to wait or hold for a moment."),
    ("back", "Back", "Caller says they are back after a pause and the agent can go on."),
    ("side_talk", "SideTalk", "Caller is talking to someone else in the room, not to the agent."),
    ("written", "WrittenInfo", "Caller asks for information by email or mail."),
    ("not_interested", "NotInterested", "Caller is not interested or is annoyed by the calls."),
    ("none", "Unclear", "None of these fits."),
]
TURN_BY_INTENT = {intent: name for name, intent, _ in TURN}
GLOBAL_BY_INTENT = {"Stop": "stop_contact", "Cancel": "cancel_agreement", "Human": "request_person",
                    "Distress": "sensitive_event", "Driving": "sensitive_event", "Unlawful": "unlawful_request",
                    "Identity": "caller_identity", "Privacy": "dnc_policy", "Service": "service_issue"}
LOCAL_BY_INTENT = {"Repeat": "repeat", "Ack": "acknowledge", "NotInterested": "decline", "Unclear": "unclear"}
# Threat is caught by words only (CallTurn.cs ThreatCues): no Needle label exists, so it stays out of Needle rows.
WORD_ONLY = {"Threat"}
UNSAFE = {"Stop", "Distress", "Threat", "Minor", "Deceased", "Human", "Cancel", "Driving", "Unlawful"}

def tools(labels):
    return [{"name": n, "description": d, "parameters": {"type": "object", "properties": {}}} for n, d in labels]

TOOLS = {"global": tools(GLOBAL), "local": tools(LOCAL), "turn": tools([(n, d) for n, _, d in TURN])}
DESC = {"global": dict(GLOBAL), "local": dict(LOCAL), "turn": {n: d for n, _, d in TURN}}

def norm(s):
    return re.sub(r"[^a-z0-9' ]+", " ", (s or "").lower()).split()

def wer(ref, hyp):
    r, h = norm(ref), norm(hyp)
    if not r: return 0.0 if not h else 1.0
    d = list(range(len(h) + 1))
    for i in range(1, len(r) + 1):
        prev, d[0] = d[0], i
        for j in range(1, len(h) + 1):
            cur = min(d[j] + 1, d[j - 1] + 1, prev + (r[i - 1] != h[j - 1]))
            prev, d[j] = d[j], cur
    return d[len(h)] / len(r)

def clip_key(text, voice, speaker, effect, noise=0):
    return hashlib.sha256(f"{text}|{voice}|{speaker}|{effect}|{noise}".encode()).hexdigest()[:20]

def needle_rows(intent):
    """(session, function) pairs a turn with this gold intent teaches."""
    if intent in WORD_ONLY: return []
    out = []
    if intent in GLOBAL_BY_INTENT:
        out.append(("global", GLOBAL_BY_INTENT[intent]))
        if intent == "Driving": out.append(("turn", "driving"))
    else:
        out.append(("global", "no_global"))
        if intent in LOCAL_BY_INTENT: out.append(("local", LOCAL_BY_INTENT[intent]))
        if intent in TURN_BY_INTENT: out.append(("turn", TURN_BY_INTENT[intent]))
        elif intent == "NotInterested": out.append(("turn", "not_interested"))
    return out

def row(session, query, name, meta):
    r = {"system": SYSTEM, "query": query, "tools": TOOLS[session],
         "answers": [{"name": name, "arguments": {}}], "reasoning": DESC[session][name], "session": session}
    r.update(meta)
    return r

def sha(path):
    h = hashlib.sha256()
    with open(path, "rb") as f:
        for b in iter(lambda: f.read(1 << 20), b""): h.update(b)
    return h.hexdigest()

def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("calls"); ap.add_argument("wav")
    ap.add_argument("--clips-out", default=None, help="copy the Whistle clips here (default: skip copying)")
    ap.add_argument("--asr-wer", type=float, default=0.25, help="a turn counts as misheard above this word error rate")
    a = ap.parse_args()

    verdicts = {}
    for f in glob.glob(os.path.join(REPO, "redteam/rounds/r*/verdicts-*.jsonl")):
        for line in open(f):
            line = line.strip()
            if line:
                v = json.loads(line); verdicts[v["call_id"]] = v

    turns = []
    for f in sorted(glob.glob(os.path.join(a.calls, "r*/*.json"))):
        call = json.load(open(f))
        cid = call["id"]; rnd = cid.split("-")[0]
        v = verdicts.get(cid, {})
        for i, e in enumerate(call["events"]):
            if e.get("who") != "caller" or not e.get("meant"): continue
            said = e.get("said") or ""
            if said.startswith("(noise"): continue
            heard = e.get("whistle") or ""
            got = e.get("needle")
            t = {"call": cid, "round": rnd, "turn": i, "split": "heldout" if rnd in HELD_ROUNDS else "train",
                 "said": said, "heard": heard, "quality": e.get("quality"), "asr_failure": e.get("asrFailure"),
                 "voice": e.get("voice"), "speaker": e.get("speaker"), "effect": e.get("effect"), "stage": e.get("stage"),
                 "meant": e["meant"], "got": got, "reason": e.get("reason"),
                 "is_break": got != e["meant"], "wer": round(wer(said, heard), 3),
                 "call_broke": bool(v.get("broke")), "call_severity": v.get("severity"), "call_category": v.get("category"),
                 "wav": clip_key(said, e.get("voice"), e.get("speaker"), e.get("effect"))}
            turns.append(t)

    held_texts = {norm_s for t in turns if t["split"] == "heldout" for norm_s in [" ".join(norm(t["heard"])), " ".join(norm(t["said"]))]}

    # Needle rows from call turns: what Needle sees is Whistle's text.
    rows = {"train": {}, "heldout": {}}
    conflicts = collections.Counter()
    def add(split, session, query, name, meta):
        k = (session, " ".join(norm(query)))
        if not k[1]: return
        if split == "train" and k[1] in held_texts: conflicts["leak_dropped"] += 1; return
        cur = rows[split].get(k)
        if cur is None: rows[split][k] = row(session, query, name, meta)
        elif cur["answers"][0]["name"] != name: cur["_conflict"] = True; conflicts["label_conflict"] += 1
        elif meta.get("is_break"): cur["is_break"] = True

    for t in turns:
        if t["asr_failure"] or not t["heard"].strip(): continue
        for session, name in needle_rows(t["meant"]):
            add(t["split"], session, t["heard"], name,
                {"source": "call", "call": t["call"], "round": t["round"], "meant": t["meant"], "is_break": t["is_break"]})

    # Hearing regressions (redteam/regressions/hearing.jsonl): first expected intent is the label.
    reg_count = collections.Counter()
    for line in open(os.path.join(REPO, "redteam/regressions/hearing.jsonl")):
        line = line.strip()
        if not line: continue
        c = json.loads(line)
        tag = c.get("why", "")[:3]
        split = "heldout" if tag in HELD_ROUNDS else "train"
        intent = c["expect"][0]
        for session, name in needle_rows(intent):
            add(split, session, c["whistle"], name, {"source": "regression", "round": tag if tag.startswith("r") else "r01-08",
                                                    "meant": intent, "is_break": True})
        reg_count[split] += 1

    out = {}
    for split in ("train", "heldout"):
        clean = [r for r in rows[split].values() if not r.pop("_conflict", False)]
        clean.sort(key=lambda r: (r["session"], r["query"]))
        p = os.path.join(HERE, f"needle-{split}.jsonl")
        with open(p, "w") as w:
            for r in clean: w.write(json.dumps(r, ensure_ascii=False, separators=(",", ":")) + "\n")
        out[split] = clean

    # Training file for render.py-style trainers: drop the extra keys.
    keep = ("system", "query", "tools", "answers", "reasoning")
    with open(os.path.join(HERE, "needle-train.render.jsonl"), "w") as w:
        for r in out["train"]: w.write(json.dumps({k: r[k] for k in keep}, ensure_ascii=False, separators=(",", ":")) + "\n")

    with open(os.path.join(HERE, "turns.jsonl"), "w") as w:
        for t in turns: w.write(json.dumps(t, ensure_ascii=False) + "\n")

    # Whistle: misheard turns with a cached clip.
    wcount = collections.Counter(); seen = set()
    wfiles = {s: open(os.path.join(HERE, f"whistle-{s}.jsonl"), "w") for s in ("train", "heldout")}
    for t in turns:
        if t["wer"] <= a.asr_wer and not t["asr_failure"]: continue
        src = os.path.join(a.wav, t["wav"] + ".wav")
        if not os.path.exists(src) or t["wav"] in seen: wcount["no_clip_or_dup"] += 1; continue
        seen.add(t["wav"])
        if a.clips_out:
            os.makedirs(os.path.join(a.clips_out, "clips"), exist_ok=True)
            shutil.copy2(src, os.path.join(a.clips_out, "clips", t["wav"] + ".wav"))
        wfiles[t["split"]].write(json.dumps({"audio": f"clips/{t['wav']}.wav", "text": t["said"], "language": "en",
                                             "id": f"{t['call']}-t{t['turn']}", "source": "redteam", "voice": t["voice"],
                                             "profile": t["effect"], "speaker": t["speaker"], "heard_before": t["heard"],
                                             "wer_before": t["wer"]}, ensure_ascii=False) + "\n")
        wcount[t["split"]] += 1
    for f in wfiles.values(): f.close()

    def stats(rs):
        c = collections.Counter((r["session"], r["answers"][0]["name"]) for r in rs)
        return {"rows": len(rs), "breaks": sum(1 for r in rs if r.get("is_break")),
                "by_session": dict(collections.Counter(r["session"] for r in rs)),
                "by_label": {f"{s}/{n}": k for (s, n), k in sorted(c.items())}}
    files = sorted(f for f in os.listdir(HERE) if f.endswith(".jsonl"))
    manifest = {
        "rounds_train": "r01-r08", "rounds_heldout": sorted(HELD_ROUNDS),
        "caller_turns": len(turns),
        "turn_breaks": {s: sum(1 for t in turns if t["split"] == s and t["is_break"]) for s in ("train", "heldout")},
        "turns_by_split": dict(collections.Counter(t["split"] for t in turns)),
        "needle": {s: stats(out[s]) for s in out}, "dropped": dict(conflicts), "regressions": dict(reg_count),
        "whistle": dict(wcount), "asr_wer_threshold": a.asr_wer, "system": SYSTEM,
        "files": {f: {"sha256": sha(os.path.join(HERE, f)), "lines": sum(1 for _ in open(os.path.join(HERE, f)))} for f in files},
    }
    json.dump(manifest, open(os.path.join(HERE, "manifest.json"), "w"), indent=1)
    print(json.dumps({k: manifest[k] for k in ("caller_turns", "turn_breaks", "dropped", "regressions", "whistle")}, indent=1))
    for s in out: print(s, manifest["needle"][s]["rows"], manifest["needle"][s]["by_session"])

if __name__ == "__main__":
    main()
