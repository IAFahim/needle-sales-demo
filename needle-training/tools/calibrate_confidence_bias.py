import argparse
import hashlib
import math
import struct
from pathlib import Path

from eval_checkpoint import write_text_atomic
from splice_head import parse


def logit(p):
    return math.log(p / (1 - p))


def write_calibrated(source, output, head_floor, runtime_floor):
    if source.resolve() == output.resolve():
        raise ValueError("the calibrated model needs a separate output path")
    if not 0 < head_floor < 1 or not 0 < runtime_floor < 1:
        raise ValueError("both floors must lie strictly between zero and one")
    data = bytearray(source.read_bytes())
    _, _, records = parse(data)
    if len(records) < 8:
        raise ValueError("missing confidence head")
    manifest, code = records[-8]
    bias, old = records[-2]
    if manifest[0] != 1 or manifest[3] != 1 or code != struct.pack("<e", 2):
        raise ValueError("expected one confidence head before the tokenizer")
    if bias[0] != 1 or bias[1] != 1 or bias[3] != 1 or len(old) != 2 or bias[8] != 2:
        raise ValueError("expected a scalar FP16 confidence bias")
    current, = struct.unpack("<e", old)
    struct.pack_into("<e", data, bias[7], current + logit(runtime_floor) - logit(head_floor))
    output.parent.mkdir(parents=True, exist_ok=True)
    with output.open("xb") as f:
        f.write(data)
    digest = hashlib.sha256(data).hexdigest()
    write_text_atomic(str(output) + ".sha256", f"{digest}  {output.name}\n")
    return digest


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("source", type=Path)
    parser.add_argument("output", type=Path)
    parser.add_argument("--head-floor", type=float, required=True)
    parser.add_argument("--runtime-floor", type=float, default=0.4)
    args = parser.parse_args()
    print(write_calibrated(args.source, args.output, args.head_floor, args.runtime_floor))


if __name__ == "__main__":
    main()
