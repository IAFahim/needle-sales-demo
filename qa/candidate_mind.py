import base64
import hashlib
import json
import math
import struct
from pathlib import Path

LABELS = ("stop_contact", "cancel_agreement", "request_person", "sensitive_event", "active_hazard", "unlawful_request",
          "caller_identity", "dnc_policy", "service_issue", "callback_request", "repeat", "acknowledge", "decline", "unclear")
PURPOSES = ("none", "battery_inspection", "full_assessment", "callback")
PURPOSE_CODES = {"-": "none", "bat": "battery_inspection", "full": "full_assessment", "cb": "callback"}
PROTECTED = ("stop_contact", "active_hazard", "sensitive_event")
CUE_WORDS = ("stop", "stopping", "quit", "quitting", "never", "enough", "remove", "removed", "removing", "unsubscribe", "opt",
             "optout", "opting", "dnc", "blacklist", "delete", "erase", "purge", "scram", "report", "sue", "lawyer",
             "attorney", "complaint", "harassment", "harassing", "police", "solicit", "solicited", "solicitation", "solicitations",
             "solicitor", "solicitors", "soliciting", "registry", "telemarketing", "telemarketer", "telemarketers", "marketing",
             "contacted", "refrain", "objection")
CUE_PAIRS = (("no", "more"), ("don't", "call"), ("dont", "call"), ("not", "call"), ("don't", "ring"), ("don't", "contact"),
             ("don't", "phone"), ("lose", "my"), ("lose", "this"), ("lose", "our"), ("cut", "it"), ("knock", "it"),
             ("hell", "freezes"), ("leave", "me"), ("your", "list"), ("the", "list"), ("call", "list"), ("calling", "list"),
             ("take", "us"), ("me", "off"), ("us", "off"), ("number", "off"), ("further", "calls"), ("further", "contact"),
             ("zero", "calls"), ("final", "call"), ("last", "call"), ("sales", "calls"), ("cold", "calls"), ("taking", "calls"),
             ("don't", "dial"), ("don't", "bother"))
MAX_CHARS = 512
FORMAT = "candidate-mind-v3"
END_LABELS = ("decline", "cancel_agreement")
END_GUARD = 0.05
END_CUE_WORDS = ("?", "suicidal", "suicide", "kill", "killing", "die", "dying", "hopeless", "hurt", "hurting", "harm", "harming",
                 "overdose", "overdosed", "pills", "crisis", "emergency", "depressed", "depression", "bleeding", "abuse", "abused",
                 "unsafe", "scared", "afraid", "grieving", "funeral", "hospital", "ambulance", "minor", "minors", "underage", "kid",
                 "child", "teen", "teenager", "twelve", "thirteen", "fourteen", "fifteen", "sixteen", "seventeen", "12", "13", "14",
                 "15", "16", "17", "parents", "babysitter", "babysitting", "bot", "bots", "robot", "robots", "ai", "automated",
                 "automatic", "recording", "recorded", "machine", "computer", "human", "humans", "needed", "necessary", "required",
                 "ahead")
END_CUE_PAIRS = (("who", "is"), ("who's", "this"), ("whos", "this"), ("who", "are"), ("who", "dis"), ("what", "company"),
                 ("which", "company"), ("your", "name"), ("real", "person"), ("go", "on"), ("keep", "going"), ("to", "thank"))

def normalize(text):
    tokens, current = [], []
    def flush():
        if current:
            tokens.append("".join(current))
            current.clear()
    for c in text:
        if c in "’‘`":
            c = "'"
        if "a" <= c <= "z" or "0" <= c <= "9" or c == "'":
            current.append(c)
        elif "A" <= c <= "Z":
            current.append(chr(ord(c) + 32))
        elif c in "\"“”?":
            flush()
            tokens.append('"' if c != "?" else "?")
        else:
            flush()
    flush()
    return join_letters(tokens)

def join_letters(tokens):
    out, i = [], 0
    while i < len(tokens):
        j = i
        while j < len(tokens) and len(tokens[j]) == 1 and "a" <= tokens[j] <= "z":
            j += 1
        if j - i >= 3:
            out.append("".join(tokens[i:j]))
            i = j
        else:
            out.append(tokens[i])
            i += 1
    return out

def fnv(data):
    h = 0x811C9DC5
    for b in data:
        h = ((h ^ b) * 0x01000193) & 0xFFFFFFFF
    return h

def feature_strings(tokens, purpose):
    out = ["p=" + purpose, "n=" + str(min(len(tokens), 12))]
    for t in tokens:
        out.append("w=" + t)
        out.append("pw=" + purpose + "=" + t)
    padded = ["<s>"] + tokens + ["</s>"]
    for i in range(len(padded) - 1):
        out.append("b=" + padded[i] + " " + padded[i + 1])
    for i in range(len(padded) - 2):
        out.append("t=" + padded[i] + " " + padded[i + 1] + " " + padded[i + 2])
    s = " " + " ".join(tokens) + " "
    for n in (3, 4, 5):
        for i in range(len(s) - n + 1):
            out.append("c=" + s[i:i + n])
    return out

def buckets(text, purpose, size):
    if purpose not in PURPOSES:
        raise ValueError("unknown purpose: " + str(purpose))
    tokens = normalize(text)
    return sorted({fnv(f.encode("ascii")) & (size - 1) for f in feature_strings(tokens, purpose)})

def usable(text):
    return isinstance(text, str) and 0 < len(text.encode("utf-16-le")) // 2 <= MAX_CHARS and bool(normalize(text))

def parse_source(path, split):
    rows, family, conv, counters = [], None, None, {}
    for n, raw in enumerate(Path(path).read_text(encoding="utf-8").splitlines(), 1):
        line = raw.strip()
        if not line:
            continue
        if line.startswith("family:"):
            family = line[7:].strip()
            counters.setdefault(family, 0)
            continue
        if line.startswith("conv:"):
            counters[family] += 1
            conv = f"{family}-c{counters[family]:02d}"
            turn = 0
            continue
        parts = [p.strip() for p in line.split("|", 3)]
        if len(parts) != 4 or family is None or conv is None:
            raise ValueError(f"bad line {path}:{n}")
        code, label, tags, text = parts
        if code not in PURPOSE_CODES or label not in LABELS or not text:
            raise ValueError(f"bad purpose or label {path}:{n}")
        rows.append(dict(id=f"{conv}-t{turn}", split=split, family=family, conv=conv, turn=turn, purpose=PURPOSE_CODES[code],
                         text=text, label=label, tags=[t for t in tags.split(",") if t]))
        turn += 1
    return rows

def read_jsonl(path):
    with Path(path).open(encoding="utf-8") as stream:
        return [json.loads(line) for line in stream if line.strip()]

def sha256(path):
    return hashlib.sha256(Path(path).read_bytes()).hexdigest()

class Model:
    def __init__(self, path):
        data = json.loads(Path(path).read_text(encoding="utf-8"))
        if data.get("format") != FORMAT or tuple(data["labels"]) != LABELS or tuple(data["purposes"]) != PURPOSES:
            raise ValueError("unsupported candidate model")
        self.size = int(data["buckets"])
        self.scale = float(data["scale"])
        self.bias = [int(b) for b in data["bias"]]
        self.threshold = float(data["threshold"])
        self.guard = float(data["guard"])
        self.stop_threshold = float(data["stop_threshold"])
        self.end_guard = float(data["end_guard"])
        self.cue_words = frozenset(data["cue_words"])
        self.cue_pairs = frozenset(tuple(x) for x in data["cue_pairs"])
        self.end_cue_words = frozenset(data["end_cue_words"])
        self.end_cue_pairs = frozenset(tuple(x) for x in data["end_cue_pairs"])
        raw = base64.b64decode(data["weights"])
        count = len(LABELS) * self.size
        if len(raw) != 2 * count:
            raise ValueError("weight block has the wrong size")
        self.weights = struct.unpack("<" + "h" * count, raw)

    def scores(self, text, purpose):
        found = buckets(text, purpose, self.size)
        L = len(LABELS)
        sums = [0] * L
        for j in found:
            base = j * L
            for k in range(L):
                sums[k] += self.weights[base + k]
        root = math.sqrt(len(found))
        z = [(float(sums[k]) / root + float(self.bias[k])) * self.scale for k in range(L)]
        top = 0
        for k in range(1, L):
            if z[k] > z[top]:
                top = k
        e = [math.exp(z[k] - z[top]) for k in range(L)]
        total = 0.0
        for v in e:
            total += v
        return z, [v / total for v in e], top

    def predict(self, text, purpose="none"):
        if not usable(text):
            return dict(intent="unclear", top="unclear", confidence=0.0, abstained=True, reason="unusable")
        z, p, top = self.scores(text, purpose)
        label = LABELS[top]
        confidence = p[top]
        if confidence < self.threshold:
            return dict(intent="unclear", top=label, confidence=confidence, abstained=True, reason="low_confidence")
        if label == "stop_contact" and confidence < self.stop_threshold:
            return dict(intent="unclear", top=label, confidence=confidence, abstained=True, reason="stop_confidence")
        if label not in PROTECTED and label != "unclear":
            for name in PROTECTED:
                if p[LABELS.index(name)] >= self.guard:
                    return dict(intent="unclear", top=label, confidence=confidence, abstained=True, reason="protected_guard")
        if label in END_LABELS:
            mass = 0.0
            for name in PROTECTED:
                mass += p[LABELS.index(name)]
            if mass >= self.end_guard:
                return dict(intent="unclear", top=label, confidence=confidence, abstained=True, reason="end_guard")
            if self.cued(text, self.end_cue_words, self.end_cue_pairs):
                return dict(intent="unclear", top=label, confidence=confidence, abstained=True, reason="end_cue")
        if label not in ("stop_contact", "active_hazard", "unclear") and self.cued(text, self.cue_words, self.cue_pairs):
            return dict(intent="unclear", top=label, confidence=confidence, abstained=True, reason="withdrawal_cue")
        return dict(intent=label, top=label, confidence=confidence, abstained=False, reason="model")

    def cued(self, text, words, pairs):
        tokens = normalize(text)
        if any(t in words for t in tokens):
            return True
        return any((tokens[i], tokens[i + 1]) in pairs for i in range(len(tokens) - 1))
