"""Test the real browser call with synthetic WAVs. See README.md for usage."""
import argparse
import base64
import json
import os
import shutil
import time
import wave
from pathlib import Path
from urllib.parse import urlparse

from playwright.sync_api import sync_playwright

# Inject only the microphone. The site's WebSocket, worklet, ASR, language
# model, state machine, synthesizer and playback graph all run normally.
MIC = """
navigator.mediaDevices.getUserMedia = async () => {
  window.micTest = new AudioContext({sampleRate:16000});
  window.portTest = micTest.createMediaStreamDestination();
  await micTest.resume();
  return portTest.stream;
};
window.blocks = [];
window.starts = [];
window.quality = [];
const send = WebSocket.prototype.send;
WebSocket.prototype.send = function(value) {
  if (typeof value === 'string') {
    const data = JSON.parse(value);
    if (data.action === 'playout') quality.push(data);
  }
  return send.call(this, value);
};
const start = AudioBufferSourceNode.prototype.start;
AudioBufferSourceNode.prototype.start = function(...args) {
  if (this.context !== window.micTest && this.buffer) {
    const ctx = this.context;
    if (window.tap?.context !== ctx) {
      window.sampleRateTest = ctx.sampleRate;
      // A silent second destination samples the rendered graph.
      window.tap = ctx.createScriptProcessor(4096, 1, 1);
      tap.onaudioprocess = e => {
        const x = e.inputBuffer.getChannelData(0), pcm = new Int16Array(x.length);
        for (let i=0; i<x.length; ++i) pcm[i]=Math.round(Math.max(-32768, Math.min(32767, x[i]*32768)));
        blocks.push(btoa(String.fromCharCode(...new Uint8Array(pcm.buffer))));
      };
      tap.connect(ctx.destination);
      if (window.includeSyntheticCaller) {
        window.callerTap = ctx.createMediaStreamSource(portTest.stream);
        callerTap.connect(tap);
      }
    }
    this.connect(tap);
    if (this.buffer.getChannelData(0).some(x=>Math.abs(x)>.02)) starts.push(this.buffer.duration);
  }
  return start.apply(this, args);
};
"""
INJECT = """async b => {
  const node = micTest.createBufferSource();
  node.buffer = await micTest.decodeAudioData(Uint8Array.from(atob(b), c => c.charCodeAt(0)).buffer);
  node.connect(portTest);
  node.start();
}"""


def run(page, args):
    turns, voices, errors, interrupts = [], [], [], []
    turn_started = None
    page.set_default_timeout(30000)
    page.add_init_script(MIC + ('window.includeSyntheticCaller = true;' if args.mix else ''))
    page.on('pageerror', lambda e: errors.append(str(e)))

    def receive(data):
        nonlocal turn_started
        if not isinstance(data, str):
            return
        obj = json.loads(data)
        kind = obj['kind']
        if kind == 'turn':
            t = obj['turn']
            turns.append(t)
            turn_started = time.monotonic()
            print(t['caller'], '→', t['after'], '·', t['reply'], flush=True)
        if kind == 'speech':
            voices.append(obj)
            if turn_started is not None:
                t = turns[-1]
                print('Timing', t['replySource'], '· server turn', t['voice']['milliseconds'],
                      'ms · reply to first speech event', round(1000 * (time.monotonic() - turn_started)), 'ms')
                turn_started = None
        if kind == 'interrupt':
            interrupts.append(1)
        if kind in ('error', 'clip_error'):
            errors.append(obj['text'])

    def wait(test):
        deadline = time.monotonic() + 40
        while not test():
            if errors or time.monotonic() > deadline:
                raise RuntimeError(errors or page.inner_text('#event'))
            page.wait_for_timeout(100)

    page.on('websocket', lambda ws: ws.on('framereceived', receive))
    page.goto(args.origin.rstrip('/') + '/')
    if args.password_file:
        assert urlparse(page.url).netloc == urlparse(args.origin).netloc
        page.fill('#password', args.password_file.read_text().rstrip('\r\n'))
        page.click('form button')
    page.wait_for_selector('#record:enabled')
    assert page.input_value('#speaker') == 'mika'
    assert page.input_value('#recognizer') == 'cascade'
    page.uncheck('#save')
    assert page.evaluate('document.body.scrollWidth <= innerWidth')
    if args.redial:
        # Hang up while Emma is speaking. Press call again the instant it is
        # enabled. A late stop from the first room must not close the second.
        for i in (1, 2):
            page.click('#record')
            wait(lambda i=i: len(voices) == i and page.evaluate('starts.length') == i)
            wait(lambda: page.inner_text('#event') == 'Emma is speaking')
            page.wait_for_timeout(300)
            assert page.evaluate('portTest.stream.getTracks()[0].readyState') == 'live'
            if i == 1:
                page.click('#record')
            else:
                page.click('#reset')
            wait(lambda: page.evaluate('portTest.stream.getTracks()[0].readyState') == 'ended')
            page.wait_for_selector('#record:enabled')
            assert page.get_attribute('#record', 'aria-pressed') == 'false'
            assert page.inner_text('#event') not in ('Listening', 'Emma is speaking')
        assert not turns and not errors, (turns, errors)
        print('Redial and reset passed with two distinct greetings and two released microphones.')
        voices.clear()
        page.evaluate('blocks.length = starts.length = quality.length = 0')
    if args.typed:
        page.fill('#message', 'Yes, sir.')
        page.click('#send')
        wait(lambda: len(turns) == 1 and len(voices) == 1)
        page.wait_for_function("() => document.querySelector('#reply').ended && document.querySelector('#reply').duration > 1")
        assert turns[-1]['after'] == 'Opening.ASKINGHOMEOWNER' and voices[0]['cached']
        page.click('#reset')
        turns.clear()
        voices.clear()
    page.click('#record')
    wait(lambda: len(voices) > 0 and page.evaluate('starts.length') > 0 and page.inner_text('#event') == 'Listening')
    assert voices[0].get('delivery') == 'take'
    page.wait_for_timeout(420)
    path = ['sir', 'stop'] if args.barge else [
        'sir', 'home', 'yes', 'yes', 'panels', 'yes', 'yes', 'day', 'exact', 'video', 'yes']
    if args.correction:
        path = path[:8] + ['change', 'hello', 'hello', 'yes', 'yes']
    for i, name in enumerate(path):
        buf = (args.clips / (name + '.wav')).read_bytes()
        page.evaluate(INJECT, base64.b64encode(buf).decode())
        wait(lambda i=i: len(turns) > i)
        if args.barge and not i:
            wait(lambda: page.inner_text('#event') == 'Emma is speaking')
        else:
            wait(lambda: page.inner_text('#event') in ('Listening', 'Call ended'))
        page.wait_for_timeout(480)
    wait(lambda: page.get_attribute('#record', 'aria-pressed') == 'false')
    assert turns[0]['after'] == 'Opening.ASKINGHOMEOWNER'
    assert len(turns) == len(path)
    assert all(t['voice']['input'] == 'Qwen3-ASR 0.6B' and t['voice']['modelPasses'] == 0 for t in turns)
    assert all('Mika' in v['voice'] and not v['fallback'] for v in voices)
    assert len(voices) == 1 + len(turns)
    if args.barge:
        assert interrupts and turns[-1]['applied'] == 'Stop'
    else:
        when = 'Wednesday at 5:30 PM Pacific' if args.correction else 'Tuesday at 6:30 PM Pacific'
        if args.correction:
            assert turns[-5]['after'] == 'Booking.Confirm' and when in turns[-5]['reply']
            assert 'hear me' in turns[-3]['reply']
            assert turns[-2]['after'] == 'Booking.Confirm' and turns[-2]['applied'] == 'Resume question'
        assert all(when in t['reply'] and 'Google Meet' in t['reply'] for t in turns[-2:])
        assert turns[-1]['applied'] == 'Simulated confirmation'
    stats = page.evaluate('({quality, starts, count:blocks.length, sampleRateTest})')
    print('Audio', stats, 'preloaded', sum(bool(v.get('localTake')) for v in voices))
    assert stats['count'] > 0
    assert len(stats['starts']) >= len(voices)
    assert not errors, errors
    if args.output:
        with args.output.open('xb') as fp, wave.open(fp, 'wb') as w:
            w.setparams((1, 2, stats['sampleRateTest'], 0, 'NONE', 'not compressed'))
            for b in page.evaluate('blocks'):
                w.writeframes(base64.b64decode(b))
    assert all(e['event'] != 'underrun' for e in stats['quality'])


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('clips', type=Path)
    parser.add_argument('--origin', default='http://127.0.0.1:8787')
    parser.add_argument('--password-file', type=Path)
    parser.add_argument('--output', type=Path, help='New WAV for the browser output')
    parser.add_argument('--mix', action='store_true', help='Include the synthetic caller in the saved WAV')
    parser.add_argument('--redial', action='store_true', help='Hang up during the greeting, redial immediately, then reset')
    parser.add_argument('--typed', action='store_true', help='Type the first answer, play it and reset before the mic call')
    scenario = parser.add_mutually_exclusive_group()
    scenario.add_argument('--correction', action='store_true', help='Change Tuesday to Wednesday, then check the line before confirming')
    scenario.add_argument('--barge', action='store_true', help='Interrupt the first reply with a stop request')
    args = parser.parse_args()
    if args.mix and not args.output:
        parser.error('--mix requires --output')
    if args.password_file and urlparse(args.origin).scheme != 'https':
        parser.error('Use HTTPS when testing a password-protected site.')
    os.umask(0o077)
    with sync_playwright() as pw:
        browser = pw.chromium.launch(executable_path=shutil.which('chromium'), headless=True,
                                     args=['--disable-gpu', '--mute-audio', '--autoplay-policy=no-user-gesture-required'])
        page = browser.new_page(viewport={'width': 390, 'height': 844})
        try:
            run(page, args)
        finally:
            if args.password_file and page.is_visible('#exit button'):
                page.click('#exit button')
                page.wait_for_selector('#password')
            browser.close()


if __name__ == '__main__':
    main()
