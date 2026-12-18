"""Physically motivated building blocks. Each returns a mono signal with peak ~1
(unless noted) so recipes can balance layers in dB."""
import numpy as np

from .core import (SR, TAU, n_of, t_of, env_perc, env_t60, env_hann, env_asr, env_seg, fade, noise,
                   norm, phase, glide, additive, smooth_random, cents, pad_to, rms, peak)
from . import filters as F
from .fx import convolve, saturate, resample, Mix


# ----------------------------------------------------------------------------
# transients and noise layers
# ----------------------------------------------------------------------------
def thump(f0, f1, dur, pitch_tau=0.025, t60=None, drive=1.2, h2=0.15, attack=0.0015):
    """Body/weight: sine dropping from f0 to f1 with an exponential amplitude decay."""
    n = n_of(dur)
    ph = phase(glide(f0, f1, n, tau=pitch_tau))
    x = np.sin(ph) + h2 * np.sin(2 * ph)
    x *= env_perc(n, attack, (t60 or dur) / 6.9)
    return norm(fade(saturate(x, drive), 0, min(0.012, dur / 4)))


def noise_hit(rng, dur, lo, hi, tau, attack=0.0004, color="white", stages=1):
    """Band-limited noise burst with exponential decay."""
    n = n_of(dur)
    x = F.band(noise(rng, n, color), lo, hi, stages=stages)[:n]
    return norm(fade(x * env_perc(n, attack, tau), 0, min(0.01, dur / 4)))


def click(rng, ms=1.5, lo=1200.0, hi=6000.0):
    """Contact transient: a couple of milliseconds of band-limited noise."""
    return noise_hit(rng, ms * 4e-3, lo, hi, ms * 1e-3 / 2.5, attack=0.0002)


def whoosh(rng, dur, f0, f1, q=2.0, skew=0.55, f_mid=None, color="pink", air=0.25, power=1.5):
    """Air movement: noise through a sweeping band-pass, bell-shaped envelope.

    f_mid (optional) makes the sweep go f0 -> f_mid -> f1 (peak at `skew`)."""
    n = n_of(dur)
    t = np.arange(n) / n
    if f_mid is None:
        fc = f0 * (f1 / f0) ** t
    else:
        fc = np.where(t < skew, f0 * (f_mid / f0) ** (t / skew),
                      f_mid * (f1 / f_mid) ** ((t - skew) / max(1e-6, 1 - skew)))
    src = noise(rng, n, color)
    x = F.svf(src, fc, q, "bp")
    if air:
        a = F.band(noise(rng, n, "white"), min(fc.max() * 1.5, 7000), 11000)[:n]
        x = x / (rms(x) + 1e-9) + air * a / (rms(a) + 1e-9)
    return norm(x * env_hann(n, skew, power))


def cloth(rng, dur, lo=250.0, hi=3500.0, skew=0.3):
    """Cloth/leather movement: soft low-passed noise swell with a little flutter."""
    n = n_of(dur)
    x = F.band(noise(rng, n, "pink"), lo, hi)[:n]
    flutter = smooth_random(rng, n, 45.0, lo=0.45, hi=1.0)
    return norm(x * flutter * env_hann(n, skew, 1.3))


# ----------------------------------------------------------------------------
# modal synthesis
# ----------------------------------------------------------------------------
def modal_ir(freqs, t60s, amps, dur):
    """Impulse response of a bank of damped resonators (sum of decaying sines)."""
    n = n_of(dur)
    t = t_of(n)
    freqs = np.asarray(freqs, dtype=float)
    keep = freqs < 0.45 * SR
    freqs, t60s, amps = freqs[keep], np.asarray(t60s, dtype=float)[keep], np.asarray(amps, dtype=float)[keep]
    out = np.zeros(n)
    for f, d, a in zip(freqs, t60s, amps):
        out += a * np.exp(-6.908 * t / d) * np.sin(TAU * f * t)
    return out


def strike(rng, modes, dur, hardness_ms=0.8, noise_mix=0.3):
    """Hit a modal object. modes = (freqs, t60s, amps). The exciter is a short raised-cosine
    pulse (contact time = hardness_ms: longer = softer mallet = fewer highs) plus noise."""
    ir = modal_ir(modes[0], modes[1], modes[2], dur)
    m = max(3, int(hardness_ms * 1e-3 * SR))
    exc = np.hanning(m + 2)[1:-1]
    exc = exc * (1.0 + noise_mix * rng.standard_normal(m))
    y = convolve(ir, exc)[: len(ir)]
    return norm(fade(y, 0, min(0.01, dur / 5)))


def excite(rng, modes, exc, dur):
    """Drive a modal bank with an arbitrary excitation signal (scrapes, creaks, rattles)."""
    ir = modal_ir(modes[0], modes[1], modes[2], min(dur, max(np.max(modes[1]) * 1.2, 0.02)))
    y = convolve(pad_to(exc, n_of(dur)), ir)[: n_of(dur)]
    return norm(y)


def _jit(rng, n, amount):
    return 1.0 + rng.uniform(-amount, amount, n)


def modes_wood(rng, f0, n=6, t60=0.09, spread=0.06, tilt=0.8):
    """Wooden bar/board: few, strongly damped modes."""
    r = np.array([1.0, 1.72, 2.57, 3.6, 4.9, 6.3, 7.8, 9.6])[:n] * _jit(rng, min(n, 8), spread)
    return f0 * r, t60 * r ** -0.7 * rng.uniform(0.8, 1.2, len(r)), r ** -tilt * rng.uniform(0.6, 1.0, len(r))


def modes_plate(rng, f0, n=14, fmax=7000.0, t60=0.25, alpha=0.6, tilt=0.5, spread=0.04):
    """Thin metal plate (shield boss, armour): dense inharmonic modes ~ (m^2 + n^2)."""
    r = sorted({(a * a + b * b) / 2.0 for a in range(1, 7) for b in range(1, 7)})
    r = np.array(r[: n * 2]) * _jit(rng, min(len(r), n * 2), spread)
    f = f0 * r
    f = f[f < fmax][:n]
    rr = f / f0
    return f, t60 * rr ** -alpha * rng.uniform(0.7, 1.3, len(f)), rr ** -tilt * rng.uniform(0.4, 1.0, len(f))


def modes_bell(rng, f0, t60=2.5, bright=1.0, n=11):
    """Church-bell partials (hum, prime, tierce, quint, nominal...) relative to the prime f0."""
    r = np.array([0.5, 1.0, 1.183, 1.506, 2.0, 2.514, 2.662, 3.011, 4.166, 5.433, 6.796])[:n]
    a = np.array([0.55, 1.0, 0.75, 0.35, 0.9, 0.3, 0.25, 0.4, 0.3, 0.18, 0.1])[:n]
    a = a * r ** (bright - 1.0)
    d = t60 * np.array([1.6, 1.0, 0.8, 0.6, 0.55, 0.4, 0.4, 0.35, 0.25, 0.18, 0.12])[:n]
    f = f0 * r * _jit(rng, len(r), 0.002)
    # doublets: each partial splits into two close modes -> slow beating, like a real bell
    f2 = f * (1.0 + rng.uniform(0.0015, 0.004, len(f)))
    return np.concatenate([f, f2]), np.concatenate([d, d * 0.9]), np.concatenate([a, a * 0.5])


def modes_bar(rng, f0, t60=0.8, n=4, tilt=1.2):
    """Free bar / tube (chimes, glockenspiel): 1, 2.76, 5.40, 8.93."""
    r = np.array([1.0, 2.756, 5.404, 8.933, 13.345])[:n]
    f = f0 * r
    f2 = f * (1.0 + rng.uniform(0.001, 0.003, len(f)))
    a = r ** -tilt
    d = t60 * r ** -0.9
    return np.concatenate([f, f2]), np.concatenate([d, d]), np.concatenate([a, a * 0.4])


def modes_stone(rng, n=22, lo=700.0, hi=5000.0, t60=0.03):
    """Stone/rock: many very short-lived modes; reads as a dry 'tock/crack'."""
    f = np.exp(rng.uniform(np.log(lo), np.log(hi), n))
    return f, t60 * rng.uniform(0.4, 1.3, n) * (f / lo) ** -0.3, rng.uniform(0.3, 1.0, n) * (f / lo) ** -0.4


def modes_membrane(rng, f0, t60=0.35, n=8):
    """Drum skin (ideal membrane ratios), upper modes die quickly."""
    r = np.array([1.0, 1.593, 2.135, 2.295, 2.653, 2.917, 3.155, 3.5])[:n] * _jit(rng, min(n, 8), 0.01)
    return f0 * r, t60 * r ** -1.6, r ** -1.0 * rng.uniform(0.5, 1.0, len(r))


def modes_hollow(rng, f0, t60=0.12, n=5):
    """Hollow wooden body / gourd / log: strong low cavity mode, few weak upper ones."""
    r = np.array([1.0, 2.2, 3.4, 4.7, 6.1])[:n] * _jit(rng, min(n, 5), 0.05)
    r[0] = 1.0  # the cavity mode is exactly f0, so the body can be tuned to a note
    a = np.array([1.0, 0.35, 0.22, 0.12, 0.08])[:n]
    return f0 * r, t60 * r ** -0.8, a


# ----------------------------------------------------------------------------
# strings
# ----------------------------------------------------------------------------
def ks_pluck(rng, f0, dur, bright=0.6, t60=1.0, pick=0.5):
    """Karplus-Strong plucked string. Runs at an integer period and is then resampled to
    the exact pitch. bright 0..1 sets the excitation low-pass, pick the comb position."""
    N = max(2, int(np.floor(SR / f0)))
    ratio = f0 / (SR / (N + 0.5))  # the 2-tap average adds half a sample of delay
    n = int(n_of(dur) * ratio) + 4
    exc = rng.uniform(-1, 1, N)
    exc = F.lp(exc, 300.0 + 9000.0 * bright ** 2, circular=True)
    p = max(1, int(N * pick * 0.5))
    exc = exc - np.roll(exc, p)  # pluck-position comb
    exc -= exc.mean()
    g = 10.0 ** (-3.0 * (N / SR) / max(t60, 1e-3))  # per-period gain for the wanted t60
    blocks = int(np.ceil(n / N)) + 1
    out = np.empty(blocks * N)
    prev = exc
    last = 0.0
    out[:N] = prev
    for b in range(1, blocks):
        shifted = np.concatenate([[last], prev[:-1]])
        cur = g * 0.5 * (prev + shifted)
        last = prev[-1]
        out[b * N:(b + 1) * N] = cur
        prev = cur
    y = resample(out[:n], ratio)[: n_of(dur)]
    return norm(fade(y, 0.0005, min(0.02, dur / 5)))


def pluck(rng, f0, dur, bright=0.5, t60=1.6, pos=0.22, inharm=0.0003):
    """Additive plucked string (exactly tuned): harmonic k has amplitude sin(k*pi*pos)/k^p
    and decays faster the higher it is. Used for melodic parts."""
    n = n_of(dur)
    t = t_of(n)
    K = int(min(40, 7500.0 / f0))
    out = np.zeros(n)
    p = 1.0 + 1.2 * (1.0 - bright)
    for k in range(1, K + 1):
        a = abs(np.sin(k * np.pi * pos)) / k ** p
        if a < 1e-4:
            continue
        fk = k * f0 * np.sqrt(1.0 + inharm * k * k)
        d = t60 / (1.0 + 0.12 * k * k * (1.2 - bright))
        out += a * np.exp(-6.908 * t / d) * np.sin(TAU * fk * t + rng.uniform(0, 0.3))
    out += 0.25 * pad_to(click(rng, 1.2, 800, 4000 + 3000 * bright), n)
    return norm(fade(out, 0.0008, min(0.03, dur / 5)))


# ----------------------------------------------------------------------------
# tonal one-shots
# ----------------------------------------------------------------------------
def bell(rng, f0, dur, t60=2.0, hardness_ms=0.7, bright=1.0):
    return strike(rng, modes_bell(rng, f0, t60, bright), dur, hardness_ms, 0.15)


def chime(rng, f0, dur, t60=0.9, hardness_ms=0.9, tilt=0.9):
    """Soft bar chime: glassy and warm."""
    return strike(rng, modes_bar(rng, f0, t60, tilt=tilt), dur, hardness_ms, 0.1)


def glow(rng, f0, dur, attack=0.08, release=0.25, shimmer=0.4, octave=0.35, fifth=0.0):
    """'Sap glow' tone: soft sine cluster (fundamental, octave, optional fifth), detuned pairs
    beating slowly, with a faint amplitude shimmer. Warm, no hard attack."""
    n = n_of(dur)
    t = t_of(n)
    out = np.zeros(n)
    parts = [(1.0, 1.0), (2.0, octave), (1.5, fifth), (3.0, octave * 0.3), (4.0, octave * 0.15)]
    for r, a in parts:
        if a <= 0:
            continue
        for det, w in ((-2.0, 1.0), (4.5, 0.45)):
            out += a * w * np.sin(TAU * f0 * r * float(cents(det)) * t + rng.uniform(0, TAU))
    sh = 1.0 - shimmer * 0.5 * (1.0 + np.sin(TAU * rng.uniform(7.0, 11.0) * t + rng.uniform(0, TAU)))
    return norm(out * sh * env_asr(n, attack, release))


def sparkle(rng, notes, dur, count=6, t60=0.12, rise=False, hardness_ms=0.35):
    """A handful of tiny chime pings from `notes` scattered over dur (rise=True: ascending
    in order, like a quick glissando)."""
    m = Mix()
    for i in range(count):
        fq = notes[i % len(notes)] if rise else notes[int(rng.integers(len(notes)))]
        at = i / count * dur * 0.85 if rise else rng.uniform(0, dur * 0.85)
        m.add(chime(rng, fq, max(0.12, t60 * 2.2), t60, hardness_ms, tilt=0.8), at=at, db=rng.uniform(-6, 0))
    return norm(m.out())


def drip(rng, f0, f1, dur=0.09, t60=0.07):
    """Droplet 'bloop': a damped sine whose pitch rises (air bubble resonance)."""
    n = n_of(dur)
    t = t_of(n)
    f = f0 * (f1 / f0) ** np.minimum(1.0, t / (dur * 0.6))
    x = np.sin(phase(f)) * env_perc(n, 0.002, t60 / 6.9)
    return norm(fade(x, 0, dur / 4))


def horn(rng, f0, dur, attack=0.07, release=0.16, bright=0.55, scoop=-40.0, players=2,
         breath=0.05, swell=0.25, vib=0.0):
    """Natural/war horn: harmonic series whose brightness follows the loudness envelope
    (louder = more upper harmonics, as in real brass), pitch scoop into the note, a body
    resonance around 450 Hz and a little breath noise."""
    n = n_of(dur)
    t = t_of(n)
    shape = 1.0 - swell + swell * np.sin(np.pi * np.minimum(1.0, t / max(dur, 1e-6))) ** 0.7
    env = env_asr(n, attack, release, shape)
    out = np.zeros(n)
    for p in range(players):
        det = float(cents(rng.uniform(-7, 7))) if players > 1 else 1.0
        drift = 1.0 + 0.0025 * (smooth_random(rng, n, 3.0) - 0.5)
        f = f0 * det * drift * cents(scoop * rng.uniform(0.6, 1.2) * np.exp(-t / 0.035))
        if vib:
            f = f * (1.0 + vib * np.sin(TAU * 5.0 * t + rng.uniform(0, TAU)) * np.minimum(1.0, t / 0.4))
        ph = phase(f)
        b = bright * (0.3 + 0.7 * env ** 0.8)
        K = int(min(24, 5500.0 / f0))
        acc = np.zeros(n)
        bk = np.ones(n)
        for k in range(1, K + 1):
            body = 1.0 + 1.6 * np.exp(-((k * f0 - 450.0) / 320.0) ** 2)
            acc += bk * body * np.sin(k * ph + rng.uniform(0, 0.4))
            bk = bk * b
        out += acc / (rms(acc) + 1e-9)
    out *= env
    if breath:
        bn = F.band(noise(rng, n, "pink"), f0 * 2, min(f0 * 10, 6000))[:n]
        chiff = 1.0 + 3.0 * np.exp(-t / 0.03)
        out = out / (rms(out) + 1e-9) + breath * chiff * env * bn / (rms(bn) + 1e-9)
    return norm(out)


def drum(rng, f0, dur, t60=0.35, hardness_ms=2.5, bend=0.12, skin=0.5):
    """Frame/war drum: pitch-dropping fundamental + membrane modes + soft beater noise."""
    n = n_of(dur)
    m = Mix()
    m.add(thump(f0 * (1 + bend), f0, dur, pitch_tau=0.04, t60=t60, drive=0.8, h2=0.05))
    modes = modes_membrane(rng, f0, t60 * 0.6)
    m.add(strike(rng, (modes[0][1:], modes[1][1:], modes[2][1:]), dur, hardness_ms, 0.4), db=-8 + 6 * (skin - 0.5))
    m.add(noise_hit(rng, 0.05, 200, 2500, 0.008), db=-14)
    return norm(m.out()[:n])


def coin(rng, f0=3100.0, dur=0.3, t60=0.18):
    """Small metal disc: a few bright, slightly split partials."""
    r = np.array([1.0, 1.52, 2.31, 3.18, 4.05]) * _jit(rng, 5, 0.03)
    f = f0 * r
    modes = (np.concatenate([f, f * 1.006]), np.concatenate([t60 * r ** -0.7, t60 * r ** -0.7]),
             np.concatenate([r ** -0.35, 0.5 * r ** -0.35]))
    return strike(rng, modes, dur, 0.25, 0.2)


def chirp(rng, f_lo, f_hi, syllables=3, syl_ms=(35, 80), gap_ms=(15, 60)):
    """Bird/spirit chirp: short sine syllables with fast pitch arcs and a soft 2nd harmonic."""
    m = Mix()
    at = 0.0
    for _ in range(syllables):
        d = rng.uniform(*syl_ms) * 1e-3
        n = n_of(d)
        a, b, c = rng.uniform(f_lo, f_hi, 3)
        t = np.arange(n) / n
        f = a + (b - a) * np.sin(np.pi * t) + (c - a) * t * 0.5
        ph = phase(f)
        m.add((np.sin(ph) + 0.15 * np.sin(2 * ph)) * env_hann(n, 0.35), at=at, db=rng.uniform(-6, 0))
        at += d + rng.uniform(*gap_ms) * 1e-3
    return norm(m.out())


# ----------------------------------------------------------------------------
# textures
# ----------------------------------------------------------------------------
def creak(rng, dur, rate0, rate1, res=(320.0, 540.0, 910.0, 1400.0, 2100.0), t60=0.02, jitter=0.25,
          rate_mid=None, breaks=0.15):
    """Wood creak by stick-slip: an irregular pulse train whose rate glides (the 'pitch' of
    the creak), ringing a small set of wood resonances. `breaks` adds short random stalls."""
    n = n_of(dur)
    exc = np.zeros(n)
    t = 0.0
    while t < dur:
        u = t / dur
        if rate_mid is None:
            rate = rate0 * (rate1 / rate0) ** u
        else:
            rate = rate0 * (rate_mid / rate0) ** (u * 2) if u < 0.5 else rate_mid * (rate1 / rate_mid) ** (u * 2 - 1)
        i = int(t * SR)
        if i < n - 3:
            a = rng.uniform(0.45, 1.0)
            exc[i:i + 3] += a * np.array([0.5, 1.0, 0.5])
        step = (1.0 / rate) * max(0.2, 1.0 + jitter * rng.standard_normal())
        if rng.random() < breaks * step * 20:
            step += rng.uniform(0.01, 0.05)
        t += step
    res = np.asarray(res, dtype=float) * _jit(rng, len(res), 0.05)
    amps = (res / res[0]) ** -0.5 * rng.uniform(0.6, 1.0, len(res))
    y = excite(rng, (res, t60 * (res / res[0]) ** -0.5, amps), exc, dur)
    return norm(y * env_hann(n, 0.4, 0.6))


def rustle(rng, dur, density=180.0, lo=2200.0, hi=9000.0, grain_ms=(2.0, 10.0), shape=None, bed=0.25,
           wrap=False):
    """Leaves: many tiny noise grains (each a leaf touching another) over a faint hiss.

    shape: optional density/level envelope (array of len n, 0..1). wrap: loopable."""
    n = n_of(dur)
    if shape is None:
        shape = env_hann(n, 0.4, 0.8)
    count = int(density * dur)
    out = np.zeros(n)
    # place grains with probability proportional to the envelope
    cdf = np.cumsum(shape)
    cdf /= cdf[-1]
    pos = np.searchsorted(cdf, rng.random(count))
    for p in pos:
        g = int(rng.uniform(*grain_ms) * 1e-3 * SR)
        a = rng.lognormal(-0.7, 0.6)
        grain = rng.standard_normal(g) * np.hanning(g) * a
        if wrap:
            out[(p + np.arange(g)) % n] += grain
        else:
            e = min(n, p + g)
            out[p:e] += grain[: e - p]
    hiss = noise(rng, n, "white") * shape * bed * (rms(out) + 1e-9) * 1.5
    y = F.apply(out + hiss, F.H("hp", lo, stages=2), F.H("lp", hi), circular=wrap)[:n]
    return norm(y)


def debris(rng, dur, count, kind="stone", f_lo=500.0, f_hi=3500.0, power=2.0, t60=None):
    """Scatter of small secondary impacts whose density and level fall off over `dur`.

    kind: stone, wood, metal. A handful of prototype grains are re-pitched for variety."""
    n = n_of(dur + 0.12)
    protos = []
    for i in range(6):
        if kind == "stone":
            g = strike(rng, modes_stone(rng, 6, 900, 4500, t60 or 0.02), 0.06, 0.3, 0.6)
        elif kind == "wood":
            g = strike(rng, modes_wood(rng, 700.0, 4, t60 or 0.035), 0.08, 0.4, 0.5)
        else:
            g = strike(rng, modes_plate(rng, 1400.0, 5, 8000, t60 or 0.07), 0.12, 0.25, 0.3)
        protos.append(g)
    out = np.zeros(n)
    base = {"stone": 2000.0, "wood": 700.0, "metal": 1400.0}[kind]
    for _ in range(count):
        u = rng.random() ** power
        at = int(u * dur * SR)
        g = protos[rng.integers(len(protos))]
        ratio = np.exp(rng.uniform(np.log(f_lo), np.log(f_hi))) / base
        g = resample(g, float(np.clip(ratio, 0.3, 3.5)))
        a = (1.0 - u) ** 1.5 * rng.uniform(0.25, 1.0)
        e = min(n, at + len(g))
        out[at:e] += a * g[: e - at]
    return norm(out)


def wind(rng, dur, fc=(350.0, 900.0), q=1.3, gust_rate=0.25, circular=False, whistle=0.0):
    """Wind: pink noise through a slowly wandering band-pass with gusting level."""
    n = n_of(dur)
    src = noise(rng, n, "pink")
    if circular:
        src = F.hp(src, 30.0, circular=True)
    cf = np.exp(smooth_random(rng, n, gust_rate * 1.7, circular, np.log(fc[0]), np.log(fc[1])))
    lvl = smooth_random(rng, n, gust_rate, circular, 0.35, 1.0)
    w = int(0.5 * SR) if circular else 0
    x = F.svf(src, cf, q, "bp", warmup=w) * lvl
    x = x / (rms(x) + 1e-9)
    if whistle:
        wf = cf * 3.1
        wsrc = noise(rng, n, "white")
        wh = F.svf(wsrc, wf, 9.0, "bp", warmup=w) * lvl ** 3
        x = x + whistle * wh / (rms(wh) + 1e-9)
    return x
