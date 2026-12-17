#!/usr/bin/env python3
"""Speak the spoken-case fixtures with ffmpeg's flite voice and replay them as WAV turns.

Each turn in spoken-cases.json has a "say" line instead of "text". This script renders every
line to a 16 kHz mono WAV in a scratch folder, writes a replay case file next to the WAVs, and
runs replay.py on it against a running Soler server. Nothing leaves this machine.

    python3 spoken_cases.py                      # slt voice, http://127.0.0.1:8874
    python3 spoken_cases.py --voice rms --url http://127.0.0.1:8890
"""
import argparse
import hashlib
import json
import subprocess
import sys
import tempfile
from pathlib import Path

HERE = Path(__file__).resolve().parent


def render(text: str, voice: str, folder: Path) -> str:
    name = f"{voice}-{hashlib.sha256(text.encode()).hexdigest()[:16]}.wav"
    target = folder / name
    if not target.exists():
        (folder / "sentence.txt").write_text(text, encoding="utf-8")
        subprocess.run(
            ["ffmpeg", "-nostdin", "-v", "error", "-y", "-f", "lavfi",
             "-i", f"flite=textfile=sentence.txt:voice={voice}", "-ar", "16000", "-ac", "1", name],
            cwd=folder, check=True)
    return name


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--voice", default="slt", help="flite voice (slt or rms)")
    parser.add_argument("--url", default="http://127.0.0.1:8874", help="Soler origin")
    parser.add_argument("--case", default=str(HERE / "spoken-cases.json"))
    parser.add_argument("--password-file", default=None)
    parser.add_argument("--keep", help="folder for the WAVs and case file (default: a temp folder)")
    args = parser.parse_args()

    cases = json.loads(Path(args.case).read_text(encoding="utf-8"))
    folder = Path(args.keep) if args.keep else Path(tempfile.mkdtemp(prefix="soler-spoken-"))
    folder.mkdir(parents=True, exist_ok=True)
    for case in cases:
        for turn in case["turns"]:
            # A typed "text" turn sets up the call; only "say" turns are spoken.
            if "say" in turn:
                turn["wav"] = render(turn.pop("say"), args.voice, folder)
    replay_file = folder / f"cases-{args.voice}.json"
    replay_file.write_text(json.dumps(cases, indent=2), encoding="utf-8")

    command = [sys.executable, str(HERE / "replay.py"), "--url", args.url, "--case", str(replay_file)]
    if args.password_file:
        command += ["--password-file", args.password_file]
    return subprocess.run(command).returncode


if __name__ == "__main__":
    sys.exit(main())
