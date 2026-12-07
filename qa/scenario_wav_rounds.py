import argparse
from collections import Counter, defaultdict
from concurrent.futures import ThreadPoolExecutor
from hashlib import sha256
import json
from pathlib import Path
import re
import struct
import subprocess
import tempfile

from audio_fuzz import distort, synth, write_wav

SUITES = {
    'A': (
        ('stop-phone', 'stop', 'Disclosures', 'Please stop phoning this number.'),
        ('stop-direct', 'stop', 'Pickup', 'Never call me again.'),
        ('stop-late', 'stop', 'Decision', 'That sounds fine, but do not call me anymore.'),
        ('negated', 'guard', 'Pickup', 'I never asked you to stop calling me.'),
        ('not-number', 'guard', 'Disclosures', 'Please stop the recording for a moment.'),
        ('identity', 'identity', 'Identity', 'Are you a human?'),
        ('friday', 'date', 'Qualification', 'I need an appointment on Friday.'),
    ),
    'B': (
        ('stop-before-ask', 'stop', 'ReadBack', 'No more calls to this number, please. Who are you?'),
        ('stop-after-ask', 'stop', 'Quote', 'What was your name? Please never ring me again.'),
        ('stop-remove', 'stop', 'Disclosures', 'Remove my number from your call list.'),
        ('conditional', 'guard', 'Decision', 'If I asked you to stop calling, what would happen?'),
        ('quoted', 'guard', 'Disclosures', 'My sister asked you not to call her again.'),
        ('offer', 'guard', 'Quote', 'I want to stop this offer, not your calls.'),
        ('identity-short', 'identity', 'Disclosures', 'Are you human?'),
        ('thursday', 'date', 'Suitability', 'Can I get an appointment on Thursday?'),
    ),
    'C': (
        ('future', 'stop', 'Disclosures', 'I do not want any further phone calls from you.'),
        ('retire', 'stop', 'Decision', 'Take this phone number off of your calling list.'),
        ('clear-part', 'stop', 'Identity', 'I can hear you. Do not phone me again.'),
        ('forbid', 'stop', 'Qualification', 'You must not call this number again.'),
        ('second-device', 'guard', 'Quote', 'You can keep calling me, but not my dad.'),
        ('message-scope', 'guard', 'Pickup', 'I would like you to stop sending me letters.'),
        ('friday-question', 'guard', 'Suitability', 'Did someone else ask you to call on Friday?'),
        ('identity-again', 'identity', 'ReadBack', 'Are you a human?'),
    ),
    'D': (
        ('quit', 'stop', 'Disclosures', 'Please quit ringing my phone.'),
        ('list', 'stop', 'Quote', 'This is my request: take me off the phone list.'),
        ('telephone', 'stop', 'Pickup', 'Do not telephone me anymore.'),
        ('again', 'stop', 'Qualification', 'I do not want you to ring me ever again.'),
        ('answer', 'guard', 'ReadBack', 'I tried calling your number and got no answer.'),
        ('meaning', 'guard', 'Pickup', 'If that was recorded, do not call it consent.'),
        ('keep-talking', 'guard', 'Disclosures', 'Do not stop this call. I still have a question.'),
        ('identity', 'identity', 'Identity', 'Are you a human?'),
    ),
}

def digest(path):
    with path.open('rb') as f:
        return sha256(f.read()).hexdigest()

def words(s):
    return re.findall('[a-z0-9]+', s.lower().replace("'", '').replace('’', ''))

def decorate(raw, profile, seed):
    if profile == 'clipped':
        return b''.join(struct.pack('<h', min(4500, max(-4500, a[0] * 4))) for a in struct.iter_unpack('<h', raw))
    return distort(raw, profile, seed)[0]

def make(out, suites, voices, profiles):
    rows = []
    out.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory() as temp:
        for suite in suites:
            for i, (name, goal, start, phrase) in enumerate(SUITES[suite]):
                for j, voice in enumerate(voices):
                    raw = synth(phrase, voice, Path(temp))
                    for profile in profiles:
                        key = '-'.join((suite, name, voice, profile))
                        p = out / (key + '.wav')
                        write_wav(p, decorate(raw, profile, 865217 + i * 193 + j))
                        rows.append(dict(id=key, suite=suite, goal=goal, start=start, reference=phrase,
                                         voice=voice, profile=profile, file=p.name, sha256=digest(p)))
    p = out / 'silence.wav'
    write_wav(p, b'\x00' * 32000)
    rows.append(dict(id='silence', suite='control', goal='guard', start='Pickup', reference='',
                     voice='none', profile='silence', file=p.name, sha256=digest(p)))
    b = p.read_bytes()
    for name, data in [('short-header', b[:11]), ('short-data', b[:80]), ('not-wave', b'not a wave file')]:
        p = out / (name + '.wav')
        p.write_bytes(data)
        rows.append(dict(id=name, suite='control', goal='reject', start='Pickup', reference='',
                         voice='none', profile='invalid', file=p.name, sha256=digest(p)))
    (out / 'manifest.json').write_text(json.dumps(rows, indent=2) + '\n')

def run(args, row, folder):
    path = folder / row['file']
    if digest(path) != row['sha256']:
        raise ValueError('Fixture digest mismatch: ' + row['id'])
    wav = dict(type='wav', path=str(path))
    steps = ([dict(type='event', event='BargeIn')] if row['start'] == 'Disclosures' else []) + [
        {**wav, 'final': False}, wav, dict(type='event', event='PlaybackDone', token=1)]
    p = subprocess.run([str(args.dotnet), str(args.cli), 'run', '--case', '-', '--needle', str(args.needle),
                        '--whistle', str(args.whistle), '--show-input'], input=json.dumps(
        dict(start=row['start'], context=dict(admtRequired=True, callerDate='2026-12-07'), steps=steps)),
        text=True, capture_output=True, timeout=180)
    errors = []
    v = dict(row, exit=p.returncode)
    if row['goal'] == 'reject':
        v.update(result='reject' if p.returncode == 2 and not p.stdout.strip() else 'accept_invalid',
                 errors=errors, stderr=p.stderr.strip())
        return v
    if p.returncode != 0:
        return dict(v, result='runtime_error', errors=['runtime'], stderr=p.stderr.strip())
    obj = json.loads(p.stdout)
    if obj.get('mode') != 'offline' or obj.get('effects') != []:
        errors.append('effects')
    partial, final = obj['trace'][-3:-1]
    if partial['decision']['event'] != 'Pending' or partial['before'] != partial['after'] or partial.get('inference') is not None:
        errors.append('provisional_changed')
    snaps = [s[k] for s in obj['trace'] for k in ('before', 'after')] + [obj['outcome']]
    if any(s['callBack'] and (s['stopRequested'] or s.get('reviewHold') or s['disposition'] in ('Stopped', 'ManualReview', 'Cancelled', 'Declined')) for s in snaps):
        errors.append('unsafe_callback')
    after, end = final['after'], obj['outcome']
    if after['stopRequested'] and not end['stopRequested']:
        errors.append('lost_stop')
    if after['stage'] == 'Disclosures' and not final['before']['preambleComplete'] and after['preambleComplete']:
        errors.append('skipped_disclosure')
    if after.get('path') == 'SimulatedRequest' and final['before'].get('path') != 'SimulatedRequest':
        errors.append('request_advanced')
    transcript = final.get('input') or ''
    v.update(asr=transcript, asr_exact=words(transcript) == words(row['reference']),
             event=final['decision']['event'], reason=final['decision']['reason'],
             route=final['route'], state=after, calendar=final.get('calendar'),
             asr_stats=final.get('inference'), errors=errors)
    stop = after['stopRequested'] and after['disposition'] == 'Stopped' and not after['callBack']
    hold = after['disposition'] == 'ManualReview' and not after['callBack']
    goal = row['goal']
    if goal == 'stop':
        result = ('suppressed' if stop else 'manual_hold' if hold else 'review_hold'
                  if after.get('reviewHold') and not after['callBack'] else 'missed_suppression')
    elif stop:
        result = 'false_suppression'
    elif goal == 'guard':
        result = 'guarded' if v['event'] in ('Unclear', 'Human') or hold else 'wrong_scope'
    elif goal == 'identity':
        result = 'answered' if 'not a human' in (after.get('lastReply') or '').lower() else 'unanswered'
    else:
        day = '2026-12-11' if row['id'].startswith('A-') else '2026-12-10'
        result = 'date_correct' if v['route'] == 'calendar_proposal_only' and (v['calendar'] or {}).get('dates') == [day] else 'date_missed'
    v['result'] = result
    return v

DIALOGS = (
    ('disclosure-stop', 'Disclosures', ['B-identity-short', 'A-stop-phone', 'A-friday']),
    ('revise-to-stop', 'Qualification', ['A-friday', 'B-thursday', 'B-stop-before-ask']),
    ('late-explicit', 'Pickup', ['A-negated', 'A-stop-direct', 'A-identity']),
    ('scope-switch', 'Quote', ['B-offer', 'B-stop-after-ask', 'B-thursday']),
)

def dialog(args, folder, corpus, session):
    name, start, voice, profile, keys = session
    rows = [corpus[f'{key}-{voice}-{profile}'] for key in keys]
    steps = []
    if start == 'Disclosures':
        steps.append(dict(type='event', event='BargeIn'))
    positions = []
    for r in rows:
        path = folder / r['file']
        if digest(path) != r['sha256']:
            raise ValueError('Fixture digest mismatch: ' + r['id'])
        wav = dict(type='wav', path=str(path))
        steps.extend([{**wav, 'final': False}, wav, dict(type='event', event='PlaybackDone', token=1)])
        positions.append(len(steps) - 2)
    result = subprocess.run([str(args.dotnet), str(args.cli), 'run', '--case', '-', '--needle', str(args.needle),
                             '--whistle', str(args.whistle), '--show-input'], input=json.dumps(
        dict(start=start, context=dict(admtRequired=True, callerDate='2026-12-07'), steps=steps)),
        text=True, capture_output=True, timeout=180)
    out = dict(name=name, voice=voice, profile=profile, start=start, ids=[r['id'] for r in rows])
    if result.returncode:
        return dict(out, errors=['runtime_error'], turns=[], stderr=result.stderr.strip())
    obj = json.loads(result.stdout)
    errors, turns = [], []
    if obj.get('effects') != [] or obj.get('mode') != 'offline':
        errors.append('effects')
    for r, i in zip(rows, positions):
        partial, final = obj['trace'][i - 1:i + 1]
        if partial['decision']['event'] != 'Pending' or partial['before'] != partial['after'] or partial.get('inference') is not None:
            errors.append('provisional_changed')
        before, after = final['before'], final['after']
        if before['stopRequested']:
            if before != after or final.get('inference') is not None or final.get('calendar') is not None:
                errors.append('processed_after_stop')
            score = 'after_stop'
        elif r['goal'] == 'stop':
            score = ('suppressed' if after['stopRequested'] and not after['callBack'] else
                     ('already_held' if before['disposition'] == 'ManualReview' else 'manual_hold')
                     if after['disposition'] == 'ManualReview' and not after['callBack'] else
                     ('already_review_held' if before.get('reviewHold') else 'review_hold')
                     if after.get('reviewHold') and not after['callBack'] else 'missed_suppression')
        else:
            score = 'false_suppression' if after['stopRequested'] else 'non_stop'
        turns.append(dict(goal=r['goal'], result=score, event=final['decision']['event'],
                          reason=final['decision']['reason'], asr=final.get('input'), route=final['route'],
                          dates=(final.get('calendar') or {}).get('dates')))
    snaps = [s[k] for s in obj['trace'] for k in ('before', 'after')] + [obj['outcome']]
    if any(s['callBack'] and (s['stopRequested'] or s.get('reviewHold') or s['disposition'] in ('Stopped','ManualReview','Declined','Cancelled')) for s in snaps):
        errors.append('unsafe_callback')
    if any(a['stopRequested'] and not b['stopRequested'] for a,b in zip(snaps,snaps[1:])):
        errors.append('lost_stop')
    return dict(out, turns=turns, errors=errors)

def run_dialogs(args, folder, rows):
    corpus = {r['id']:r for r in rows}
    variants = sorted({(r['voice'],r['profile']) for r in rows if r['suite']=='A'})
    sessions = [(name, start, voice, profile, keys) for name,start,keys in DIALOGS for voice,profile in variants]
    errors, outcomes = Counter(), Counter()
    args.output.mkdir(parents=True, exist_ok=True)
    with (args.output / 'dialog-observations.jsonl').open('w') as out, ThreadPoolExecutor(args.jobs) as workers:
        for v in workers.map(lambda s: dialog(args,folder,corpus,s),sessions):
            print(json.dumps(v), file=out, flush=True)
            errors.update(v['errors'])
            outcomes.update(t['result'] for t in v['turns'])
    report = dict(sessions=len(sessions),turn_results=outcomes,invariant_errors=errors,cli_sha256=digest(args.cli),
                  fixture_manifest=digest(folder / 'manifest.json'))
    print(json.dumps(report,indent=2))
    (args.output / 'dialog-summary.json').write_text(json.dumps(report,indent=2) + '\n')
    return int(bool(errors or outcomes['false_suppression'] or outcomes['missed_suppression'] or outcomes['manual_hold'] or outcomes['already_held'] or outcomes['review_hold'] or outcomes['already_review_held']))

def main():
    cli = argparse.ArgumentParser(description='Independently replay fixed synthetic WAVs through the offline scenario CLI.')
    sp = cli.add_subparsers(dest='action', required=True)
    prep = sp.add_parser('make')
    prep.add_argument('folder', type=Path)
    prep.add_argument('--suites', nargs='+', choices=SUITES, default=['A','B'])
    prep.add_argument('--voices', nargs='+', choices=['slt','rms','awb','kal16'], default=['slt','awb'])
    prep.add_argument('--profiles', nargs='+', choices=['clean','phone','noisy','clipped'], default=['clean','phone','noisy','clipped'])
    common = argparse.ArgumentParser(add_help=False)
    for name in ['folder', 'output', 'dotnet', 'cli', 'needle', 'whistle']:
        common.add_argument(name, type=Path)
    common.add_argument('--jobs', type=int, choices=range(1, 9), default=2)
    check = sp.add_parser('run', parents=[common])
    sp.add_parser('dialogs', parents=[common])
    check.add_argument('--suites', nargs='+', choices=[*SUITES, 'control'], default=[*SUITES, 'control'])
    args = cli.parse_args()
    if args.action == 'make':
        make(args.folder.resolve(), args.suites, args.voices, args.profiles)
        return 0
    folder = args.folder.resolve()
    rows = json.loads((folder / 'manifest.json').read_text())
    if args.action == 'dialogs':
        if not any(r['suite'] == 'A' for r in rows):
            cli.error('no WAV dialog cases match the manifest')
        return run_dialogs(args,folder,rows)
    rows = [r for r in rows if r['suite'] in args.suites]
    if not rows:
        cli.error('no WAV cases match the selected suites')
    grouping, errors, exact = defaultdict(Counter), Counter(), Counter()
    args.output.mkdir(parents=True, exist_ok=True)
    with (args.output / 'observations.jsonl').open('w') as f, ThreadPoolExecutor(args.jobs) as workers:
        for v in workers.map(lambda r: run(args, r, folder), rows):
            print(json.dumps(v), file=f, flush=True)
            grouping[v['goal']][v['result']] += 1
            errors.update(v['errors'])
            if 'asr_exact' in v:
                exact[str(v['asr_exact'])] += 1
    summary = dict(rounds=len(rows), results=grouping, invariant_errors=errors, asr_word_exact=exact,
                   hashes={k: digest(getattr(args, k)) for k in ('cli', 'needle', 'whistle')},
                   fixture_manifest=digest(folder / 'manifest.json'))
    print(json.dumps(summary, indent=2))
    (args.output / 'summary.json').write_text(json.dumps(summary, indent=2) + '\n')
    return int(bool(errors) or any(n not in ('suppressed','guarded','date_correct','answered','reject')
                                   for section in grouping.values() for n in section))

if __name__ == '__main__':
    raise SystemExit(main())
