import asyncio
import json
from pathlib import Path
import sys

import numpy as np


SHARDS = {
    'model-00001-of-00002.safetensors': 5355439768,
    'model-00002-of-00002.safetensors': 4373662288,
}


class TurnDetection:
    def __init__(self, assets):
        self.assets = Path(assets)
        self.path = self.assets / 'atd'
        self.engine = None
        self.status = 'Waiting for Fish ATD weights'
        self.lock = asyncio.Lock()

    @property
    def progress(self):
        received = 0
        for name, size in SHARDS.items():
            for filename in (name, name + '.part'):
                try:
                    received += min(size, (self.path / filename).stat().st_blocks * 512)
                    break
                except FileNotFoundError:
                    continue
        return int(100 * received / sum(SHARDS.values()))

    async def prepare(self):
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
