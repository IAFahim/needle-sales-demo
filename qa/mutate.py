import argparse
import json
import sys
from pathlib import Path

PATTERNS = (
    ('case', lambda text: text.upper()),
    ('spacing', lambda text: '  ' + '   '.join(text.split()) + ' '),
    ('punctuation', lambda text: '… ' + text.replace(',', ' — ').rstrip('.?!') + ' …'),
)

def variants(row):
    for name, mutate in PATTERNS:
        changed = [dict(turn, text=mutate(turn['text'])) if turn['text'].strip() else dict(turn)
                   for turn in row['turns']]
        yield dict(row, id=f"{row['id']}.{name}", turns=changed)
    turns = [dict(turn, final=False, expected='Pending') for turn in row['turns']]
    yield dict(row, id=f"{row['id']}.provisional", turns=turns)
    turns = [dict(turn, quality=0.10, expected='Unclear' if turn['final'] else 'Pending')
             for turn in row['turns']]
    yield dict(row, id=f"{row['id']}.low-quality", turns=turns)

def main():
    p = argparse.ArgumentParser(description='Derive a held-out robustness set, never training rows.')
    p.add_argument('cases', type=Path)
    a = p.parse_args()
    count = 0
    with a.cases.open(encoding='utf-8') as stream:
        for line in stream:
            row = json.loads(line)
            if row['split'] != 'holdout':
                continue
            for variant in variants(row):
                print(json.dumps(variant, ensure_ascii=False))
                count += 1
    if not count:
        sys.exit('No held-out conversations to mutate')

if __name__ == '__main__':
    main()
