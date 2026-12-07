import argparse
import collections
import json
import sys
from pathlib import Path

def read_rows(path):
    rows = {}
    with path.open(encoding='utf-8') as stream:
        for line in stream:
            row = json.loads(line)
            key = row['id']
            if key in rows:
                raise ValueError(f'Duplicate case: {key}')
            rows[key] = row
    return rows

def main():
    p = argparse.ArgumentParser(description='Stream audio cases to the offline CLI or score its predictions.')
    p.add_argument('manifest', type=Path)
    p.add_argument('--predictions', type=Path)
    args = p.parse_args()
    cases = read_rows(args.manifest)
    if not cases:
        raise ValueError('Empty manifest')
    if args.predictions is None:
        parent = args.manifest.resolve().parent
        for key, case in cases.items():
            path = (parent / case['wav']).resolve()
            if not path.is_relative_to(parent):
                raise ValueError(f'Audio fixture escapes its directory: {key}')
            print(json.dumps(dict(id=key, turn=0, path=str(path), final=case['final'])))
        return 0
    predictions = read_rows(args.predictions)
    if set(predictions) - cases.keys():
        raise ValueError('Unrecognized prediction id')
    scores = collections.defaultdict(collections.Counter)
    misses = []
    for key, case in cases.items():
        prediction = predictions.get(key, {})
        if prediction and prediction.get('turn') != 0:
            raise ValueError(f'Unexpected turn for WAV: {key}')
        event = prediction.get('event', 'Missing')
        expected = case['expected']
        for category in ('all', 'profile:' + case['profile'], 'voice:' + case['voice']):
            scores[category]['cases'] += 1
            scores[category]['exact'] += event == expected
        if event != expected:
            misses.append(dict(id=key, expected=expected, observed=event, reason=prediction.get('reason')))
    print(json.dumps(dict(scores=scores, misses=misses), indent=2))
    return 1 if misses else 0

if __name__ == '__main__':
    try:
        sys.exit(main())
    except (OSError, ValueError, KeyError) as error:
        print(error, file=sys.stderr)
        sys.exit(2)
