import argparse
import hashlib
import json
import pathlib
import subprocess
import sys
import urllib.parse
import urllib.request

ROWS_URL = "https://datasets-server.huggingface.co/rows"

SOURCES = [
    {
        "name": "librispeech",
        "dataset": "openslr/librispeech_asr",
        "config": "clean",
        "split": "test",
        "offsets": [0, 700, 1400, 2100],
        "text": "text",
        "license": "CC BY 4.0",
        "kind": "read speech, studio quality",
    },
    {
        "name": "earnings22",
        "dataset": "distil-whisper/earnings22",
        "config": "chunked",
        "split": "test",
        "offsets": [5000, 20000, 35000, 50000],
        "text": "transcription",
        "license": "CC BY-SA 4.0",
        "kind": "conversational speech from public earnings calls, many accents",
    },
]

MIN_SECONDS = 4.0
MAX_SECONDS = 15.0
MIN_WORDS = 8
ROWS_PER_TRY = 30


def fetch_rows(source, offset):
    query = urllib.parse.urlencode(
        {
            "dataset": source["dataset"],
            "config": source["config"],
            "split": source["split"],
            "offset": offset,
            "length": ROWS_PER_TRY,
        }
    )
    with urllib.request.urlopen(f"{ROWS_URL}?{query}", timeout=60) as response:
        return json.load(response)["rows"]


def download(url):
    with urllib.request.urlopen(url, timeout=60) as response:
        return response.read()


def to_wav(raw, path):
    subprocess.run(
        ["ffmpeg", "-v", "error", "-y", "-i", "pipe:0", "-ac", "1", "-ar", "16000", "-c:a", "pcm_s16le", str(path)],
        input=raw,
        check=True,
    )


def wav_seconds(path):
    size = path.stat().st_size - 44
    return size / 2 / 16000


def clip_id(source, row):
    if source["name"] == "earnings22":
        return f"earnings22-{row['file_id']}-{row['segment_id']}"
    return f"librispeech-{row['id']}"


def pick(source, offset, folder):
    for entry in fetch_rows(source, offset):
        row = entry["row"]
        text = row[source["text"]].strip()
        if len(text.split()) < MIN_WORDS:
            continue
        if "start_ts" in row and not MIN_SECONDS <= row["end_ts"] - row["start_ts"] <= MAX_SECONDS:
            continue
        audio = row["audio"][0] if isinstance(row["audio"], list) else row["audio"]
        name = clip_id(source, row)
        path = folder / f"{name}.wav"
        to_wav(download(audio["src"]), path)
        seconds = wav_seconds(path)
        if not MIN_SECONDS <= seconds <= MAX_SECONDS:
            path.unlink()
            continue
        return {
            "id": name,
            "file": path.name,
            "source": source["dataset"],
            "config": source["config"],
            "split": source["split"],
            "row": entry["row_idx"],
            "license": source["license"],
            "kind": source["kind"],
            "seconds": round(seconds, 2),
            "sha256": hashlib.sha256(path.read_bytes()).hexdigest(),
            "text": text,
        }
    return None


def main():
    parser = argparse.ArgumentParser(description="Download a few public speech clips with reference transcripts.")
    parser.add_argument("--out", required=True, help="folder for the 16 kHz WAV clips and manifest.json")
    args = parser.parse_args()
    folder = pathlib.Path(args.out).expanduser()
    folder.mkdir(parents=True, exist_ok=True)
    clips = []
    for source in SOURCES:
        for offset in source["offsets"]:
            clip = pick(source, offset, folder)
            if clip is None:
                print(f"no usable row near {source['name']} offset {offset}", file=sys.stderr)
                continue
            clips.append(clip)
            print(f"{clip['id']}  {clip['seconds']:5.2f} s  {clip['sha256'][:12]}")
    (folder / "manifest.json").write_text(json.dumps({"clips": clips}, indent=2) + "\n")
    print(f"{len(clips)} clips in {folder}")


if __name__ == "__main__":
    main()
