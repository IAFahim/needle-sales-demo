import argparse
import json
import re
import sys
from pathlib import Path

from evaluate import corpus, selected

GLOBAL = {
    "Stop": "stop_contact",
    "Cancel": "cancel_agreement",
    "Human": "request_person",
    "IdentityQuestion": "caller_identity",
    "DncPolicy": "dnc_policy",
    "ServiceIssue": "service_issue",
    "Sensitive": "sensitive_event",
    "Unlawful": "unlawful_request",
}
LOCAL = {"Repeat": "repeat", "Acknowledge": "acknowledge", "Decline": "decline", "Unclear": "unclear"}
GLOBAL_NEGATIVE = "no_global"
VOICE = Path(__file__).resolve().parents[1] / "voice"
STRING = r'"(?:[^"\\]|\\.)*"'

def runtime_contract(voice):
    models = (voice / "Models.cs").read_text(encoding="utf-8")
    boundary = (voice / "Boundary.cs").read_text(encoding="utf-8")
    lists = {}
    for name, expected in (("global", set(GLOBAL.values()) | {GLOBAL_NEGATIVE}), ("local", set(LOCAL.values()))):
        match = re.search(rf"\b{name}\s*=\s*Create\(new\[\]\s*\{{(.*?)\}}\s*\)", models, re.S)
        if not match:
            raise ValueError(f"cannot find {name} tool catalog in Models.cs")
        tools = []
        for key, desc in re.findall(rf"\(\s*({STRING})\s*,\s*({STRING})\s*\)", match[1]):
            tools.append({"name": json.loads(key), "description": json.loads(desc),
                          "parameters": {"type": "object", "properties": {}}})
        if len(tools) != len(expected) or {t["name"] for t in tools} != expected:
            raise ValueError(f"{name} tools no longer match the export mapping")
        lists[name] = tools
    system = re.search(rf"\bSystem\s*=\s*({STRING})", models)
    floor = re.search(r"\bAsrFloor\s*=\s*([0-9.]+)", boundary)
    length = re.search(r"\bMaxChars\s*=\s*([0-9]+)", boundary)
    if not system or not floor or not length:
        raise ValueError("cannot find inference system, ASR floor or maximum turn length")
    return lists, json.loads(system[1]), float(floor[1]), int(length[1])

def training_rows(turns, contract, pass_name):
    lists, system, floor, length = contract
    for t in turns.values():
        if t["split"] != "train":
            continue
        text = t["text"]
        if not t["final"] or t["quality"] < floor or not text.strip() or len(text.encode("utf-16-le")) // 2 > length:
            continue
        if "@" in text or any(c.isdecimal() for c in text):
            continue
        label = t["expected"]
        if label not in GLOBAL and label not in LOCAL:
            raise ValueError(f"unexpected label in eligible final turn at {t['id']}/{t['turn']}")
        if pass_name in ("global", "both"):
            name = GLOBAL.get(label, GLOBAL_NEGATIVE)
            answers = [] if label == "Unclear" else [{"name": name, "arguments": {}}]
            yield {"query": text, "system": system, "tools": lists["global"], "answers": answers}
        if label in LOCAL and label != "Unclear" and pass_name in ("local", "both"):
            yield {"query": text, "system": system, "tools": lists["local"], "answers": [{"name": LOCAL[label], "arguments": {}}]}

def main(argv=None):
    p = argparse.ArgumentParser(description="Export synthetic train-only, single-turn rows for local cactus finetune.")
    p.add_argument("corpus")
    p.add_argument("--pass", choices=("global", "local", "both"), default="both", dest="pass_name")
    a = p.parse_args(argv)
    rows = list(training_rows(selected(corpus(a.corpus), "train"), runtime_contract(VOICE), a.pass_name))
    if not rows:
        raise ValueError("no eligible training rows")
    for row in rows:
        print(json.dumps(row, ensure_ascii=False, separators=(",", ":")))
    return 0

if __name__ == "__main__":
    try:
        sys.exit(main())
    except (OSError, ValueError, TypeError) as error:
        print(error, file=sys.stderr)
        sys.exit(2)
