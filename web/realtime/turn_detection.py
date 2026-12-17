import asyncio
import json
import os
from time import perf_counter
from types import SimpleNamespace
from pathlib import Path
import sys

import numpy as np


SHARDS = {
    'model-00001-of-00002.safetensors': 5355439768,
    'model-00002-of-00002.safetensors': 4373662288,
}


class SileroTurns:
    """Two 32 ms frames per inference, with a short onset and a half-second pause."""
    def __init__(self, path):
        import onnxruntime as ort
        options = ort.SessionOptions()
        options.intra_op_num_threads = options.inter_op_num_threads = 1
        self.net = ort.InferenceSession(str(path), sess_options=options, providers=['CPUExecutionProvider'])
        self.reset()

    def reset(self):
        self.context = np.zeros(64, dtype=np.float32)
        self.h = np.zeros((1, 1, 128), dtype=np.float32)
        self.c = np.zeros_like(self.h)
        self.talking = False
        self.speech = self.silence = 0

    def step(self, samples, playing):
        start = perf_counter()
        frames = samples.reshape(-1, 512)
        context = np.concatenate([self.context[None, :], frames[:-1, -64:]], axis=0)
        self.context = frames[-1, -64:].copy()
        output, self.h, self.c = self.net.run(
            None, {'input': np.concatenate([context, frames], axis=1), 'h': self.h, 'c': self.c})
        label = 'background_quiet'
        for score in output.ravel():
            if not self.talking:
                self.speech = self.speech + 1 if score >= (.85 if playing else .5) else 0
                if self.speech >= (5 if playing else 2):
                    self.talking = True
                    self.silence = 0
                    label = 'user_turn_taken'
            else:
                self.silence = self.silence + 1 if score < .35 else 0
                if self.silence >= 16:
                    self.talking = False
                    self.speech = 0
                    label = 'user_turn_end'
        return SimpleNamespace(decoded_token=label, step_ms=(perf_counter() - start) * 1000)


class TurnDetection:
    def __init__(self, assets):
        self.assets = Path(assets)
        self.path = self.assets / 'atd'
        self.kind = os.environ.get('SOLER_TURN_ENGINE', 'silero')
        if self.kind not in ('silero', 'fish'):
            raise ValueError('SOLER_TURN_ENGINE must be silero or fish')
        self.engine = None
        self.status = 'Starting turn detection'
        self.lock = asyncio.Lock()

    @property
    def progress(self):
        if self.kind == 'silero':
            return 100
        received = 0
        for name, size in SHARDS.items():
            for filename in (name, name + '.part'):
                try:
                    received += min(size, (self.path / filename).stat().st_blocks * 512)
                    break
                except FileNotFoundError:
                    continue
        return int(100 * received / sum(SHARDS.values()))

    def samples(self, first):
        return 1024 if self.kind == 'silero' else (5360 if first else 5120)

    async def prepare(self):
        if self.kind == 'silero':
            try:
                self.engine = await asyncio.to_thread(SileroTurns, self.assets / 'silero_vad_v6.onnx')
                self.status = 'Silero ready on the CPU'
            except Exception:
                self.status = 'Silero unavailable. Click Stop mic to send.'
                import traceback
                traceback.print_exc()
            return
        required = (*SHARDS, 'tokenizer.json', 'tokenizer_config.json')
        while not all((self.path / name).is_file() for name in required):
            await asyncio.sleep(3)
        self.status = 'Loading Fish ATD on the GPU'
        try:
            self.engine = await asyncio.to_thread(self.load)
            self.status = 'Fish ATD ready on the GPU'
        except Exception:
            self.status = 'Fish ATD could not start. Manual recording is available.'
            import traceback
            traceback.print_exc()

    def load(self):
        import torch
        from transformers import AutoModel

        sys.path.insert(0, str(self.path))
        import streaming_engine
        from audio_mel import chunk_available_at_samples
        from quickstart import load_wav_16k

        class CudaModel:
            @staticmethod
            def from_pretrained(path, **kwargs):
                return AutoModel.from_pretrained(path, device_map={'': 'cuda:0'}, **kwargs)

        streaming_engine.AutoModel = CudaModel
        torch.set_num_threads(2)
        engine = streaming_engine.AtdStreamingEngine(self.path, device='cuda', preroll_chunks=4)
        engine.warmup()
        fixture = self.path / 'examples/reference_chunks_preroll4.jsonl'
        pcm = load_wav_16k(self.path / 'examples/sample_speech.wav')
        rows = []
        fed = 0
        for line in fixture.read_text().splitlines():
            expected = json.loads(line)
            need = chunk_available_at_samples(expected['chunk'])
            result = engine.step(pcm[fed:need])
            rows.append({'chunk': result.chunk, 'decoded': result.decoded_token,
                         'reference': expected['decoded'], 'step_ms': result.step_ms})
            fed = need
        engine.reset()
        matches = sum(row['decoded'] == row['reference'] for row in rows)
        print(f'Fish sample: {matches}/{len(rows)} decoded decisions match the reference, '
              f'median {np.median([row["step_ms"] for row in rows]):.1f} ms per chunk, '
              f'{torch.cuda.max_memory_allocated() / 2**30:.2f} GiB peak on {torch.cuda.get_device_name()}', flush=True)
        (self.assets / 'atd-sample-results.json').write_text(json.dumps(rows, indent=2) + '\n')
        return engine
