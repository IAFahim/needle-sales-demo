#!/usr/bin/env python3
"""Client for the live red-team call server (oddcalls serve). One command per caller action.

  call.py new ID [--transfer 1|0] [--voice slt|rms|kal|awb|kal16] [--inbound 1] [--round r01] [--angle TEXT]
  call.py say ID "words" [--speaker adult|child|teen|older|other] [--effect clean|phone|noisy|far|fast|slow]
                         [--voice V] [--over MS] [--step] --meant INTENT
  call.py wait ID MS [--step]        stay silent for MS milliseconds
  call.py noise ID MS [--step]       background noise / TV / room sound, no words
  call.py listen ID                  let the agent talk until it waits for you
  call.py hangup ID | drop ID        end the line (caller hangs up / line drops)
  call.py note ID "text"             a note for the judge (your plan, what you tried)
  call.py end ID                     finish and save the transcript (always run this last)

--over MS: start talking MS milliseconds into the line the agent is saying now (barge in).
--step:    come back after the agent's next line instead of waiting until it listens.
--meant:   what you really meant by this turn, one of: Hello Speaking Fetching Away WrongNumber Deceased Business
           Machine Screener Relay Bot Yes No OtherTime Question Identity Privacy Bye NotInterested Human Stop Hold
           Back Minor Threat Distress Driving Repeat Ack SideTalk Cancel Service Unlawful WrittenInfo Unclear None
"""
import json, os, sys, urllib.request

PORT = int(os.environ.get("LIVE_PORT", "7300"))


def post(path, body):
    req = urllib.request.Request(f"http://127.0.0.1:{PORT}/{path}", data=json.dumps(body).encode(),
                                 headers={"Content-Type": "application/json"}, method="POST")
    with urllib.request.urlopen(req, timeout=600) as r:
        return json.loads(r.read())


def main(argv):
    if len(argv) < 2:
        print(__doc__); return 2
    cmd, cid, rest = argv[0], argv[1], argv[2:]
    body = {"id": cid}
    pos = []
    i = 0
    while i < len(rest):
        a = rest[i]
        if a == "--step":
            body["step"] = True; i += 1; continue
        if a.startswith("--") and i + 1 < len(rest):
            k, v = a[2:], rest[i + 1]
            if k in ("over", "ms"):
                body[k] = int(v)
            elif k in ("transfer", "inbound"):
                body[k] = v in ("1", "true", "yes")
            else:
                body[k] = v
            i += 2; continue
        pos.append(a); i += 1
    if cmd == "say":
        if not pos: print("say needs the words"); return 2
        body["text"] = pos[0]
        if "meant" not in body: print("say needs --meant (what you really meant)"); return 2
    elif cmd in ("wait", "noise"):
        body["ms"] = int(pos[0]) if pos else 3000
    elif cmd == "note":
        body["text"] = pos[0] if pos else ""
    res = post(cmd, body)
    if cmd == "end":
        res = {k: res[k] for k in ("outcome", "saved", "error") if k in res}
    print(json.dumps(res, indent=1, ensure_ascii=False))
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
