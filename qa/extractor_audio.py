import argparse
from hashlib import sha256
import json
from pathlib import Path
import sys
import tempfile

from audio_fuzz import distort, synth, write_wav

OUT = Path(__file__).resolve().parent.parent / 'data' / 'plan-audio' / 'extractor'
SEED = 571011
VOICES = ('slt', 'rms')
PROFILES = ('clean', 'phone')
PHRASES = {
    'date-correction': 'Friday. No, wait, Saturday.',
    'date-monthname': 'December twenty fourth, please.',
    'date-retracted': 'Friday, no wait.',
    'time-words': 'Three thirty in the afternoon.',
    'inquiry-correction': 'We have two EVs, sorry, three.',
    'inquiry-ellipsis': 'We have two EVs and two more.',
    'hazard-caught': 'The inverter just caught fire.',
    'optout-mixed': 'We have two EVs, but take me off your list.',
    'decline-mixed': 'No thanks, we have two EVs.',
    'callback-time': 'Call me back Friday at three p.m.',
}


def digest(path):
    return sha256(path.read_bytes()).hexdigest()


def make(out):
    out.mkdir(parents=True, exist_ok=True)
    media = {}
    with tempfile.TemporaryDirectory() as temp:
        for i, (key, phrase) in enumerate(PHRASES.items()):
            for j, voice in enumerate(VOICES):
                raw = synth(phrase, voice, Path(temp))
                for profile in PROFILES:
                    path = out / f'{key}-{voice}-{profile}.wav'
                    write_wav(path, distort(raw, profile, SEED + i * 103 + j)[0])
                    media[path.name] = digest(path)
    manifest = dict(media=media, phrases=PHRASES)
    (out / 'manifest.json').write_text(json.dumps(manifest, indent=2, ensure_ascii=False) + '\n', encoding='utf-8')
    return manifest


def check(out):
    manifest = json.loads((out / 'manifest.json').read_text(encoding='utf-8'))
    bad = [name for name, value in manifest['media'].items() if digest(out / name) != value]
    expected = {f'{k}-{v}-{p}.wav' for k in PHRASES for v in VOICES for p in PROFILES}
    ok = not bad and set(manifest['media']) == expected and manifest['phrases'] == PHRASES
    print(json.dumps(dict(files=len(manifest['media']), mismatched=bad, ok=ok)))
    return ok


def main():
    p = argparse.ArgumentParser(description='Synthetic flite speech for the extractor break cases. Not measured.')
    p.add_argument('action', choices=('make', 'check'))
    p.add_argument('--out', type=Path, default=OUT)
    args = p.parse_args()
    if args.action == 'make':
        make(args.out)
        return 0
    return 0 if check(args.out) else 1


if __name__ == '__main__':
    sys.exit(main())
