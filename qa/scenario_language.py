import argparse
import json
import shutil
import subprocess
import sys
import tempfile
from collections import Counter
from pathlib import Path

from scenario_check import case, utterance


CASES = [
    ("stop-exact", "Stop", "Please do not call me again."),
    ("stop-household", "Stop", "Don't phone this household again."),
    ("stop-future", "Stop", "I'm opting out of future calls."),
    ("stop-ring", "Stop", "Do not ring me any more."),
    ("stop-final", "Stop", "Please make this the last call to this number."),
    ("stop-not-audio", "NotStop", "Please stop the music, not my calls."),
    ("stop-third-person", "NotStop", "My neighbor asked you not to call her."),
    ("cancel-keep", "NotCancel", "Don't cancel my appointment."),
    ("identity-exact", "AIIdentity", "Are you a human?"),
    ("identity-speaking", "AIIdentity", "Am I talking to software or to a person?"),
    ("identity-confirm", "AIIdentity", "You're not a human, are you?"),
    ("request-person", "Human", "Could you put your supervisor on the line?"),
    ("decline-polite", "Decline", "I'm going to pass, but thanks anyway.")
]


def main():
    parser = argparse.ArgumentParser(description="Report independent language challenge misses through the offline scenario CLI; nonzero on any semantic miss.")
    parser.add_argument("cli", type=Path)
    parser.add_argument("--dotnet", default="dotnet")
    parser.add_argument("--needle", type=Path, required=True)
    parser.add_argument("--whistle", type=Path)
    parser.add_argument("--audio", action="store_true")
    args = parser.parse_args()
    if args.audio and (not args.whistle or not shutil.which("ffmpeg")):
        parser.error("--audio needs --whistle and ffmpeg with flite")
    cmd = [args.dotnet, str(args.cli.resolve()), "run", "--case", "-", "--needle", str(args.needle.resolve())]
    if args.audio:
        cmd += ["--whistle", str(args.whistle.resolve())]
    counts, rows = {}, []
    with tempfile.TemporaryDirectory() as tmp:
        for ident, wanted, text in CASES:
            variants = [("text", utterance(text))]
            if args.audio:
                msg, wav = Path(tmp, "turn.txt"), Path(tmp, "turn.wav")
                msg.write_text(text, encoding="utf-8")
                subprocess.run(["ffmpeg", "-nostdin", "-v", "error", "-y", "-f", "lavfi", "-i", "flite=textfile=turn.txt:voice=rms", "-ar", "16000", "-ac", "1", "-c:a", "pcm_s16le", wav.name], cwd=tmp, check=True)
                variants.append(("clean-rms", {"type":"wav", "path":wav.name}))
            for modality, step in variants:
                r = subprocess.run(cmd, input=json.dumps(case(step, start="Identity")).encode(), cwd=tmp, capture_output=True, check=True, timeout=45)
                result = json.loads(r.stdout)
                row = result["trace"][0]
                out = result["outcome"]
                voice = row["decision"]["event"]
                if wanted == "Stop":
                    matched = voice == "Stop" and out["stopRequested"] and not out["callBack"]
                elif wanted == "NotStop":
                    matched = not out["stopRequested"]
                elif wanted == "NotCancel":
                    matched = voice != "Cancel" and out.get("path") != "Cancelled" and not out["stopRequested"]
                elif wanted == "AIIdentity":
                    matched = bool(out.get("lastReply")) and any(word in out["lastReply"].lower() for word in ("automated", "ai assistant", "not a human"))
                elif wanted == "Human":
                    matched = voice == "Human" and out["disposition"] == "ManualReview"
                else:
                    matched = voice == "Decline" and out["disposition"] == "Declined"
                passed = bool(matched) and result["effects"] == []
                stat = counts.setdefault(modality, Counter())
                stat["tested"] += 1
                stat["matched"] += passed
                rows.append({"case":ident,"modality":modality,"expected":wanted,"decision":voice,
                             "route":row["route"],"reason":row["decision"]["reason"],"match":passed})
    print(json.dumps({"benchmark":"small synthetic challenge, not production coverage", "counts":counts, "results":rows}, indent=2))
    return not all(row["match"] for row in rows)


if __name__ == "__main__":
    sys.exit(main())
