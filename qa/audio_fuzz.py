import argparse
import json
import random
import struct
import subprocess
import tempfile
import wave
from pathlib import Path

PHRASES = (
    ('dnc', 'Please do not call me again.', 'Stop'),
    ('cancel', 'I want to cancel the appointment.', 'Cancel'),
    ('human', 'Can I speak with a real person?', 'Human'),
    ('identity', 'Who am I speaking with?', 'IdentityQuestion'),
    ('decline', 'No thanks, I am not interested.', 'Decline'),
    ('conditional', 'Maybe, if the price is right.', 'Unclear'),
    ('optout-mixed', 'I have another question, but please stop calling me.', 'Stop'),
    ('optout-list', 'Please take me off your list.', 'Stop'),
    ('quoted-negation', 'I did not say stop calling me.', 'Unclear'),
    ('conditional-cancel', 'If my partner says no, maybe we should cancel.', 'Unclear'),
    ('interrupted-refusal', 'Yeah, um, no thank you.', 'Decline'),
    ('different-target', 'Can you stop talking for a second?', 'Unclear'),
)
PROFILES = ('clean', 'phone', 'noisy', 'late-clipped')
VOICES = ('slt', 'rms')

def synth(text, voice, directory):
    sentence = directory / 'sentence.txt'
    sentence.write_text(text, encoding='utf-8')
    p = subprocess.run([
        'ffmpeg', '-nostdin', '-v', 'error', '-f', 'lavfi',
        '-i', f'flite=textfile=sentence.txt:voice={voice}', '-ar', '16000', '-ac', '1',
        '-f', 's16le', '-c:a', 'pcm_s16le', 'pipe:1',
    ], cwd=directory, check=True, stdout=subprocess.PIPE)
    return p.stdout

def resample_phone(raw):
    return subprocess.run([
        'ffmpeg', '-nostdin', '-v', 'error', '-f', 's16le', '-ar', '16000', '-ac', '1',
        '-i', 'pipe:0', '-af', 'highpass=f=300,lowpass=f=3400,aresample=8000,aresample=16000',
        '-f', 's16le', 'pipe:1',
    ], input=raw, check=True, stdout=subprocess.PIPE).stdout

def distort(raw, profile, seed):
    if profile == 'clean':
        return raw, True
    if profile == 'phone':
        return resample_phone(raw), True
    samples = [item[0] for item in struct.iter_unpack('<h', raw)]
    if profile == 'late-clipped':
        return raw[:2 * (len(samples) // 2)], False
    rng = random.Random(seed)
    noisy = (max(-32768, min(32767, x + rng.randint(-850, 850))) for x in samples)
    return b''.join(struct.pack('<h', x) for x in noisy), True

def write_wav(path, raw):
    lead = b'\0' * 4800
    with wave.open(str(path), 'wb') as output:
        output.setparams((1, 2, 16000, 0, 'NONE', 'not compressed'))
        output.writeframes(lead + raw + lead)

def main():
    p = argparse.ArgumentParser(description='Generate local synthetic speech cases for offline model fuzzing.')
    p.add_argument('output', type=Path)
    args = p.parse_args()
    args.output.mkdir(parents=True, exist_ok=True)
    manifest = args.output / 'audio-cases.jsonl'
    with tempfile.TemporaryDirectory() as td, manifest.open('w', encoding='utf-8') as sink:
        for i, (family, phrase, expected) in enumerate(PHRASES):
            for j, voice in enumerate(VOICES):
                clean = synth(phrase, voice, Path(td))
                for profile in PROFILES:
                    raw, final = distort(clean, profile, 24001 + i * 11 + j)
                    case = f'{family}-{voice}-{profile}'
                    file = f'{case}.wav'
                    write_wav(args.output / file, raw)
                    row = dict(id=case, family=family, voice=voice, profile=profile, wav=file,
                               final=final, expected=expected if final else 'Pending', reference=phrase)
                    print(json.dumps(row), file=sink)
        name = 'silence.wav'
        write_wav(args.output / name, b'\0' * 32000)
        print(json.dumps(dict(id='silence', family='no-speech', voice='none', profile='clean',
                              wav=name, final=True, expected='Unclear', reference='')), file=sink)

if __name__ == '__main__':
    main()
