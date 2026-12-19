"""Compare local phone recognizers without importing any customer data into Git."""

import argparse
import io
import json
import os
import time
from pathlib import Path
from urllib.request import Request, urlopen

import soundfile as sf


def idle():
    while True:
        with urlopen("http://127.0.0.1:8787/health", timeout=5) as r:
            gpu = json.load(r)["gpu"]
        if not gpu.get("inUse") and not gpu.get("switching"):
            return
        time.sleep(3)


def qwen(data):
    boundary = b'--phoneaudio\r\nContent-Disposition: form-data; name="language"\r\n\r\nen\r\n--phoneaudio\r\nContent-Disposition: form-data; name="file"; filename="a.wav"\r\nContent-Type: audio/wav\r\n\r\n'
    r = Request(
        "http://127.0.0.1:8301/v1/audio/transcriptions",
        data=boundary + data + b"\r\n--phoneaudio--\r\n",
        headers={"Content-Type": "multipart/form-data; boundary=phoneaudio"},
    )
    with urlopen(r, timeout=30) as f:
        return json.load(f)["text"]


def cohere(data):
    host = "http://127.0.0.1:18879"
    with urlopen(host + "/health", timeout=5) as f:
        if json.load(f).get("active") != "cohere":
            raise RuntimeError("Cohere must already be loaded")
    x, s = sf.read(io.BytesIO(data), dtype="float32")
    if x.ndim != 1 or s != 16000:
        raise ValueError("Expected mono 16 kHz input")
    r = Request(
        host + "/asr/cohere",
        data=x.astype("<f4").tobytes(),
        headers={"Content-Type": "application/octet-stream"},
    )
    with urlopen(r, timeout=30) as f:
        return json.load(f)["text"]


def parakeet(path):
    import onnx_asr
    import onnxruntime

    opts = onnxruntime.SessionOptions()
    opts.intra_op_num_threads = 2
    opts.inter_op_num_threads = 1
    model = onnx_asr.load_model(
        "nemo-parakeet-tdt-0.6b-v2",
        path=path,
        quantization="int8",
        sess_options=opts,
        providers=["CPUExecutionProvider"],
    )

    def decode(data):
        x, s = sf.read(io.BytesIO(data), dtype="float32")
        return model.recognize(x, sample_rate=s)

    return decode


def run():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("engine", choices=["qwen", "cohere", "parakeet"])
    parser.add_argument("sets", type=Path, nargs="+")
    parser.add_argument("--model", default="model")
    parser.add_argument("--output", type=Path, required=True)
    args = parser.parse_args()
    os.umask(0o077)
    recognize = {"qwen": qwen, "cohere": cohere}.get(args.engine) or parakeet(
        args.model
    )
    seen = set()
    if args.output.exists():
        for line in args.output.read_text().splitlines():
            prior = json.loads(line)
            if prior["engine"] != args.engine or prior["id"] in seen:
                raise ValueError("Use one output file per recognizer and trial")
            seen.add(prior["id"])
    requested = set()
    with args.output.open("a") as out:
        for manifest in args.sets:
            for line in manifest.read_text().splitlines():
                row = json.loads(line)
                if row["id"] in requested:
                    raise ValueError("Repeated reference id")
                requested.add(row["id"])
                if row["id"] in seen:
                    continue
                idle()
                data = (manifest.parent / row["file"]).read_bytes()
                start = time.monotonic()
                hypothesis = recognize(data)
                result = {
                    "id": row["id"],
                    "engine": args.engine,
                    "hyp": hypothesis,
                    "ms": round((time.monotonic() - start) * 1000),
                }
                print(json.dumps(result), file=out, flush=True)
                seen.add(row["id"])
                if len(seen) % 20 == 0:
                    print(args.engine, len(seen), flush=True)
                time.sleep(0.08)


if __name__ == "__main__":
    run()
