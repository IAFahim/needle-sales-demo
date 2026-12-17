"""Compare selectable recognizers on the same synthetic, English solar-call turns."""
import argparse
from io import BytesIO
import json
import re
from statistics import median
from urllib.request import Request, urlopen

import numpy as np
from scipy.signal import resample_poly
import soundfile

from review import endpoint
from server import spoken_reply, SAMPLE_RATE, SolarCall, wav_bytes

LINES = [
    "Yeah, some river.", "I own the home.", "I'm on the phone.", "Are you on the phone?",
    "I don't own the home.", "Yes, I am.", "We own the house.", "I own the phone.",
    "I'm the homeowner.", "Yes, I own the house.", "I co-own the home.", "Yeah, Sam Rivera.",
    "Yes, this is Sam.", "Hello, how can I go?", "This is Sarah.", "No, I rent the house.",
    "It's not me.", "I'm his wife.", "What is this about?", "I don't have solar yet.",
    "The panels are leased.", "Can you call me later?", "I'm not interested.", "Stop calling me.",
]


def normalize(line):
    return re.sub(r"[^a-z0-9]+", " ", line.lower().replace("’", "").replace("'", "")).strip()


def generate(line):
    audio, rate = soundfile.read(BytesIO(spoken_reply(line)), dtype='float32')
    return np.pad(resample_poly(audio, SAMPLE_RATE, rate).clip(-1, 1), (4000, 11520)).astype('<f4')


def evaluate(models):
    clips = [generate(line) for line in LINES]
    for name in models:
        times, memory, mismatches = [], [], []
        client = SolarCall() if name == 'whistle' else None
        try:
            for i, pcm in enumerate([clips[0]] + clips):
                if client:
                    client.request('reset')
                    turn = client.request('audio', wav_bytes(pcm))['turns'][-1]
                    heard = turn['caller']
                    ms = turn['voice']['milliseconds']
                else:
                    request = Request(endpoint() + '/asr/' + name, data=pcm.tobytes(),
                                      headers={'Content-Type': 'application/octet-stream'})
                    with urlopen(request, timeout=90) as response:
                        info = json.load(response)
                    heard = info['text']
                    ms = info['milliseconds']
                    memory.append(info['peakMiB'])
                if i:
                    times.append(ms)
                    if normalize(heard) != normalize(LINES[i - 1]):
                        mismatches.append([LINES[i - 1], heard])
        finally:
            if client:
                client.request('close')
        print(json.dumps(dict(model=name, exact=len(times)-len(mismatches), total=len(times),
                              median_ms=median(times), peak_mib=max(memory, default=None),
                              mismatches=mismatches)), flush=True)


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('models', nargs='+', choices=['cohere', 'nano', 'whisper', 'whistle'])
    evaluate(parser.parse_args().models)
