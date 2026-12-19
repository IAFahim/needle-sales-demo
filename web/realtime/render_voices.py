"""Pre-render approved Emma prompts with Ming 3.0 or Qwen3-TTS CustomVoice on CUDA."""
import argparse
from pathlib import Path
import re
import sys
import time
import wave

import numpy as np

from speech import clip_name, spoken_form


def prompts():
    source = (Path(__file__).resolve().parents[1] / 'Call.cs').read_text()
    # Only fixed script lines, never caller audio, user text or dynamic booking slots.
    yield 'Hi, this is Emma from the solar assessment team. Am I speaking with Sam Rivera?'
    yield "Thanks, Sam. I'm following up about a solar assessment for homes on Maple Court. Do you own or co-own the home?"
    yield "Thanks, Sam. I'll keep it quick. I'm following up about a solar assessment for homes on Maple Court. Do you own or co-own the home?"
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
    # Small talk, re-asks and endings. Re-running renders only the lines that are new.
    yield from re.findall(r'=> *\n? *"([^"{}]+)",', source[source.index('static string Farewell'):source.index('// The scenario machines')])
    yield "Thanks for your time. Based on your answers, this assessment isn't a fit right now. Have a good day."
    yield "I'm having trouble following, so I'll let you go for now. Thanks for your time. Goodbye."
    yield "Understood. I'll end the call here. Thanks for your time."
    yield 'Sure, take your time.'
    yield 'Sure. This is Emma from the solar assessment team. Am I speaking with Sam Rivera?'
    opening = ['Of course. ', "You're welcome. ", 'Hi there. ', "I'm doing well, thanks for asking. "]
    for prefix in opening:
        yield prefix + 'Am I speaking with Sam Rivera?'
    clarify = ["Sorry, I didn't quite catch that. ", 'Just so I get this right: ', 'Sorry, one more time. ']
    for question in questions:
        for prefix in clarify + ['Sure. ', 'Of course. ', "You're welcome. "]:
            yield prefix + question
        for prefix in ['Just to check, ', 'So, ']:
            yield prefix + question[0].lower() + question[1:]
    # Turns the speech reader could not settle: a quoted turn, a weak transcript, a guess.
    yield "I'm having trouble hearing you, so I'll let you go for now. Thanks for your time. Goodbye."
    yield 'Sorry, is this Sam Rivera? A yes or no is fine.'
    asides = ['', 'This is Emma, the AI salesperson in this solar assessment simulation. ',
              "I'm checking whether a solar assessment would fit the home. "]
    for aside in asides:
        for answer in ['yes', 'no']:
            yield f'{aside}Sorry, just to be sure, was that a {answer}?'
    for prefix in clarify:
        yield prefix + 'Is this Sam Rivera?'
    for question in questions:
        yield 'Sorry, I want to make sure I heard you. ' + question
        yield 'A best guess is fine. ' + question
    yield 'This is Emma, the AI salesperson in this solar assessment simulation. Is this Sam Rivera?'
    yield "That's okay. I need that detail to check the fit, so I'll let you go for now. Thanks for your time. Goodbye."
    yield 'Of course. I\'ll end this call here. A callback is noted for this simulation.'
    answers = ['Your number is on the fictional test profile for this solar assessment simulation. ',
               "It's not. This is a practice call in a solar assessment simulation, and nothing is bought or charged. ",
               'This is Emma, the AI salesperson in this solar assessment simulation. ',
               "That's something the assessment would go over for your home. ",
               'Just a few more questions. ', 'Sure. ']
    for question in questions:
        yield "That's okay. If you had to guess, " + question[0].lower() + question[1:]
        for answer in answers:
            yield answer + question
    for answer in answers:
        yield answer + 'Am I speaking with Sam Rivera?'
    # Answers given ahead of their question.
    for question in questions:
        yield 'Got it, thanks. ' + question
        yield 'Got it, that covers a few of my questions. ' + question
        for ack in ['Got it. ', 'Thanks. ', 'Okay. ']:
            yield ack + question
        yield ("Thanks, Sam, and thanks for telling me about the home. "
               "I'm following up about a solar assessment for homes on Maple Court. " + question)
    for name in ['TrueUpExplained', 'BatteryExplained']:
        line = re.search(r'const string ' + name + r' = "([^"]+)";', source).group(1)
        question = 'Do you get a yearly True-Up bill?' if name == 'TrueUpExplained' else 'Would you be interested in battery storage?'
        yield f'{line} {question}'
    # Booking turns that keep an answer given early or change the day. Only the offered slots.
    day_prompt = 'For this simulation, would Tuesday or Wednesday work for an assessment?'
    for ack in ['Got it. ', 'Thanks. ', 'Okay. ']:
        yield ack + day_prompt
    time_prompt = 'We can try 10 AM, noon, 4 PM, or 6 PM Pacific. What exact time works for you?'
    format_prompt = 'Would you prefer a home visit or Google Meet?'
    for said in ['10 AM', 'noon', '4 PM', '6 PM', 'Google Meet', 'a home visit']:
        yield f'Got it, {said} works. {day_prompt}'
    yield f'Got it, Google Meet works. {time_prompt}'
    yield f'Got it, a home visit works. {time_prompt}'
    for day in ['Tuesday', 'Wednesday']:
        yield f'{day} it is, then. {time_prompt}'
        for prompt in [time_prompt, format_prompt]:
            yield f'Okay, {day} instead. {prompt}'
    yield f"Let's go with Tuesday, then. {format_prompt}"
    yield f"Let's go with Tuesday, then. {time_prompt}"
    yield 'Great. Which works better, Tuesday or Wednesday?'
    yield 'No problem. This simulation only has Tuesday or Wednesday. Would either of those work?'
    yield 'This simulation only has a home visit or Google Meet, not a phone call. Would a home visit work?'
    yield "Of course. I won't book anything now. A callback is noted for this simulation."
    yield "No problem. This simulation only has those two days, so I'll note a callback instead. Thanks for your time."
    yield 'No problem. Would Tuesday work instead?'
    yield "That's okay, a rough idea is fine. Is it usually $100 a month or more?"
    yield 'This program is only for PG&E customers. Is PG&E your electric utility?'
    yield 'This simulation only has 10 AM, noon, 4 PM, or 6 PM Pacific. Which of those works best?'
    yield 'This simulation has Tuesday or Wednesday. Which works better for you?'
    yield "There's 10 AM, noon, 4 PM, or 6 PM Pacific. Which works best for you?"
    yield 'Either works. A home visit is in person at the house, and Google Meet is a video call. Which would you prefer?'
    yield f"That's okay, the assessment can go over it. {day_prompt}"
    yield 'No problem. Would Wednesday work instead?'
    yield "That's fine, you don't need to share the number. Is it at least 650? A yes or no is enough."
    for prompt in [time_prompt, format_prompt]:
        yield 'Sure. ' + prompt
    yield f"Let's say 10 AM, then. {format_prompt}"
    for clock in ['10 AM', 'noon', '4 PM', '6 PM']:
        yield f'{clock[0].upper() + clock[1:]} it is, then. {format_prompt}'
        for day in ['Tuesday', 'Wednesday']:
            yield f'{day} at {clock}, then. {format_prompt}'


def load_ming(args):
    import torch
    if not args.source:
        raise ValueError('Supply --source with the Ming checkout directory.')
    sys.path.insert(0, str(args.source.resolve()))
    from ming_tts import MingTTS

    model = MingTTS(str(args.model.resolve()), device='cuda:0', text_normalization=False)

    def generate(line):
        torch.manual_seed(1895)
        audio = model.synthesize(task='IP', text=line, language_id='English',
                                 instruction=None, controls={'ip': 'US_Emma'},
                                 use_zero_spk_emb=True, max_decode_steps=360)
        return audio.detach().float().cpu().numpy().ravel(), model.sample_rate
    return generate


def load_qwen(args):
    import torch
    if args.accelerated:
        from faster_qwen3_tts import FasterQwen3TTS
        model = FasterQwen3TTS.from_pretrained(str(args.model.resolve()), device='cuda', dtype=torch.bfloat16,
                    attn_implementation='sdpa', max_seq_len=512, local_files_only=True)
    else:
        from qwen_tts import Qwen3TTSModel
        model = Qwen3TTSModel.from_pretrained(str(args.model.resolve()), device_map='cuda:0', dtype=torch.bfloat16,
                    attn_implementation='sdpa', local_files_only=True)

    def generate(line):
        torch.manual_seed(42)
        # With a lowercase hyphenated "true-up" the standalone question
        # transcribed as "truck bill" in the round-trip check.
        if line == 'Do you get a yearly true-up bill?':
            line = line.replace('true-up', 'True Up')
        audio, rate = model.generate_custom_voice(
            text=line, language='English', speaker='Serena', max_new_tokens=220,
            instruct='Speak in a warm, clear, relaxed and conversational voice. Use a natural American English accent.')
        return np.asarray(audio[0]).reshape(-1), rate
    return generate


def main():
    import torch
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('engine', choices=['ming', 'qwen'])
    parser.add_argument('--source', type=Path)
    parser.add_argument('--accelerated', action='store_true', help='Use faster-qwen3-tts for Qwen')
    parser.add_argument('model', type=Path)
    parser.add_argument('output', type=Path)
    args = parser.parse_args()

    args.output.mkdir(parents=True, exist_ok=True, mode=0o700)
    torch.set_num_threads(2)
    torch.cuda.set_per_process_memory_fraction(.70)
    generate = load_ming(args) if args.engine == 'ming' else load_qwen(args)
    for line in prompts():
        path = args.output / clip_name(line)
        if path.exists():
            continue
        start = time.monotonic()
        with torch.inference_mode():
            x, rate = generate(spoken_form(line))
        seconds = len(x) / rate
        if not .3 <= seconds <= 18 or not np.isfinite(x).all() or np.max(np.abs(x)) < .02:
            raise ValueError('Invalid synthesis for ' + line)
        temp = path.with_suffix('.tmp')
        with wave.open(str(temp), 'wb') as f:
            f.setparams((1, 2, rate, 0, 'NONE', 'NONE'))
            f.writeframes((np.clip(x, -1, 1) * 32767).astype('<i2').tobytes())
        temp.replace(path)
        print(f'WAV {seconds:.2f}s in {time.monotonic() - start:.2f}s | {line}', flush=True)
        time.sleep(.35)


if __name__ == '__main__':
    main()
