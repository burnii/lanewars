"""Optional background music: one loop per race, built from the same synthesis tools.

LOW CONFIDENCE. The notes, rhythm, mix levels and loop points are verified by measurement;
whether the result is pleasant music can only be judged by ear. Treat these as placeholders
a human should audition before they ship.

Both pieces are 8 bars of 4/4 and loop exactly (tempo chosen so the loop is a whole number
of samples; every note is mixed with wrap-around and the reverb is circular)."""
import numpy as np

from lwsynth import *  # noqa: F401,F403
from .common import V, scale, VERDANT_NOTES, HIGHMARK_NOTES
from .units_verdant import sing


# The loop point sits 40 ms before the first downbeat, in the tail of the last bar, so the seam
# never coincides with a note onset (an onset exactly on the seam is indistinguishable from a click).
PREROLL = 0.04


def flute(rng, f, dur, breath=0.04):
    """Recorder-like tone: few harmonics, delayed vibrato, a little breath."""
    n = n_of(dur)
    t = t_of(n)
    vib = 1.0 + 0.004 * np.sin(TAU * 5.0 * t + rng.uniform(0, TAU)) * np.clip(t / 0.25, 0, 1)
    ph = phase(f * vib * cents(-25.0 * np.exp(-t / 0.03)))
    x = np.sin(ph) + 0.32 * np.sin(2 * ph) + 0.1 * np.sin(3 * ph) + 0.04 * np.sin(4 * ph)
    bn = F.band(noise(rng, n, "white"), f * 1.5, 6000.0)[:n]
    x = x / rms(x) + breath * (1.0 + 2.0 * np.exp(-t / 0.04)) * bn / (rms(bn) + 1e-9)
    shape = 0.8 + 0.2 * np.sin(np.pi * np.clip(t / dur, 0, 1))
    return norm(x * env_asr(n, 0.045, min(0.12, dur * 0.3), shape))


@sound("music_highmark", "music", 1, loop=True, tonal=True,
       trigger="Optional music bed while playing Highmark (or in menus)",
       desc="84 BPM, 8 bars: plucked lute arpeggios over D-G-A-D, plucked bass, frame drum, soft horn pad, "
            "a recorder melody from bar 3")
def music_highmark(rng, v):
    beat = 60.0 / 84.0
    Lm = 32 * beat
    m = Mix(stereo=True, wrap=Lm)
    N = note
    chords = [  # (bass, pad notes, arpeggio notes), two bars each
        (N("D2"), (N("D3"), N("A3")), ("D3", "A3", "D4", "E4", "A3", "D4", "E4", "A3")),
        (N("G2"), (N("G3"), N("D4")), ("G3", "D4", "G4", "B3", "D4", "G4", "B3", "D4")),
        (N("A2"), (N("A3"), N("E4")), ("A3", "E4", "A4", "B3", "E4", "A4", "B3", "E4")),
        (N("D2"), (N("D3"), N("A3")), ("D3", "A3", "D4", "E4", "A3", "E4", "D4", "A3")),
    ]
    for ci, (bass, pad, arp) in enumerate(chords):
        t0 = ci * 8 * beat
        for half in range(2):  # bass on beats 1 and 3 of each bar, alternating root / fifth-below feel
            for b, f, g in ((0, bass, 0), (2, bass * 1.5 if half else bass, -3), (3.5, bass, -6)):
                m.add(E(pluck(rng, f, 1.3, 0.35, 1.4, pos=0.3)), at=t0 + (half * 4 + b) * beat, db=-5 + g, pan_pos=0.0)
        for i in range(16):  # lute: eighth notes, slightly uneven like a hand
            f = N(arp[i % 8])
            acc = 0 if i % 4 == 0 else (-3 if i % 2 == 0 else -6)
            m.add(E(pluck(rng, f, 1.1, 0.55, 1.0)), at=t0 + i * beat / 2 + rng.uniform(-0.006, 0.006),
                  db=-4 + acc + rng.uniform(-1, 1), pan_pos=-0.35 + 0.15 * (i % 2))
        for f, p in zip(pad, (-0.5, 0.5)):  # horn pad: soft, slow, under everything
            m.add(P(horn(rng, f, 8 * beat + 0.3, 0.5, 0.9, 0.34, players=2, breath=0.02)), at=t0 - 0.1, db=-13, pan_pos=p)
    for bar in range(8):  # frame drum
        t0 = bar * 4 * beat
        for b, g, f0 in ((0, 0, 70), (1.5, -9, 110), (2, -4, 78), (3.5, -8, 110)):
            m.add(E(drum(rng, f0, 0.5, 0.3, 3.0, skin=0.4)), at=t0 + b * beat, db=-3 + g, pan_pos=0.1)
    mel = [  # (bar, beat, length in beats, note)
        (1, 3.5, 0.5, "A4"),
        (2, 0, 1.5, "B4"), (2, 1.5, 0.5, "A4"), (2, 2, 1, "G4"), (2, 3, 1, "D5"),
        (3, 0, 2, "B4"), (3, 2, 1, "A4"), (3, 3, 1, "G4"),
        (4, 0, 1.5, "E5"), (4, 1.5, 0.5, "D5"), (4, 2, 1, "B4"), (4, 3, 1, "A4"),
        (5, 0, 2, "A4"), (5, 2, 1, "B4"), (5, 3, 1, "D5"),
        (6, 0, 1, "E5"), (6, 1, 1, "D5"), (6, 2, 1, "B4"), (6, 3, 1, "A4"),
        (7, 0, 3, "D5"),
    ]
    for bar, b, ln, s in mel:
        m.add(P(flute(rng, N(s), ln * beat * 0.96)), at=(bar * 4 + b) * beat, db=-4, pan_pos=0.25)
    x = reverb(m.out(), rng, 0.25, 1.6, 0.015, 0.5, stereo=True, circular=True)
    return np.roll(x, n_of(PREROLL), axis=0)


@sound("music_verdant", "music", 1, loop=True, tonal=True,
       trigger="Optional music bed while playing Verdant Choir (or in menus)",
       desc="72 BPM, 8 bars: breathing choir chords D - Bm - A(sus) - D6, a kalimba-like chime arpeggio, "
            "hollow-log pulse, a soprano line, leaves")
def music_verdant(rng, v):
    beat = 60.0 / 72.0
    Lm = 32 * beat
    n = n_of(Lm)
    m = Mix(stereo=True, wrap=Lm)
    N = note
    chords = [  # (root for the low glow, choir notes, arpeggio notes)
        (N("D2"), ("D3", "A3", "F#4"), ("D5", "F#5", "A5", "F#5", "D6", "A5", "F#5", "A5")),
        (N("B2"), ("B2", "F#3", "D4"), ("B4", "D5", "F#5", "D5", "B5", "F#5", "D5", "F#5")),
        (N("A2"), ("A2", "E3", "B3"), ("A4", "B4", "E5", "B4", "A5", "E5", "B4", "E5")),
        (N("D2"), ("D3", "A3", "B3"), ("D5", "A5", "B5", "A5", "D6", "B5", "A5", "F#5")),
    ]
    for ci, (root, ch, arp) in enumerate(chords):
        t0 = ci * 8 * beat
        m.add(P(glow(rng, root, 8 * beat + 0.6, 0.8, 1.2, 0.2, 0.5, 0.0)), at=t0 - 0.2, db=-15)
        for i, s in enumerate(ch):
            vow = ("bo", "to", "so")[i]
            m.add(P(sing(rng, N(s), N(s), 8 * beat + 1.0, vow, tract=(0.9, 0.97, 1.05)[i], breath=0.35, voices=2,
                         attack=1.0, release=1.4)), at=t0 - 0.4, db=-9 - i, pan_pos=(-0.5, 0.5, 0.0)[i])
        for i in range(16):
            f = N(arp[i % 8])
            m.add(E(chime(rng, f, 1.4, 0.8, 1.1)), at=t0 + i * beat / 2 + rng.uniform(-0.008, 0.008),
                  db=-7 + (0 if i % 4 == 0 else -3) + rng.uniform(-1, 1), pan_pos=0.45 * (1 if i % 2 else -1))
    for bar in range(8):  # hollow logs tuned D / A
        t0 = bar * 4 * beat
        for b, f0, g in ((0, N("D3"), 0), (1.5, N("A3"), -6), (3, N("D3"), -4), (3.5, N("A3"), -8)):
            m.add(E(strike(rng, modes_hollow(rng, f0, 0.14), 0.3, 1.0, 0.3)), at=t0 + b * beat, db=-6 + g, pan_pos=-0.15)
    mel = [(2, 0, 3, "F#5"), (2, 3, 1, "E5"), (3, 0, 4, "D5"),
           (4, 0, 2, "E5"), (4, 2, 2, "B4"), (5, 0, 4, "A4"),
           (6, 0, 2, "A4"), (6, 2, 1, "B4"), (6, 3, 1, "D5"), (7, 0, 3.5, "F#5")]
    for bar, b, ln, s in mel:
        m.add(P(sing(rng, N(s), N(s), ln * beat + 0.25, "su", "so", tract=1.08, breath=0.4, voices=2, attack=0.12,
                     release=0.3)), at=(bar * 4 + b) * beat, db=-5, pan_pos=0.2)
    t = np.arange(n) / n
    shape = 0.2 + 0.8 * (0.5 + 0.5 * np.sin(TAU * 2 * t + 0.7)) ** 2
    m.add(P(rustle(rng, Lm, 150, 2400, 8000, shape=shape, wrap=True)), db=-24, pan_pos=-0.6)
    x = reverb(m.out(), rng, 0.3, 2.0, 0.015, 0.45, stereo=True, circular=True)
    return np.roll(x, n_of(PREROLL), axis=0)
