"""Private voice clips and call archives on the simulator host."""
import wave
import json
import os
from pathlib import Path
import re
import secrets
import time

ASSETS = Path(os.environ.get('SOLER_REALTIME_HOME', Path.home() / '.local/share/fish-realtime-local'))


class Recordings:
    def __init__(self, directory=ASSETS / 'recordings', limit=None, hours=None):
        self.root = Path(directory)
        self.limit = limit
        self.ttl = hours * 3600 if hours else None

    def path(self, key, ext):
        if not isinstance(key, str) or not re.fullmatch(r'[0-9]{13}-[a-f0-9]{16}', key):
            raise ValueError('Invalid clip identifier')
        return self.root / (key + ext)

    def delete(self, key):
        for ext in ('.json', '.wav'):
            self.path(key, ext).unlink(missing_ok=True)

    def keys(self):
        if not self.root.exists():
            return []
        cutoff = (time.time() - self.ttl) * 1000 if self.ttl else None
        keys = []
        for file in sorted(self.root.glob('*.wav'), reverse=True):
            key = file.stem
            if not re.fullmatch(r'[0-9]{13}-[a-f0-9]{16}', key):
                continue
            if ((cutoff is not None and int(key[:13]) < cutoff) or
                    (self.limit is not None and len(keys) >= self.limit)):
                self.delete(key)
            elif self.path(key, '.json').exists():
                keys.append(key)
        return keys

    def save(self, wav, turn, call_id):
        self.root.mkdir(mode=0o700, parents=True, exist_ok=True)
        self.root.chmod(0o700)
        now = int(time.time() * 1000)
        key = f'{now}-{secrets.token_hex(8)}'
        meta = {'id': key, 'created': now, 'call': call_id, 'seconds': round((len(wav)-44)/32000, 2), 'turn': turn}
        try:
            for ext, data in (('.wav', wav), ('.json', json.dumps(meta, ensure_ascii=False).encode())):
                with os.fdopen(os.open(self.path(key, ext), os.O_WRONLY | os.O_CREAT | os.O_EXCL, 0o600), 'wb') as fp:
                    fp.write(data)
        except OSError:
            self.delete(key)
            raise
        if self.ttl or self.limit:
            self.keys()
        return meta

    def read(self, key):
        return json.loads(self.path(key, '.json').read_text(encoding='utf-8'))

    def summaries(self, latest=100):
        result = []
        for key in self.keys()[:latest]:
            try:
                m = self.read(key)
                t = m['turn']
                result.append({'id': key, 'created': m['created'], 'seconds': m['seconds'],
                               'source': t['voice']['input'], 'text': t['caller'], 'applied': t['applied'],
                               'interpreted': t['voice'].get('interpreted'), 'reply': t.get('reply')})
            except (FileNotFoundError, ValueError, KeyError):
                continue
        return result


class CallArchive:
    """Append-only turn log plus the two audio streams sent over the WebSocket.

    Each new mic connection starts new tracks in the same call directory.
    The written WAV header is valid after every block, even on disconnect.
    """
    def __init__(self, call_id, root=ASSETS / 'calls'):
        if not re.fullmatch(r'[a-f0-9]{16}', call_id):
            raise ValueError('Invalid call identifier')
        root.mkdir(mode=0o700, parents=True, exist_ok=True)
        self.directory = root / call_id
        self.directory.mkdir(mode=0o700, exist_ok=True)
        self.started = time.monotonic()
        self.part = secrets.token_hex(4)
        self.tracks = {}
        self.log = os.fdopen(os.open(self.directory / 'events.jsonl',
                                     os.O_CREAT | os.O_APPEND | os.O_WRONLY, 0o600), 'a',
                             encoding='utf-8', buffering=1)

    def event(self, kind, **fields):
        record = {'time_ms': int(time.time() * 1000), 'part': self.part,
                  'offset_ms': round((time.monotonic() - self.started) * 1000),
                  'kind': kind, **fields}
        self.log.write(json.dumps(record, ensure_ascii=False) + '\n')

    def create(self, name):
        return os.fdopen(os.open(self.directory / name, os.O_WRONLY | os.O_EXCL | os.O_CREAT, 0o600), 'wb')

    def pcm(self, side, data, rate):
        if side not in ('caller', 'emma') or not data:
            return
        if side not in self.tracks:
            name = f'{self.part}-{side}.wav'
            file = self.create(name)
            track = wave.open(file, 'wb')
            self.tracks[side] = track, file
            track.setparams((1, 2, rate, 0, 'NONE', ''))
            self.event('track', side=side, file=name, rate=rate)
        track, file = self.tracks[side]
        track.writeframes(data)
        file.flush()

    def reply(self, wav):
        name = f'{self.part}-reply-{secrets.token_hex(4)}.wav'
        with self.create(name) as file:
            file.write(wav)
        self.event('reply_audio', file=name)

    def close(self):
        for track, file in self.tracks.values():
            try:
                track.close()
            except OSError:
                pass
            finally:
                file.close()
        self.tracks.clear()
        self.log.close()
