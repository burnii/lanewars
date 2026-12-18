"""Breathy formant voice for the Verdant Choir (and the Highmark monks).

Additive source-filter synthesis: every harmonic of a gently wandering f0 gets the gain of
a parallel formant bank at its instantaneous frequency, so vibrato sweeps harmonics through
the formants like a real voice. Breath is noise shaped by the same formants."""
import numpy as np

from .core import SR, TAU, n_of, t_of, env_asr, noise, norm, phase, smooth_random, cents, rms
from . import filters as F

# formant frequency (Hz), level (dB), bandwidth (Hz): standard sung-vowel tables
VOWELS = {
    "sa": ((800, 1150, 2900, 3900, 4950), (0, -6, -32, -20, -50), (80, 90, 120, 130, 140)),
    "so": ((450, 800, 2830, 3800, 4950), (0, -11, -22, -22, -50), (70, 80, 100, 130, 135)),
    "su": ((325, 700, 2700, 3800, 4950), (0, -16, -35, -40, -60), (50, 60, 170, 180, 200)),
    "se": ((350, 2000, 2800, 3600, 4950), (0, -20, -15, -40, -56), (60, 100, 120, 150, 200)),
    "si": ((270, 2140, 2950, 3900, 4950), (0, -12, -26, -26, -44), (60, 90, 100, 120, 120)),
    "ta": ((650, 1080, 2650, 2900, 3250), (0, -6, -7, -8, -22), (80, 90, 120, 130, 140)),
    "to": ((400, 800, 2600, 2800, 3000), (0, -10, -12, -12, -26), (40, 80, 100, 120, 120)),
    "tu": ((350, 600, 2700, 2900, 3300), (0, -20, -17, -14, -26), (40, 60, 100, 120, 120)),
    "ba": ((600, 1040, 2250, 2450, 2750), (0, -7, -9, -9, -20), (60, 70, 110, 120, 130)),
    "bo": ((400, 750, 2400, 2600, 2900), (0, -11, -21, -20, -40), (40, 80, 100, 120, 120)),
    "bu": ((350, 600, 2400, 2675, 2950), (0, -20, -32, -28, -36), (40, 80, 100, 120, 120)),
}


def _vowel(name, tract, bw_scale):
    fr, lv, bw = VOWELS[name]
    return (np.array(fr, dtype=float) * tract, 10.0 ** (np.array(lv, dtype=float) / 20.0),
            np.array(bw, dtype=float) * bw_scale * tract)


def _formant_gain(f, fr, lv, bw):
    """Parallel resonator bank magnitude at frequencies f. fr/lv/bw: (5,) or (n, 5)."""
    f = np.asarray(f, dtype=float)[..., None]
    return np.sum(lv / np.sqrt(1.0 + ((f - fr) / (bw * 0.5)) ** 2), axis=-1)


def voice(rng, f0, dur, vowel="so", vowel2=None, tract=1.0, breath=0.3, vib_rate=5.2,
          vib_depth=0.006, vib_delay=0.18, voices=1, detune=9.0, attack=0.07, release=0.14,
          tilt=1.4, bw_scale=1.6, env=None, morph=None):
    """Sung, breathy tone.

    f0: Hz (scalar or array of length n). vowel/vowel2: keys of VOWELS; with vowel2 the
    formants glide from one to the other (morph: optional 0..1 curve). tract > 1 shrinks the
    vocal tract (small spirit), < 1 enlarges it (ancient tree). voices > 1 = unison choir."""
    n = n_of(dur)
    t = t_of(n)
    f0 = np.broadcast_to(np.asarray(f0, dtype=float), (n,)).copy()
    fa = _vowel(vowel, tract, bw_scale)
    if vowel2:
        fb = _vowel(vowel2, tract, bw_scale)
        m = (np.arange(n) / n if morph is None else np.asarray(morph))[:, None]
        fr = fa[0] * (1 - m) + fb[0] * m
        lv = fa[1] * (1 - m) + fb[1] * m
        bw = fa[2] * (1 - m) + fb[2] * m
    else:
        fr, lv, bw = fa
    table = None
    if not vowel2:
        grid = np.arange(0.0, 9000.0, 2.0)
        table = _formant_gain(grid, fr, lv, bw)
    voiced = np.zeros(n)
    vib_env = np.clip((t - vib_delay) / 0.25, 0.0, 1.0)
    for v in range(voices):
        det = 1.0 if voices == 1 else float(cents(rng.uniform(-detune, detune)))
        vib = 1.0 + vib_depth * rng.uniform(0.7, 1.3) * vib_env * np.sin(
            TAU * vib_rate * rng.uniform(0.9, 1.1) * t + rng.uniform(0, TAU))
        drift = 1.0 + 0.004 * (smooth_random(rng, n, 4.0) - 0.5)
        f = f0 * det * vib * drift
        ph = phase(f)
        K = int(min(48, 6500.0 * tract / f.min()))
        acc = np.zeros(n)
        for k in range(1, K + 1):
            if table is not None:  # static vowel: look the gain up (much faster)
                g = np.interp(k * f, grid, table)
            else:
                g = _formant_gain(k * f, fr, lv, bw)
            acc += g * k ** -tilt * np.sin(k * ph + rng.uniform(0, TAU))
        # shimmer: tiny per-voice amplitude wobble
        acc *= 1.0 + 0.06 * (smooth_random(rng, n, 9.0) - 0.5)
        voiced += acc
    voiced /= rms(voiced) + 1e-9
    out = voiced
    if breath > 0:
        # static breath filter at the mean vowel
        mfr = fr if fr.ndim == 1 else fr.mean(axis=0)
        mlv = lv if lv.ndim == 1 else lv.mean(axis=0)
        mbw = bw if bw.ndim == 1 else bw.mean(axis=0)

        def resp(fq):
            return _formant_gain(fq, mfr, mlv, mbw * 2.0) * np.sqrt(np.clip(fq, 200.0, 6000.0) / 1000.0)

        bn = F.apply(noise(rng, n, "white"), resp, F.H("hp", 350.0), F.H("lp", 7500.0))[:n]
        out = voiced + breath * 0.65 * bn / (rms(bn) + 1e-9)  # breath 0.4 -> noise 12 dB under the tone
    e = env_asr(n, attack, release) if env is None else np.asarray(env)
    return norm(out * e)
