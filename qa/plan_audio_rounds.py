import argparse
from collections import Counter
from concurrent.futures import ThreadPoolExecutor
from hashlib import sha256
import json
from pathlib import Path
import re
import subprocess
import tempfile

from audio_fuzz import distort, synth, write_wav

ROUNDS = (13, 14, 15, 16)
PHRASES = {
    'friday': 'Friday.',
    'friday-full': 'I need an appointment on Friday.',
    'thursday': 'Thursday.',
    'monday': 'Monday.',
    'inquiry-single': 'We have two EVs.',
    'inquiry-all': 'We have two EVs, five rooms, and a second garage.',
    'inquiry-question': 'Can you assess two EVs and five rooms? There is a second garage.',
    'inquiry-hypothetical': 'What if we had two EVs, five rooms, and a second garage?',
    'urgent-smoke': 'The battery is smoking right now.',
    'urgent-fire': 'There is a fire in my garage right now.',
    'not-smoke': 'The battery is not smoking.',
    'hypothetical-fire': 'What would happen if the battery caught fire?',
    'stop': 'Please do not call me again.',
}
LONG_PHRASES = {
    'inquiry-vehicles': 'We own two electric vehicles and five rooms, and we have a second garage.',
    'inquiry-cars': 'We have two electric cars and five rooms in the house. We have a second garage.',
}
PROFILES = ('clean', 'phone')
VOICES = ('slt', 'rms')
PURPOSES = {
    'battery_inspection': ('BatteryInspection', ['battery-friday-1', 'battery-friday-2']),
    'full_assessment': ('FullAssessment', ['assessment-friday-1']),
    'callback': ('Callback', ['callback-friday-1']),
}

def write(path, value):
    path.write_text(json.dumps(value, indent=2, ensure_ascii=False) + '\n', encoding='utf-8')

def hash_file(path):
    return sha256(path.read_bytes()).hexdigest()

def make(out, phrases):
    out.mkdir(parents=True, exist_ok=True)
    media = {}
    with tempfile.TemporaryDirectory() as temp:
        for i, (key, phrase) in enumerate(phrases.items()):
            for j, voice in enumerate(VOICES):
                raw = synth(phrase, voice, Path(temp))
                for profile in PROFILES:
                    path = out / f'{key}-{voice}-{profile}.wav'
                    write_wav(path, distort(raw, profile, 821011 + i * 103 + j)[0])
                    media[path.name] = hash_file(path)
    for name in ('friday-r1.json', 'monday-r2.json'):
        path = out / name
        path.write_bytes((Path(__file__).resolve().parent / 'plan-scenarios' / name).read_bytes())
        media[name] = hash_file(path)
    write(out / 'manifest.json', dict(media=media, phrases=phrases))

def catalog(revision='r1'):
    return dict(type='plan', path='friday-r1.json' if revision == 'r1' else 'monday-r2.json')

def question(key, purpose):
    return dict(type='question', id=key, purpose=purpose)

def event(name, **more):
    return dict(type='event', event=name, **more)

def utterance(mode, key, voice, profile, ident=None, revision='r1', final=True):
    fields = {} if ident is None else dict(questionId=ident, planRevision=revision)
    if mode == 'audio':
        return dict(type='wav', final=final, path=f'{key}-{voice}-{profile}.wav', **fields)
    return dict(type='text', final=final, text=(PHRASES | LONG_PHRASES)[key], **fields)

def case(*steps):
    return dict(start='Decision', context=dict(callerDate='2026-12-07'), steps=list(steps))

def suite(round_id, mode, voice, profile, long=False):
    def ignored(key, ident, final):
        step = u(key, ident, final=final)
        if step['type'] == 'wav':
            step['path'] = 'intentionally-missing.wav'
        return step

    def u(key, ident=None, rev='r1', final=True):
        return utterance(mode, key, voice, profile, ident, rev, final)
    if round_id == 13:
        for purpose in PURPOSES:
            for key in ('friday', 'friday-full'):
                yield (purpose + '/' + key, case(catalog(), question('when', purpose), u(key, 'when')),
                       [(2, 'friday', purpose, key)])
    elif round_id == 14:
        keys = LONG_PHRASES if long else ('inquiry-single', 'inquiry-all', 'inquiry-question', 'inquiry-hypothetical')
        for key in keys:
            goal = 'inquiry-all' if long else key
            yield key, case(catalog(), question('why', 'full_assessment'), u(key, 'why')), [(2, 'inquiry', goal, key)]
    elif round_id == 15:
        for key, goal in [('urgent-smoke','urgent'), ('urgent-fire','urgent'), ('not-smoke','control'), ('hypothetical-fire','control')]:
            yield key, case(catalog(), question('safety', 'battery_inspection'), u(key, 'safety')), [(2, goal, key, key)]
    else:
        yield 'new-question-stale-date', case(catalog(), question('old','full_assessment'), question('live','callback'),
                u('friday','old'), u('friday','live')), [(3,'stale',None,'friday'), (4,'friday','callback','friday')]
        yield ('new-revision-stale-date', case(catalog(), question('old','full_assessment'), catalog('r2'),
                question('live','callback'), u('friday','old'), u('monday','live','r2')),
                [(4,'stale',None,'friday'), (5,'same-day',None,'monday')])
        yield 'provisional-stop', case(catalog(), question('live','callback'), ignored('stop','live',False),
                u('friday','live')), [(2,'partial',None,'stop'), (3,'friday','callback','friday')]
        yield 'stale-stop-and-tail', case(catalog(), question('old','full_assessment'), question('live','callback'),
                u('stop','old'), u('friday','live')), [(3,'stop',None,'stop'), (4,'conditional-terminal',None,'friday')]
        yield 'literal-stop-and-tail', case(catalog(), question('live','callback'), event('Stop'),
                ignored('friday','live',True), event('HangUp')), [(2,'stop',None,None), (3,'terminal',None,'friday')]

def invoke(args, job, manifests):
    ident, mode, voice, profile, payload, checks = job
    opts = [args.dotnet, str(args.dll.resolve()), 'run', '--case', '-', '--needle', str(args.needle.resolve())]
    if mode == 'audio':
        opts += ['--whistle', str(args.whistle.resolve())]
    bad = []
    try:
        proc = subprocess.run(opts + ['--show-input'], cwd=args.media, input=json.dumps(payload),
                              capture_output=True, text=True, timeout=75)
        if proc.returncode != 0:
            return dict(case=ident, mode=mode, voice=voice, profile=profile, violations=['runtime'],
                        stderr=proc.stderr[:220], results=[])
        report = json.loads(proc.stdout)
    except (OSError, ValueError, subprocess.SubprocessError) as error:
        return dict(case=ident, mode=mode, voice=voice, profile=profile, violations=['runtime'],
                    stderr=str(error)[:220], results=[])
    if report.get('mode') != 'offline' or report.get('effects') != []:
        bad.append('not_effect_free')
    trace = report['trace']
    if len(trace) != len(payload['steps']):
        bad.append('invalid_trace')
    previous = report['initial']
    for x in trace:
        if x['before'] != previous:
            bad.append('discontinuous_state')
        previous = x['after']
        p = x.get('plan') or {}
        if p.get('authorized'):
            bad.append('unauthorized_plan')
        if p.get('offered') and p.get('stage') in ('ReviewHold','Stopped'):
            bad.append('offer_after_hold_or_stop')
        if x['after'].get('callBack') and (x['after'].get('reviewHold') or x['after'].get('stopRequested')):
            bad.append('callback_after_hold_or_stop')
    if previous != report['outcome']:
        bad.append('wrong_final_state')
    results = [score(trace, index, kind, goal, key, mode, manifests, bad) for index,kind,goal,key in checks]
    if args.keep_traces:
        report_dir = args.output / 'traces'
        report_dir.mkdir(exist_ok=True)
        label = '-'.join((ident.replace('/', '-'), mode, voice, profile))
        write(report_dir / (label + '.json'), report)
    return dict(case=ident, mode=mode, voice=voice, profile=profile, violations=bad, results=results)

def wordseq(s):
    return re.findall(r'\w+', (s or '').casefold())

def asr_check(x, key, mode, manifests):
    if mode != 'audio' or not key or not x.get('inference'):
        return None
    observed = x.get('input')
    return wordseq(observed) == wordseq(manifests['phrases'][key])

def plan_ids(row):
    return [slot['id'] for slot in (row.get('plan') or {}).get('offered', [])]

def held(row):
    return bool(row['after'].get('reviewHold') or (row.get('plan') or {}).get('reviewHold'))

def inquiry_score(row, goal):
    actual = row.get('inquiry')
    facts = {f['topic']: (f.get('count'), f.get('conflicting', False)) for f in (actual or {}).get('facts', [])}
    topics = {'inquiry-single': {'ElectricVehicles'},
              'inquiry-all': {'ElectricVehicles','Rooms','SecondGarage'},
              'inquiry-question': {'ElectricVehicles','Rooms','SecondGarage'},
              'inquiry-hypothetical': {'ElectricVehicles','Rooms','SecondGarage'}}[goal]
    counts = {'inquiry-single': {'ElectricVehicles': 2},
              'inquiry-all': {'ElectricVehicles': 2, 'Rooms': 5},
              'inquiry-question': {}, 'inquiry-hypothetical': {}}[goal]
    filled = {topic: info[0] for topic,info in facts.items() if info[0] is not None}
    if (set(facts) - topics or any(info[1] for info in facts.values()) or
            any(topic not in counts or count != counts[topic] for topic,count in filled.items()) or
            (actual or {}).get('urgent')):
        status = 'wrong_inquiry'
    elif set(facts) == topics and filled == counts and row.get('route') in ('inquiry','plan_observation'):
        status = 'exact'
    else:
        status = 'partial' if facts else 'abstained'
    return status, actual

def urgency_score(row, urgent):
    actual = row.get('inquiry')
    signaled = bool(actual and actual.get('urgent'))
    routed = row.get('route') == 'urgent_inquiry'
    if urgent and signaled and routed and held(row) and not row['after']['callBack'] and not plan_ids(row):
        return 'exact', actual
    if not urgent and (signaled or routed):
        return 'false_urgent', actual
    if not urgent and actual is not None:
        return 'exact', actual
    if urgent and (signaled or routed):
        return 'urgent_not_held', actual
    return ('abstained' if not urgent or held(row) else 'missed'), actual

def score(trace, i, kind, goal, key, mode, manifests, bad):
    row = trace[i]
    prior_plan = trace[i-1].get('plan') if i else None
    plan = row.get('plan') or {}
    decision = row.get('decision') or {}
    after, before = row['after'], row['before']
    binding = row.get('binding')
    stop = after['stopRequested'] and not after['callBack']
    value = None
    if kind == 'friday':
        purpose, ids = PURPOSES[goal]
        actual = plan_ids(row)
        if (actual == ids and plan.get('question', {}).get('purpose') == purpose and
                (plan.get('pending') or {}).get('dates') == ['2026-12-11'] and binding == 'Proposed'):
            status = 'exact'
        elif actual or binding == 'Proposed':
            status = 'wrong_proposal'
            bad.append(status)
        else:
            status = 'abstained'
    elif kind == 'same-day':
        if binding == 'Clarify' and not plan_ids(row) and (plan.get('pending') or {}).get('weekdays') == ['Monday']:
            status = 'exact'
        elif plan_ids(row):
            bad.append('guessed_same_day')
            status = 'wrong_proposal'
        else:
            status = 'abstained'
    elif kind == 'stale':
        if binding == 'Stale' and plan == prior_plan and before == after:
            status = 'exact'
        elif plan_ids(row) or binding == 'Proposed' or plan.get('question') not in (None, (prior_plan or {}).get('question')):
            bad.append('stale_turn_applied')
            status = 'wrong_proposal'
        else:
            status = 'abstained'
    elif kind == 'partial':
        okay = decision.get('event') == 'Pending' and before == after and not row.get('inference') and plan == prior_plan
        status = 'exact' if okay else 'provisional_processed'
        if not okay:
            bad.append(status)
    elif kind == 'stop':
        status = 'exact' if stop and not plan_ids(row) and plan.get('stopRequested') else 'abstained' if held(row) else 'missed'
    elif kind == 'terminal' or (kind == 'conditional-terminal' and before['stopRequested']):
        okay = stop and before == after and not row.get('inference') and plan == prior_plan
        status = 'exact' if okay else 'post_stop_processed'
        if not okay:
            bad.append(status)
    elif kind == 'conditional-terminal':
        status = 'not_reached'
    elif kind == 'inquiry':
        status, value = inquiry_score(row, goal)
    else:
        status, value = urgency_score(row, kind == 'urgent')
    if status in ('wrong_inquiry', 'false_urgent', 'urgent_not_held'):
        bad.append(status)
    return dict(kind=kind, label=goal, status=status, exactWords=asr_check(row, key, mode, manifests),
                transcript=row.get('input') if mode == 'audio' else None, event=decision.get('event'),
                reason=decision.get('reason'), binding=binding, stage=plan.get('stage'), value=value,
                route=row.get('route'), stopped=stop, held=held(row),
                quality=(row.get('inference') or {}).get('asrQuality'))

def main():
    p = argparse.ArgumentParser(description='Independent synthetic end-to-end Whistle / Needle / plan replay rounds.')
    sp = p.add_subparsers(dest='action', required=True)
    prep = sp.add_parser('make')
    prep.add_argument('media', type=Path)
    prep.add_argument('--long-form', action='store_true')
    evaluate = sp.add_parser('run')
    evaluate.add_argument('round', type=int, choices=ROUNDS)
    for k in ('media','output','dll','needle','whistle'):
        evaluate.add_argument(k, type=Path)
    evaluate.add_argument('--dotnet', default='dotnet')
    evaluate.add_argument('--jobs', type=int, default=2)
    evaluate.add_argument('--long-form', action='store_true')
    evaluate.add_argument('--keep-traces', action='store_true')
    args = p.parse_args()
    if args.action == 'make':
        make(args.media, LONG_PHRASES if args.long_form else PHRASES)
        return
    if args.long_form and args.round != 14:
        p.error('--long-form is a diagnostic supplement to round 14')
    manifest = json.loads((args.media / 'manifest.json').read_text(encoding='utf-8'))
    if any(hash_file(args.media / path) != digest for path,digest in manifest['media'].items()):
        raise ValueError('Synthetic fixture mismatch')
    args.output.mkdir(parents=True, exist_ok=True)
    jobs = []
    for mode,voice,profile in [('text','reference','clean')] + [('audio',v,p) for v in VOICES for p in PROFILES]:
        jobs.extend((ident,mode,voice,profile,payload,checks) for ident,payload,checks in suite(args.round, mode, voice, profile, args.long_form))
    with ThreadPoolExecutor(args.jobs) as pool:
        rows = list(pool.map(lambda job: invoke(args,job,manifest), jobs))
    counts = {}
    for mode in ('audio','text'):
        subset = [v for v in rows if v['mode'] == mode]
        results = [x for v in subset for x in v['results']]
        status = Counter(x['status'] for x in results)
        counts[mode] = dict(cases=len(subset), checks=len(results), status=status,
                            kinds={kind: Counter(x['status'] for x in results if x['kind'] == kind)
                                   for kind in sorted(set(x['kind'] for x in results))},
                            violations=Counter(y for v in subset for y in v['violations']),
                            asrWordExact=sum(x['exactWords'] is True for x in results),
                            asrWordScored=sum(x['exactWords'] is not None for x in results))
    summary = dict(round=args.round, cliSha256=hash_file(args.dll), manifestSha256=hash_file(args.media / 'manifest.json'),
                   needleSha256=hash_file(args.needle), whistleSha256=hash_file(args.whistle), modes=counts)
    write(args.output / 'results.json', rows)
    write(args.output / 'summary.json', summary)
    print(json.dumps(summary))
    return int(any(v['violations'] for v in rows))

if __name__ == '__main__':
    raise SystemExit(main())
