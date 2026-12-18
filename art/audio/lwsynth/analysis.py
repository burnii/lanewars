"""Measurement and pictures: loudness, spectral metrics, spectrogram and contact-sheet PNGs.

There is no matplotlib/PIL here: the PNG writer and the 5x7 font are local."""
import struct
import zlib

import numpy as np

from .core import SR, TAU, lin2db, db2lin
from .fx import to_mono

# ----------------------------------------------------------------------------
# loudness (ITU-R BS.1770 K-weighting, evaluated in the frequency domain)
# ----------------------------------------------------------------------------


def _k_response(f):
    # stage 1: high shelf, stage 2: high-pass (analog prototypes from BS.1770, re-derived per SR)
    def biquad(b, a):
        z = np.exp(-1j * TAU * f / SR)
        return (b[0] + b[1] * z + b[2] * z * z) / (a[0] + a[1] * z + a[2] * z * z)

    f0, G, Q = 1681.974450955533, 3.999843853973347, 0.7071752369554196
    K = np.tan(np.pi * f0 / SR)
    Vh = 10.0 ** (G / 20.0)
    Vb = Vh ** 0.4996667741545416
    a0 = 1.0 + K / Q + K * K
    b1 = [(Vh + Vb * K / Q + K * K) / a0, 2.0 * (K * K - Vh) / a0, (Vh - Vb * K / Q + K * K) / a0]
    a1 = [1.0, 2.0 * (K * K - 1.0) / a0, (1.0 - K / Q + K * K) / a0]
    f0, Q = 38.13547087602444, 0.5003270373238773
    K = np.tan(np.pi * f0 / SR)
    a0 = 1.0 + K / Q + K * K
    b2 = [1.0, -2.0, 1.0]
    a2 = [1.0, 2.0 * (K * K - 1.0) / a0, (1.0 - K / Q + K * K) / a0]
    return biquad(b1, a1) * biquad(b2, a2)


def k_weight(x):
    x = np.asarray(x, dtype=float)
    n = x.shape[0]
    N = 1 << int(np.ceil(np.log2(n + SR // 4)))
    X = np.fft.rfft(x, N, axis=0)
    h = _k_response(np.fft.rfftfreq(N, 1.0 / SR))
    if x.ndim == 2:
        h = h[:, None]
    return np.fft.irfft(X * h, N, axis=0)[:n]


def _power(x):
    """Per-sample K-weighted power summed over channels."""
    y = k_weight(x)
    return y * y if y.ndim == 1 else np.sum(y * y, axis=1)


def loudness_short(x, win=0.2):
    """Loudest `win`-second window, K-weighted, in LUFS. This is the level one-shots are
    normalised to (sounds shorter than the window are measured as if padded with silence)."""
    p = _power(x)
    w = int(win * SR)
    if len(p) <= w:
        ms = p.sum() / w
    else:
        c = np.concatenate([[0.0], np.cumsum(p)])
        ms = np.max(c[w:] - c[:-w]) / w
    return -0.691 + 10.0 * np.log10(ms + 1e-20)


def loudness_integrated(x):
    """Gated integrated loudness (BS.1770-4) for loops and long cues, in LUFS."""
    p = _power(x)
    w = int(0.4 * SR)
    hop = w // 4
    if len(p) < w:
        return -0.691 + 10.0 * np.log10(p.mean() + 1e-20)
    c = np.concatenate([[0.0], np.cumsum(p)])
    starts = np.arange(0, len(p) - w + 1, hop)
    ms = (c[starts + w] - c[starts]) / w
    l = -0.691 + 10.0 * np.log10(ms + 1e-20)
    keep = ms[l > -70.0]
    if len(keep) == 0:
        return -70.0
    rel = -0.691 + 10.0 * np.log10(keep.mean()) - 10.0
    keep = ms[(l > -70.0) & (l > rel)]
    return -0.691 + 10.0 * np.log10(keep.mean() + 1e-20)


# ----------------------------------------------------------------------------
# metrics
# ----------------------------------------------------------------------------
def band_energy_ratio(x, lo, hi):
    m = to_mono(x)
    P = np.abs(np.fft.rfft(m)) ** 2
    f = np.fft.rfftfreq(len(m), 1.0 / SR)
    tot = P[f > 20].sum() + 1e-20
    return float(P[(f >= lo) & (f < hi)].sum() / tot)


def metrics(x, loop=False):
    m = to_mono(x)
    n = len(m)
    pk = float(np.max(np.abs(x)))
    P = np.abs(np.fft.rfft(m)) ** 2
    f = np.fft.rfftfreq(n, 1.0 / SR)
    P[f < 20] = 0.0
    tot = P.sum() + 1e-20
    centroid = float((P * f).sum() / tot)
    # envelope: 1 ms moving RMS
    w = max(1, SR // 1000)
    env = np.sqrt(np.convolve(m * m, np.ones(w) / w, mode="same"))
    epk = env.max() + 1e-12
    ipk = int(np.argmax(env))
    above = np.nonzero(env > 0.1 * epk)[0]
    attack_ms = (ipk - above[0]) * 1000.0 / SR if len(above) else 0.0
    # 1/6-octave band powers for flatness and for the dominant-partial share
    edges = 100.0 * 2.0 ** (np.arange(0, 41) / 6.0)
    edges = edges[edges < 0.49 * SR]
    bp = np.array([P[(f >= a) & (f < b)].sum() for a, b in zip(edges[:-1], edges[1:])]) + 1e-20
    flat = float(np.exp(np.mean(np.log(bp))) / np.mean(bp))
    k = int(np.argmax(P))
    dom = float(P[(f > f[k] * 0.97) & (f < f[k] * 1.03)].sum() / tot)
    tail = m[-max(1, SR // 100):]
    return {
        "dur": n / SR,
        "peak_db": float(lin2db(pk)),
        "rms_db": float(lin2db(np.sqrt(np.mean(m * m)))),
        "lufs": float(loudness_integrated(x) if loop else loudness_short(x)),
        "crest_db": float(lin2db(pk) - lin2db(np.sqrt(np.mean(m * m)))),
        "centroid": centroid,
        "attack_ms": float(attack_ms),
        "dc": float(abs(np.mean(m))),
        "head": float(np.max(np.abs(x[0]))),
        "tail_db": float(lin2db(np.sqrt(np.mean(tail * tail)))),
        "low": float(P[f < 200].sum() / tot),
        "lowmid": float(P[(f >= 200) & (f < 800)].sum() / tot),
        "mid": float(P[(f >= 800) & (f < 2000)].sum() / tot),
        "highmid": float(P[(f >= 2000) & (f < 6000)].sum() / tot),
        "high": float(P[f >= 6000].sum() / tot),
        "flatness": flat,
        "dominant": dom,
    }


def loop_seam(x):
    """How audible is the wrap from the last sample to the first? Returns
    jump     the step at the seam relative to the 99.9th percentile of ordinary
             sample-to-sample steps (<= ~1: indistinguishable from the material itself)
    level_db level difference between the first and the last half second
    click_db high-frequency energy (2nd difference, 1.5 ms blocks) in the two blocks at the
             seam relative to the 95th percentile of the 4096 samples either side of it;
             a click or a phase jump shows up as a large positive number."""
    m = to_mono(x)
    d = np.abs(np.diff(m))
    ref = np.percentile(d, 99.9) + 1e-12
    jump = abs(m[0] - m[-1]) / ref
    h = SR // 2
    a = np.sqrt(np.mean(m[:h] ** 2)) + 1e-12
    b = np.sqrt(np.mean(m[-h:] ** 2)) + 1e-12
    y = np.concatenate([m[-4096:], m[:4096]])
    d2 = np.diff(y, 2)
    e = np.array([np.sum(d2[i:i + 64] ** 2) for i in range(0, len(d2) - 64, 64)]) + 1e-20
    k = 4096 // 64
    click = 10 * np.log10(max(e[k - 1], e[min(k, len(e) - 1)]) / np.percentile(e, 95))
    return float(jump), float(20 * np.log10(a / b)), float(click)


def seam_view(x, secs=1.5):
    """The end of a loop followed by its start, for a picture of the seam (it is in the middle)."""
    k = int(secs * SR)
    return np.concatenate([x[-k:], x[:k]])


# ----------------------------------------------------------------------------
# PNG + font
# ----------------------------------------------------------------------------
def write_png(path, rgb):
    rgb = np.asarray(rgb, dtype=np.uint8)
    h, w, _ = rgb.shape
    raw = np.concatenate([np.zeros((h, 1), dtype=np.uint8), rgb.reshape(h, w * 3)], axis=1).tobytes()

    def chunk(tag, data):
        c = struct.pack(">I", len(data)) + tag + data
        return c + struct.pack(">I", zlib.crc32(tag + data) & 0xFFFFFFFF)

    with open(path, "wb") as f:
        f.write(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", w, h, 8, 2, 0, 0, 0))
                + chunk(b"IDAT", zlib.compress(raw, 6)) + chunk(b"IEND", b""))


# classic 5x7 column font, ASCII 32..95 (lower case is drawn as upper case)
_FONT = bytes.fromhex(
    "0000000000" "00005F0000" "0007000700" "147F147F14" "242A7F2A12" "2313086462" "3649552250" "0005030000"
    "001C224100" "0041221C00" "14083E0814" "08083E0808" "0050300000" "0808080808" "0060600000" "2010080402"
    "3E5149453E" "00427F4000" "4261514946" "2141454B31" "1814127F10" "2745454539" "3C4A494930" "0171090503"
    "3649494936" "064949291E" "0036360000" "0056360000" "0814224100" "1414141414" "0041221408" "0201510906"
    "324979413E" "7E1111117E" "7F49494936" "3E41414122" "7F4141221C" "7F49494941" "7F09090901" "3E4149497A"
    "7F0808087F" "00417F4100" "2040413F01" "7F08142241" "7F40404040" "7F020C027F" "7F0408107F" "3E4141413E"
    "7F09090906" "3E4151215E" "7F09192946" "4649494931" "01017F0101" "3F4040403F" "1F2040201F" "3F4038403F"
    "6314081463" "0708700807" "6151494543" "007F414100" "0204081020" "0041417F00" "0402010204" "4040404040")


def draw_text(img, x, y, text, color=(230, 230, 230), scale=1):
    h, w, _ = img.shape
    for ch in text.upper():
        o = ord(ch)
        if o < 32 or o > 95:
            o = 63
        g = _FONT[(o - 32) * 5:(o - 32) * 5 + 5]
        for cx in range(5):
            col = g[cx]
            for cy in range(7):
                if col >> cy & 1:
                    x0, y0 = x + cx * scale, y + cy * scale
                    if 0 <= x0 < w - scale and 0 <= y0 < h - scale:
                        img[y0:y0 + scale, x0:x0 + scale] = color
        x += 6 * scale
    return x


_CMAP_PTS = np.array([[0, 0, 4], [28, 16, 68], [79, 18, 123], [129, 37, 129], [181, 54, 122],
                      [229, 80, 100], [251, 135, 97], [254, 194, 135], [252, 253, 191]], dtype=float)


def _cmap(v):
    v = np.clip(v, 0.0, 1.0) * (len(_CMAP_PTS) - 1)
    i = np.minimum(v.astype(int), len(_CMAP_PTS) - 2)
    fr = (v - i)[..., None]
    return (_CMAP_PTS[i] * (1 - fr) + _CMAP_PTS[i + 1] * fr).astype(np.uint8)


def spectrogram(x, width=360, height=120, fmin=40.0, fmax=20000.0, db_range=66.0, nfft=None):
    """Log-frequency spectrogram as an RGB image (height x width). Low frequencies at the bottom."""
    m = to_mono(x)
    n = len(m)
    if nfft is None:
        nfft = 1024 if n < SR * 1.5 else 2048
    hop = max(8, int(np.ceil(n / width)))
    pad = nfft // 2
    xp = np.concatenate([np.zeros(pad), m, np.zeros(pad + nfft)])
    nfr = max(1, n // hop)
    idx = np.arange(nfft)[None, :] + hop * np.arange(nfr)[:, None]
    win = np.hanning(nfft)
    S = np.abs(np.fft.rfft(xp[idx] * win, axis=1)) / (win.sum() / 2)  # full-scale sine = 1.0
    f = np.fft.rfftfreq(nfft, 1.0 / SR)
    edges = np.geomspace(fmin, min(fmax, SR / 2), height + 1)
    out = np.zeros((nfr, height))
    for r in range(height):
        a = np.searchsorted(f, edges[r])
        b = np.searchsorted(f, edges[r + 1])
        if b > a:
            out[:, r] = S[:, a:b].max(axis=1)
        else:  # between bins: interpolate
            fc = 0.5 * (edges[r] + edges[r + 1])
            i = min(len(f) - 2, max(0, np.searchsorted(f, fc) - 1))
            fr = (fc - f[i]) / (f[i + 1] - f[i])
            out[:, r] = S[:, i] * (1 - fr) + S[:, i + 1] * fr
    d = 20 * np.log10(out + 1e-9)
    top = max(d.max(), -60.0)
    v = (d - (top - db_range)) / db_range
    cols = np.minimum(nfr - 1, (np.arange(width) * nfr / width).astype(int))
    return _cmap(v[cols].T[::-1])


def waveform(x, width=360, height=44):
    m = to_mono(x)
    m = m / (np.max(np.abs(m)) + 1e-12)  # display only: always full height
    img = np.full((height, width, 3), 18, dtype=np.uint8)
    n = len(m)
    edges = np.linspace(0, n, width + 1).astype(int)
    mid = height // 2
    img[mid, :] = (50, 50, 60)
    for c in range(width):
        seg = m[edges[c]:max(edges[c] + 1, edges[c + 1])]
        lo = int(round(mid - seg.max() * (mid - 1)))
        hi = int(round(mid - seg.min() * (mid - 1)))
        img[max(0, lo):min(height, hi + 1), c] = (120, 200, 255)
    return img


def cell(x, title, info, width=360, spec_h=120, wave_h=44):
    """One labelled tile: title, metrics line, waveform, spectrogram with frequency ticks."""
    head = 30
    img = np.full((head + wave_h + spec_h + 4, width + 4, 3), 8, dtype=np.uint8)
    draw_text(img, 3, 2, title, (255, 235, 160), 2)
    draw_text(img, 3, 20, info, (190, 200, 210), 1)
    img[head:head + wave_h, 2:2 + width] = waveform(x, width, wave_h)
    sp = spectrogram(x, width, spec_h)
    edges = np.geomspace(40.0, min(20000.0, SR / 2), spec_h + 1)
    for fq, lab in ((100, "100"), (1000, "1K"), (5000, "5K")):
        r = spec_h - 1 - int(np.searchsorted(edges, fq))
        sp[r, ::6] = (90, 90, 90)
        draw_text(sp, 2, max(0, r - 8), lab, (140, 140, 140), 1)
    # time ticks every 100 ms (1 s for long sounds)
    dur = len(x) / SR
    step = 0.1 if dur <= 3 else (1.0 if dur <= 30 else 5.0)
    k = 1
    while k * step < dur:
        c = int(k * step / dur * width)
        sp[-4:, c] = (255, 255, 255)
        k += 1
    img[head + wave_h + 2:head + wave_h + 2 + spec_h, 2:2 + width] = sp
    return img


def contact_sheet(path, cells, cols=4):
    if not cells:
        return
    ch, cw, _ = cells[0].shape
    rows = int(np.ceil(len(cells) / cols))
    sheet = np.zeros((rows * ch, cols * cw, 3), dtype=np.uint8)
    for i, c in enumerate(cells):
        r, q = divmod(i, cols)
        sheet[r * ch:(r + 1) * ch, q * cw:(q + 1) * cw] = c
    write_png(path, sheet)


def big_spectrogram(path, x, title="", width=1100, height=360):
    """Single large picture for close inspection."""
    sp = spectrogram(x, width, height)
    wv = waveform(x, width, 90)
    img = np.full((height + 90 + 22, width, 3), 8, dtype=np.uint8)
    draw_text(img, 4, 3, title, (255, 235, 160), 2)
    img[22:112] = wv
    edges = np.geomspace(40.0, min(20000.0, SR / 2), height + 1)
    for fq, lab in ((100, "100"), (200, "200"), (500, "500"), (1000, "1K"), (2000, "2K"), (5000, "5K"), (10000, "10K")):
        r = height - 1 - int(np.searchsorted(edges, fq))
        sp[r, ::5] = (90, 90, 90)
        draw_text(sp, 2, max(0, r - 8), lab, (150, 150, 150), 1)
    img[112:] = sp
    write_png(path, img)
