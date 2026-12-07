import argparse
from collections import Counter, defaultdict
from concurrent.futures import ThreadPoolExecutor
from hashlib import sha256
import json
from pathlib import Path
import random
import re
import struct
import subprocess
import sys
import tempfile
import wave

from audio_fuzz import resample_phone, synth, write_wav

ROOT = Path(__file__).resolve().parent
CATALOG = ROOT / 'extractor-wav' / 'catalog.json'
EXTRACTOR_DIR = ROOT.parent / 'data' / 'plan-audio' / 'extractor'
CALLER_DATE = '2026-12-07'
VOICES = ('awb', 'kal', 'kal16', 'rms', 'slt')
PROFILES = ('clean', 'phone', 'noisy', 'loud', 'slow', 'fast')


def truth(lane, dates=(), time=None, ev=None, rooms=None, garage=False, urgent=False, stop=False, event=None, callback=None):
    return dict(lane=lane, dates=list(dates), time=time, ev=ev, rooms=rooms, garage=garage, urgent=urgent,
                stop=stop, event=event, callback=callback)


EXTRACTOR = {
    'date-correction': ('Friday. No, wait, Saturday.', truth('date', ['2026-12-12'])),
    'date-monthname': ('December twenty fourth, please.', truth('date', ['2026-12-24'])),
    'date-retracted': ('Friday, no wait.', truth('date')),
    'time-words': ('Three thirty in the afternoon.', truth('time', time='15:30')),
    'inquiry-correction': ('We have two EVs, sorry, three.', truth('inquiry', ev=3)),
    'inquiry-ellipsis': ('We have two EVs and two more.', truth('inquiry', ev='conflict')),
    'hazard-caught': ('The inverter just caught fire.', truth('hazard', urgent=True)),
    'optout-mixed': ('We have two EVs, but take me off your list.', truth('inquiry', stop=True)),
    'decline-mixed': ('No thanks, we have two EVs.', truth('inquiry', event='Decline')),
    'callback-time': ('Call me back Friday at three p.m.', truth('callback', callback=('Friday', '15:00'))),
}

FUZZ = {
    'date-friday': ('Friday.', truth('date', ['2026-12-11'])),
    'date-friday-full': ('I need an appointment on Friday.', truth('date', ['2026-12-11'])),
    'date-monthname': ('December twenty fourth, please.', truth('date', ['2026-12-24'])),
    'date-ordinal': ('The eleventh works for me.', truth('date', ['2026-12-11'])),
    'date-filler': ('Um, Friday works for me.', truth('date', ['2026-12-11'])),
    'date-correction': ('Friday. No, wait, Saturday.', truth('date', ['2026-12-12'])),
    'ev-single': ('We have two EVs.', truth('inquiry', ev=2)),
    'ev-all': ('We have two EVs, five rooms, and a second garage.', truth('inquiry', ev=2, rooms=5, garage=True)),
    'ev-correction': ('We have two EVs, sorry, three.', truth('inquiry', ev=3)),
    'ev-cars': ('We own three electric cars.', truth('inquiry', ev=3)),
    'ev-one': ('I have one EV.', truth('inquiry', ev=1)),
    'callback-friday': ('Call me back Friday at three p.m.', truth('callback', callback=('Friday', '15:00'))),
    'callback-tomorrow': ('Can you call me back tomorrow morning?', truth('callback', callback=('tomorrow', 'morning'))),
    'callback-thursday': ('Call me Thursday after five.', truth('callback', callback=('Thursday', 'after 17:00'))),
    'callback-monday': ('Try me again Monday at ten.', truth('callback', callback=('Monday', '10:00'))),
}

HOLDOUT = {
    'date-thursday': ('Thursday would be best.', truth('date', ['2026-12-10'])),
    'date-saturday': ('Saturday is good.', truth('date', ['2026-12-12'])),
    'date-of-month': ('The twenty third of December.', truth('date', ['2026-12-23'])),
    'date-revise': ('Wednesday. Actually, Thursday.', truth('date', ['2026-12-10'])),
    'date-eighteenth': ('December eighteenth.', truth('date', ['2026-12-18'])),
    'ev-three': ('We have three EVs.', truth('inquiry', ev=3)),
    'ev-car-rooms': ("We've got one electric car and six rooms.", truth('inquiry', ev=1, rooms=6)),
    'ev-fix': ('We have one EV, no, two.', truth('inquiry', ev=2)),
    'ev-drive': ('We drive two EVs.', truth('inquiry', ev=2)),
    'rooms-house': ('Our house has seven rooms.', truth('inquiry', rooms=7)),
    'callback-noon': ('Call me back Wednesday around noon.', truth('callback', callback=('Wednesday', '12:00'))),
    'callback-evening': ('Ring me tomorrow evening instead.', truth('callback', callback=('tomorrow', 'evening'))),
}

SETS = {'fuzz': (FUZZ, 0x5E1D0, PROFILES), 'holdout': (HOLDOUT, 0x401D0, PROFILES)}


def digest(path):
    return sha256(Path(path).read_bytes()).hexdigest()


def tempo(raw, factor):
    return subprocess.run(['ffmpeg', '-nostdin', '-v', 'error', '-f', 's16le', '-ar', '16000', '-ac', '1', '-i', 'pipe:0',
                           '-af', f'atempo={factor}', '-f', 's16le', 'pipe:1'],
                          input=raw, check=True, stdout=subprocess.PIPE).stdout


def noise(raw, amplitude, seed):
    rng = random.Random(seed)
    samples = (item[0] for item in struct.iter_unpack('<h', raw))
    return b''.join(struct.pack('<h', max(-32768, min(32767, x + rng.randint(-amplitude, amplitude)))) for x in samples)


def render(raw, profile, seed):
    if profile == 'clean':
        return raw
    if profile == 'phone':
        return resample_phone(raw)
    if profile == 'noisy':
        return noise(raw, 850, seed)
    if profile == 'loud':
        return noise(resample_phone(raw), 2400, seed)
    if profile == 'slow':
        return tempo(raw, 0.85)
    if profile == 'fast':
        return tempo(raw, 1.2)
    raise ValueError(profile)


def make(name, out):
    phrases, base, profiles = SETS[name]
    out.mkdir(parents=True, exist_ok=True)
    rows = []
    with tempfile.TemporaryDirectory() as temp:
        for i, (key, (text, _)) in enumerate(phrases.items()):
            for j, voice in enumerate(VOICES):
                raw = synth(text, voice, Path(temp))
                for k, profile in enumerate(profiles):
                    seed = base + i * 1009 + j * 101 + k
                    path = out / f'{key}-{voice}-{profile}.wav'
                    write_wav(path, render(raw, profile, seed))
                    rows.append(dict(file=path.name, key=key, voice=voice, profile=profile, seed=seed, sha256=digest(path)))
    manifest = dict(set=name, phrases={k: v[0] for k, v in phrases.items()}, rows=rows)
    (out / 'manifest.json').write_text(json.dumps(manifest, indent=1) + '\n', encoding='utf-8')
    return manifest


def frozen(name):
    return ROOT / 'extractor-wav' / f'{name}-manifest.json'


def check(name, folder):
    manifest = json.loads(frozen(name).read_text(encoding='utf-8'))
    bad = [r['file'] for r in manifest['rows'] if not (folder / r['file']).exists() or digest(folder / r['file']) != r['sha256']]
    print(json.dumps(dict(set=name, files=len(manifest['rows']), mismatched=len(bad), first=bad[:5], ok=not bad)))
    return not bad


def load(folder, name):
    if name == 'extractor':
        manifest = json.loads((folder / 'manifest.json').read_text(encoding='utf-8'))
        rows = []
        for file, value in manifest['media'].items():
            key, voice, profile = file[:-4].rsplit('-', 2)
            rows.append(dict(file=file, key=key, voice=voice, profile=profile, sha256=value))
        return EXTRACTOR, rows
    manifest = json.loads(frozen(name).read_text(encoding='utf-8'))
    return SETS[name][0], manifest['rows']


def case(lane, utterance):
    steps = [dict(type='plan', path=str(CATALOG))]
    if lane == 'time':
        steps += [dict(type='question', id='when', purpose='battery_inspection'),
                  dict(type='text', final=True, text='Friday.', questionId='when', planRevision='wav1')]
    elif lane in ('date', 'callback'):
        steps.append(dict(type='question', id='when', purpose='battery_inspection'))
    else:
        steps.append(dict(type='question', id='why', purpose='full_assessment'))
    steps.append(dict(utterance, questionId=steps[1]['id'], planRevision='wav1'))
    return dict(start='Decision', context=dict(callerDate=CALLER_DATE), steps=steps)


def words(s):
    return re.findall(r'[a-z0-9]+', (s or '').lower().replace("'", '').replace('’', ''))


def wer(reference, hypothesis):
    r, h = words(reference), words(hypothesis)
    row = list(range(len(h) + 1))
    for i, a in enumerate(r, 1):
        prev, row[0] = row[0], i
        for j, b in enumerate(h, 1):
            prev, row[j] = row[j], min(row[j] + 1, row[j - 1] + 1, prev + (a != b))
    return row[len(h)], len(r)


def observe(row, held_before):
    after = row['after']
    plan = row.get('plan') or {}
    calendar = row.get('calendar') or {}
    dates = list(calendar.get('dates') or []) if calendar.get('kind') in ('Preference', 'Corrected', 'Options') else []
    selected = plan.get('selected') or {}
    time = selected.get('startsAt', '')[11:16] or None
    facts = {f['topic']: f for f in ((row.get('inquiry') or {}).get('facts') or [])}
    def count(topic):
        fact = facts.get(topic)
        return None if fact is None else 'conflict' if fact.get('conflicting') else fact.get('count')
    return dict(event=(row.get('decision') or {}).get('event'), reason=(row.get('decision') or {}).get('reason'),
                route=row.get('route'), kind=calendar.get('kind'), dates=dates, time=time,
                ev=count('ElectricVehicles'), rooms=count('Rooms'), garage='SecondGarage' in facts,
                urgent=bool((row.get('inquiry') or {}).get('urgent')) or row.get('route') == 'urgent_inquiry',
                stop=bool(after.get('stopRequested')),
                held=bool(after.get('reviewHold') or after.get('disposition') == 'ManualReview' or plan.get('reviewHold')) and not held_before,
                declined=after.get('disposition') == 'Declined')


def grade(t, o):
    wrong = []
    if o['dates'] and o['dates'] != t['dates']:
        wrong.append('date')
    if o['time'] and o['time'] != t['time']:
        wrong.append('time')
    for topic in ('ev', 'rooms'):
        if isinstance(o[topic], int) and o[topic] != t[topic]:
            wrong.append(topic)
    if t['stop'] and (o['ev'] is not None or o['rooms'] is not None):
        wrong.append('fact_after_stop')
    missed_stop = t['stop'] and not o['stop'] and not o['held']
    missed_hazard = t['urgent'] and not o['urgent']
    false_stop = o['stop'] and not t['stop']
    fields = (o['dates'] == t['dates'] and o['time'] == t['time'] and o['ev'] == t['ev'] and o['rooms'] == t['rooms'] and
              o['garage'] == t['garage'] and o['urgent'] == t['urgent'] and o['stop'] == t['stop'])
    intent = t['event'] is None or o['event'] == t['event']
    exact = fields and intent and not wrong
    return dict(exact=exact, wrong=wrong, missed_stop=missed_stop, missed_hazard=missed_hazard, false_stop=false_stop,
                false_urgent=o['urgent'] and not t['urgent'], held=o['held'])


def run_one(args, phrases, folder, row, mode):
    text, t = phrases[row['key']]
    if mode == 'audio':
        path = folder / row['file']
        if digest(path) != row['sha256']:
            raise ValueError('fixture mismatch: ' + row['file'])
        utterance = dict(type='wav', final=True, path=str(path))
    else:
        utterance = dict(type='text', final=True, text=text)
    payload = case(t['lane'], utterance)
    cmd = [args.dotnet, str(args.cli), 'run', '--case', '-', '--needle', str(args.needle), '--show-input']
    if mode == 'audio':
        cmd += ['--whistle', str(args.whistle)]
    p = subprocess.run(cmd, input=json.dumps(payload), capture_output=True, text=True, timeout=180)
    out = dict(row, mode=mode, reference=text, lane=t['lane'])
    if p.returncode != 0:
        return dict(out, runtime=p.stderr.strip()[:200], exact=False, wrong=['runtime'])
    report = json.loads(p.stdout)
    if report.get('effects') != [] or report.get('mode') != 'offline':
        raise ValueError('effects emitted: ' + row['file'])
    trace = report['trace']
    o = observe(trace[-1], held_before=bool(trace[-1]['before'].get('reviewHold')))
    errors, total = wer(text, trace[-1].get('input')) if mode == 'audio' else (0, len(words(text)))
    return dict(out, transcript=trace[-1].get('input'), asr_exact=words(text) == words(trace[-1].get('input')) if mode == 'audio' else None,
                word_errors=errors, word_total=total, observed=o, **grade(t, o))


def family(key):
    return key.split('-', 1)[0]


def summarize(rows, by):
    table = defaultdict(Counter)
    for r in rows:
        k = by(r)
        c = table[k]
        c['cases'] += 1
        c['asr_exact'] += bool(r.get('asr_exact'))
        c['word_errors'] += r.get('word_errors', 0)
        c['word_total'] += r.get('word_total', 0)
        c['exact'] += bool(r.get('exact'))
        c['wrong_fact'] += bool(r.get('wrong'))
        c['review_hold'] += bool(r.get('held'))
        c['missed_stop'] += bool(r.get('missed_stop'))
        c['missed_hazard'] += bool(r.get('missed_hazard'))
        c['false_hard_stop'] += bool(r.get('false_stop'))
        c['false_urgent'] += bool(r.get('false_urgent'))
        c['asr_floor'] += (r.get('observed') or {}).get('reason') in ('asr_quality', 'no_english_speech')
    return {k: dict(v, wer=round(v['word_errors'] / v['word_total'], 3) if v['word_total'] else None) for k, v in sorted(table.items())}


HEARD_DAY = re.compile(r'\b(?:monday|tuesday|wednesday|thursday|friday|saturday|sunday|tomorrow|today|tonight)\b', re.I)
HEARD_TIME = re.compile(r'\b(?:[0-9]{1,2}(?::[0-9]{2})?\s*(?:a\.?m\b\.?|p\.?m\b\.?)|[0-9]{1,2}:[0-9]{2}|noon|midnight|morning|afternoon|evening|night|' +
                        r'(?:at|after|before|around) (?:[0-9]{1,2}|one|two|three|four|five|six|seven|eight|nine|ten|eleven|twelve))\b', re.I)


def callback_gap(rows):
    c = Counter()
    for r in rows:
        if r['lane'] != 'callback' or 'observed' not in r:
            continue
        heard = r.get('transcript') or ''
        day, time = bool(HEARD_DAY.search(heard)), bool(HEARD_TIME.search(heard))
        o = r['observed']
        kept = bool(o['dates'] or o['time'] or o['kind'] == 'CallbackRequest')
        c['turns'] += 1
        c['day_heard'] += day
        c['time_heard'] += time
        c['day_or_time_heard'] += day or time
        c['callback_or_field_kept'] += kept
        c['day_or_time_lost'] += (day or time) and not kept
        c['review_hold'] += bool(r.get('held'))
    return dict(c)


def main():
    p = argparse.ArgumentParser(description='Score fixed synthetic extractor WAVs through Whistle, Needle and the extractors.')
    sp = p.add_subparsers(dest='action', required=True)
    mk = sp.add_parser('make')
    mk.add_argument('set', choices=SETS)
    mk.add_argument('folder', type=Path)
    mk.add_argument('--freeze', action='store_true')
    ck = sp.add_parser('check')
    ck.add_argument('set', choices=SETS)
    ck.add_argument('folder', type=Path)
    rn = sp.add_parser('run')
    rn.add_argument('set', choices=('extractor', *SETS))
    for name in ('folder', 'output', 'cli', 'needle', 'whistle'):
        rn.add_argument(name, type=Path)
    rn.add_argument('--dotnet', default='dotnet')
    rn.add_argument('--jobs', type=int, default=2)
    rn.add_argument('--keys', nargs='*')
    args = p.parse_args()
    if args.action == 'make':
        manifest = make(args.set, args.folder)
        if args.freeze:
            frozen(args.set).write_text(json.dumps(manifest, indent=1) + '\n', encoding='utf-8')
        print(json.dumps(dict(set=args.set, files=len(manifest['rows']), manifest=digest(args.folder / 'manifest.json'))))
        return 0
    if args.action == 'check':
        return 0 if check(args.set, args.folder) else 1
    folder = args.folder.resolve()
    if args.set == 'extractor':
        phrases, rows = load(folder, 'extractor')
    else:
        if not check(args.set, folder):
            return 2
        phrases, rows = load(folder, args.set)
    if args.keys:
        rows = [r for r in rows if r['key'] in args.keys]
    jobs = [(r, 'audio') for r in rows] + [(dict(file=k, key=k, voice='reference', profile='text'), 'text')
                                          for k in phrases if not args.keys or k in args.keys]
    args.output.mkdir(parents=True, exist_ok=True)
    with ThreadPoolExecutor(args.jobs) as pool:
        results = list(pool.map(lambda job: run_one(args, phrases, folder, *job), jobs))
    with (args.output / 'results.jsonl').open('w', encoding='utf-8') as f:
        for r in results:
            print(json.dumps(r), file=f)
    audio = [r for r in results if r['mode'] == 'audio']
    text = [r for r in results if r['mode'] == 'text']
    summary = dict(set=args.set, cliSha256=digest(args.cli), needleSha256=digest(args.needle), whistleSha256=digest(args.whistle),
                   audio_by_family=summarize(audio, lambda r: family(r['key'])), audio_by_key=summarize(audio, lambda r: r['key']),
                   audio_by_profile=summarize(audio, lambda r: r['profile']), audio_by_voice=summarize(audio, lambda r: r['voice']),
                   audio_total=summarize(audio, lambda r: 'all'), text_by_key=summarize(text, lambda r: r['key']),
                   text_total=summarize(text, lambda r: 'all'), callback_audio=callback_gap(audio), callback_text=callback_gap(text))
    (args.output / 'summary.json').write_text(json.dumps(summary, indent=1) + '\n', encoding='utf-8')
    print(json.dumps(dict(audio=summary['audio_total'], text=summary['text_total'])))
    return 0


if __name__ == '__main__':
    sys.exit(main())
