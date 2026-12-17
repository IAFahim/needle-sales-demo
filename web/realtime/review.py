"""Inspect saved microphone turns or compare a clip with other installed ASR models."""
import argparse
from array import array
import json
import os
from pathlib import Path
import sys
from urllib.error import URLError
from urllib.request import Request, urlopen
import wave

from recordings import ASSETS, Recordings


def endpoint():
    settings = ASSETS / 'asr-url'
    url = os.environ.get('SOLER_ASR_URL') or (settings.read_text().strip() if settings.exists() else '')
    prefix = 'http://127.0.0.1:'
    if not url.startswith(prefix) or not url.removeprefix(prefix).isdigit():
        raise SystemExit('Set SOLER_ASR_URL to the local SSH forward.')
    return url


def compare(wav, models):
    with wave.open(str(wav), 'rb') as f:
        if (f.getframerate(), f.getsampwidth(), f.getnchannels()) != (16000, 2, 1):
            raise ValueError('Expected 16 kHz mono PCM16')
        samples = array('h', f.readframes(f.getnframes()))
    if sys.byteorder != 'little':
        samples.byteswap()
    pcm = array('f', (x / 32768 for x in samples))
    if sys.byteorder != 'little':
        pcm.byteswap()
    for name in models:
        req = Request(endpoint() + '/asr/' + name, data=pcm.tobytes(), headers={'Content-Type': 'application/octet-stream'})
        with urlopen(req, timeout=90) as r:
            print(json.dumps(json.load(r), ensure_ascii=False), flush=True)


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    target = parser.add_mutually_exclusive_group()
    target.add_argument('--id', help='Clip ID or latest')
    target.add_argument('--wav', type=Path, help='Use a separate test WAV')
    parser.add_argument('--compare', nargs='+', choices=['cohere', 'nano', 'whisper'])
    args = parser.parse_args()
    store = Recordings()
    if args.wav:
        wav = args.wav
    elif args.id:
        keys = store.keys()
        key = keys[0] if keys and args.id == 'latest' else args.id
        if key not in keys:
            raise SystemExit('No such saved clip.')
        wav = store.path(key, '.wav')
        print(json.dumps(store.read(key), ensure_ascii=False), flush=True)
    else:
        for row in store.summaries():
            print(json.dumps(row, ensure_ascii=False))
        sys.exit(0)
    if args.compare:
        try:
            compare(wav, args.compare)
        except (OSError, URLError, ValueError, wave.Error) as exc:
            raise SystemExit(f'ASR comparison failed: {exc}') from exc
