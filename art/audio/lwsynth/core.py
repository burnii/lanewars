"""Lane Wars synthesis library - core: constants, oscillators, noise, envelopes.

Everything is numpy only (Blender's bundled Python has no scipy). All signals are
float64 arrays; mono is shape (n,), stereo is shape (n, 2). Peak 1.0 == 0 dBFS.
"""
import zlib

import numpy as np

SR = 44100
TAU = 2.0 * np.pi

_NOTE = {"C": 0, "D": 2, "E": 4, "F": 5, "G": 7, "A": 9, "B": 11}


def rng_for(sound_id, variation=0, salt=0):
    """Deterministic generator: depends only on the id, variation and salt."""
    return np.random.default_rng([zlib.crc32(sound_id.encode("ascii")), int(variation), int(salt)])


def n_of(dur):
    return max(1, int(round(dur * SR)))


def t_of(n):
    return np.arange(n) / SR


def db2lin(d):
    return 10.0 ** (np.asarray(d, dtype=float) / 20.0)


def lin2db(x):
    return 20.0 * np.log10(np.maximum(np.abs(x), 1e-12))


def note(name):
    """'D4' -> Hz (equal temperament, A4 = 440). Accepts sharps: 'F#4'."""
    name = name.strip()
    semi = _NOTE[name[0].upper()]
    rest = name[1:]
    if rest.startswith("#"):
        semi += 1
        rest = rest[1:]
    elif rest.startswith("b"):
        semi -= 1
        rest = rest[1:]
    octave = int(rest)
    midi = 12 * (octave + 1) + semi
    return 440.0 * 2.0 ** ((midi - 69) / 12.0)


def cents(c):
    return 2.0 ** (np.asarray(c, dtype=float) / 1200.0)


def rms(x):
    return float(np.sqrt(np.mean(np.square(x)) + 1e-30))


def peak(x):
    return float(np.max(np.abs(x))) if len(x) else 0.0


def norm(x, level=1.0):
    p = peak(x)
    return x * (level / p) if p > 1e-12 else x


def E(x):
    """Energy-normalise a layer (unit energy == 10 ms at RMS 1). With this, the dB offsets
    between layers in a recipe are energy ratios, which is what the ear and the band-share
    metrics follow - peak-normalised layers of different lengths are not comparable."""
    e = float(np.sqrt(np.sum(np.square(x))))
    return x * (np.sqrt(SR * 0.01) / e) if e > 1e-12 else x


def P(x):
    """Power-normalise a sustained layer to RMS 0.22. That is the short-term level of an
    E()-normalised hit, so 'E(hit) at 0 dB' and 'P(pad) at 0 dB' are about equally loud.
    Use E for hits, plucks and decaying notes, P for held tones, pads and beds."""
    r = float(np.sqrt(np.mean(np.square(x))))
    return x * (0.22 / r) if r > 1e-12 else x


def pad_to(x, n):
    if len(x) >= n:
        return x[:n]
    shape = (n - len(x),) + x.shape[1:]
    return np.concatenate([x, np.zeros(shape)])


# ----------------------------------------------------------------------------
# envelopes
# ----------------------------------------------------------------------------
def env_perc(n, attack, tau):
    """Cosine attack of `attack` seconds, then exp(-t/tau)."""
    t = t_of(n)
    a = max(1, int(attack * SR))
    e = np.exp(-np.maximum(t - attack, 0.0) / max(tau, 1e-5))
    if a > 1:
        m = min(a, n)
        e[:m] *= 0.5 - 0.5 * np.cos(np.pi * np.arange(m) / a)
    return e


def env_t60(n, t60):
    return np.exp(-6.908 * t_of(n) / max(t60, 1e-5))


def env_seg(n, pts, curve=1.0):
    """Piecewise-linear envelope through (time_s, value) points; optional power curve."""
    ts = np.array([p[0] for p in pts], dtype=float)
    vs = np.array([p[1] for p in pts], dtype=float)
    e = np.interp(t_of(n), ts, vs)
    if curve != 1.0:
        e = np.sign(e) * np.abs(e) ** curve
    return e


def env_hann(n, skew=0.5, power=1.0):
    """Smooth swell 0 -> 1 -> 0 with the peak at `skew` (0..1) of the length."""
    k = max(1, min(n - 1, int(n * skew)))
    up = 0.5 - 0.5 * np.cos(np.pi * np.arange(k) / k)
    dn = 0.5 + 0.5 * np.cos(np.pi * np.arange(n - k) / max(1, n - k))
    e = np.concatenate([up, dn])
    return e ** power


def env_asr(n, attack, release, sustain_shape=None):
    """Cosine attack / release with a flat (or supplied) sustain."""
    e = np.ones(n) if sustain_shape is None else np.asarray(sustain_shape, dtype=float).copy()
    a = min(n, max(1, int(attack * SR)))
    r = min(n, max(1, int(release * SR)))
    e[:a] *= 0.5 - 0.5 * np.cos(np.pi * np.arange(a) / a)
    e[n - r:] *= 0.5 + 0.5 * np.cos(np.pi * np.arange(r) / r)
    return e


def fade(x, fin=0.0, fout=0.0):
    x = np.array(x, dtype=float, copy=True)
    n = len(x)
    a = min(n, int(fin * SR))
    r = min(n, int(fout * SR))
    if a > 1:
        w = 0.5 - 0.5 * np.cos(np.pi * np.arange(a) / a)
        x[:a] = (x[:a].T * w).T
    if r > 1:
        w = 0.5 + 0.5 * np.cos(np.pi * (np.arange(r) + 1) / r)
        x[n - r:] = (x[n - r:].T * w).T
    return x


def smooth_random(rng, n, rate_hz, circular=False, lo=0.0, hi=1.0):
    """Smooth random control signal in [lo, hi], roughly `rate_hz` changes per second.

    circular=True builds it from sinusoids with whole cycles over n, so it loops."""
    if circular:
        dur = n / SR
        kmax = max(1, int(round(rate_hz * dur)))
        t = np.arange(n) / n
        y = np.zeros(n)
        for k in range(1, kmax + 1):
            y += rng.normal() / np.sqrt(k) * np.sin(TAU * k * t + rng.uniform(0, TAU))
    else:
        m = max(4, int(np.ceil(n / SR * rate_hz)) + 3)
        pts = rng.standard_normal(m)
        pos = np.arange(n) / SR * rate_hz
        i = np.floor(pos).astype(int)
        fr = pos - i
        fr = 0.5 - 0.5 * np.cos(np.pi * fr)
        y = pts[i] * (1 - fr) + pts[i + 1] * fr
    y = y - y.min()
    m = y.max()
    if m > 1e-12:
        y = y / m
    return lo + (hi - lo) * y


# ----------------------------------------------------------------------------
# oscillators
# ----------------------------------------------------------------------------
def phase(f, n=None):
    """Phase (radians) of an oscillator with frequency f (scalar with n, or array)."""
    if np.isscalar(f):
        return TAU * f * t_of(n)
    f = np.asarray(f, dtype=float)
    ph = np.cumsum(f) * (TAU / SR)
    return ph - ph[0]


def sine(f, n=None, ph0=0.0):
    return np.sin(phase(f, n) + ph0)


def glide(f0, f1, n, tau=None):
    """Frequency curve from f0 to f1: exponential approach (tau) or geometric glide."""
    t = t_of(n)
    if tau is None:
        return f0 * (f1 / f0) ** (t / max(t[-1], 1e-9))
    return f1 + (f0 - f1) * np.exp(-t / tau)


def additive(f, amps, n=None, phases=None):
    """Sum of harmonics k*f with amplitudes amps[k-1] (scalars or arrays). Band-limited."""
    ph = phase(f, n)
    n = len(ph)
    farr = np.full(n, float(f)) if np.isscalar(f) else np.asarray(f, dtype=float)
    out = np.zeros(n)
    for k, a in enumerate(amps, start=1):
        if np.isscalar(a) and a == 0.0:
            continue
        if k * farr.min() > 0.45 * SR:
            break
        mask = (k * farr) < 0.45 * SR
        p0 = 0.0 if phases is None else phases[k - 1]
        out += a * mask * np.sin(k * ph + p0)
    return out


def fm(fc, ratio, index, n=None, feedback=0.0):
    """Two-operator FM: sin(phi_c + index * sin(ratio * phi_c))."""
    ph = phase(fc, n)
    mod = np.sin(ratio * ph)
    if feedback:
        mod = np.sin(ratio * ph + feedback * mod)
    return np.sin(ph + index * mod)


def wavefold(x, amount):
    """Sine wavefolder: amount 0 = clean, larger = more folds (adds odd harmonics)."""
    return np.sin(x * (0.5 * np.pi) * (1.0 + amount))


def noise(rng, n, color="white"):
    """Unit-RMS noise. color: white, pink (-3 dB/oct), brown (-6 dB/oct), blue."""
    w = rng.standard_normal(n)
    if color == "white":
        return w
    X = np.fft.rfft(w)
    f = np.fft.rfftfreq(n, 1.0 / SR)
    f[0] = f[1] if len(f) > 1 else 1.0
    if color == "pink":
        X *= 1.0 / np.sqrt(f)
    elif color == "brown":
        X *= 1.0 / np.maximum(f, 20.0)
    elif color == "blue":
        X *= np.sqrt(f)
    X[0] = 0.0
    y = np.fft.irfft(X, n)
    return y / (rms(y) + 1e-12)
