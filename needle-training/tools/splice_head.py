import struct
import sys

HDR = "<48If"
REC = "<BBHIIIIQQII"
RAW = None
ALIGN = 64


def parse(raw):
    hdr = list(struct.unpack_from(HDR, raw, 0))
    n, cb_n = hdr[1], hdr[2]
    off = struct.calcsize(HDR)
    codebook = raw[off:off + cb_n * 4]
    off += cb_n * 4
    recs = []
    for _ in range(n):
        r = list(struct.unpack_from(REC, raw, off)); off += struct.calcsize(REC)
        recs.append((r, raw[r[7]:r[7] + r[8]]))
    return hdr, codebook, recs


def main(base_path, tuned_path, out_path):
    bh, bcb, brecs = parse(open(base_path, "rb").read())
    th, tcb, trecs = parse(open(tuned_path, "rb").read())
    assert bcb == tcb, "codebooks differ"
    assert bh[3:] == th[3:], "geometry differs"
    nb = len(trecs) - 1
    for i in range(nb):
        assert brecs[i][0][:7] == trecs[i][0][:7], f"tensor {i} shape/dtype differs"
    heads = brecs[nb:-1]
    recs = trecs[:nb] + heads + [trecs[-1]]
    hdr = list(th); hdr[1] = len(recs)
    pos = struct.calcsize(HDR) + len(tcb) + len(recs) * struct.calcsize(REC)
    layout = []
    for r, blob in recs:
        pos = (pos + ALIGN - 1) & ~(ALIGN - 1)
        r = list(r); r[7] = pos; r[8] = len(blob)
        layout.append((r, blob)); pos += len(blob)
    buf = bytearray(struct.pack(HDR, *hdr) + tcb + b"".join(struct.pack(REC, *r) for r, _ in layout))
    for r, blob in layout:
        buf.extend(b"\0" * (r[7] - len(buf))); buf.extend(blob)
    open(out_path, "wb").write(buf)
    print(f"{out_path}: {len(recs)} tensors ({len(heads)} head tensors from {base_path}), {len(buf)} bytes")


if __name__ == "__main__":
    main(*sys.argv[1:4])
