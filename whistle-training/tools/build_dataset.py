"""Build Whistle (speech-to-text) training clips from the made-up homeowner lines.

The lines are text. Whistle learns from audio, so each line is spoken by a flite voice (ffmpeg's flite filter), sometimes
squeezed through a phone band or given light noise, and paired with its text as the reference transcript.

Splits (the line's own "split" field decides, so held lines never reach training):
  train       fix lines, voices slt / rms / kal16, random speed 0.9-1.15 and clean / phone / noisy
  validation  fix lines not in train, voice kal (loss only)
  test        held lines, voice awb (never trained on), alternating clean / phone
  control     everyday sentences unrelated to sales calls, voice awb: checks the model did not forget plain English
Any line whose normalized text also appears in test or control is dropped from train and validation.

Skipped sources: qa/breakers/asr-*.jsonl. Those lines are deliberate speech-to-text mistakes and typos ("thississss",
"reel human"); as reference transcripts they would teach Whistle to make the mistakes.

usage: python3 build_dataset.py SRC_DIR OUT_DIR [--train N] [--validation N] [--test N] [--seed S] [--jobs J]
SRC_DIR holds qa/homeowner-sim/lines.jsonl and qa/breakers/*.jsonl (needle-sales-demo branch claude/project-thread-jv98y4).
"""
import argparse
import glob
import hashlib
import json
import os
import random
import re
import struct
import subprocess
import sys
import tempfile
import wave
from concurrent.futures import ProcessPoolExecutor
from pathlib import Path

RATE = 16000
SPEAKABLE = re.compile(r"[A-Za-z0-9 .,!?'$%&:;\-]*")
TRAIN_VOICES = ("slt", "rms", "kal16")

CONTROL = """The weather should clear up by the weekend.
Please send me the report before Friday afternoon.
My brother moved to Chicago last spring.
We need eggs, milk and a loaf of bread.
The train to the city leaves every twenty minutes.
She plays the piano every evening after dinner.
Can you turn the music down a little?
The library closes early on Sundays.
I left my keys on the kitchen table.
Our meeting was moved to next Tuesday morning.
The dog barked at the mailman again.
He has been learning to cook Italian food.
The museum has a new exhibit about ancient Egypt.
It took us three hours to drive to the coast.
Remember to water the plants while I am away.
The children built a sandcastle near the water.
I think the movie starts at seven thirty.
Our neighbors are painting their fence green.
The coffee shop on the corner makes great bagels.
Please close the window before you leave.
The flight was delayed because of the storm.
My grandmother tells the best stories.
We watched the sunset from the top of the hill.
The printer is out of paper again.
I would like a table for four, please.
The bridge is closed for repairs this week.
She finished the marathon in under four hours.
Let me know if you need a ride to the airport.
The garden looks beautiful in the morning light.
He forgot his umbrella at the restaurant.
The new phone has a much better camera.
We are planning a trip to the mountains in July.
The soup needs a little more salt.
My favorite season is autumn.
The store opens at nine on weekdays.
Turn left at the second traffic light.
The baby finally fell asleep after midnight.
I have to renew my passport before the trip.
The team won the championship last year.
Could you pass me the salt and pepper?
The old house at the end of the street was sold.
They are building a new school downtown.
I read three books on vacation.
The concert was louder than I expected.
Please remember to lock the back door.
The cat likes to sleep in the sunny spot by the window.
We ran out of time before the last question.
The bakery sells fresh bread every morning.
My sister works as a nurse at the hospital.
The river flooded after a week of heavy rain.
""".strip().splitlines()


def norm(text):
    return re.sub(r"[^a-z0-9 ]", "", re.sub(r"\s+", " ", text.lower())).strip()


def styled(text):
    """Whistle writes sentence case with end punctuation; give the targets the same shape."""
    text = re.sub(r"\s+", " ", text).strip().strip("\"")
    text = re.sub(r"\bi\b", "I", text)
    text = re.sub(r"\bi'(m|ll|ve|d)\b", lambda m: "I'" + m.group(1), text)
    if text and text[0].islower():
        text = text[0].upper() + text[1:]
    if text and text[-1] not in ".?!":
        text += "."
    return text


def read_lines(src):
    files = [os.path.join(src, "qa/homeowner-sim/lines.jsonl")]
    files += sorted(f for f in glob.glob(os.path.join(src, "qa/breakers/*.jsonl"))
                    if not os.path.basename(f).startswith("asr-"))
    rows = []
    for f in files:
        with open(f, encoding="utf-8") as h:
            for line in h:
                r = json.loads(line)
                t = r["text"].strip()
                if not t or not SPEAKABLE.fullmatch(t) or not re.search(r"[A-Za-z]", t):
                    continue
                if not 1 <= len(t.split()) <= 40:
                    continue
                rows.append(dict(id=r["id"], split=r["split"], text=t, source=os.path.basename(f)))
    return rows


def synth(text, voice, tempo, profile, seed):
    with tempfile.TemporaryDirectory() as d:
        Path(d, "s.txt").write_text(text, encoding="utf-8")
        chain = f"atempo={tempo:.3f}," if abs(tempo - 1) > 1e-3 else ""
        if profile == "phone":
            chain += "highpass=f=300,lowpass=f=3400,aresample=8000,"
        chain += f"aresample={RATE}"
        raw = subprocess.run(["ffmpeg", "-nostdin", "-v", "error", "-f", "lavfi", "-i",
                              f"flite=textfile=s.txt:voice={voice}", "-af", chain, "-ac", "1",
                              "-f", "s16le", "-c:a", "pcm_s16le", "pipe:1"],
                             cwd=d, check=True, stdout=subprocess.PIPE).stdout
    if profile == "noisy":
        rng = random.Random(seed)
        n = len(raw) // 2
        samples = struct.unpack(f"<{n}h", raw[:2 * n])
        raw = struct.pack(f"<{n}h", *(max(-32768, min(32767, x + rng.randint(-600, 600))) for x in samples))
    return raw


def render(job):
    path, text, voice, tempo, profile, seed = job
    raw = synth(text, voice, tempo, profile, seed)
    lead = b"\0" * (RATE // 5 * 2)
    with wave.open(path, "wb") as w:
        w.setparams((1, 2, RATE, 0, "NONE", "not compressed"))
        w.writeframes(lead + raw + lead)
    return len(raw) / 2 / RATE


def main():
    p = argparse.ArgumentParser()
    p.add_argument("src")
    p.add_argument("out", type=Path)
    p.add_argument("--train", type=int, default=0, help="0 = every eligible fix line")
    p.add_argument("--validation", type=int, default=200)
    p.add_argument("--test", type=int, default=600, help="0 = every eligible held line")
    p.add_argument("--seed", type=int, default=7)
    p.add_argument("--jobs", type=int, default=os.cpu_count())
    a = p.parse_args()
    rng = random.Random(a.seed)
    rows = read_lines(a.src)
    held = [r for r in rows if r["split"] == "held"]
    fix = [r for r in rows if r["split"] == "fix"]

    def dedupe(items):
        seen, out = set(), []
        for r in items:
            k = norm(r["text"])
            if k and k not in seen:
                seen.add(k)
                out.append(r)
        return out

    held, fix = dedupe(held), dedupe(fix)
    rng.shuffle(held)
    rng.shuffle(fix)
    test = held[:a.test] if a.test else held
    blocked = {norm(r["text"]) for r in held} | {norm(t) for t in CONTROL}
    fix = [r for r in fix if norm(r["text"]) not in blocked]
    validation = fix[:a.validation]
    pool = fix[a.validation:]
    train = pool[:a.train] if a.train else pool

    a.out.mkdir(parents=True, exist_ok=True)
    (a.out / "clips").mkdir(exist_ok=True)
    jobs, manifest = [], {}
    for part, items in (("train", train), ("validation", validation), ("test", test),
                        ("control", [dict(id=f"control-{i:03}", text=t, split="control", source="control")
                                     for i, t in enumerate(CONTROL)])):
        rows_out = []
        for i, r in enumerate(items):
            seed = int(hashlib.md5((part + r["id"]).encode()).hexdigest()[:8], 16)
            if part == "train":
                voice = TRAIN_VOICES[i % len(TRAIN_VOICES)]
                tempo = 0.9 + 0.25 * random.Random(seed).random()
                profile = ("clean", "phone", "noisy")[seed % 3]
            elif part == "validation":
                voice, tempo, profile = "kal", 1.0, ("clean", "phone")[i % 2]
            else:
                voice, tempo, profile = "awb", 1.0, ("clean", "phone")[i % 2]
            name = f"clips/{part}-{i:05}.wav"
            jobs.append((str(a.out / name), r["text"], voice, tempo, profile, seed))
            rows_out.append(dict(audio=name, text=styled(r["text"]), language="en", id=r["id"],
                                 source=r["source"], voice=voice, profile=profile, tempo=round(tempo, 3)))
        manifest[part] = rows_out
    with ProcessPoolExecutor(a.jobs) as ex:
        seconds = sum(ex.map(render, jobs, chunksize=16))
    for part, rows_out in manifest.items():
        with open(a.out / f"{part}.jsonl", "w", encoding="utf-8") as h:
            for r in rows_out:
                h.write(json.dumps(r, ensure_ascii=False) + "\n")
    info = dict(counts={k: len(v) for k, v in manifest.items()}, speech_minutes=round(seconds / 60, 1),
                eligible=dict(fix=len(fix), held=len(held)), seed=a.seed)
    (a.out / "manifest.json").write_text(json.dumps(info, indent=2) + "\n")
    print(json.dumps(info))


if __name__ == "__main__":
    main()
