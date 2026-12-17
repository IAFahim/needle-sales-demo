# /// script
# requires-python = ">=3.11"
# dependencies = ["mcp>=1.14,<2", "websockets>=15,<18", "httpx>=0.27,<1"]
# ///
"""Local stdio MCP for synthetic Soler simulations. No file input or recording tools."""
import io
import json
import math
import os
from pathlib import Path
from typing import Literal
import statistics
import subprocess
import sys
import time
import wave

import httpx
from mcp.server.fastmcp import FastMCP
from pydantic import BaseModel, Field
from websockets.sync.client import connect

WEB = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(WEB))
from replay import compare, Soler

server = FastMCP('Soler sales simulator')
PORT = int(os.environ.get('SOLER_REALTIME_PORT', 8787))
API = int(os.environ.get('SOLER_REALTIME_API_PORT', 8875))
ROOT = Path(os.environ.get('SOLER_REALTIME_HOME', Path.home() / '.local/share/fish-realtime-local'))
ORIGIN = f'http://127.0.0.1:{PORT}'


class Step(BaseModel):
    text: str = Field(min_length=1, max_length=512)
    expect: dict[str, bool | str | int] = Field(default_factory=dict)


class Scenario(BaseModel):
    name: str = Field(min_length=1, max_length=100)
    turns: list[Step] = Field(min_length=1, max_length=40)


def timing(samples):
    if not samples:
        return {}
    return {'count': len(samples), 'median_ms': round(statistics.median(samples), 1),
            'p95_ms': round(sorted(samples)[math.ceil(.95 * len(samples)) - 1], 1)}


@server.tool()
def sales_status() -> dict:
    """Show actual recognizers, voices and turn detector available on this host."""
    with httpx.Client(trust_env=False, timeout=5) as client:
        state = client.get(ORIGIN + '/health').raise_for_status().json()
    return {k: state.get(k) for k in ('soler', 'models', 'voices', 'auto', 'detector')}


@server.tool()
def sales_simulate(replies: list[str], voice: str = 'kokoro') -> dict:
    """Run a fresh live WebSocket call with typed synthetic replies. Measure decisions and complete WAV arrival, including cache hits. No microphone or playback."""
    if not 1 <= len(replies) <= 30 or any(not text.strip() or len(text) > 512 for text in replies):
        raise ValueError('Supply 1 to 30 replies of 1 to 512 characters.')
    if voice not in sales_status()['voices']:
        raise ValueError('Select an available voice from sales_status.')
    turns = []
    with connect(f'ws://127.0.0.1:{PORT}/session', origin=ORIGIN, proxy=None, max_size=4_000_000) as ws:
        opening = json.loads(ws.recv(timeout=15))
        if opening.get('kind') != 'opening':
            raise RuntimeError('Could not open a fresh call.')
        ws.send(json.dumps({'action': 'voice', 'voice': voice}))
        for text in replies:
            start = time.perf_counter()
            ws.send(json.dumps({'action': 'text', 'text': text}))
            entry = {}
            while True:
                packet = ws.recv(timeout=60)
                ms = round((time.perf_counter() - start) * 1000, 1)
                if isinstance(packet, bytes):
                    with wave.open(io.BytesIO(packet)) as wav:
                        entry.update(audio_ms=ms, seconds=round(wav.getnframes() / wav.getframerate(), 2))
                    break
                message = json.loads(packet)
                if message['kind'] == 'error':
                    raise RuntimeError(message['text'])
                if message['kind'] == 'speech':
                    entry['speech'] = {k: message[k] for k in ('voice', 'cached', 'fallback')}
                if message['kind'] == 'turn':
                    t = message['turn']
                    entry.update(decision_ms=ms, ended=message['ended'], reply=t['reply'],
                                 before=t['before'], after=t['after'], action=t['applied'],
                                 label=t['voice']['label'], reason=t['voice']['reason'],
                                 model_passes=t['voice']['modelPasses'], fallback=t['fallback'], source=t['replySource'])
                    if not t['reply']:
                        break
            turns.append(entry)
            if entry['ended']:
                break
    return {'opening': opening['text'], 'turns': turns, 'skipped': len(replies) - len(turns),
            'decision': timing([t['decision_ms'] for t in turns]),
            'through_audio': timing([t['audio_ms'] for t in turns if 'audio_ms' in t])}


@server.tool()
def sales_audio_check(recognizer: Literal['cohere', 'nano', 'whisper', 'whistle'] = 'cohere') -> dict:
    """Test synthetic microphone audio, missed speech, recognition, transitions, voice output and stop. Never opens a microphone or saves recordings. Changing recognizers reloads the shared ASR worker."""
    if recognizer != 'whistle' and recognizer not in sales_status()['models']:
        raise ValueError('The requested recognizer is offline.')
    python = os.environ.get('SOLER_REALTIME_PYTHON', str(ROOT / '.venv/bin/python'))
    cmd = [python, '-u', str(WEB / 'realtime/smoke.py'), '--require-atd', '--port', str(PORT),
           '--recognizer', recognizer]
    start = time.perf_counter()
    proc = subprocess.run(cmd, text=True, capture_output=True, timeout=150, check=False,
                          env={**os.environ, 'OPENBLAS_NUM_THREADS': '1', 'OMP_NUM_THREADS': '1'})
    return {'passed': proc.returncode == 0, 'elapsed_ms': round((time.perf_counter() - start) * 1000),
            'results': proc.stdout.splitlines()[-8:], 'error': proc.stderr.splitlines()[-1][:400]
            if proc.returncode and proc.stderr else None}


@server.tool()
def sales_benchmark(cases: list[Scenario] | None = None, repeat: int = 1) -> dict:
    """Run the repository regression suite, or synthetic scenarios, against the real local .NET API without audio. Expect keys include before, after, applied, label, reason, ended, modelPasses, fallback and replyContains."""
    if cases is None:
        cases = [Scenario.model_validate(case) for case in json.loads((WEB / 'replay-cases.json').read_text())]
    if not cases or not 1 <= repeat <= 20 or repeat * sum(len(c.turns) for c in cases) > 1000:
        raise ValueError('Supply 1 to 20 repetitions and up to 1000 total turns.')
    client = Soler(f'http://127.0.0.1:{API}')
    client.request('POST', '/login', {'password': (ROOT / 'soler-password').read_text().rstrip('\r\n')})
    timings, failures, passed, checks, untested = [], [], 0, 0, 0
    try:
        for run in range(repeat):
            for case in cases:
                state = client.request('POST', '/api/reset')
                previous = len(failures)
                for step, item in enumerate(case.turns, 1):
                    if state['ended']:
                        failures.append({'case': case.name, 'step': step, 'run': run + 1, 'error': 'Ended early'})
                        break
                    start = time.perf_counter()
                    state = client.request('POST', '/api/chat', {'revision': state['revision'], 'text': item.text})
                    timings.append(1000 * (time.perf_counter() - start))
                    turn = state['turns'][-1]
                    checks += len(item.expect)
                    errors = compare(item.expect, turn, state)
                    if errors:
                        failures.append({'case': case.name, 'step': step, 'run': run + 1, 'errors': errors,
                                         'after': turn['after'], 'action': turn['applied'], 'reason': turn['voice']['reason']})
                if len(failures) == previous:
                    if any(s.expect for s in case.turns):
                        passed += 1
                    else:
                        untested += 1
    finally:
        client.request('POST', '/logout')
    return {'cases': len(cases) * repeat, 'passed': passed, 'without_assertions': untested,
            'checks': checks, 'failure_count': len(failures), 'first_failures': failures[:25], 'decision': timing(timings)}


if __name__ == '__main__':
    server.run(transport='stdio')
