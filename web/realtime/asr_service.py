"""Loopback ASR worker. Use an SSH forward for another computer. No files or URLs as input."""
import argparse
import gc
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
import json
import os
from pathlib import Path
import threading
from time import monotonic
import traceback

os.environ['HF_HUB_OFFLINE'] = '1'
os.environ['HF_HUB_DISABLE_TELEMETRY'] = '1'
os.environ['HF_HUB_DISABLE_PROGRESS_BARS'] = '1'
import numpy as np
import torch
from transformers import AutoModelForSpeechSeq2Seq, AutoProcessor

NAMES = ['cohere', 'nano', 'whisper']
BASE = Path(__file__).resolve().parent / 'models'


class Recognizer:
    def __init__(self):
        self.lock = threading.Lock()
        self.active = self.model = self.processor = None

    def available(self):
        return [name for name in NAMES if (BASE / name / 'model.safetensors').is_file()]

    def load(self, name):
        if name == self.active:
            return
        if name not in self.available():
            raise ValueError('Model is not installed')
        self.active = self.model = self.processor = None
        gc.collect()
        torch.cuda.empty_cache()
        torch.cuda.reset_peak_memory_stats()
        self.processor = AutoProcessor.from_pretrained(BASE / name, local_files_only=True)
        self.model = AutoModelForSpeechSeq2Seq.from_pretrained(
            BASE / name, local_files_only=True, use_kernels=False,
            dtype=torch.bfloat16, device_map={'': 'cuda:0'}).eval()
        self.active = name
        print(f'{name} ready on {torch.cuda.get_device_name()}', flush=True)

    @torch.inference_mode()
    def transcribe(self, name, audio):
        with self.lock:
            started = monotonic()
            self.load(name)
            p, model = self.processor, self.model
            inference = monotonic()
            if name == 'whisper':
                inputs = p(audio, sampling_rate=16000, return_tensors='pt', return_attention_mask=True)
                options = dict(language='en', task='transcribe', return_timestamps=False)
            else:
                inputs = p.apply_transcription_request(audio, language='en', transcript_mode='verbatim')
                options = {}
            inputs = inputs.to(model.device, dtype=model.dtype)
            result = model.generate(**inputs, **options, max_new_tokens=192, do_sample=False, num_beams=1,
                                    return_dict_in_generate=True, output_scores=True)
            if name == 'whisper':
                text = p.batch_decode(result.sequences, skip_special_tokens=True)[0]
            else:
                text = p.decode(result.sequences, skip_special_tokens=True,
                                audio_chunk_index=inputs['audio_chunk_index'])[0]
            # Geometric mean of the probabilities of generated non-special tokens.
            # It is a decoder diagnostic, not a calibrated measure of accuracy.
            scores = result.scores
            score = None
            if scores:
                ids = result.sequences[0, -len(scores):]
                logits = torch.cat(scores, dim=0).float()
                selected = logits.log_softmax(-1).gather(1, ids[:, None]).flatten()
                special = set(p.tokenizer.all_special_ids)
                mask = [i for i, token in enumerate(ids.tolist()) if token not in special]
                if mask:
                    score = float(selected[mask].mean().exp().clamp(0, 1))
            return {'model': name, 'text': text.strip(), 'quality': score,
                    'milliseconds': round((monotonic() - inference) * 1000),
                    'loadMs': round((inference - started) * 1000),
                    'peakMiB': round(torch.cuda.max_memory_allocated() / 2**20)}


class Handler(BaseHTTPRequestHandler):
    def log_message(self, *args):
        pass

    def respond(self, code, data):
        body = json.dumps(data, allow_nan=False).encode()
        self.send_response(code)
        self.send_header('Content-Type', 'application/json')
        self.send_header('Content-Length', str(len(body)))
        self.send_header('Cache-Control', 'no-store')
        self.end_headers()
        self.wfile.write(body)

    def do_GET(self):
        if self.path != '/health':
            return self.respond(404, {})
        self.respond(200, {'models': recognizer.available(), 'active': recognizer.active})

    def do_POST(self):
        name = self.path.removeprefix('/asr/')
        if self.path != '/asr/' + name or name not in recognizer.available():
            return self.respond(404, {})
        if self.headers.get('Origin') or self.headers.get('Content-Type') != 'application/octet-stream':
            return self.respond(403, {})
        try:
            length = int(self.headers.get('Content-Length', '0'))
            if not 0 < length <= 30 * 16000 * 4 or length % 4:
                raise ValueError()
            self.connection.settimeout(8)
            audio = np.frombuffer(self.rfile.read(length), dtype='<f4').copy()
            if audio.nbytes != length or not np.isfinite(audio).all() or np.abs(audio).max() > 1.001:
                raise ValueError()
        except (ValueError, OSError):
            return self.respond(400, {})
        try:
            if np.abs(audio).max() < .003:
                return self.respond(200, {'model': name, 'text': '', 'quality': None, 'milliseconds': 0})
            self.respond(200, recognizer.transcribe(name, audio))
        except (ConnectionResetError, BrokenPipeError, ConnectionAbortedError):
            pass
        except Exception:
            traceback.print_exc()
            self.respond(503, {'error': 'ASR unavailable'})


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--port', type=int, default=48851)
    parser.add_argument('--preload', choices=NAMES)
    args = parser.parse_args()
    torch.set_num_threads(3)
    recognizer = Recognizer()
    server = ThreadingHTTPServer(('127.0.0.1', args.port), Handler)
    if args.preload:
        recognizer.load(args.preload)
    server.serve_forever()
