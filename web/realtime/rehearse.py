"""Record and audition adjacent fixed Emma lines with one continuous Mika delivery."""

import argparse
import asyncio
import json
import os
import wave
from pathlib import Path

import aiohttp
import numpy as np

from mika_cache import LIMIT, NATURAL, MikaCache, valid
from speech import MIKA_URL, spoken_form

GROUPS = {
    "booking": ["Day", "Time", "Format"],
    "pickup": ["Opening", "Intro Homeowner"],
    "panels": ["Utility", "Solar", "OwnFollowUp"],
}
RATE = 24000


def script(group):
    return [
        spoken_form(" ".join(NATURAL[k] for k in line.split()))
        for line in GROUPS[group]
    ]


def divide(pcm, cuts, count):
    """Split only in a pause. Reject a stale boundary inside a word."""
    if not valid(pcm) or len(cuts) != count - 1:
        raise ValueError("Expected one quiet cut per gap between replies")
    samples = np.frombuffer(pcm, "<i2")
    points = [round(sec * RATE) for sec in cuts]
    parts = [x.tobytes() for x in np.split(samples, points)]
    if not all(valid(piece) for piece in parts):
        raise ValueError("Cuts must be ordered and inside the take")
    for i in points:
        if np.max(np.abs(samples[i - 720 : i + 720].astype(np.int32))) > 220:
            raise ValueError("Choose the middle of a quiet gap")
    return parts


def write(path, pcm):
    with wave.open(str(path), "wb") as f:
        f.setparams((1, 2, RATE, 0, "NONE", "not compressed"))
        f.writeframes(pcm)


async def record(folder, group, pause):
    folder.mkdir(mode=0o700, parents=True)
    lines = script(group)
    text = (" ... " if pause else " ").join(lines)
    async with (
        aiohttp.ClientSession(timeout=aiohttp.ClientTimeout(total=60)) as client,
        client.post(
            MIKA_URL + "/v1/audio/speech",
            json={"voice": "mika", "input": text},
            allow_redirects=False,
        ) as response,
    ):
        response.raise_for_status()
        data = await response.read()
    if not valid(data):
        raise ValueError("Invalid Mika response")
    write(folder / "take.wav", data)
    (folder / "script.json").write_text(json.dumps(lines))
    print("Listen to", folder / "take.wav", "and mark the pauses between these turns.")
    for line in lines:
        print(line)


def split(folder, group, cuts, install):
    lines = script(group)
    if lines != json.loads((folder / "script.json").read_text()):
        raise ValueError("The fixed script changed. Record a new take.")
    with wave.open(str(folder / "take.wav"), "rb") as f:
        if (f.getnchannels(), f.getsampwidth(), f.getframerate()) != (1, 2, RATE):
            raise ValueError("Expected 24 kHz mono PCM16")
        parts = divide(f.readframes(LIMIT // 2 + 1), cuts, len(lines))
    for i, piece in enumerate(parts, 1):
        write(folder / f"line-{i}.wav", piece)
    if not install:
        print("Listen to the split WAVs before using --install.")
        return
    cache = MikaCache()
    if not all(line in cache.fixed for line in lines):
        raise ValueError("Only prepared lines may be installed")
    for i, (line, piece) in enumerate(zip(lines, parts), 1):
        backup = folder / f"previous-{i}.wav"
        old = cache.read(line)
        if old and not backup.exists():
            write(backup, old)
        cache.save(line, piece)
        print("Installed", line)


if __name__ == "__main__":
    os.umask(0o077)
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("group", choices=GROUPS)
    parser.add_argument(
        "folder", type=Path, help="Private directory outside the repository"
    )
    parser.add_argument(
        "--pause",
        action="store_true",
        help="Add an ellipsis between turns during synthesis",
    )
    parser.add_argument(
        "--cuts",
        type=float,
        nargs="+",
        help="Split an existing take at these times in seconds",
    )
    parser.add_argument(
        "--install",
        action="store_true",
        help="Replace the prepared audio with the split take",
    )
    args = parser.parse_args()
    if args.cuts:
        split(args.folder, args.group, args.cuts, args.install)
    elif args.install:
        parser.error("--install requires --cuts")
    else:
        asyncio.run(record(args.folder, args.group, args.pause))
