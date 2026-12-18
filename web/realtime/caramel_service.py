"""Optional loopback Caramel 2 TTS. Use original weights with a pinned CUDA port."""
import asyncio
import hashlib
import os
from pathlib import Path
import sys
from tempfile import TemporaryDirectory

from aiohttp import web

PORT_SHA256 = '9ce2dec0b8529d119fb0bf414ddcd2e22b714fff3e4948871a248c25f8b9566b'


def main():
    root = Path(os.environ['SOLER_CARAMEL_HOME']).resolve(strict=True)
    if hashlib.sha256((root / 'generate_caramel2.py').read_bytes()).hexdigest() != PORT_SHA256:
        raise RuntimeError('Unexpected Caramel runner version')
    sys.path.insert(0, str(root))
    import torch
    import soundfile as sf
    from generate_caramel2 import CaramelEngine
    torch.cuda.set_per_process_memory_fraction(.6)
    torch.backends.cuda.matmul.allow_tf32 = True
    model = CaramelEngine(root / 'caramel', torch.device('cuda:0'))
    lock = asyncio.Lock()

    def synth(line):
        with TemporaryDirectory() as tmp:
            path = Path(tmp) / 'speech.wav'
            model.generate(line, 'caramel-2-female', 697, 16, 'normal', 'cosine125_180',
                           path, best_of=1, max_patches=180, master=True)
            data, rate = sf.read(path, dtype='int16')
            if rate != 48000 or data.ndim != 1 or len(data) < 4800:
                raise ValueError('Invalid Caramel audio')
            return data.tobytes()

    async def say(request):
        text = (await request.json()).get('input')
        if not isinstance(text, str) or not 0 < len(text.strip()) <= 512:
            raise web.HTTPBadRequest()
        async with lock:
            return web.Response(body=await asyncio.to_thread(synth, text), content_type='audio/pcm')

    async def health(request):
        return web.Response(text='ok')

    app = web.Application(client_max_size=8192)
    app.router.add_get('/health', health)
    app.router.add_post('/v1/audio/speech', say)
    web.run_app(app, host='127.0.0.1', port=8304, access_log=None)


if __name__ == '__main__':
    main()
