import argparse
import json
import sys
from pathlib import Path

from candidate_mind import END_CUE_PAIRS, END_CUE_WORDS, FORMAT

ROOT = Path(__file__).resolve().parents[1]
MODEL = ROOT / "data" / "candidate" / "candidate-mind.json"

def main(argv=None):
    p = argparse.ArgumentParser(description="Write the end-call cue policy into an exported candidate Mind without retraining.")
    p.add_argument("--model", default=str(MODEL))
    a = p.parse_args(argv)
    path = Path(a.model)
    data = json.loads(path.read_text(encoding="utf-8"))
    out = {}
    for key, value in data.items():
        if key in ("end_cue_words", "end_cue_pairs"):
            continue
        if key == "weights":
            out["end_cue_words"] = list(END_CUE_WORDS)
            out["end_cue_pairs"] = [list(x) for x in END_CUE_PAIRS]
        out[key] = FORMAT if key == "format" else value
    path.write_text(json.dumps(out, separators=(",", ":")) + "\n", encoding="utf-8")
    return 0

if __name__ == "__main__":
    try:
        sys.exit(main())
    except (OSError, ValueError, KeyError) as error:
        print(error, file=sys.stderr)
        sys.exit(2)
