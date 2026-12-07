import argparse
import hashlib
import json
import re
import tempfile
from collections import Counter
from pathlib import Path

from audio_fuzz import distort, synth, write_wav
from evaluate import corpus, selected

def main():
    p = argparse.ArgumentParser(description='Generate train-only synthetic Whistle pilot partitions.')
    p.add_argument('cases', type=Path)
    p.add_argument('output', type=Path)
    args = p.parse_args()
    turns = list(selected(corpus(args.cases), 'train').values())
    safe = re.compile(r"[^a-zA-Z.,!? '\u2019-]")
    eligible = [t for t in turns if t['final'] and t['quality'] >= 0.5 and
                3 <= len(t['text'].split()) <= 40 and not safe.search(t['text'])]
    families = sorted({t['family'] for t in eligible},
                      key=lambda name: hashlib.sha256(('whistle-pilot-v1:' + name).encode()).digest())
    if len(families) < 7:
        raise ValueError('Whistle pilot needs at least seven known training families')
    bins = {name: 'validation' if i < 2 else 'test' if i < 4 else 'train'
            for i, name in enumerate(families)}
    parts = ('train', 'validation', 'test')
    args.output.mkdir(parents=True, exist_ok=True)
    assets = args.output / 'clips'
    assets.mkdir(exist_ok=True)
    rows = {part: [] for part in parts}
    with tempfile.TemporaryDirectory() as td:
        for i, turn in enumerate(eligible):
            part = bins[turn['family']]
            text = turn['text']
            filename = f'clips/{part}-{i:04}.wav'
            voice = {'train': 'slt', 'validation': 'rms', 'test': 'awb'}[part]
            samples = synth(text, voice, Path(td))
            samples, _ = distort(samples, 'phone' if i % 3 == 0 else 'clean', 8401 + i)
            write_wav(args.output / filename, samples)
            rows[part].append(dict(audio=filename, text=text, language='en'))
    for part in parts:
        with (args.output / f'{part}.jsonl').open('w', encoding='utf-8') as stream:
            for row in rows[part]:
                print(json.dumps(row, ensure_ascii=False), file=stream)
    print(json.dumps(dict(clips={k: len(v) for k,v in rows.items()}, families=Counter(bins.values())),
                     indent=2))

if __name__ == '__main__':
    main()
