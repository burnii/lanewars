"""Economy, interface and round/match stingers. Stereo, non-positional.

The interface is 'wooden and warm': knocks, coins, soft chimes in D. Stingers use both
races' voices (horns + bells, choir + chimes) so they fit whoever is playing."""
import numpy as np

from lwsynth import *  # noqa: F401,F403
from .common import V, soften, scale, VERDANT_NOTES, HIGHMARK_NOTES
from .units_verdant import sing
from .buildings import hammer_hit


def st(x, rng, mix=0.12, rt=0.4, width=0.18, damp=0.6):
    """Mono dry signal -> stereo with a little width and a stereo room."""
    return reverb(widen(x, rng, width), rng, mix, rt, 0.004, damp, stereo=True)


def tok(rng, f0=520.0, t60=0.05, hard=0.5):
    """The interface's basic wooden knock."""
    m = Mix()
    m.add(E(strike(rng, modes_hollow(rng, f0, t60), 0.15, hard, 0.3)))
    m.add(E(strike(rng, modes_wood(rng, f0 * 2.0, 4, t60 * 0.7, tilt=0.5), 0.1, hard * 0.7, 0.3)), db=-5)
    return m.out()


def coins(rng, count, dur, f_lo=2400.0, f_hi=3600.0):
    """A few coins landing on each other."""
    m = Mix()
    for i in range(count):
        at = dur * (i / max(1, count - 1)) ** 1.4 if count > 1 else 0.0
        m.add(E(coin(rng, rng.uniform(f_lo, f_hi), 0.25, rng.uniform(0.09, 0.16))), at=at + rng.uniform(0, 0.012),
              db=rng.uniform(-5, 0))
    return m.out()


# ----------------------------------------------------------------------------
# buttons and placement
# ----------------------------------------------------------------------------
@sound("button_hover", "ui", 1, lufs=-29.0, trigger="UI: pointer enters a button",
       desc="Barely-there wooden tick")
def button_hover(rng, v):
    m = Mix()
    m.add(E(strike(rng, modes_wood(rng, 1150, 3, 0.02, tilt=0.6), 0.05, 0.6, 0.2)))
    m.add(E(sine(note("D6"), n_of(0.03)) * env_perc(n_of(0.03), 0.002, 0.006)), db=-6)
    return st(m.out(), rng, 0.06, 0.2)


@sound("button_click", "ui", 1, trigger="UI: button pressed",
       desc="Soft wooden 'tok' with a little weight")
def button_click(rng, v):
    m = Mix()
    m.add(tok(rng, 500, 0.05))
    m.add(E(thump(170, 95, 0.05, 0.012)), db=-6)
    m.add(E(click(rng, 1.0, 1500, 4500)), db=-12)
    return st(m.out(), rng, 0.08, 0.25)


@sound("panel_open", "ui", 1, lufs=-25.0, trigger="UI: a panel or menu opens",
       desc="Paper/cloth sweep upward and a light knock")
def panel_open(rng, v):
    m = Mix()
    m.add(E(whoosh(rng, 0.16, 500, 2200, 2.5, 0.6, air=0.1)))
    m.add(tok(rng, 700, 0.03), at=0.11, db=-6)
    return st(m.out(), rng, 0.08, 0.25)


@sound("panel_close", "ui", 1, lufs=-25.0, trigger="UI: a panel or menu closes",
       desc="The same sweep downward, lower knock")
def panel_close(rng, v):
    m = Mix()
    m.add(E(whoosh(rng, 0.14, 2000, 450, 2.5, 0.4, air=0.1)))
    m.add(tok(rng, 420, 0.035), at=0.1, db=-5)
    return st(m.out(), rng, 0.08, 0.25)


@sound("placement_snap", "ui", 1, lufs=-28.0, trigger="UI: the building ghost snaps to another grid cell",
       desc="Tiny dry tick")
def placement_snap(rng, v):
    return st(E(strike(rng, modes_wood(rng, 820, 3, 0.022, tilt=0.6), 0.05, 0.6, 0.2)), rng, 0.05, 0.2)


@sound("placement_valid", "ui", 1, trigger="UI: PlaceBuilding command accepted",
       desc="A firm knock and two soft rising chime notes (A-D)")
def placement_valid(rng, v):
    m = Mix()
    m.add(tok(rng, 360, 0.07, 0.6))
    m.add(E(thump(140, 70, 0.08, 0.02)), db=-4)
    m.add(E(chime(rng, note("A5"), 0.4, 0.3, 0.7)), at=0.03, db=-4)
    m.add(E(chime(rng, note("D6"), 0.5, 0.35, 0.7)), at=0.12, db=-3)
    return st(m.out(), rng, 0.14, 0.5)


@sound("placement_invalid", "ui", 1, trigger="UI: PlaceBuilding rejected (blocked cell, out of range)",
       desc="Two dull, low knocks: 'no'")
def placement_invalid(rng, v):
    m = Mix()
    for at, f in ((0.0, 196.0), (0.13, 165.0)):
        m.add(tok(rng, f, 0.06, 1.4), at=at)
        m.add(E(thump(f * 0.8, f * 0.5, 0.07, 0.02)), at=at, db=-3)
        m.add(E(noise_hit(rng, 0.04, 200, 900, 0.01, color="pink")), at=at, db=-7)
    return st(m.out(), rng, 0.08, 0.25)


# ----------------------------------------------------------------------------
# economy
# ----------------------------------------------------------------------------
@sound("gold_tick", "ui", 1, lufs=-25.0, tonal=True, trigger="GoldTick (income arrives, every 10 s)",
       desc="Three coins settle with a faint D-A shimmer; quiet, it plays all match long")
def gold_tick(rng, v):
    m = Mix()
    m.add(E(coins(rng, 3, 0.13)))
    m.add(E(chime(rng, note("D6"), 0.5, 0.4, 0.8)), at=0.02, db=-7)
    m.add(E(chime(rng, note("A6"), 0.5, 0.35, 0.8)), at=0.1, db=-9)
    return st(soften(m.out(), -3.0, 3500), rng, 0.14, 0.5)


@sound("coin_bounty", "economy", 4, trigger="Bounty (kill reward), positional at the dead unit",
       desc="One or two small coins flipping out")
def coin_bounty(rng, v):
    m = Mix()
    m.add(E(coins(rng, int(rng.integers(1, 3)), 0.07, 2600, 3800)))
    m.add(E(thump(260, 180, 0.03, 0.008)), db=-10)
    return reverb(soften(m.out(), -3.0, 3500), rng, 0.08, 0.3, 0.002, 0.6)


@sound("purchase", "ui", 1, tonal=True, trigger="Gold spent: building bought or upgrade started",
       desc="A handful of coins counted out and a bright confirming ping")
def purchase(rng, v):
    m = Mix()
    m.add(E(coins(rng, 6, 0.26)))
    m.add(E(tok(rng, 300, 0.06)), db=-7)
    m.add(E(chime(rng, note("D6"), 0.6, 0.45, 0.6)), at=0.27, db=-2)
    m.add(E(chime(rng, note("A6"), 0.6, 0.4, 0.6)), at=0.3, db=-6)
    return st(soften(m.out(), -3.0, 3500), rng, 0.15, 0.6)


@sound("not_enough_gold", "ui", 1, trigger="UI: purchase refused, not enough gold or special resource",
       desc="An empty purse: two muted metal clunks falling in pitch, and a cloth pat")
def not_enough_gold(rng, v):
    m = Mix()
    for at, f in ((0.0, 330.0), (0.12, 277.0)):
        m.add(E(strike(rng, modes_plate(rng, f, 6, 3500, 0.06, alpha=0.8, tilt=0.6), 0.15, 0.9, 0.3)), at=at)
        m.add(E(thump(f * 0.5, f * 0.33, 0.06, 0.015)), at=at, db=-5)
    m.add(E(cloth(rng, 0.14, 250, 1800, 0.3)), at=0.02, db=-6)
    return st(m.out(), rng, 0.08, 0.25)


@sound("stone_produced", "ui", 1, trigger="ResourceProduced stone (Quarry)",
       desc="Chisel tick, a block knocked loose, it lands")
def stone_produced(rng, v):
    m = Mix()
    m.add(E(strike(rng, modes_plate(rng, 2600, 3, 6500, 0.05, tilt=0.0), 0.1, 0.2, 0.2)), db=-5)
    m.add(E(strike(rng, modes_stone(rng, 16, 700, 4000, 0.04), 0.12, 0.25, 0.6)), at=0.005)
    m.add(E(strike(rng, modes_stone(rng, 20, 350, 2500, 0.06), 0.18, 0.4, 0.6)), at=0.17, db=1)
    m.add(E(thump(120, 60, 0.12, 0.025, drive=1.5)), at=0.17, db=-1)
    m.add(E(debris(rng, 0.18, 5, "stone", 900, 3200)), at=0.2, db=-8)
    return st(soften(m.out()), rng, 0.12, 0.4)


@sound("sap_produced", "ui", 1, tonal=True, trigger="ResourceProduced sap (mature Verdant building drips)",
       desc="Two fat drops of sap and a soft F#-A glow")
def sap_produced(rng, v):
    m = Mix()
    m.add(E(drip(rng, 380, 950, 0.1, 0.08)))
    m.add(E(drip(rng, 520, 1400, 0.09, 0.07)), at=0.13, db=-1)
    m.add(E(glow(rng, note("F#5"), 0.5, 0.04, 0.3, 0.35, 0.5)), at=0.05, db=-4)
    m.add(E(chime(rng, note("A5"), 0.5, 0.4, 0.8)), at=0.16, db=-4)
    return st(m.out(), rng, 0.18, 0.7)


@sound("bread_connected", "ui", 1, tonal=True, trigger="Bread chain completed (Farm-Mill-Bakery connected); optional",
       desc="Grain pours, the mill turns once, three warm plucked notes rise")
def bread_connected(rng, v):
    n = n_of(0.5)
    m = Mix()
    grain = F.band(noise(rng, n, "white"), 1800, 6000)[:n] * env_hann(n, 0.3, 1.2) * smooth_random(rng, n, 30, lo=0.5, hi=1.0)
    m.add(E(grain), db=-8)
    m.add(E(creak(rng, 0.35, 35, 60, res=(240, 430, 720, 1150), t60=0.025)), at=0.05, db=-7)
    for i, s in enumerate(("D4", "G4", "B4")):
        m.add(E(pluck(rng, note(s), 0.9, 0.5, 0.9)), at=0.2 + 0.11 * i, db=-1)
    return st(m.out(), rng, 0.16, 0.6)


@sound("upgrade_complete", "ui", 1, tonal=True, trigger="Upgrade finished",
       desc="Anvil ding, four chimes climbing D-A-D-A, a sparkle on top")
def upgrade_complete(rng, v):
    m = Mix()
    m.add(E(strike(rng, modes_plate(rng, 1480, 6, 7000, 0.35, alpha=0.3, tilt=0.2), 0.5, 0.2, 0.2)), db=-3)
    m.add(tok(rng, 300, 0.07), db=-4)
    for i, s in enumerate(("D5", "A5", "D6", "A6")):
        m.add(E(chime(rng, note(s), 0.9, 0.6, 0.7)), at=0.08 + 0.085 * i, db=-1)
    m.add(E(sparkle(rng, [note("D7"), note("E7"), note("A7")], 0.35, 6, 0.1)), at=0.4, db=-9)
    m.add(E(glow(rng, note("D4"), 0.8, 0.1, 0.4, 0.3, 0.5, 0.3)), at=0.05, db=-6)
    return st(m.out(), rng, 0.2, 0.9)


@sound("countdown_tick", "ui", 1, lufs=-23.0, trigger="UI: pre-round countdown, once per second",
       desc="Wood block tick")
def countdown_tick(rng, v):
    m = Mix()
    m.add(tok(rng, 880, 0.04, 0.4))
    m.add(E(click(rng, 0.8, 2000, 5000)), db=-12)
    return st(m.out(), rng, 0.10, 0.3)


# ----------------------------------------------------------------------------
# stingers
# ----------------------------------------------------------------------------
def _hall(m, rng, mix=0.25, rt=1.8):
    return reverb(m.out(), rng, mix, rt, 0.012, 0.5, stereo=True)


def _horns(m, rng, notes, at, dur, db=0.0, bright=0.6, attack=0.05, release=0.25, spread=0.35):
    """A horn section chord: each note panned a little differently."""
    for i, f in enumerate(notes):
        p = spread * (2 * i / max(1, len(notes) - 1) - 1) if len(notes) > 1 else 0.0
        m.add(P(horn(rng, f, dur, attack, release, bright, players=2)), at=at, db=db - 4.0 - 1.5 * i, pan_pos=p)


@sound("round_start", "stinger", 1, tonal=True, trigger="Round begins",
       desc="Two war-drum beats and a horn call rising a fifth")
def round_start(rng, v):
    m = Mix(stereo=True)
    m.add(E(drum(rng, 62, 0.8, 0.5, 3.0)), at=0.0, db=2, pan_pos=-0.15)
    m.add(E(drum(rng, 62, 0.8, 0.5, 3.0)), at=0.4, db=3, pan_pos=0.15)
    _horns(m, rng, [note("D3")], 0.45, 0.4, 2, bright=0.74, attack=0.04, release=0.08)
    _horns(m, rng, [note("A3"), note("D3")], 0.82, 1.2, 3, bright=0.78, release=0.5)
    m.add(E(drum(rng, 62, 0.9, 0.55, 3.0)), at=0.82, db=3)
    return _hall(m, rng, 0.22, 1.6)


@sound("round_won", "stinger", 1, tonal=True, trigger="RoundEnded, local player won the round",
       desc="Quick rising horn fanfare D-A-D, bells and a bright choir chord")
def round_won(rng, v):
    m = Mix(stereo=True)
    m.add(E(drum(rng, 65, 0.7, 0.45, 3.0)), db=1)
    _horns(m, rng, [note("D3")], 0.0, 0.2, 1, bright=0.78, attack=0.03, release=0.06)
    _horns(m, rng, [note("A3")], 0.19, 0.2, 1.5, bright=0.8, attack=0.03, release=0.06)
    _horns(m, rng, [note("D4"), note("A3"), note("D3")], 0.38, 1.4, 3, bright=0.82, release=0.6)
    m.add(E(drum(rng, 65, 0.9, 0.55, 3.0)), at=0.38, db=3)
    m.add(E(bell(rng, note("D5"), 2.0, 1.6, 0.8, 0.9)), at=0.4, db=0, pan_pos=0.4)
    m.add(E(bell(rng, note("A5"), 1.8, 1.3, 0.8, 0.9)), at=0.6, db=-2, pan_pos=-0.4)
    for i, (s, p) in enumerate((("D4", -0.5), ("A4", 0.5), ("F#5", 0.0))):
        m.add(P(sing(rng, note(s), note(s), 1.3, "sa", tract=1.0, breath=0.3, voices=3, attack=0.12, release=0.6, tilt=1.2)),
              at=0.42, db=-8, pan_pos=p)
    return _hall(m, rng, 0.25, 1.9)


@sound("round_lost", "stinger", 1, tonal=True, trigger="RoundEnded, local player lost the round",
       desc="A muffled drum and horns stepping down A-G-D, one low bell")
def round_lost(rng, v):
    m = Mix(stereo=True)
    m.add(E(drum(rng, 55, 0.9, 0.6, 4.5, skin=0.2)), db=2)
    _horns(m, rng, [note("A3")], 0.05, 0.5, 1, bright=0.42, attack=0.08, release=0.12)
    _horns(m, rng, [note("G3")], 0.52, 0.5, 1, bright=0.4, attack=0.08, release=0.12)
    _horns(m, rng, [note("D3"), note("A2")], 1.0, 1.5, 2, bright=0.38, attack=0.1, release=0.8)
    m.add(E(drum(rng, 55, 0.9, 0.6, 4.5, skin=0.2)), at=1.0, db=2)
    m.add(E(bell(rng, note("D4"), 2.2, 2.0, 1.6, 0.6)), at=1.05, db=-1, pan_pos=0.3)
    return _hall(m, rng, 0.3, 2.2)


@sound("match_won", "stinger", 1, tonal=True, trigger="MatchEnded, local player won the series",
       desc="Victory: drum pick-up, a horn fanfare over D-G-A-D, pealing bells and the choir on the final chord")
def match_won(rng, v):
    m = Mix(stereo=True)
    q = 0.26  # one beat of the fanfare
    for i, at in enumerate((0.0, q * 0.5, q * 0.75)):  # pick-up
        m.add(E(drum(rng, 66, 0.5, 0.35, 2.5)), at=at, db=-2 + i)
    t0 = q
    # melody: D D A | B A D' | (hold)
    mel = [("D4", 0, 0.9), ("D4", 1, 0.5), ("A4", 1.5, 1.4), ("B4", 3, 0.9), ("A4", 4, 0.9), ("D5", 5, 3.2)]
    for s, b, l in mel:
        _horns(m, rng, [note(s)], t0 + b * q, l * q + 0.08, 3, bright=0.84, attack=0.03, release=0.1 if l < 3 else 0.9)
    # harmony underneath: D | G | A | D
    for names, b, l in ((("D3", "A3"), 0, 1.5), (("G3", "D3"), 1.5, 1.5), (("A3", "E3"), 3, 2), (("D3", "A3", "D2"), 5, 3.2)):
        _horns(m, rng, [note(s) for s in names], t0 + b * q, l * q + 0.1, 0, bright=0.7, attack=0.05,
               release=0.12 if b < 5 else 0.9)
    for b in (0, 1.5, 3, 4, 5):
        m.add(E(drum(rng, 62, 0.9, 0.55, 3.0)), at=t0 + b * q, db=2 if b < 5 else 4)
    fin = t0 + 5 * q
    for i, (s, p) in enumerate((("D5", 0.5), ("A5", -0.5), ("D6", 0.2), ("F#5", -0.2), ("A5", 0.45))):
        m.add(E(bell(rng, note(s), 2.6, 2.0, 0.7, 0.95)), at=fin + 0.02 + 0.17 * i, db=-1 - i, pan_pos=p)
    for s, p, vw in (("D3", 0.0, "bo"), ("A3", -0.5, "to"), ("D4", 0.5, "sa"), ("F#4", -0.3, "sa"), ("A4", 0.3, "sa")):
        m.add(P(sing(rng, note(s), note(s), 2.3, vw, "sa" if vw != "sa" else None, tract=1.0, breath=0.3, voices=3,
                     attack=0.15, release=1.1, tilt=1.15)), at=fin, db=-8, pan_pos=p)
    return _hall(m, rng, 0.28, 2.3)


@sound("match_lost", "stinger", 1, tonal=True, trigger="MatchEnded, local player lost the series",
       desc="Defeat: slow drum, horns sinking A-G-F-D over a low drone, a bell tolling twice, wind")
def match_lost(rng, v):
    m = Mix(stereo=True)
    q = 0.62
    for i, s in enumerate(("A3", "G3", "F3")):
        _horns(m, rng, [note(s)], i * q, q + 0.05, 1, bright=0.4, attack=0.09, release=0.14)
        m.add(E(drum(rng, 52, 1.0, 0.7, 5.0, skin=0.2)), at=i * q, db=1 - i)
    _horns(m, rng, [note("D3"), note("A2"), note("D2")], 3 * q, 2.8, 2, bright=0.36, attack=0.12, release=1.6)
    m.add(E(drum(rng, 48, 1.2, 0.8, 5.0, skin=0.2)), at=3 * q, db=3)
    m.add(E(bell(rng, note("D4"), 3.0, 2.6, 1.8, 0.55)), at=3 * q + 0.05, db=0, pan_pos=0.3)
    m.add(E(bell(rng, note("D4"), 2.4, 2.2, 1.8, 0.5)), at=3 * q + 1.35, db=-4, pan_pos=0.3)
    m.add(P(sing(rng, note("D3"), note("D3"), 3.4, "bu", tract=0.9, breath=0.45, voices=3, attack=0.5, release=1.6)),
          at=1.0, db=-8, pan_pos=-0.3)
    n = n_of(4.6)
    w = F.lp(wind(rng, 4.6, (300, 700), 1.2, 0.5), 2500)[:n] * env_hann(n, 0.55, 0.8)
    m.add(P(w), db=-16, pan_pos=0.0)
    return _hall(m, rng, 0.32, 2.6)
