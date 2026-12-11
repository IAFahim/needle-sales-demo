import argparse
import hashlib
import json
import struct
import sys
from pathlib import Path

import numpy as np

HEADER_FORMAT = "<48If"
RECORD_FORMAT = "<BBHIIIIQQII"
ALIGN = 64
FP16 = 1
FP32 = 2
CQ = 3
GROUP = 128
HEAD_BITS = 4
CONFIDENCE_CODE = 2
HEAD_PARTS = ("manifest", "probes", "gain", "query", "row_bias", "proj", "bias")
REFIT_PARTS = ("gain", "query", "row_bias", "proj", "bias")
SHAPED_PARTS = ("probes",) + REFIT_PARTS


def parse_cact(raw):
    header = list(struct.unpack_from(HEADER_FORMAT, raw, 0))
    tensor_count, codebook_count = header[1], header[2]
    offset = struct.calcsize(HEADER_FORMAT)
    codebook = np.frombuffer(raw, dtype=np.float32, count=codebook_count, offset=offset).copy()
    offset += codebook_count * 4
    records = []
    for _ in range(tensor_count):
        record = list(struct.unpack_from(RECORD_FORMAT, raw, offset))
        offset += struct.calcsize(RECORD_FORMAT)
        records.append((record, raw[record[7]:record[7] + record[8]]))
    return header, raw[struct.calcsize(HEADER_FORMAT):struct.calcsize(HEADER_FORMAT) + codebook_count * 4], codebook, records


def hadamard(size):
    matrix = np.array([[1.0]], dtype=np.float64)
    while matrix.shape[0] < size:
        matrix = np.block([[matrix, matrix], [matrix, -matrix]])
    return (matrix / np.sqrt(size)).astype(np.float32)


def four_bit_levels(codebook):
    return codebook[12:28].astype(np.float32)


def cq4_unpack(blob, rows, cols):
    packed_bytes = rows * cols * HEAD_BITS // 8
    packed = np.frombuffer(blob, dtype=np.uint8, count=packed_bytes).reshape(rows, cols // 2)
    norms = np.frombuffer(blob, dtype=np.float16, count=rows * (cols // GROUP), offset=packed_bytes).reshape(rows, cols // GROUP)
    indices = np.empty((rows, cols), dtype=np.uint8)
    indices[:, 0::2] = packed & 0x0F
    indices[:, 1::2] = packed >> 4
    return indices, norms


def cq4_pack(indices, norms):
    packed = (indices[:, 0::2] | (indices[:, 1::2] << 4)).astype(np.uint8)
    return packed.tobytes() + np.asarray(norms, dtype=np.float16).tobytes()


def cq4_decode(blob, rows, cols, levels):
    indices, norms = cq4_unpack(blob, rows, cols)
    unit = levels[indices].reshape(rows, cols // GROUP, GROUP)
    scaled = unit * norms.astype(np.float32).reshape(rows, cols // GROUP, 1)
    return (scaled @ hadamard(GROUP)).reshape(rows, cols)


def cq4_encode(matrix, levels):
    rows, cols = matrix.shape
    assert cols % GROUP == 0
    groups = matrix.astype(np.float32).reshape(rows, cols // GROUP, GROUP)
    rotated = groups @ hadamard(GROUP)
    norms = np.sqrt((rotated.astype(np.float64) ** 2).sum(-1, keepdims=True)).astype(np.float32)
    unit = rotated / np.maximum(norms, 1e-12)
    order = np.argsort(levels)
    sorted_levels = levels[order]
    flat = unit.reshape(-1)
    position = np.clip(np.searchsorted(sorted_levels, flat), 1, len(sorted_levels) - 1)
    left = sorted_levels[position - 1]
    right = sorted_levels[position]
    nearest = np.where(np.abs(flat - left) <= np.abs(flat - right), position - 1, position)
    indices = order[nearest].reshape(rows, cols).astype(np.uint8)
    return cq4_pack(indices, norms[:, :, 0].astype(np.float16))


def fp16_blob(values):
    return np.asarray(values, dtype=np.float32).astype(np.float16).tobytes()


def head_record_slice(records):
    tokenizer = len(records) - 1
    start = tokenizer - len(HEAD_PARTS)
    manifest, blob = records[start]
    if manifest[0] != FP16 or manifest[3] != 1 or np.frombuffer(blob, dtype=np.float16)[0] != CONFIDENCE_CODE:
        raise SystemExit("expected one confidence head right before the tokenizer")
    return start


def read_head(path):
    raw = Path(path).read_bytes()
    _, _, codebook, records = parse_cact(raw)
    start = head_record_slice(records)
    levels = four_bit_levels(codebook)
    parts = {name: records[start + i] for i, name in enumerate(HEAD_PARTS)}
    probes_record, probes_blob = parts["probes"]
    query_record, query_blob = parts["query"]
    proj_record, proj_blob = parts["proj"]
    for name in ("probes", "query", "proj"):
        record = parts[name][0]
        if record[0] != CQ or record[9] != GROUP or record[10] != HEAD_BITS:
            raise SystemExit(f"head {name} is not a 4-bit CQ matrix")
    rows = probes_record[3]
    head = {
        "probes": cq4_decode(probes_blob, rows, probes_record[4], levels),
        "gain": np.frombuffer(parts["gain"][1], dtype=np.float16).astype(np.float32).reshape(rows),
        "query": cq4_decode(query_blob, query_record[3], query_record[4], levels),
        "row_bias": np.frombuffer(parts["row_bias"][1], dtype=np.float16).astype(np.float32).reshape(query_record[3], rows),
        "proj": cq4_decode(proj_blob, proj_record[3], proj_record[4], levels).reshape(-1),
        "bias": np.frombuffer(parts["bias"][1], dtype=np.float16).astype(np.float32).reshape(-1),
    }
    return head, levels, parts


def deployed_head(base, fitted, levels):
    head = {name: np.asarray(base[name], dtype=np.float32) for name in REFIT_PARTS}
    for name, value in fitted.items():
        value = np.asarray(value, dtype=np.float32)
        if name == "query":
            head[name] = cq4_decode(cq4_encode(value, levels), value.shape[0], value.shape[1], levels)
        elif name == "proj":
            flat = value.reshape(1, -1)
            head[name] = cq4_decode(cq4_encode(flat, levels), 1, flat.shape[1], levels).reshape(-1)
        else:
            head[name] = value.astype(np.float16).astype(np.float32).reshape(head[name].shape)
    return head


def shaped_record(record, shape):
    record = list(record)
    record[1] = len(shape)
    dims = list(shape) + [0] * (4 - len(shape))
    record[3:7] = dims
    return record


def write_head(source_path, out_path, head):
    raw = Path(source_path).read_bytes()
    header, codebook_bytes, codebook, records = parse_cact(raw)
    start = head_record_slice(records)
    levels = four_bit_levels(codebook)
    old = {name: records[start + i] for i, name in enumerate(HEAD_PARTS)}
    unknown = set(head) - set(SHAPED_PARTS)
    if unknown:
        raise SystemExit(f"cannot write head parts {sorted(unknown)}")
    layer_rows = old["gain"][0][3]
    probes_per_row = old["gain"][0][4]
    if "probes" in head:
        probes_per_row = np.asarray(head["probes"]).shape[0] // layer_rows
        if probes_per_row * layer_rows != np.asarray(head["probes"]).shape[0]:
            raise SystemExit("probe rows are not a whole number per layer row")
        changed = {"gain", "row_bias"} - set(head)
        if changed and probes_per_row != old["gain"][0][4]:
            raise SystemExit(f"a new probe count needs new {sorted(changed)}")
    queries = old["query"][0][3]
    shapes = {
        "probes": (layer_rows * probes_per_row, old["probes"][0][4]),
        "gain": (layer_rows, probes_per_row),
        "query": (queries, old["query"][0][4]),
        "row_bias": (queries, layer_rows, probes_per_row),
        "proj": (1, old["proj"][0][4]),
        "bias": (1,),
    }
    blobs = {}
    for name, value in head.items():
        value = np.asarray(value, dtype=np.float32).reshape(shapes[name])
        if name in ("probes", "query", "proj"):
            blobs[name] = cq4_encode(value, levels)
        else:
            blobs[name] = fp16_blob(value.reshape(-1))
    new_records = list(records)
    for i, name in enumerate(HEAD_PARTS):
        if name in blobs:
            new_records[start + i] = (shaped_record(old[name][0], shapes[name]), blobs[name])
    position = struct.calcsize(HEADER_FORMAT) + len(codebook_bytes) + len(new_records) * struct.calcsize(RECORD_FORMAT)
    layout = []
    for record, blob in new_records:
        position = (position + ALIGN - 1) & ~(ALIGN - 1)
        record = list(record)
        record[7] = position
        record[8] = len(blob)
        layout.append((record, blob))
        position += len(blob)
    out = bytearray(struct.pack(HEADER_FORMAT, *header) + codebook_bytes + b"".join(struct.pack(RECORD_FORMAT, *r) for r, _ in layout))
    for record, blob in layout:
        out.extend(b"\0" * (record[7] - len(out)))
        out.extend(blob)
    out_p = Path(out_path)
    out_p.parent.mkdir(parents=True, exist_ok=True)
    tmp = out_p.with_name(f".{out_p.name}.tmp")
    tmp.write_bytes(bytes(out))
    tmp.replace(out_p)
    digest = hashlib.sha256(bytes(out)).hexdigest()
    Path(str(out_p) + ".sha256").write_text(f"{digest}  {out_p.name}\n", encoding="utf-8")
    return digest


def roundtrip_check(path):
    from needle.model.quantize import _cq_codebook_np, cq_quantize
    head, levels, parts = read_head(path)
    report = {"levels_match_needle": bool(np.abs(levels - _cq_codebook_np(HEAD_BITS, GROUP)).max() < 1e-7)}
    for name in ("probes", "query", "proj"):
        record, blob = parts[name]
        indices, norms = cq4_unpack(blob, record[3], record[4])
        report[f"{name}_packing"] = cq4_pack(indices, norms) == blob
    for name in ("gain", "row_bias", "bias"):
        report[f"{name}_fp16"] = fp16_blob(head[name].reshape(-1)) == parts[name][1]
    rng = np.random.default_rng(0)
    worst = 0.0
    for shape in ((4, 768), (1, 3072), (84, 768)):
        matrix = rng.normal(0.0, 0.05, shape).astype(np.float32)
        ours = cq4_decode(cq4_encode(matrix, levels), shape[0], shape[1], levels)
        theirs = np.asarray(cq_quantize(matrix, HEAD_BITS, GROUP), dtype=np.float32)
        worst = max(worst, float(np.abs(ours - theirs).max() / np.abs(theirs).max()))
    report["encoder_matches_needle_cq_quantize"] = worst < 1e-5
    report["encoder_worst_relative_difference"] = worst
    return report


def main():
    ap = argparse.ArgumentParser()
    sub = ap.add_subparsers(dest="command", required=True)
    check = sub.add_parser("roundtrip")
    check.add_argument("cact")
    write = sub.add_parser("write")
    write.add_argument("source_cact")
    write.add_argument("head_npz")
    write.add_argument("out_cact")
    show = sub.add_parser("show")
    show.add_argument("cact")
    args = ap.parse_args()
    if args.command == "roundtrip":
        report = roundtrip_check(args.cact)
        print(json.dumps(report))
        if not all(v for k, v in report.items() if not k.endswith("_difference")):
            sys.exit(1)
    elif args.command == "write":
        loaded = np.load(args.head_npz)
        head = {name: loaded[name] for name in loaded.files}
        print(write_head(args.source_cact, args.out_cact, head))
    else:
        head, _, _ = read_head(args.cact)
        print(json.dumps({k: {"shape": list(v.shape), "min": float(v.min()), "max": float(v.max()), "abs_min": float(np.abs(v).min())} for k, v in head.items()}))


if __name__ == "__main__":
    main()
