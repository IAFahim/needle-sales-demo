import argparse
import collections
import json
import re
import subprocess
import sys
from pathlib import Path

EXPECTED_ROUNDS = set(range(1, 101)) | set(range(104, 404))
LIVE_EVIDENCE = 'not-measured'

def read_rounds(learning):
    log = (learning / 'debate/rounds.md').read_text(encoding='utf-8')
    matches = re.findall(r'^### Round (\d+)\. Winner: (Designer|Breaker)\s*$', log, re.M)
    rounds = {int(number): winner for number, winner in matches}
    if len(matches) != len(rounds) or set(rounds) != EXPECTED_ROUNDS:
        raise ValueError('Merged design log must contain every original and follow-up round exactly once')
    with (learning / 'debate/batches/summary.tsv').open(encoding='utf-8') as stream:
        rows = [line.rstrip('\r\n').split('\t') for line in stream]
    seen = set()
    for row in rows:
        if len(row) != 5:
            raise ValueError('Expected five columns in every batch row')
        number = int(row[0])
        if number in seen or number < 104 or rounds.get(number) != row[1] or not row[2]:
            raise ValueError(f'Invalid or conflicting batch row {number}')
        seen.add(number)
    if seen != set(range(104, 404)):
        raise ValueError('Follow-up batch ledger must account for rounds 104 through 403')
    return rounds

def read_atlas(learning, rounds):
    atlas = json.loads((learning / 'states/states.json').read_text(encoding='utf-8'))
    names, group_names, references = set(), set(), set()
    groups = []
    for group in atlas:
        name = group['g']
        if not name or name in group_names or not group['s']:
            raise ValueError(f'Empty or duplicate group: {name}')
        group_names.add(name)
        for state, description, numbers in group['s']:
            if not state or not description or state in names or set(numbers) - rounds.keys():
                raise ValueError(f'Invalid atlas state or reference: {state}')
            names.add(state)
            references.update(numbers)
        groups.append({'group': name, 'states': len(group['s'])})
    if (len(group_names), len(names)) != (9, 96):
        raise ValueError(f'Unexpected atlas size: {len(group_names)} groups / {len(names)} states')
    return groups, names, references

def main():
    parser = argparse.ArgumentParser(description='Verify the design corpus; optionally run the offline state checks.')
    parser.add_argument('learning', type=Path)
    parser.add_argument('--run-state-checks', action='store_true')
    args = parser.parse_args()
    rounds = read_rounds(args.learning)
    groups, names, references = read_atlas(args.learning, rounds)
    if args.run_state_checks:
        project = Path(__file__).resolve().parents[1] / 'checks' / 'Checks.csproj'
        subprocess.run(['dotnet', 'run', '--project', str(project), '-c', 'Release'], check=True, stdout=sys.stderr)
    print(json.dumps({
        'design_rounds': len(rounds),
        'design_verdicts': dict(collections.Counter(rounds.values())),
        'atlas_states': len(names),
        'atlas_groups': groups,
        'rounds_referenced_by_atlas': len(references),
        'executable_offline_state_checks': 'passed' if args.run_state_checks else 'not-run',
        'live_call_model_accuracy': LIVE_EVIDENCE,
        'production_release_certification': LIVE_EVIDENCE,
    }, indent=2))
    return 0

if __name__ == '__main__':
    try:
        sys.exit(main())
    except (KeyError, ValueError, OSError, subprocess.CalledProcessError) as error:
        print(error, file=sys.stderr)
        sys.exit(1)
