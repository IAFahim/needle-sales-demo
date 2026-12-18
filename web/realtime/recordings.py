"""Short-lived, per-turn audio and trace files for the loopback simulator."""
import json
import os
from pathlib import Path
import re
import secrets
import time

ASSETS = Path(os.environ.get('SOLER_REALTIME_HOME', Path.home() / '.local/share/fish-realtime-local'))


class Recordings:
    def __init__(self, directory=ASSETS / 'recordings', limit=100, hours=24):
        self.root = Path(directory)
        self.limit = limit
        self.ttl = hours * 3600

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
        cutoff = (time.time() - self.ttl) * 1000
        keys = []
        for file in sorted(self.root.glob('*.wav'), reverse=True):
            key = file.stem
            if not re.fullmatch(r'[0-9]{13}-[a-f0-9]{16}', key):
                continue
            if int(key[:13]) < cutoff or len(keys) >= self.limit:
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
        self.keys()
        return meta

    def read(self, key):
        return json.loads(self.path(key, '.json').read_text(encoding='utf-8'))

    def summaries(self):
        result = []
        for key in self.keys():
            try:
                m = self.read(key)
                t = m['turn']
                result.append({'id': key, 'created': m['created'], 'seconds': m['seconds'],
                               'source': t['voice']['input'], 'text': t['caller'], 'applied': t['applied'],
                               'interpreted': t['voice'].get('interpreted'), 'reply': t.get('reply')})
            except (FileNotFoundError, ValueError, KeyError):
                continue
        return result
