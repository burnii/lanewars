"""Helpers shared by the recipe modules: variation, space, the two races' note sets."""
import numpy as np

from lwsynth import F, reverb, note, n_of, t_of, env_perc, TAU

# One key for the whole game: D. The Verdant Choir sings D major pentatonic; Highmark horns and
# bells use the "open" set without a third, so both races can sound at once without clashing.
VERDANT_NOTES = ("D", "E", "F#", "A", "B")
HIGHMARK_NOTES = ("D", "E", "G", "A", "B")


def scale(names, lo, hi):
    """All notes of the set between octaves lo..hi (inclusive), ascending, in Hz."""
    out = [note(f"{nm}{o}") for o in range(lo, hi + 1) for nm in names]
    return sorted(out)


def V(rng, x, pct=0.08):
    """x varied by +-pct."""
    return x * rng.uniform(1.0 - pct, 1.0 + pct)


def space(x, rng, mix=0.10, rt=0.3, damp=0.7):
    """A little outdoor slap/room so dry synthesis sits in a world. Mono in, mono out."""
    return reverb(x, rng, mix, rt, 0.002, damp)


def soften(x, db=-3.0, fc=3200.0, q=0.8):
    """Dip the high-mids: keeps stacks of the same sound from turning harsh."""
    return F.peakeq(x, fc, db, q)[: len(x)]


def quiver(rng, f=175.0, flutter=38.0, dur=0.14, tau=0.03):
    """Arrow shaft vibrating after it sticks: damped low tone with a fast flutter."""
    n = n_of(dur)
    t = t_of(n)
    return np.sin(TAU * f * t) * (0.6 + 0.4 * np.sin(TAU * flutter * t)) * env_perc(n, 0.004, tau)
