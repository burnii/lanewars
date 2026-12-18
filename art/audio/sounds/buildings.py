"""Buildings and castles: placement, construction, completion, destruction, alarms.

Highmark = timber, stone, hammer, horn and bell. Verdant = seed, growth creaks, leaves,
choir and chimes (D major pentatonic). The rare events here are the 'big' sounds of the game
and are allowed length, low end and reverb that the combat sounds are denied."""
import numpy as np

from lwsynth import *  # noqa: F401,F403
from .common import V, space, soften, scale, VERDANT_NOTES, HIGHMARK_NOTES
from .units_verdant import sing, leaves, above
from .combat import boulder


def hammer_hit(rng, f0=None, hard=0.3):
    """Mallet on a wooden peg/beam: bright knock, short iron 'tk' of the hammer head."""
    f0 = f0 or V(rng, 430, 0.12)
    m = Mix()
    m.add(E(strike(rng, modes_wood(rng, f0, 7, 0.07, tilt=0.3), 0.2, hard, 0.4)))
    m.add(E(strike(rng, modes_hollow(rng, f0 * 0.45, 0.09), 0.2, 0.8, 0.4)), db=-4)
    m.add(E(strike(rng, modes_plate(rng, V(rng, 2100, 0.1), 3, 6000, 0.04, tilt=0.0), 0.08, 0.2, 0.2)), db=-9)
    m.add(E(click(rng, 1.0, 1500, 5000)), db=-10)
    return m.out()


def saw_stroke(rng, dur=0.36, up=True):
    """One stroke of a hand saw: rasping noise, tooth rate rising and falling with the arm."""
    n = n_of(dur)
    t = np.arange(n) / n
    rate = V(rng, 85, 0.1) * (0.5 + np.sin(np.pi * t))  # teeth per second
    teeth = 0.5 + 0.5 * np.sign(np.sin(phase(rate))) * 0.8
    src = noise(rng, n, "white") * teeth
    fc = (1050 if up else 880) * (1.0 + 0.25 * np.sin(np.pi * t))
    x = F.svf(src, fc, 1.6, "bp")
    x = x + 0.12 * F.band(src, 2200, 5000)[:n]
    return norm(x * env_hann(n, 0.45, 0.8))


def rubble(rng, dur, stone=30, wood=14, low=1.0):
    """Collapse bed: falling masonry and timber over a low rumble and a wash of dust."""
    n = n_of(dur)
    m = Mix()
    m.add(E(debris(rng, dur * 0.9, stone, "stone", 300, 3000, power=1.3, t60=0.04)))
    if wood:
        m.add(E(debris(rng, dur * 0.8, wood, "wood", 160, 900, power=1.2, t60=0.08)), at=0.05, db=-1)
    rum = F.band(noise(rng, n, "brown"), 35, 220)[:n] * env_perc(n, 0.03, dur / 3.5)
    m.add(E(rum), db=low)
    dust = F.band(noise(rng, n, "pink"), 300, 3500)[:n] * env_perc(n, 0.08, dur / 3.0)
    m.add(E(dust), db=-6)
    return m.out()


# ----------------------------------------------------------------------------
# placement
# ----------------------------------------------------------------------------
@sound("building_place_highmark", "building", 2, trigger="BuildingPlaced, race highmark",
       desc="Foundation set: a beam and a stone block come down, dust puffs out")
def building_place_highmark(rng, v):
    m = Mix()
    m.add(E(thump(V(rng, 110, 0.1), 50, 0.2, 0.035, drive=1.6)))
    m.add(E(strike(rng, modes_wood(rng, V(rng, 190, 0.1), 7, 0.11, tilt=0.35), 0.3, 0.5, 0.4)), db=-1)
    m.add(E(strike(rng, modes_stone(rng, 18, 400, 3000, 0.05), 0.15, 0.3, 0.6)), at=V(rng, 0.07, 0.2), db=-2)
    m.add(E(noise_hit(rng, 0.3, 300, 3000, 0.07, attack=0.01, color="pink")), at=0.02, db=-7)
    m.add(E(debris(rng, 0.2, 5, "stone", 800, 3000)), at=0.1, db=-10)
    return space(m.out(), rng, 0.12, 0.45)


@sound("building_place_verdant", "building", 2, tonal=True, trigger="BuildingPlaced, race verdant",
       desc="A seed is pressed into soft earth: muffled thump, crumbling soil, a drop of sap and one glow note")
def building_place_verdant(rng, v):
    f = [note("D4"), note("A4")][v % 2]
    m = Mix()
    m.add(E(thump(V(rng, 120, 0.1), 60, 0.15, 0.03, drive=1.2)))
    m.add(E(noise_hit(rng, 0.25, 200, 1800, 0.06, attack=0.005, color="pink")), db=-3)
    m.add(E(drip(rng, V(rng, 450, 0.1), V(rng, 1100, 0.1), 0.08, 0.06)), at=0.09, db=-3)
    m.add(E(glow(rng, f, 0.55, 0.06, 0.35, 0.3, 0.5, 0.25)), at=0.1, db=-1)
    m.add(E(chime(rng, f * 4, 0.4, 0.3, 0.7)), at=0.12, db=-7)
    m.add(E(leaves(rng, 0.35, 180, 2400, 8000)), at=0.05, db=-8)
    return reverb(m.out(), rng, 0.18, 0.7, 0.006, 0.5)


# ----------------------------------------------------------------------------
# construction / growth
# ----------------------------------------------------------------------------
@sound("construction_hammer", "building", 5, lufs=-22.0, pitch=1.0,
       trigger="While a Highmark building is under construction: one hit at random intervals (0.3-0.9 s)",
       desc="Single mallet blow on a wooden peg")
def construction_hammer(rng, v):
    return space(soften(hammer_hit(rng)), rng, 0.10, 0.3)


@sound("construction_saw", "building", 3, lufs=-24.0, pitch=1.0,
       trigger="While a Highmark building is under construction: occasional saw stroke between hammer hits",
       desc="One push-pull of a hand saw through a plank")
def construction_saw(rng, v):
    m = Mix()
    m.add(saw_stroke(rng, V(rng, 0.34, 0.1), True))
    m.add(saw_stroke(rng, V(rng, 0.3, 0.1), False), at=V(rng, 0.37, 0.05), db=-2)
    return space(soften(m.out(), -4.0), rng, 0.08, 0.3)


@sound("construction_loop_highmark", "building_loop", 1, loop=True, lufs=-31.0,
       trigger="Alternative to the one-shots: loop on a Highmark building while it is under construction",
       desc="4 s loop: two carpenters hammering in an uneven rhythm with a saw in between")
def construction_loop_highmark(rng, v):
    L = 4.0
    m = Mix(wrap=L)
    f_a, f_b = V(rng, 410, 0.05), V(rng, 520, 0.05)
    for at, f, g in ((0.0, f_a, 0), (0.42, f_a, -2), (0.84, f_a, -1), (1.15, f_b, -4), (1.52, f_b, -3),
                     (2.9, f_a, -1), (3.2, f_b, -4), (3.34, f_a, -2), (3.72, f_b, -3)):
        m.add(hammer_hit(rng, f * rng.uniform(0.98, 1.02)), at=at + rng.uniform(-0.012, 0.012), db=g)
    m.add(E(saw_stroke(rng, 0.34, True)), at=1.85, db=-5)
    m.add(E(saw_stroke(rng, 0.3, False)), at=2.22, db=-7)
    m.add(E(saw_stroke(rng, 0.32, True)), at=2.55, db=-6)
    x = F.peakeq(m.out(), 3200.0, -3.0, 0.8, circular=True)
    x = reverb(x, rng, 0.10, 0.3, 0.002, 0.7, circular=True)
    return np.roll(x, n_of(0.05))  # keep the loop point off the first hammer blow


@sound("growth_creak", "building", 4, lufs=-22.0, trigger="While a Verdant sapling building grows: occasional one-shot",
       desc="Young wood stretching: a rising creak, a small pop, leaves")
def growth_creak(rng, v):
    m = Mix()
    m.add(E(creak(rng, V(rng, 0.4, 0.15), V(rng, 40, 0.2), V(rng, 130, 0.2), res=(260, 470, 800, 1300, 2000), t60=0.022)))
    m.add(E(drip(rng, V(rng, 500, 0.2), V(rng, 1200, 0.2), 0.07, 0.05)), at=V(rng, 0.3, 0.2), db=-5)
    m.add(E(leaves(rng, 0.45, 160, 2400, 8000, 0.6)), db=-6)
    return space(m.out(), rng, 0.10, 0.35)


@sound("growth_loop_verdant", "building_loop", 1, loop=True, tonal=True,
       trigger="Alternative to the one-shots: loop on a Verdant building while it is a sapling",
       desc="4 s loop: soft D/A hum with slow shimmer, leaf movement, two quiet creaks and a sap drop")
def growth_loop_verdant(rng, v):
    L = 4.0
    n = n_of(L)
    t = np.arange(n) / n
    m = Mix(wrap=L)
    # drone: partial frequencies are whole numbers of cycles over the loop, so it closes exactly
    drone = np.zeros(n)
    for f, a in ((note("D3"), 1.0), (note("A3"), 0.6), (note("D4"), 0.45), (note("F#4"), 0.2), (note("A4"), 0.15)):
        for det in (0.0, 0.75):
            cyc = round(f * L) + det * 4
            drone += a * np.sin(TAU * cyc * t + rng.uniform(0, TAU))
    drone *= 0.75 + 0.25 * np.sin(TAU * 2 * t + 1.0)
    m.add(E(drone), db=-2)
    shape = 0.5 + 0.5 * np.sin(TAU * 1 * t - 1.0) ** 2
    m.add(E(rustle(rng, L, 160, 2400, 8000, shape=shape, wrap=True)), db=-3)
    m.add(E(creak(rng, 0.45, 38, 95, res=(260, 470, 800, 1300), t60=0.022)), at=0.7, db=-7)
    m.add(E(creak(rng, 0.35, 90, 45, res=(300, 520, 900, 1500), t60=0.02)), at=2.6, db=-9)
    m.add(E(drip(rng, 520, 1250, 0.08, 0.06)), at=1.9, db=-10)
    return reverb(m.out(), rng, 0.15, 0.6, 0.004, 0.6, circular=True)


# ----------------------------------------------------------------------------
# completion
# ----------------------------------------------------------------------------
@sound("building_complete_highmark", "building", 1, tonal=True, lufs=-16.0, trigger="BuildingCompleted, race highmark",
       desc="Last hammer blow, then a short horn call rising a fifth with one bell stroke")
def building_complete_highmark(rng, v):
    m = Mix()
    m.add(hammer_hit(rng, 400), db=-9)
    m.add(hammer_hit(rng, 400), at=0.16, db=-7)
    m.add(E(horn(rng, note("D3"), 0.32, 0.04, 0.08, 0.72, players=2)), at=0.3, db=1)
    m.add(E(horn(rng, note("A3"), 0.75, 0.05, 0.3, 0.76, players=2)), at=0.6, db=3)
    m.add(E(bell(rng, note("D5"), 1.4, 1.1, 0.9, 0.8)), at=0.62, db=0)
    return reverb(m.out(), rng, 0.22, 1.0, 0.008, 0.55)


@sound("building_complete_verdant", "building", 1, tonal=True, lufs=-16.0, trigger="BuildingCompleted, race verdant",
       desc="The sapling opens: three voices bloom into a D major chord, chimes run up, leaves unfold")
def building_complete_verdant(rng, v):
    m = Mix()
    for i, (f, vw) in enumerate(((note("D4"), "so"), (note("A4"), "so"), (note("F#5"), "su"))):
        m.add(E(sing(rng, f, f, 1.2 - 0.12 * i, vw, "sa", tract=1.05, breath=0.35, voices=2,
                     attack=0.18, release=0.5)), at=0.12 * i, db=-1.5 * i)
    for i, f in enumerate(above(note("D5"), 5)):
        m.add(E(chime(rng, f * 2, 0.8, 0.6, 0.7)), at=0.3 + 0.075 * i, db=-4)
    m.add(E(leaves(rng, 0.9, 220, 2400, 8000, 0.35)), at=0.05, db=-7)
    m.add(E(creak(rng, 0.3, 50, 140, res=(260, 470, 800, 1300), t60=0.02)), db=-9)
    return reverb(m.out(), rng, 0.28, 1.3, 0.008, 0.45)


@sound("building_mature_verdant", "building", 1, tonal=True, lufs=-17.0,
       trigger="Rootgrowth: a Verdant building matures (3 minutes after placement)",
       desc="Deeper than 'complete': a low hum rises an octave into a chord of bells of sap, wood stretches")
def building_mature_verdant(rng, v):
    m = Mix()
    m.add(E(sing(rng, note("D3"), note("D3"), 1.3, "bu", "bo", tract=0.9, breath=0.3, voices=3, attack=0.3, release=0.5)))
    m.add(E(sing(rng, note("A3"), note("A3"), 1.1, "to", "ta", tract=0.95, breath=0.3, voices=2, attack=0.3, release=0.5)), at=0.2, db=-2)
    m.add(E(creak(rng, 0.6, 25, 90, res=(180, 330, 560, 900, 1400), t60=0.03)), at=0.05, db=-5)
    for i, s in enumerate(("A5", "D6", "F#6")):
        m.add(E(chime(rng, note(s), 1.0, 0.8, 0.8)), at=0.65 + 0.05 * i, db=-3)
    m.add(E(glow(rng, note("D5"), 0.9, 0.3, 0.4, 0.4, 0.5, 0.3)), at=0.5, db=-5)
    m.add(E(leaves(rng, 0.8, 200, 2400, 8000, 0.5)), at=0.3, db=-8)
    return reverb(m.out(), rng, 0.28, 1.4, 0.008, 0.45)


# ----------------------------------------------------------------------------
# destruction
# ----------------------------------------------------------------------------
@sound("building_destroyed_highmark", "building", 3, lufs=-16.0, trigger="BuildingDestroyed, race highmark",
       desc="Walls give way: crack, boom, tumbling stone and timbers, dust")
def building_destroyed_highmark(rng, v):
    m = Mix()
    m.add(E(strike(rng, modes_wood(rng, V(rng, 160, 0.1), 8, 0.13, tilt=0.3), 0.4, 0.3, 0.6)), db=-5)
    m.add(E(thump(V(rng, 80, 0.1), 36, 0.5, 0.07, drive=2.0)), at=0.06, db=0)
    m.add(E(strike(rng, modes_stone(rng, 30, 250, 3500, 0.09), 0.3, 0.3, 0.7)), at=0.06, db=-4)
    m.add(E(rubble(rng, V(rng, 1.2, 0.1), 34, 14)), at=0.08, db=1)
    return reverb(m.out(), rng, 0.18, 0.8, 0.004, 0.7)


@sound("building_destroyed_verdant", "building", 3, tonal=True, lufs=-16.0, trigger="BuildingDestroyed, race verdant",
       desc="The living wood splits and topples, leaves pour down, a voice sighs away")
def building_destroyed_verdant(rng, v):
    f = [note("A3"), note("D4"), note("B3")][v % 3]
    m = Mix()
    m.add(E(strike(rng, modes_wood(rng, V(rng, 130, 0.1), 8, 0.15, tilt=0.25), 0.4, 0.25, 0.7)), db=-5)
    m.add(E(noise_hit(rng, 0.05, 700, 4000, 0.008)), db=-11)
    m.add(E(creak(rng, 0.6, 110, 20, res=(140, 260, 450, 760, 1200), t60=0.04)), at=0.04, db=-1)
    m.add(E(sing(rng, f, f * 2 / 3, 0.9, "so", "su", tract=0.95, breath=0.5, voices=2, attack=0.05, release=0.5)), at=0.08, db=-2)
    at = 0.6
    m.add(E(thump(80, 36, 0.4, 0.06, drive=1.8)), at=at, db=1)
    m.add(E(debris(rng, 0.6, 18, "wood", 200, 1100, power=1.4, t60=0.07)), at=at, db=-1)
    m.add(E(leaves(rng, 1.0, 320, 1900, 7500, 0.2)), at=at - 0.1, db=-4)
    return reverb(m.out(), rng, 0.2, 0.9, 0.004, 0.6)


# ----------------------------------------------------------------------------
# castles
# ----------------------------------------------------------------------------
@sound("castle_hit_highmark", "heavy", 3, trigger="DamageDealt, target highmark_castle (rate-limit to ~2 per second)",
       desc="Something heavy hits thick masonry: dull boom, mortar and chips fall")
def castle_hit_highmark(rng, v):
    return reverb(boulder(rng, 1.15), rng, 0.22, 0.9, 0.004, 0.7)


@sound("castle_hit_verdant", "heavy", 3, trigger="DamageDealt, target verdant_castle (rate-limit to ~2 per second)",
       desc="A blow against the great tree: deep hollow knock, bark splinters, the crown shivers")
def castle_hit_verdant(rng, v):
    m = Mix()
    m.add(E(thump(V(rng, 85, 0.1), 38, 0.45, 0.06, drive=2.0)))
    m.add(E(strike(rng, modes_hollow(rng, V(rng, 105, 0.1), 0.32), 0.6, 1.2, 0.4)), db=-1)
    m.add(E(strike(rng, modes_wood(rng, V(rng, 210, 0.1), 8, 0.13, tilt=0.3), 0.4, 0.35, 0.5)), db=-2)
    m.add(E(debris(rng, 0.4, 12, "wood", 400, 2000, power=1.4)), at=0.03, db=-6)
    m.add(E(leaves(rng, 0.8, 260, 2000, 7000, 0.2)), at=0.06, db=-7)
    return reverb(m.out(), rng, 0.2, 0.9, 0.004, 0.7)


@sound("castle_alarm_highmark", "castle", 1, tonal=True,
       trigger="Own highmark_castle takes damage (first hit, then at most every ~12 s)",
       desc="Alarm bell hammered five times, quickening, over a two-note war horn")
def castle_alarm_highmark(rng, v):
    m = Mix()
    at, gap = 0.0, 0.36
    for i in range(6):
        m.add(E(bell(rng, note("A4"), 1.2, 0.9, 0.5, 1.1)), at=at, db=-1 + 0.5 * i)
        at += gap
        gap *= 0.9
    m.add(E(horn(rng, note("D3"), 0.75, 0.06, 0.1, 0.8, players=3)), at=0.1, db=2)
    m.add(E(horn(rng, note("A3"), 1.25, 0.06, 0.35, 0.84, players=3)), at=0.85, db=3)
    return reverb(m.out(), rng, 0.2, 1.3, 0.01, 0.5)


@sound("castle_alarm_verdant", "castle", 1, tonal=True,
       trigger="Own verdant_castle takes damage (first hit, then at most every ~12 s)",
       desc="The grove cries out: voices rock urgently between A and B over a hollow-log drum roll and a low call")
def castle_alarm_verdant(rng, v):
    m = Mix()
    a, b = note("A4"), note("B4")
    at = 0.0
    for i in range(6):
        f = a if i % 2 == 0 else b
        m.add(E(sing(rng, f, f, 0.3, "sa", "se", tract=1.05, breath=0.3, voices=3, attack=0.03, release=0.12, tilt=1.1)),
              at=at, db=-1 + 0.4 * i)
        m.add(E(strike(rng, modes_hollow(rng, note("D3") * (1.0 if i % 2 == 0 else 1.5), 0.16), 0.3, 0.9, 0.4)), at=at, db=-2)
        m.add(E(strike(rng, modes_hollow(rng, note("D3"), 0.1), 0.2, 0.9, 0.4)), at=at + 0.13, db=-7)
        at += 0.27
    m.add(E(sing(rng, note("D3"), note("D3"), 1.7, "bo", "ba", tract=0.85, breath=0.3, voices=3, attack=0.1, release=0.5, tilt=1.1)), db=1)
    m.add(E(sing(rng, a, note("D5"), 0.9, "sa", tract=1.05, breath=0.3, voices=3, attack=0.05, release=0.5, tilt=1.1)), at=at, db=2)
    return reverb(m.out(), rng, 0.22, 1.3, 0.01, 0.5)


@sound("castle_destroyed_highmark", "castle", 1, tonal=True, tail_db=-62.0,
       trigger="RoundEnded: highmark_castle destroyed (positional, at the castle)",
       desc="The keep comes down: a great crack, long avalanche of stone, the tower bell falls and tolls once, dust")
def castle_destroyed_highmark(rng, v):
    m = Mix()
    m.add(E(strike(rng, modes_stone(rng, 36, 200, 3500, 0.12), 0.4, 0.3, 0.7)), db=-4)
    m.add(E(thump(90, 30, 0.9, 0.1, drive=2.5)), at=0.02, db=2)
    m.add(E(rubble(rng, 2.6, 80, 26, 3.0)), at=0.1, db=4)
    m.add(E(thump(70, 28, 0.8, 0.09, drive=2.5)), at=0.95, db=3)
    m.add(E(rubble(rng, 1.8, 50, 14, 2.0)), at=1.0, db=2)
    # the bell: struck as it falls, its pitch sagging, then a dull final clank
    b = bell(rng, note("D4"), 2.6, 2.2, 0.8, 0.9)
    b = varispeed(b, 1.0 - 0.06 * np.clip(t_of(len(b)) / 1.5, 0, 1) ** 2)
    m.add(E(b), at=1.25, db=3)
    m.add(E(bell(rng, note("D4") * 0.94, 0.5, 0.18, 0.6, 0.7)), at=2.7, db=-2)
    m.add(E(thump(75, 32, 0.6, 0.08, drive=2.2)), at=2.7, db=2)
    m.add(E(rubble(rng, 1.3, 30, 8, 0.0)), at=2.72, db=-1)
    return reverb(m.out(), rng, 0.25, 1.8, 0.01, 0.6)


@sound("castle_destroyed_verdant", "castle", 1, tonal=True, tail_db=-62.0,
       trigger="RoundEnded: verdant_castle destroyed (positional, at the castle)",
       desc="The heart-tree dies: a rending crack, a long falling groan, the choir sinking from a chord to one low "
            "note, the crash, and leaves raining down")
def castle_destroyed_verdant(rng, v):
    m = Mix()
    m.add(E(strike(rng, modes_wood(rng, 95, 8, 0.25, tilt=0.15), 0.6, 0.2, 0.8)))
    m.add(E(noise_hit(rng, 0.08, 500, 4000, 0.012)), db=-4)
    m.add(E(creak(rng, 1.7, 120, 11, res=(90, 170, 300, 520, 850, 1350), t60=0.06)), at=0.06, db=7)
    for i, (s0, s1, vw) in enumerate((("D3", "D2", "bo"), ("A3", "D3", "to"), ("F#4", "A3", "so"), ("D5", "F#4", "sa"))):
        f0, f1 = note(s0), note(s1)
        m.add(E(sing(rng, f0, f1, 2.6, vw, "bu" if i == 0 else "su", tract=0.85 + 0.07 * i, breath=0.4, voices=3,
                     attack=0.1, release=1.2)), at=0.12, db=6 - 1.0 * i)
    m.add(E(whoosh(rng, 0.9, 150, 800, 1.4, 0.88, air=0.2, power=2.0)), at=1.15, db=-1)
    at = 2.0
    m.add(E(thump(66, 26, 1.0, 0.1, drive=2.6)), at=at, db=5)
    m.add(E(strike(rng, modes_hollow(rng, 78, 0.5), 0.8, 1.5, 0.4)), at=at, db=3)
    m.add(E(debris(rng, 1.4, 46, "wood", 160, 1100, power=1.5, t60=0.09)), at=at + 0.03, db=3)
    n = n_of(1.4)
    m.add(E(F.band(noise(rng, n, "brown"), 35, 220)[:n] * env_perc(n, 0.02, 0.4)), at=at, db=2)
    m.add(E(leaves(rng, 2.2, 380, 1800, 7500, 0.12)), at=at - 0.1, db=-1)
    return reverb(m.out(), rng, 0.25, 1.9, 0.01, 0.6)
