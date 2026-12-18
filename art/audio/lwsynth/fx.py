"""Effects: convolution reverb with synthesised impulse responses, saturation, limiter,
chorus, resampling, stereo helpers and a small mixing canvas."""
import numpy as np

from .core import SR, TAU, db2lin, n_of, t_of, pad_to, peak


def convolve(x, ir, circular=False):
    """FFT convolution. Mono/stereo x with mono/stereo ir. circular keeps len(x)."""
    x = np.asarray(x, dtype=float)
    ir = np.asarray(ir, dtype=float)
    if x.ndim == 1 and ir.ndim == 2:
        x = np.stack([x, x], axis=1)
    n = x.shape[0]
    full = n + ir.shape[0] - 1
    if circular:
        N = n
        if ir.shape[0] > n:  # fold a long ir onto the loop length
            reps = int(np.ceil(ir.shape[0] / n))
            irp = pad_to(ir, reps * n)
            ir = irp.reshape((reps, n) + ir.shape[1:]).sum(axis=0)
    else:
        N = 1 << int(np.ceil(np.log2(full)))
    X = np.fft.rfft(x, N, axis=0)
    I = np.fft.rfft(ir, N, axis=0)
    if X.ndim == 2 and I.ndim == 1:
        I = I[:, None]
    y = np.fft.irfft(X * I, N, axis=0)
    return y[:n] if circular else y[:full]


def make_ir(rng, rt60=0.8, predelay=0.004, damp=0.6, er_count=8, er_span=0.045, er_gain=0.6,
            stereo=False):
    """Synthetic room impulse response: sparse early reflections + exponentially decaying
    noise whose high bands die faster (damp 0..1). Unit energy per channel."""
    n = n_of(rt60 * 1.15 + er_span)
    pre = int(predelay * SR)
    t = t_of(n)
    f = np.fft.rfftfreq(n, 1.0 / SR)
    lf = np.log2(np.maximum(f, 1.0))

    def xover(fc):  # smooth low-pass weight, 1 octave wide
        return 1.0 / (1.0 + np.exp((lf - np.log2(fc)) * 4.0))

    w1, w2, w3 = xover(300.0), xover(1500.0), xover(5000.0)
    bands = [(w1, 1.15), (w2 - w1, 1.0), (w3 - w2, 1.0 - 0.45 * damp), (1.0 - w3, 1.0 - 0.8 * damp)]

    def one():
        X = np.fft.rfft(rng.standard_normal(n))
        late = np.zeros(n)
        for w, m in bands:
            late += np.fft.irfft(X * w, n) * np.exp(-6.908 * t / (rt60 * max(m, 0.08)))
        late *= 1.0 - np.exp(-t / 0.006)
        late /= np.sqrt(np.sum(late ** 2)) + 1e-12
        er = np.zeros(n)
        for _ in range(er_count):
            ti = rng.uniform(0.003, er_span)
            i = int(ti * SR)
            a = er_gain * (1.0 - 0.6 * ti / er_span) * rng.choice([-1.0, 1.0]) / np.sqrt(max(er_count, 1))
            w = np.hanning(9) * a  # slightly smeared tap = air/wall absorption
            er[i:i + 9] += w[: max(0, min(9, n - i))]
        ir = late + er
        ir /= np.sqrt(np.sum(ir ** 2)) + 1e-12
        return np.concatenate([np.zeros(pre), ir])

    if stereo:
        return np.stack([one(), one()], axis=1)
    return one()


def reverb(x, rng, mix=0.15, rt60=0.6, predelay=0.004, damp=0.6, stereo=False, circular=False,
           er_gain=0.6, tail=True):
    """dry + mix * (x convolved with a synthetic IR). Extends the signal by the tail."""
    ir = make_ir(rng, rt60, predelay, damp, stereo=stereo, er_gain=er_gain)
    wet = convolve(x, ir, circular=circular)
    x = np.asarray(x, dtype=float)
    if wet.ndim == 2 and x.ndim == 1:
        x = np.stack([x, x], axis=1)
    if not circular:
        if tail:
            x = pad_to(x, wet.shape[0])
        else:
            wet = wet[: x.shape[0]]
    return x + mix * wet


def saturate(x, drive=1.0):
    """tanh saturation normalised to unity small-signal gain at drive -> 0."""
    if drive <= 1e-6:
        return x
    return np.tanh(x * drive) / np.tanh(drive)


def _sliding_min(x, L):
    """y[i] = min(x[i - L//2 : i - L//2 + L]) (centred), edges padded."""
    L = max(1, int(L))
    xp = np.concatenate([np.full(L, x[0]), x, np.full(L, x[-1])])
    y = xp.copy()
    w = 1
    while w < L:
        s = min(w, L - w)
        y[:-s] = np.minimum(y[:-s], y[s:])
        w += s
    start = L - L // 2
    return y[start:start + len(x)]


def limiter(x, ceiling_db=-1.0, look_ms=4.0):
    """Transparent look-ahead peak limiter (gain = smoothed sliding minimum)."""
    c = float(db2lin(ceiling_db))
    a = np.abs(x) if x.ndim == 1 else np.max(np.abs(x), axis=1)
    need = np.minimum(1.0, c / np.maximum(a, 1e-9))
    if need.min() >= 1.0:
        return x
    L = max(3, int(look_ms * 1e-3 * SR)) | 1
    g = _sliding_min(need, 2 * L)
    w = np.hanning(L + 2)[1:-1]
    w /= w.sum()
    gp = np.concatenate([np.full(L // 2, g[0]), g, np.full(L // 2, g[-1])])
    g = np.convolve(gp, w, mode="valid")[: len(need)]
    return x * g if x.ndim == 1 else x * g[:, None]


def resample(x, ratio):
    """Play x at `ratio` speed (2.0 = octave up, half length). Linear interpolation."""
    n = len(x)
    m = max(2, int(n / ratio))
    pos = np.arange(m) * ratio
    return np.interp(pos, np.arange(n), x)


def varispeed(x, ratio_curve):
    """Time-varying playback speed (array of ratios, one per output sample)."""
    pos = np.cumsum(ratio_curve) - ratio_curve[0]
    pos = pos[pos < len(x) - 1]
    return np.interp(pos, np.arange(len(x)), x)


def frac_delay_read(x, delay_samples):
    """Read x through a time-varying delay (array, in samples)."""
    n = len(x)
    pos = np.arange(n) - delay_samples
    return np.interp(pos, np.arange(n), x, left=0.0, right=0.0)


def chorus(x, rng, voices=2, depth_ms=2.5, base_ms=9.0, rate=0.7, mix=0.5, stereo=False):
    """Modulated-delay chorus. stereo=True returns (n, 2) with voices spread left/right."""
    n = len(x)
    t = t_of(n)
    outs = [np.zeros(n), np.zeros(n)]
    for v in range(voices):
        r = rate * rng.uniform(0.7, 1.4)
        d = (base_ms + depth_ms * np.sin(TAU * r * t + rng.uniform(0, TAU))) * 1e-3 * SR
        w = frac_delay_read(x, d * rng.uniform(0.8, 1.2))
        outs[v % 2] += w
        if not stereo:
            outs[(v + 1) % 2] += w
    scale = mix / max(1, (voices + 1) // 2 if stereo else voices)
    if stereo:
        return np.stack([x + scale * outs[0], x + scale * outs[1]], axis=1)
    return x + scale * outs[0]


def echo(x, time, feedback=0.35, mix=0.3, repeats=4, lp_fc=None):
    from .filters import lp
    d = int(time * SR)
    n = len(x) + d * repeats
    out = pad_to(np.asarray(x, dtype=float), n).copy()
    cur = np.asarray(x, dtype=float)
    g = mix
    for i in range(1, repeats + 1):
        if lp_fc:
            cur = lp(cur, lp_fc)[: len(x)]
        out[i * d:i * d + len(x)] += g * cur
        g *= feedback
    return out


def pan(x, pos):
    """Mono -> stereo, equal power. pos -1 (left) .. +1 (right)."""
    a = (pos + 1.0) * 0.25 * np.pi
    return np.stack([x * np.cos(a), x * np.sin(a)], axis=1)


def to_stereo(x):
    return x if x.ndim == 2 else np.stack([x, x], axis=1)


def to_mono(x):
    return x if x.ndim == 1 else x.mean(axis=1)


def widen(x, rng, amount=0.3, delay_ms=11.0):
    """Mono -> stereo by adding a decorrelated, slightly delayed side signal."""
    from .filters import band
    d = int(delay_ms * 1e-3 * SR)
    side = np.concatenate([np.zeros(d), x])[: len(x)]
    side = band(side, 300.0, 6000.0)[: len(x)] * amount
    return np.stack([x + side, x - side], axis=1)


class Mix:
    """Additive mixing canvas. add() places a layer at a time with a gain in dB.

    stereo=True makes an (n, 2) canvas; mono layers are then panned with `pan`.
    wrap=<seconds> makes a fixed-length loop canvas where layers wrap around the end."""

    def __init__(self, stereo=False, wrap=None):
        self.stereo = stereo
        self.wrap_n = n_of(wrap) if wrap else None
        shape = (self.wrap_n or 0,) + ((2,) if stereo else ())
        self.buf = np.zeros(shape)

    def add(self, x, at=0.0, db=0.0, pan_pos=0.0):
        x = np.asarray(x, dtype=float) * float(db2lin(db))
        if self.stereo and x.ndim == 1:
            x = pan(x, pan_pos)
        if not self.stereo and x.ndim == 2:
            x = x.mean(axis=1)
        i = int(round(at * SR))
        if self.wrap_n:
            i %= self.wrap_n
            pos = 0
            while pos < x.shape[0]:  # write in pieces, wrapping at the loop end
                k = min(x.shape[0] - pos, self.wrap_n - i)
                self.buf[i:i + k] += x[pos:pos + k]
                pos += k
                i = 0
            return self
        if i < 0:
            x = x[-i:]
            i = 0
        end = i + x.shape[0]
        if end > self.buf.shape[0]:
            self.buf = pad_to(self.buf, end)
        self.buf[i:end] += x
        return self

    def out(self):
        return self.buf
