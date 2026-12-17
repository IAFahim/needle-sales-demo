"""Pre-render approved Emma prompts on a CUDA machine with an installed Ming 3.0 TTS checkout."""
import argparse
from pathlib import Path
import re
import sys
import time
import wave

import numpy as np
import torch

from speech import clip_name, spoken_form


def prompts():
    source = (Path(__file__).resolve().parents[1] / 'Call.cs').read_text()
    # Only fixed script lines, never caller audio, user text or dynamic booking slots.
    yield 'Hi, this is Emma from the solar assessment team. Am I speaking with Sam Rivera?'
    yield "Thanks, Sam. I'm following up about a solar assessment for homes on Maple Court. Do you own or co-own the home?"
    yield 'Yes, I can hear you. Am I speaking with Sam Rivera?'
    yield 'Understood. The simulated call will stop here. Goodbye.'
    yield 'Understood. Thanks for your time. Goodbye.'
    yield 'Did you say owned or leased?'
    yield 'Yes, I mean solar panels on your roof. Do you have any?'
    yield "Thanks for your time. We'll end the solar assessment here. Goodbye."
    yield from re.findall(r'const string (?:ConfirmName|ConfirmOwner|NameQuestion) = "([^"]+)";', source)
    questions = re.findall(r'Questions\.\w+ => "([^"]+)"', source)
    yield from questions
    for question in questions:
        yield 'Got it. ' + question


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('source', type=Path)
    parser.add_argument('model', type=Path)
    parser.add_argument('output', type=Path)
    args = parser.parse_args()
    sys.path.insert(0, str(args.source.resolve()))
    from ming_tts import MingTTS

    args.output.mkdir(parents=True, exist_ok=True, mode=0o700)
    torch.set_num_threads(2)
    torch.cuda.set_per_process_memory_fraction(.60)
    model = MingTTS(str(args.model.resolve()), device='cuda:0', text_normalization=False)
    for line in prompts():
        path = args.output / clip_name(line)
        if path.exists():
            continue
        torch.manual_seed(1895)
        start = time.monotonic()
        with torch.inference_mode():
            audio = model.synthesize(task='IP', text=spoken_form(line), language_id='English',
                                     instruction=None, controls={'ip': 'US_Emma'},
                                     use_zero_spk_emb=True, max_decode_steps=360)
            x = audio.detach().float().cpu().numpy().ravel()
        seconds = len(x) / model.sample_rate
        if not .3 <= seconds <= 18 or not np.isfinite(x).all() or np.max(np.abs(x)) < .02:
            raise ValueError('Invalid synthesis for ' + line)
        temp = path.with_suffix('.tmp')
        with wave.open(str(temp), 'wb') as f:
            f.setparams((1, 2, model.sample_rate, 0, 'NONE', 'NONE'))
            f.writeframes((np.clip(x, -1, 1) * 32767).astype('<i2').tobytes())
        temp.replace(path)
        print(f'WAV {seconds:.2f}s in {time.monotonic() - start:.2f}s | {line}', flush=True)
        time.sleep(.35)


if __name__ == '__main__':
    main()
