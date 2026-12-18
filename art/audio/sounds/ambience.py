"""Ambience beds: stereo, seamless loops of 24 s.

How the loops are made seamless: every bed is periodic by construction, not cross-faded.
Noise comes from an inverse FFT (periodic over the loop), control curves are sums of whole
cycles, filters run a warm-up lap, events are mixed with wrap-around, and reverb is a
circular convolution. The last sample therefore flows into the first one."""
import numpy as np

from lwsynth import *  # noqa: F401,F403
from lwsynth.voice import VOWELS, _formant_gain, _vowel
from .common import V, scale, VERDANT_NOTES
from .buildings import hammer_hit

L = 24.0


def wind_bed(rng, lo=(260, 620), hi=(700, 1600), whistle=0.05, lp_fc=3200.0, depth=0.85, rate=0.12):
    """Stereo wind: a shared centre plus a different wandering layer on each side, all riding
    one slow gust envelope (depth 0..1) so the bed breathes instead of hissing steadily."""
    n = n_of(L)
    g = smooth_random(rng, n, rate, circular=True)
    g = (1.0 - depth) + depth * g ** 1.5
    mid = wind(rng, L, (200, 500), 1.0, 0.15, circular=True)
    sides = []
    for _ in range(2):
        a = wind(rng, L, lo, 1.1, 0.2, circular=True, whistle=whistle)
        b = wind(rng, L, hi, 1.6, 0.3, circular=True)
        sides.append(a + 0.3 * b)
    x = np.stack([sides[0] + 0.8 * mid, sides[1] + 0.8 * mid], axis=1) * g[:, None]
    return F.apply(x, F.H("lp", lp_fc), F.H("hs", 600.0, 0.7071, -9.0), F.H("hp", 70.0), circular=True)


def gusts(rng, n, rate=0.2, power=2.0):
    return smooth_random(rng, n, rate, circular=True) ** power


def far(x, lp_fc=2800.0):
    """Push a sound into the distance: air absorbs the highs."""
    return F.lp(x, lp_fc)[: len(x)]


@sound("amb_battlefield_wind", "ambience", 1, loop=True,
       trigger="Always on, neutral bed over the lane",
       desc="Open-field wind with slow gusts, a faint whistle in the strong ones, dry grass moving")
def amb_battlefield_wind(rng, v):
    n = n_of(L)
    m = Mix(stereo=True, wrap=L)
    m.add(wind_bed(rng, depth=0.9) / 3.0)
    for p in (-0.7, 0.6):
        g = rustle(rng, L, 40, 2500, 7000, shape=0.03 + gusts(rng, n, 0.25, 3.0), bed=0.4, wrap=True)
        m.add(g, db=-30, pan_pos=p)
    rum = F.apply(noise(rng, n, "brown"), F.H("hp", 35.0), F.H("lp", 110.0), circular=True)
    m.add(rum / (rms(rum) + 1e-9) * (0.5 + 0.5 * gusts(rng, n, 0.15, 1.0)), db=-22)
    return m.out()


@sound("amb_highmark", "ambience", 1, loop=True,
       trigger="Bed near a Highmark base (cross-fade by camera position)",
       desc="A quiet village behind the lines: light breeze, songbirds, a far anvil and hammering, "
            "a banner flapping, one distant bell")
def amb_highmark(rng, v):
    n = n_of(L)
    m = Mix(stereo=True, wrap=L)
    m.add(wind_bed(rng, (220, 480), (600, 1200), 0.0, 2400.0, 0.8) / 3.0, db=-14)
    ev = Mix(stereo=True, wrap=L)  # everything that should sit in the distance, through one reverb
    for _ in range(10):  # songbirds
        c = chirp(rng, rng.uniform(2200, 3000), rng.uniform(3400, 4600), int(rng.integers(2, 6)))
        ev.add(E(far(c, 6000)), at=rng.uniform(0, L), db=rng.uniform(-22, -15), pan_pos=rng.uniform(-0.9, 0.9))
    at = 3.2  # the smith: ting ... ting-ting
    for grp in range(2):
        for d in (0.0, 0.62, 0.9):
            a = strike(rng, modes_plate(rng, 1250, 5, 5000, 0.4, alpha=0.4, tilt=0.2), 0.6, 0.3, 0.2)
            ev.add(E(far(a, 3500)), at=at + d + rng.uniform(-0.02, 0.02), db=-16 - 2 * (d > 0), pan_pos=0.55)
        at += 11.4
    for i in range(5):  # carpenters far off
        ev.add(E(far(hammer_hit(rng, V(rng, 400, 0.05)), 2200)), at=8.0 + 0.47 * i + rng.uniform(-0.02, 0.02),
               db=-20, pan_pos=-0.5)
    for at in (1.2, 9.6, 17.9):  # banner
        for k in range(int(rng.integers(2, 5))):
            ev.add(E(cloth(rng, V(rng, 0.13, 0.2), 200, 2200, 0.25)), at=at + 0.17 * k + rng.uniform(0, 0.03),
                   db=-17 - 1.5 * k, pan_pos=-0.35)
    ev.add(E(far(bell(rng, note("D4"), 4.0, 3.2, 1.2, 0.7), 2500)), at=13.5, db=-15, pan_pos=0.2)
    ev.add(E(far(creak(rng, 0.7, 30, 55, res=(210, 380, 640, 1000), t60=0.03), 2500)), at=20.6, db=-20, pan_pos=-0.65)
    wet = reverb(ev.out(), rng, 0.35, 1.3, 0.02, 0.6, stereo=True, circular=True)
    m.add(wet, db=6)
    return m.out()


def _choir_drone(rng, n, notes, level_cycles):
    """A wordless choir chord that loops exactly: every partial completes whole cycles in the
    loop, and each note swells on its own slow whole-cycle LFO."""
    t = np.arange(n) / n
    fr, lv, bw = _vowel("so", 1.0, 1.8)
    out = np.zeros(n)
    for i, f0 in enumerate(notes):
        tone = np.zeros(n)
        for det in (-10, 8):  # two singers per note, a fraction of a hertz apart
            for k in range(1, int(3000 / f0) + 1):
                cyc = round(k * f0 * L) + det * k // 2
                g = float(_formant_gain(np.array([cyc / L]), fr, lv, bw)[0]) * k ** -1.5
                tone += g * np.sin(TAU * cyc * t + rng.uniform(0, TAU))
        swell = 0.5 + 0.5 * np.sin(TAU * level_cycles[i % len(level_cycles)] * t + rng.uniform(0, TAU))
        out += tone / (rms(tone) + 1e-9) * (0.25 + 0.75 * swell ** 2)
    return out


@sound("amb_verdant", "ambience", 1, loop=True, tonal=True,
       trigger="Bed near a Verdant base (cross-fade by camera position)",
       desc="A singing grove: leaves moving in waves, a soft choir chord (D-A-D-F#) breathing in and out, "
            "wind-chimes and spirit chirps in the key, drops of sap, old wood creaking")
def amb_verdant(rng, v):
    n = n_of(L)
    notes = scale(VERDANT_NOTES, 5, 6)
    m = Mix(stereo=True, wrap=L)
    m.add(wind_bed(rng, (240, 520), (650, 1300), 0.0, 2600.0, 0.8) / 3.0, db=-18)
    for p in (-0.8, 0.75):  # canopy
        g = rustle(rng, L, 240, 2000, 8000, shape=0.15 + gusts(rng, n, 0.22, 2.0), bed=0.35, wrap=True)
        m.add(g, db=-22, pan_pos=p)
    dr = _choir_drone(rng, n, [note("D3"), note("A3"), note("D4"), note("F#4")], (1, 2, 3, 2))
    dr2 = _choir_drone(rng, n, [note("D3"), note("A3"), note("D4"), note("F#4")], (2, 1, 2, 3))
    m.add(np.stack([dr, dr2], axis=1) / 2.0, db=-22)
    ev = Mix(stereo=True, wrap=L)
    for _ in range(8):  # wind chimes
        f = notes[int(rng.integers(len(notes)))]
        ev.add(E(chime(rng, f, 1.8, 1.3, 1.0)), at=rng.uniform(0, L), db=rng.uniform(-22, -16), pan_pos=rng.uniform(-0.8, 0.8))
    for _ in range(8):  # spirit chirps: little glides from one scale note to the next
        k = int(rng.integers(2, 5))
        i0 = int(rng.integers(3, len(notes) - 4))
        at = rng.uniform(0, L)
        pp = rng.uniform(-0.9, 0.9)
        for j in range(k):
            a, b = notes[i0 + int(rng.integers(-2, 3))] * 2, notes[i0 + int(rng.integers(-2, 3))] * 2
            d = rng.uniform(0.06, 0.11)
            nn = n_of(d)
            ph = phase(glide(a, b, nn))
            ev.add(E((np.sin(ph) + 0.12 * np.sin(2 * ph)) * env_hann(nn, 0.3)), at=at, db=rng.uniform(-25, -19), pan_pos=pp)
            at += d + rng.uniform(0.02, 0.07)
    for _ in range(6):
        ev.add(E(drip(rng, V(rng, 480, 0.25), V(rng, 1250, 0.25), 0.08, 0.06)), at=rng.uniform(0, L),
               db=rng.uniform(-24, -19), pan_pos=rng.uniform(-0.7, 0.7))
    for at, p in ((6.3, -0.6), (18.4, 0.5)):
        ev.add(E(far(creak(rng, 0.8, 28, 70, res=(170, 310, 520, 880), t60=0.035), 2600)), at=at, db=-19, pan_pos=p)
    wet = reverb(ev.out(), rng, 0.4, 1.7, 0.02, 0.5, stereo=True, circular=True)
    m.add(wet, db=6)
    return m.out()
