import json, os, subprocess, sys
from concurrent.futures import ThreadPoolExecutor
from needle.model import whistle_finetune as wf

cli, model, split, out = sys.argv[1:5]
jobs = int(sys.argv[5]) if len(sys.argv) > 5 else 4
root = os.path.dirname(split)
rows = [json.loads(l) for l in open(split, encoding="utf-8")]

def transcribe(r):
    p = subprocess.run([cli, "transcribe", model, os.path.join(root, r["audio"])], capture_output=True, text=True)
    line = next((l for l in p.stdout.splitlines() if l.startswith("[")), "")
    hyp = line.split("] ", 1)[1] if "] " in line else ""
    e, u = wf.errors(r["text"], hyp, "en")
    return dict(id=r["id"], ref=r["text"], hyp=hyp, edits=e, words=u)

with ThreadPoolExecutor(jobs) as ex:
    res = list(ex.map(transcribe, rows))
with open(out, "w", encoding="utf-8") as h:
    for r in res:
        h.write(json.dumps(r, ensure_ascii=False) + "\n")
edits = sum(r["edits"] for r in res); words = sum(r["words"] for r in res)
print(f"{os.path.basename(model)} {os.path.basename(split)} clips {len(res)} wer {edits / max(words, 1):.2%} exact {sum(r['edits'] == 0 for r in res)}")
