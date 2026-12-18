"""Highmark Kingdom units: wood, steel, leather, cloth; horns and bells for the tonal parts.

Sonic identity: dry, material, human-made. No voices except the monks' low chant."""
import numpy as np

from lwsynth import *  # noqa: F401,F403
from .common import V, space, soften, scale, HIGHMARK_NOTES
from .combat import _bow, siege_release


def step(rng, weight=1.0):
    """Boot on packed earth."""
    m = Mix()
    m.add(E(noise_hit(rng, 0.07, 200, 2500 / weight, 0.015, attack=0.002, color="pink")))
    m.add(E(thump(V(rng, 130, 0.1) / weight, 75 / weight, 0.06, 0.015)), db=-4)
    return m.out()


def hoof(rng):
    """Hoof on turf: hollow knock with a soft earthy thud."""
    m = Mix()
    m.add(E(strike(rng, modes_hollow(rng, V(rng, 260, 0.12), 0.05), 0.1, 0.7, 0.5)))
    m.add(E(thump(V(rng, 120, 0.1), 60, 0.08, 0.02)), db=-2)
    m.add(E(noise_hit(rng, 0.05, 400, 2200, 0.012, color="pink")), db=-5)
    return m.out()


def jingle(rng, dur, count, f_lo=1200.0, f_hi=3500.0):
    """Mail, buckles and plates rattling."""
    return debris(rng, dur, count, "metal", f_lo, f_hi, power=1.2, t60=0.05)


def body_fall(rng, weight=1.0):
    m = Mix()
    m.add(E(thump(V(rng, 150, 0.1) / weight, 60 / weight, 0.16, 0.03, drive=1.6)))
    m.add(E(noise_hit(rng, 0.12, 250, 1600, 0.03, attack=0.003, color="pink")), db=-1)
    m.add(E(cloth(rng, 0.2, 300, 3000, 0.2)), db=-6)
    return m.out()


# ----------------------------------------------------------------------------
# Militia
# ----------------------------------------------------------------------------
@sound("militia_attack", "combat_attack", 4, trigger="AttackStarted, unit militia",
       desc="Spear thrust: quick rising rush of air, leather creak, shield strap knock")
def militia_attack(rng, v):
    m = Mix()
    m.add(E(whoosh(rng, V(rng, 0.16, 0.12), V(rng, 500, 0.2), V(rng, 2400, 0.15), 3.5, 0.7, air=0.1)))
    m.add(E(cloth(rng, 0.14, 300, 2500, 0.3)), db=-6)
    m.add(E(strike(rng, modes_wood(rng, V(rng, 420, 0.2), 4, 0.04), 0.1, 0.5, 0.5)), at=V(rng, 0.09, 0.2), db=-9)
    return space(soften(m.out()), rng, 0.05, 0.2)


@sound("militia_death", "unit_death", 3, trigger="UnitDied, unit militia",
       desc="Body falls, shield drops and wobbles to rest, a buckle rings")
def militia_death(rng, v):
    m = Mix()
    m.add(body_fall(rng))
    at = V(rng, 0.13, 0.2)
    gap = V(rng, 0.085, 0.15)
    f0 = V(rng, 230, 0.12)
    for i in range(4):  # shield rocking on its rim: knocks getting closer and quieter
        m.add(E(strike(rng, modes_wood(rng, f0 * (1 + 0.04 * i), 6, 0.08, tilt=0.4), 0.2, 0.4, 0.4)), at=at, db=-2 - 3.5 * i)
        at += gap
        gap *= 0.72
    m.add(E(jingle(rng, 0.2, 3)), at=0.1, db=-9)
    return space(soften(m.out()), rng, 0.08, 0.3)


@sound("militia_spawn", "unit_spawn", 2, trigger="UnitSpawned, unit militia",
       desc="Two boot steps and gear settling")
def militia_spawn(rng, v):
    m = Mix()
    m.add(step(rng))
    m.add(step(rng), at=V(rng, 0.17, 0.1), db=-2)
    m.add(E(jingle(rng, 0.25, 4)), at=0.02, db=-8)
    m.add(E(strike(rng, modes_wood(rng, V(rng, 300, 0.1), 5, 0.06), 0.15, 0.6, 0.4)), at=0.19, db=-5)
    m.add(E(cloth(rng, 0.3, 300, 2500, 0.4)), db=-7)
    return space(soften(m.out()), rng, 0.06, 0.25)


# ----------------------------------------------------------------------------
# Longbowman
# ----------------------------------------------------------------------------
@sound("longbowman_attack", "combat_attack", 5, trigger="ProjectileFired / AttackStarted, unit longbowman",
       desc="Longbow: deeper twang than the generic bow, longer arrow hiss")
def longbowman_attack(rng, v):
    return space(soften(_bow(rng, V(rng, 98, 0.09), slap_db=-8.0, whoosh_db=-7.0, t60=0.26)), rng, 0.06, 0.25)


@sound("longbowman_death", "unit_death", 3, trigger="UnitDied, unit longbowman",
       desc="Soft fall and the bow clattering on the ground")
def longbowman_death(rng, v):
    m = Mix()
    m.add(body_fall(rng, 0.9))
    at = V(rng, 0.15, 0.2)
    f0 = V(rng, 520, 0.15)
    for i, g in enumerate((0.0, -4.0, -9.0)):  # light stave bouncing
        m.add(E(strike(rng, modes_wood(rng, f0 * rng.uniform(0.9, 1.15), 5, 0.05, tilt=0.3), 0.15, 0.3, 0.4)), at=at, db=g - 3)
        at += V(rng, 0.07, 0.3) * (0.8 ** i)
    m.add(E(ks_pluck(rng, V(rng, 140, 0.1), 0.25, 0.3, 0.12)), at=0.16, db=-10)
    return space(soften(m.out()), rng, 0.08, 0.3)


@sound("longbowman_spawn", "unit_spawn", 2, trigger="UnitSpawned, unit longbowman",
       desc="Arrows rattle in the quiver, a test pluck of the string")
def longbowman_spawn(rng, v):
    m = Mix()
    m.add(E(debris(rng, 0.28, 7, "wood", 1000, 2600, power=1.0)), db=-2)
    m.add(E(ks_pluck(rng, V(rng, 130, 0.08), 0.35, 0.35, 0.2)), at=0.16)
    m.add(E(cloth(rng, 0.3, 300, 2500, 0.3)), db=-6)
    m.add(step(rng), at=0.02, db=-6)
    return space(soften(m.out()), rng, 0.06, 0.25)


# ----------------------------------------------------------------------------
# Knight
# ----------------------------------------------------------------------------
def _shing(rng, dur, f0=1900.0):
    """Blade singing through the air: a noise sweep exciting a few high plate modes."""
    n = n_of(dur)
    exc = whoosh(rng, dur, 800, 3000, 2.0, 0.5, air=0.0)
    return excite(rng, modes_plate(rng, f0, 5, 7000, 0.12, alpha=0.3, tilt=0.2), exc, dur)[:n]


@sound("knight_attack", "combat_attack", 4, trigger="AttackStarted, unit knight",
       desc="Heavy sword swing from horseback: low rush, blade sings, armour shifts")
def knight_attack(rng, v):
    dur = V(rng, 0.27, 0.1)
    m = Mix()
    m.add(E(whoosh(rng, dur, V(rng, 220, 0.2), V(rng, 380, 0.2), 3.0, 0.6, f_mid=V(rng, 1250, 0.15), air=0.08)))
    m.add(E(_shing(rng, dur, V(rng, 1900, 0.15))), db=-9)
    m.add(E(jingle(rng, 0.2, 4, 900, 2600)), at=0.03, db=-9)
    m.add(E(cloth(rng, 0.2, 200, 1800, 0.4)), db=-7)
    return space(soften(m.out()), rng, 0.06, 0.25)


@sound("knight_charge", "ability", 3, trigger="AbilityTriggered charge (Knight starts its first attack run)",
       desc="Quickening hoofbeats, armour ringing, a swell of air")
def knight_charge(rng, v):
    m = Mix()
    at = 0.0
    gap = V(rng, 0.13, 0.08)
    for i in range(4):
        m.add(hoof(rng), at=at, db=-5 + 1.6 * i)
        m.add(hoof(rng), at=at + 0.035, db=-9 + 1.6 * i)
        m.add(E(jingle(rng, 0.1, 3, 900, 2800)), at=at + 0.01, db=-13 + i)
        at += gap
        gap *= 0.84
    m.add(E(whoosh(rng, at + 0.1, 250, 1500, 2.0, 0.9, air=0.1, power=2.0)), db=-3)
    return space(soften(m.out()), rng, 0.08, 0.3)


@sound("knight_death", "unit_death", 3, trigger="UnitDied, unit knight",
       desc="Heavy fall in full plate: crash, clatter of pieces, low thud")
def knight_death(rng, v):
    m = Mix()
    m.add(body_fall(rng, 1.3))
    m.add(E(strike(rng, modes_plate(rng, V(rng, 420, 0.12), 20, 6500, 0.35, alpha=0.5, tilt=0.0), 0.7, 0.2, 0.3)), at=0.02, db=1)
    m.add(E(debris(rng, 0.45, 12, "metal", 700, 2800, power=1.6, t60=0.09)), at=0.06, db=-3)
    m.add(hoof(rng), at=V(rng, 0.22, 0.2), db=-7)
    return space(soften(m.out(), -4.0), rng, 0.10, 0.4)


@sound("knight_spawn", "unit_spawn", 2, trigger="UnitSpawned, unit knight",
       desc="Horse snorts and stamps, harness jingles")
def knight_spawn(rng, v):
    m = Mix()
    # snort: breath noise through a nose-like resonance with lip flutter
    n = n_of(V(rng, 0.3, 0.1))
    t = t_of(n)
    flut = 0.55 + 0.45 * np.sin(TAU * V(rng, 27, 0.1) * t + 1.0)
    sn = F.apply(noise(rng, n, "pink"), F.H("bp", 520, 1.4), F.H("peak", 1500, 1.5, 6.0), F.H("lp", 3500))[:n]
    m.add(E(sn * flut * env_hann(n, 0.25, 1.2)), db=-3)
    m.add(hoof(rng), at=0.26)
    m.add(hoof(rng), at=0.26 + V(rng, 0.14, 0.15), db=-3)
    m.add(E(jingle(rng, 0.4, 7, 1100, 3000)), at=0.05, db=-7)
    return space(soften(m.out()), rng, 0.07, 0.3)


# ----------------------------------------------------------------------------
# Monk (tonal: D / A)
# ----------------------------------------------------------------------------
@sound("monk_attack", "combat_attack", 4, tonal=True, trigger="ProjectileFired / AttackStarted, unit monk",
       desc="A small hand bell struck once with a soft breath of air: the monk's rebuke")
def monk_attack(rng, v):
    f = [note("A5"), note("D6"), note("B5"), note("E6")][v % 4]
    m = Mix()
    m.add(E(bell(rng, f, 0.45, 0.3, 0.5, 0.8)))
    m.add(E(whoosh(rng, 0.28, 500, 2600, 2.5, 0.35, air=0.1)), db=-5)
    m.add(E(glow(rng, f / 2, 0.3, 0.03, 0.2, 0.3, 0.3)), db=-7)
    return reverb(soften(m.out()), rng, 0.15, 0.5, 0.004, 0.6)


@sound("monk_heal", "ability", 4, tonal=True, trigger="Heal, healer unit monk",
       desc="Chant: two low voices on an open fifth, a soft bell on top")
def monk_heal(rng, v):
    roots = [("D3", "A3", "A5"), ("D3", "A3", "D6"), ("A2", "E3", "A5"), ("D3", "G3", "D6")]
    a, b, c = [note(s) for s in roots[v % 4]]
    dur = 0.85
    m = Mix()
    m.add(E(voice(rng, a, dur, "bo", "ba", tract=0.95, breath=0.25, voices=2, attack=0.09, release=0.3, vib_depth=0.004, tilt=1.1)))
    m.add(E(voice(rng, b, dur, "to", "tu", tract=0.97, breath=0.25, voices=2, attack=0.14, release=0.3, vib_depth=0.004, tilt=1.1)), db=-3)
    m.add(E(bell(rng, c, 0.8, 0.6, 0.9, 0.7)), at=0.08, db=-6)
    m.add(E(glow(rng, a * 2, dur, 0.2, 0.3, 0.3, 0.3)), db=-10)
    return reverb(m.out(), rng, 0.3, 1.1, 0.01, 0.5)


@sound("monk_death", "unit_death", 3, tonal=True, trigger="UnitDied, unit monk",
       desc="Robes fold, prayer beads scatter, the hand bell rolls away muted")
def monk_death(rng, v):
    m = Mix()
    m.add(body_fall(rng, 0.85))
    m.add(E(debris(rng, 0.35, 10, "wood", 1400, 3200, power=1.3, t60=0.02)), at=0.1, db=-5)
    f = [note("A5"), note("D6"), note("B5")][v % 3]
    for i, at in enumerate((0.12, 0.25, 0.34)):  # muted bell bouncing
        m.add(E(bell(rng, f * (1 - 0.004 * i), 0.2, 0.09, 0.6, 0.7)), at=V(rng, at, 0.1), db=-4 - 4 * i)
    return space(soften(m.out()), rng, 0.10, 0.4)


@sound("monk_spawn", "unit_spawn", 2, tonal=True, trigger="UnitSpawned, unit monk",
       desc="One ring of the hand bell and the rustle of robes")
def monk_spawn(rng, v):
    f = [note("D6"), note("A5")][v % 2]
    m = Mix()
    m.add(E(bell(rng, f, 0.7, 0.5, 0.6, 0.8)), at=0.05)
    m.add(E(cloth(rng, 0.35, 250, 2500, 0.4)), db=-4)
    m.add(step(rng, 0.9), at=0.03, db=-7)
    return reverb(m.out(), rng, 0.14, 0.6, 0.004, 0.6)


# ----------------------------------------------------------------------------
# Trebuchet
# ----------------------------------------------------------------------------
@sound("trebuchet_attack", "heavy", 3, trigger="ProjectileFired / AttackStarted, unit trebuchet",
       desc="Bigger, slower siege release: rope groan, long arm swoosh, beam slam, frame rattle")
def trebuchet_attack(rng, v):
    m = Mix()
    m.add(siege_release(rng, 1.3))
    m.add(E(creak(rng, 0.3, 70, 25, res=(180, 330, 560, 900), t60=0.035)), at=0.42, db=-10)
    return reverb(m.out(), rng, 0.14, 0.6, 0.004, 0.7)


@sound("trebuchet_death", "heavy", 2, trigger="UnitDied, unit trebuchet",
       desc="The frame cracks and collapses in a pile of timber")
def trebuchet_death(rng, v):
    m = Mix()
    m.add(E(strike(rng, modes_wood(rng, V(rng, 150, 0.1), 8, 0.14, tilt=0.3), 0.4, 0.3, 0.6)))
    m.add(E(noise_hit(rng, 0.05, 700, 4000, 0.008)), db=-6)
    m.add(E(creak(rng, 0.5, 80, 22, res=(160, 300, 520, 860, 1300), t60=0.035)), at=0.05, db=-4)
    m.add(E(debris(rng, 0.9, 22, "wood", 180, 900, power=1.4, t60=0.07)), at=0.15, db=1)
    m.add(E(thump(80, 40, 0.3, 0.05, drive=1.8)), at=V(rng, 0.45, 0.1), db=-2)
    m.add(E(noise_hit(rng, 0.5, 200, 1800, 0.12, attack=0.01, color="pink")), at=0.45, db=-7)
    return reverb(m.out(), rng, 0.16, 0.7, 0.004, 0.7)


@sound("trebuchet_spawn", "unit_spawn", 2, trigger="UnitSpawned, unit trebuchet",
       desc="Heavy wheels roll out over planks, the frame creaks")
def trebuchet_spawn(rng, v):
    dur = 0.9
    n = n_of(dur)
    t = t_of(n)
    # wheel rumble: low noise with a slow bump rhythm from the spokes/planks
    bumps = 0.5 + 0.5 * np.sin(TAU * V(rng, 7.5, 0.1) * t) ** 4
    rum = F.band(noise(rng, n, "brown"), 60, 500)[:n] * bumps * env_hann(n, 0.4, 0.7)
    m = Mix()
    m.add(E(rum))
    for k in range(6):
        m.add(E(strike(rng, modes_wood(rng, V(rng, 200, 0.2), 5, 0.07), 0.15, 0.7, 0.4)), at=0.08 + k * V(rng, 0.13, 0.1), db=-10)
    m.add(E(creak(rng, 0.45, 28, 60, res=(200, 380, 640, 1000), t60=0.03)), at=0.3, db=-6)
    return space(m.out(), rng, 0.08, 0.35)
