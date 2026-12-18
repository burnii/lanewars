"""Filters.

Static filters are RBJ biquads evaluated analytically and applied in the frequency
domain (exactly the biquad's response, vectorised, any number of stages in one FFT).
Time-varying filters use a per-sample TPT state-variable filter.
"""
import numpy as np

from .core import SR, TAU


# ----------------------------------------------------------------------------
# RBJ biquad designs -> frequency response functions H(f)
# ----------------------------------------------------------------------------
def _rbj(kind, fc, q=0.7071, gain_db=0.0):
    fc = float(min(max(fc, 5.0), 0.49 * SR))
    w0 = TAU * fc / SR
    cw, sw = np.cos(w0), np.sin(w0)
    alpha = sw / (2.0 * q)
    A = 10.0 ** (gain_db / 40.0)
    if kind == "lp":
        b = [(1 - cw) / 2, 1 - cw, (1 - cw) / 2]
        a = [1 + alpha, -2 * cw, 1 - alpha]
    elif kind == "hp":
        b = [(1 + cw) / 2, -(1 + cw), (1 + cw) / 2]
        a = [1 + alpha, -2 * cw, 1 - alpha]
    elif kind == "bp":  # constant 0 dB peak gain
        b = [alpha, 0.0, -alpha]
        a = [1 + alpha, -2 * cw, 1 - alpha]
    elif kind == "peak":
        b = [1 + alpha * A, -2 * cw, 1 - alpha * A]
        a = [1 + alpha / A, -2 * cw, 1 - alpha / A]
    elif kind == "ls":
        s = 2 * np.sqrt(A) * alpha
        b = [A * ((A + 1) - (A - 1) * cw + s), 2 * A * ((A - 1) - (A + 1) * cw), A * ((A + 1) - (A - 1) * cw - s)]
        a = [(A + 1) + (A - 1) * cw + s, -2 * ((A - 1) + (A + 1) * cw), (A + 1) + (A - 1) * cw - s]
    elif kind == "hs":
        s = 2 * np.sqrt(A) * alpha
        b = [A * ((A + 1) + (A - 1) * cw + s), -2 * A * ((A - 1) + (A + 1) * cw), A * ((A + 1) + (A - 1) * cw - s)]
        a = [(A + 1) - (A - 1) * cw + s, 2 * ((A - 1) - (A + 1) * cw), (A + 1) - (A - 1) * cw - s]
    else:
        raise ValueError(kind)
    return np.array(b) / a[0], np.array(a) / a[0]


def H(kind, fc, q=0.7071, gain_db=0.0, stages=1):
    """Return a function f(Hz array) -> complex response of `stages` cascaded biquads."""
    b, a = _rbj(kind, fc, q, gain_db)

    def resp(f):
        z = np.exp(-1j * TAU * f / SR)
        h = (b[0] + b[1] * z + b[2] * z * z) / (a[0] + a[1] * z + a[2] * z * z)
        return h ** stages if stages != 1 else h

    return resp


def _next_fast(n):
    return 1 << int(np.ceil(np.log2(max(n, 2))))


def apply(x, *responses, circular=False, tail=0.0, pad=0.3):
    """Filter x with the product of the given responses.

    circular=True: circular convolution (for seamless loops; length unchanged).
    tail: seconds of filter ring-out to keep after the end of x."""
    x = np.asarray(x, dtype=float)
    n = x.shape[0]
    keep = n + int(tail * SR)
    N = n if circular else _next_fast(n + int(max(pad, tail + 0.05) * SR))
    X = np.fft.rfft(x, N, axis=0)
    f = np.fft.rfftfreq(N, 1.0 / SR)
    h = np.ones(len(f), dtype=complex)
    for r in responses:
        h = h * r(f)
    if x.ndim == 2:
        h = h[:, None]
    y = np.fft.irfft(X * h, N, axis=0)
    return y[:n] if circular else y[:keep]


def lp(x, fc, q=0.7071, stages=1, **kw):
    return apply(x, H("lp", fc, q, stages=stages), **kw)


def hp(x, fc, q=0.7071, stages=1, **kw):
    return apply(x, H("hp", fc, q, stages=stages), **kw)


def bp(x, fc, q=1.0, stages=1, **kw):
    return apply(x, H("bp", fc, q, stages=stages), **kw)


def band(x, lo, hi, stages=1, **kw):
    return apply(x, H("hp", lo, stages=stages), H("lp", hi, stages=stages), **kw)


def peakeq(x, fc, gain_db, q=1.0, **kw):
    return apply(x, H("peak", fc, q, gain_db), **kw)


def lowshelf(x, fc, gain_db, **kw):
    return apply(x, H("ls", fc, 0.7071, gain_db), **kw)


def highshelf(x, fc, gain_db, **kw):
    return apply(x, H("hs", fc, 0.7071, gain_db), **kw)


def curve(points):
    """Arbitrary zero-phase magnitude curve from (Hz, dB) points (log-frequency interpolation)."""
    fs = np.log(np.array([p[0] for p in points], dtype=float))
    gs = np.array([p[1] for p in points], dtype=float)

    def resp(f):
        return 10.0 ** (np.interp(np.log(np.maximum(f, 1.0)), fs, gs) / 20.0)

    return resp


# ----------------------------------------------------------------------------
# time-varying state variable filter (TPT / Zavalishin)
# ----------------------------------------------------------------------------
def svf(x, fc, q=1.0, mode="bp", warmup=0):
    """State-variable filter with per-sample cutoff (scalar or array) and Q.

    mode: 'lp', 'bp' (unit peak gain), 'hp'. warmup: number of samples from the END
    of x (and of the control arrays) run first, so a loop keeps its filter state."""
    x = np.asarray(x, dtype=float)
    n = len(x)
    fc = np.clip(np.broadcast_to(np.asarray(fc, dtype=float), (n,)), 10.0, 0.45 * SR)
    qa = np.broadcast_to(np.asarray(q, dtype=float), (n,))
    g = np.tan(np.pi * fc / SR)
    k = 1.0 / qa
    a1 = 1.0 / (1.0 + g * (g + k))
    a2 = g * a1
    a3 = g * a2
    if warmup:
        w = int(warmup)
        idx = np.concatenate([np.arange(n - w, n), np.arange(n)])
        x, a1, a2, a3, k = x[idx], a1[idx], a2[idx], a3[idx], k[idx]
    xl, a1l, a2l, a3l, kl = x.tolist(), a1.tolist(), a2.tolist(), a3.tolist(), k.tolist()
    out = [0.0] * len(xl)
    ic1 = 0.0
    ic2 = 0.0
    m = {"lp": 0, "bp": 1, "hp": 2}[mode]
    for i in range(len(xl)):
        v3 = xl[i] - ic2
        v1 = a1l[i] * ic1 + a2l[i] * v3
        v2 = ic2 + a2l[i] * ic1 + a3l[i] * v3
        ic1 = 2.0 * v1 - ic1
        ic2 = 2.0 * v2 - ic2
        if m == 0:
            out[i] = v2
        elif m == 1:
            out[i] = v1 * kl[i]
        else:
            out[i] = xl[i] - kl[i] * v1 - v2
    y = np.array(out)
    return y[int(warmup):] if warmup else y
