"""Sound registry: categories (mix targets + playback hints), the @sound decorator and the
shared mastering chain every sound goes through before it is written."""
import os

import numpy as np

from .core import SR, db2lin, lin2db, fade, peak, rng_for
from . import filters as F
from .fx import to_stereo, limiter
from .analysis import loudness_short, loudness_integrated

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "..", ".."))
OUT_DIR = os.path.join(ROOT, "game", "assets", "audio")
PREVIEW_DIR = os.path.join(ROOT, "art", "audio", "previews")

# Mix targets per category.
#   lufs      target loudness of the file (one-shots: loudest 200 ms window, K-weighted;
#             loops/stingers/music: gated integrated loudness)
#   peak      sample-peak ceiling in dBFS
#   clip      how many dB of tanh soft-clip drive mastering may use to reach the loudness
#             target on spiky material (0 = look-ahead limiter only)
#   lp        band-limit (Hz) applied to every file of the category, None = full band
# Playback hints for the client (copied into manifest.json):
#   volume_db, pitch (+- semitones of random pitch), voices (max simultaneous in category),
#   cooldown_ms (minimum gap between two starts of the SAME sound id), ref/max distance (m)
CATEGORIES = {
    "combat_hit":    dict(dir="sfx", stereo=False, lufs=-21.0, peak=-4.0, clip=7, lp=8000, integrated=False,
                          bus="Combat", volume_db=-6.0, pitch=1.5, voices=10, cooldown_ms=40, ref_m=14, max_m=70),
    "combat_attack": dict(dir="sfx", stereo=False, lufs=-23.0, peak=-6.0, clip=5, lp=8000, integrated=False,
                          bus="Combat", volume_db=-8.0, pitch=1.5, voices=8, cooldown_ms=50, ref_m=14, max_m=70),
    "unit_death":    dict(dir="sfx", stereo=False, lufs=-21.0, peak=-4.0, clip=6, lp=9000, integrated=False,
                          bus="Units", volume_db=-6.0, pitch=1.0, voices=6, cooldown_ms=60, ref_m=14, max_m=70),
    "unit_spawn":    dict(dir="sfx", stereo=False, lufs=-24.0, peak=-6.0, clip=4, lp=9000, integrated=False,
                          bus="Units", volume_db=-9.0, pitch=1.0, voices=4, cooldown_ms=120, ref_m=12, max_m=60),
    "ability":       dict(dir="sfx", stereo=False, lufs=-20.0, peak=-3.0, clip=3, lp=10000, integrated=False,
                          bus="Abilities", volume_db=-5.0, pitch=0.7, voices=6, cooldown_ms=80, ref_m=16, max_m=80),
    "heavy":         dict(dir="sfx", stereo=False, lufs=-17.0, peak=-2.0, clip=7, lp=10000, integrated=False,
                          bus="Heavy", volume_db=-3.0, pitch=1.0, voices=4, cooldown_ms=100, ref_m=22, max_m=110),
    "building":      dict(dir="sfx", stereo=False, lufs=-18.0, peak=-3.0, clip=7, lp=11000, integrated=False,
                          bus="Buildings", volume_db=-4.0, pitch=0.5, voices=4, cooldown_ms=100, ref_m=20, max_m=100),
    "building_loop": dict(dir="sfx", stereo=False, lufs=-25.0, peak=-6.0, clip=0, lp=9000, integrated=True,
                          bus="Buildings", volume_db=-10.0, pitch=0.0, voices=3, cooldown_ms=0, ref_m=10, max_m=45),
    "castle":        dict(dir="sfx", stereo=False, lufs=-15.0, peak=-1.5, clip=5, lp=None, integrated=False,
                          bus="Buildings", volume_db=-1.0, pitch=0.0, voices=2, cooldown_ms=400, ref_m=40, max_m=200),
    "economy":       dict(dir="sfx", stereo=False, lufs=-23.0, peak=-6.0, clip=4, lp=10000, integrated=False,
                          bus="Economy", volume_db=-8.0, pitch=1.0, voices=4, cooldown_ms=60, ref_m=12, max_m=60),
    "ui":            dict(dir="ui", stereo=True, lufs=-21.0, peak=-3.0, clip=3, lp=None, integrated=False,
                          bus="UI", volume_db=-4.0, pitch=0.0, voices=4, cooldown_ms=30, ref_m=0, max_m=0),
    "stinger":       dict(dir="ui", stereo=True, lufs=-16.0, peak=-1.5, clip=0, lp=None, integrated=True,
                          bus="UI", volume_db=-2.0, pitch=0.0, voices=1, cooldown_ms=0, ref_m=0, max_m=0),
    "ambience":      dict(dir="ambience", stereo=True, lufs=-27.0, peak=-6.0, clip=0, lp=None, integrated=True,
                          bus="Ambience", volume_db=-6.0, pitch=0.0, voices=3, cooldown_ms=0, ref_m=0, max_m=0),
    "music":         dict(dir="music", stereo=True, lufs=-20.0, peak=-2.0, clip=0, lp=None, integrated=True,
                          bus="Music", volume_db=-8.0, pitch=0.0, voices=1, cooldown_ms=0, ref_m=0, max_m=0),
}


class SoundDef:
    def __init__(self, fn, sid, cat, n, family, trigger, desc, loop, tonal, lufs, tail_db, pitch, module):
        self.fn, self.id, self.cat, self.n = fn, sid, cat, n
        self.family, self.trigger, self.desc = family, trigger, desc
        self.loop, self.tonal, self.lufs, self.tail_db, self.pitch = loop, tonal, lufs, tail_db, pitch
        self.module = module

    def files(self):
        c = CATEGORIES[self.cat]
        if c["dir"] == "sfx":
            return [f"sfx/{self.id}_{v + 1:02d}.wav" for v in range(self.n)]
        if self.n == 1:
            return [f"{c['dir']}/{self.id}.wav"]
        return [f"{c['dir']}/{self.id}_{v + 1:02d}.wav" for v in range(self.n)]


SOUNDS = {}


def sound(sid, cat, n=1, family=None, trigger="", desc="", loop=False, tonal=False, lufs=None,
          tail_db=-56.0, pitch=None):
    """Register a recipe. The function gets (rng, v) and returns a mono (n,) or stereo (n, 2)
    array at any level; mastering is done by finalize().

    tonal=True marks sounds that carry musical pitch in the game's key: the client must not
    pitch-randomise them (variations exist instead)."""
    assert cat in CATEGORIES, cat

    def deco(fn):
        assert sid not in SOUNDS, f"duplicate sound id {sid}"
        fam = family or fn.__module__.split(".")[-1]
        SOUNDS[sid] = SoundDef(fn, sid, cat, n, fam, trigger, desc, loop, tonal, lufs, tail_db, pitch,
                               fn.__module__)
        return fn

    return deco


def trim(x, head_db=-46.0, tail_db=-56.0, pre=0.0006, post=0.006):
    """Cut leading silence (keeping the transient) and the inaudible end of the tail."""
    a = np.abs(x) if x.ndim == 1 else np.max(np.abs(x), axis=1)
    pk = a.max()
    if pk < 1e-9:
        return x
    # smooth a little so a single stray sample does not define the tail end
    w = 64
    sm = np.convolve(a, np.ones(w) / w, mode="same")
    i0 = int(np.argmax(a > pk * db2lin(head_db)))
    over = np.nonzero(sm > pk * db2lin(tail_db))[0]
    i1 = int(over[-1]) if len(over) else len(a) - 1
    i0 = max(0, i0 - int(pre * SR))
    i1 = min(len(a), i1 + int(post * SR))
    return x[i0:i1]


def finalize(x, sd):
    """Shared mastering: DC/sub removal, category band-limit, trim, fades, loudness, ceiling."""
    c = CATEGORIES[sd.cat]
    x = np.asarray(x, dtype=float)
    if c["stereo"]:
        x = to_stereo(x)
    elif x.ndim == 2:
        raise ValueError(f"{sd.id}: positional sounds must be mono")
    resp = [F.H("hp", 28.0)]
    if c["lp"]:
        resp.append(F.H("lp", float(c["lp"]), stages=2))
    x = F.apply(x, *resp, circular=sd.loop)
    if not sd.loop:
        x = trim(x, tail_db=sd.tail_db)
        n = x.shape[0]
        x = fade(x, 0.0005, min(0.03, 0.2 * n / SR))
    target = sd.lufs if sd.lufs is not None else c["lufs"]
    integrated = c["integrated"] or sd.loop
    measure = loudness_integrated if integrated else loudness_short
    ceil = float(db2lin(c["peak"]))
    g = float(db2lin(target - measure(x)))
    if peak(x) * g <= ceil:
        return x * g
    # sustained tonal material must not be audibly distorted; short tonal pops are percussive
    max_clip = min(c["clip"], 2.0) if (sd.tonal and x.shape[0] > 0.4 * SR) else c["clip"]
    if max_clip <= 0 or sd.loop:
        # sustained material: transparent look-ahead limiting of up to 4 dB, the rest is turned down
        over = float(lin2db(peak(x) * g / ceil))
        y = limiter(x * g * float(db2lin(-max(0.0, over - 4.0))), c["peak"])
        return y if sd.loop else fade(y, 0.0003, 0.002)
    # percussive material: tanh soft clip. Peaks are rounded off (the "fat" sound of a mastered
    # hit) while everything below the ceiling passes almost unchanged. Drive is capped per
    # category; a file that is still more than 1.5 dB short gets 3 dB more, so the variations
    # of one sound stay equally loud.
    g0 = g
    for limit in (max_clip, max_clip + 3.0):
        g = g0
        for _ in range(5):
            over = float(lin2db(peak(x) * g / ceil))
            if over > limit:
                g *= float(db2lin(limit - over))
            y = ceil * np.tanh(x * g / ceil)
            short = target - measure(y)
            room = limit - float(lin2db(peak(x) * g / ceil))
            if short < 0.2 or room < 0.2:
                break
            g *= float(db2lin(min(short, room)))
        if target - measure(ceil * np.tanh(x * g / ceil)) < 1.5 or max_clip <= 2.0:
            break
    y = ceil * 0.97 * np.tanh(x * g / (ceil * 0.97))
    # clipping an asymmetric transient leaves a small offset: remove it again
    y = F.apply(y, F.H("hp", 28.0))[: y.shape[0]]
    if peak(y) > ceil:  # the high-pass shifts phases and can lift a peak by a fraction of a dB
        y *= ceil / peak(y)
    return fade(y, 0.0003, 0.003)


def render(sid, v):
    sd = SOUNDS[sid]
    rng = rng_for(sid, v)
    return finalize(sd.fn(rng, v), sd)
