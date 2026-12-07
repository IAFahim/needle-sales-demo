import argparse
import json
import sys
from pathlib import Path

from candidate_mind import Model, read_jsonl

ROOT = Path(__file__).resolve().parents[1]
DATA = ROOT / "data" / "candidate"

def main(argv=None):
    p = argparse.ArgumentParser(description="Reference Python predictions of the exported candidate Mind.")
    p.add_argument("--model", default=str(DATA / "candidate-mind.json"))
    p.add_argument("--input", nargs="+", default=[str(DATA / n) for n in ("dev.jsonl", "holdout-v4.jsonl", "holdout-v3.jsonl", "holdout-v2.jsonl", "holdout-v1.jsonl", "break.jsonl", "residual.jsonl")])
    p.add_argument("--out", default=str(DATA / "python-predictions.jsonl"))
    a = p.parse_args(argv)
    model = Model(a.model)
    with Path(a.out).open("w", encoding="utf-8", newline="\n") as stream:
        for path in a.input:
            for r in read_jsonl(path):
                d = model.predict(r["text"], r.get("purpose", "none"))
                stream.write(json.dumps({"id": r["id"], "split": r.get("split", ""), "purpose": r.get("purpose", "none"),
                                         "text": r["text"], "intent": d["intent"], "top": d["top"],
                                         "abstained": d["abstained"], "reason": d["reason"], "confidence": d["confidence"]},
                                        ensure_ascii=False, separators=(",", ":")) + "\n")
    return 0

if __name__ == "__main__":
    try:
        sys.exit(main())
    except (OSError, ValueError, KeyError) as error:
        print(error, file=sys.stderr)
        sys.exit(2)
