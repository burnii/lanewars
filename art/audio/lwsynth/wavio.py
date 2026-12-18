"""16-bit PCM WAV writer/reader (with an optional 'smpl' loop chunk that Godot's WAV
importer picks up as loop points when its loop mode is 'Detect From WAV')."""
import struct

import numpy as np

from .core import SR


def write_wav(path, x, sr=SR, loop=False):
    x = np.asarray(x, dtype=float)
    ch = 1 if x.ndim == 1 else x.shape[1]
    pcm = np.clip(np.round(x * 32767.0), -32768, 32767).astype("<i2")
    data = pcm.tobytes()
    fmt = struct.pack("<HHIIHH", 1, ch, sr, sr * ch * 2, ch * 2, 16)
    chunks = b"fmt " + struct.pack("<I", len(fmt)) + fmt
    chunks += b"data" + struct.pack("<I", len(data)) + data
    if len(data) % 2:
        chunks += b"\x00"
    if loop:
        frames = x.shape[0]
        smpl = struct.pack("<9I", 0, 0, int(1e9 / sr), 60, 0, 0, 0, 1, 0)
        smpl += struct.pack("<6I", 0, 0, 0, frames - 1, 0, 0)  # forward loop over the whole file
        chunks += b"smpl" + struct.pack("<I", len(smpl)) + smpl
    with open(path, "wb") as f:
        f.write(b"RIFF" + struct.pack("<I", 4 + len(chunks)) + b"WAVE" + chunks)


def read_wav(path):
    """Returns (float array, sample rate, has_loop). Only what write_wav produces."""
    with open(path, "rb") as f:
        b = f.read()
    assert b[:4] == b"RIFF" and b[8:12] == b"WAVE"
    pos = 12
    ch = 1
    sr = SR
    x = None
    loop = False
    while pos + 8 <= len(b):
        cid = b[pos:pos + 4]
        size = struct.unpack("<I", b[pos + 4:pos + 8])[0]
        body = b[pos + 8:pos + 8 + size]
        if cid == b"fmt ":
            _, ch, sr = struct.unpack("<HHI", body[:8])
        elif cid == b"data":
            x = np.frombuffer(body, dtype="<i2").astype(float) / 32767.0
        elif cid == b"smpl":
            loop = True
        pos += 8 + size + (size & 1)
    if ch == 2:
        x = x.reshape(-1, 2)
    return x, sr, loop
