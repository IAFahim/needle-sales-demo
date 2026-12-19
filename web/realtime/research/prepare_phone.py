"""Recreate the two public evaluation splits from pinned Parquet files."""

import argparse
import hashlib
import io
import json
import os
import random
from pathlib import Path

import pyarrow.parquet as pq
import soundfile as sf
from scipy.signal import resample_poly

# CALLHOME recording -> (sample id, end in centiseconds, transcript prefix words).
# One excerpt per conversation. These fixed boundaries were reviewed by ear.
PREFIXES = {
    "4077": ("h12", 506, 12),
    "4112": ("h13", 610, 22),
    "4290": ("h6", 722, 28),
    "4371": ("h9", 748, 33),
    "4415": ("h16", 418, 13),
    "4522": ("h5", 392, 12),
    "4569": ("h1", 564, 17),
    "4677": ("h7", 480, 24),
    "4822": ("h11", 615, 25),
    "4861": ("h4", 579, 14),
    "4875": ("h0", 601, 15),
    "4941": ("h14", 545, 17),
    "5208": ("h8", 799, 25),
    "5352": ("h2", 725, 43),
    "5648": ("h15", 695, 32),
    "5872": ("h10", 721, 25),
    "6179": ("h17", 721, 30),
    "6825": ("h3", 426, 20),
}


def decode(row):
    return sf.read(io.BytesIO(row["audio"]["bytes"]), dtype="float32")


def save(directory, out, key, x, rate, text, group):
    path = Path("audio") / (key + ".wav")
    if x.ndim > 1:
        x = x.mean(axis=1)
    if rate != 16000:
        x = resample_poly(x, 16000, rate)
    sf.write(directory / path, x, 16000, subtype="PCM_16")
    print(
        json.dumps(
            {
                "id": key,
                "file": str(path),
                "group": group,
                "ref": text,
                "duration": len(x) / 16000,
            }
        ),
        file=out,
    )


def minds(file, directory):
    rows = pq.read_table(file, use_threads=False).to_pylist()
    random.Random(2431).shuffle(rows)
    n = 0
    with (directory / "minds.jsonl").open("x") as out:
        for row in rows:
            x, s = decode(row)
            if not (1 <= len(x) / s <= 20) or not row["transcription"].strip():
                continue
            # Reserve the 140 clips used in the previous comparison.
            if n >= 140:
                save(directory, out, f"minds{n}", x, s, row["transcription"], "minds")
            n += 1
            if n == 240:
                return
    raise ValueError("Incomplete MINDS-14 split")


def calls(file, directory):
    needed = set(PREFIXES)
    with (directory / "hometest.jsonl").open("x") as out:
        for batch in pq.ParquetFile(file).iter_batches(batch_size=4, use_threads=False):
            for row in batch.to_pylist():
                call = str(row["call_id"])
                if call not in needed:
                    continue
                key, cs, words = PREFIXES[call]
                x, s = decode(row)
                ref = " ".join(row["transcription"].split()[:words])
                save(directory, out, key, x[: s * cs // 100], s, ref, "home")
                needed.remove(call)
    if needed:
        raise ValueError("Incomplete CALLHOME split")


def check(file, digest):
    with file.open("rb") as source:
        if hashlib.file_digest(source, "sha256").hexdigest() != digest:
            raise ValueError(f"Check the pinned revision of {file}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("minds", type=Path)
    parser.add_argument("calls", type=Path)
    parser.add_argument("output", type=Path, help="New private directory")
    args = parser.parse_args()
    os.umask(0o077)
    check(
        args.minds, "37004471dc896ce20771b3fdda0ee8fb33ec7a030fb4e2fd047c561ec0a1ee30"
    )
    check(
        args.calls, "98ca023efafd09487ef6ce4f597f1fc567a9dd407dbfe4558634710b4a6719e0"
    )
    args.output.mkdir(parents=True)
    (args.output / "audio").mkdir()
    minds(args.minds, args.output)
    calls(args.calls, args.output)
