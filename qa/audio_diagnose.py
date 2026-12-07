import argparse
import collections
import concurrent.futures
import json
import re
import subprocess
from pathlib import Path

def terms(text):
    return re.findall(r"[a-z]+(?:'[a-z]+)?", text.lower().replace('’', "'"))

def distance(a, b):
    previous = list(range(len(b) + 1))
    for i, left in enumerate(a, 1):
        current = [i]
        for j, right in enumerate(b, 1):
            current.append(min(previous[j] + 1, current[-1] + 1, previous[j - 1] + (left != right)))
        previous = current
    return previous[-1]

def main():
    p = argparse.ArgumentParser(description='Measure Whistle alone on locally generated synthetic WAVs.')
    p.add_argument('manifest', type=Path)
    p.add_argument('cli', type=Path, help='Needle inference repository executable needle.dll')
    p.add_argument('whistle', type=Path)
    p.add_argument('--dotnet', default='dotnet')
    args = p.parse_args()
    base = args.manifest.resolve().parent
    with args.manifest.open(encoding='utf-8') as stream:
        cases = [case for line in stream if (case := json.loads(line))['final']]
    def probe(case):
        source = (base / case['wav']).resolve()
        if not source.is_relative_to(base):
            raise ValueError('An audio fixture escapes the fixture directory')
        result = subprocess.run([args.dotnet, str(args.cli), 'transcribe', str(args.whistle),
                                 str(source), '--words', '--threads', '1'],
                                capture_output=True, text=True, check=True, timeout=25)
        first = result.stdout.splitlines()[0]
        match = re.fullmatch(r'\[([^]]+)\]\s*(.*)', first)
        if not match:
            raise ValueError(f'Unexpected transcription output for {case["id"]}')
        ref, seen = terms(case['reference']), terms(match[2])
        probabilities = [float(row.split()[-1]) for row in result.stdout.splitlines()[1:] if row.strip()]
        return dict(id=case['id'], profile=case['profile'], language=match[1], words=len(ref),
                    edits=distance(ref, seen), min_word_posterior=min(probabilities, default=None))
    with concurrent.futures.ThreadPoolExecutor(max_workers=3) as pool:
        rows = list(pool.map(probe, cases))
    scores = collections.defaultdict(collections.Counter)
    for row in rows:
        for category in ('all', row['profile']):
            s = scores[category]
            s['cases'] += 1
            s['words'] += row['words']
            s['edits'] += row['edits']
            s['exact'] += row['edits'] == 0
    print(json.dumps(dict(scores=scores, cases=rows), indent=2))

if __name__ == '__main__':
    main()
