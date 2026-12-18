"""Verdant Choir units: singing forest spirits.

Sonic identity: breathy formant voices, creaking wood, leaves, soft chimes and sap drops.
Every pitched element is a note of D major pentatonic (D E F# A B), and every glide lands on
one, so any number of spirits sounding at once make a chord instead of a cluster. These
sounds are flagged tonal: the client must not pitch-randomise them."""
import numpy as np

from lwsynth import *  # noqa: F401,F403
from .common import V, space, soften, scale, VERDANT_NOTES

ALL = scale(VERDANT_NOTES, 1, 8)


def above(f, k, skip=0):
    """The next k scale notes at or above f."""
    return [x for x in ALL if x >= f * 0.99][skip:skip + k]


def sing(rng, f_from, f_to, dur, vowel, vowel2=None, tract=1.0, breath=0.4, voices=1, **kw):
    """A sung gesture gliding from one note to another (or holding one)."""
    n = n_of(dur)
    u = np.clip(np.arange(n) / n * 1.5 - 0.15, 0.0, 1.0)
    u = 0.5 - 0.5 * np.cos(np.pi * u)
    f = f_from * (f_to / f_from) ** u
    kw.setdefault("tilt", 1.15 if tract > 1.2 else 1.4)  # small spirits: brighter, less whistle-like
    return voice(rng, f, dur, vowel, vowel2, tract=tract, breath=breath, voices=voices, **kw)


def leaves(rng, dur, density=200.0, lo=2200.0, hi=8000.0, skew=0.3):
    return rustle(rng, dur, density, lo, hi, shape=env_hann(n_of(dur), skew, 0.8))


# ----------------------------------------------------------------------------
# Thornling: small, quick, high
# ----------------------------------------------------------------------------
@sound("thornling_attack", "combat_attack", 4, tonal=True, trigger="AttackStarted, unit thornling",
       desc="A thin switch through the air, a twig snap and a tiny sung 'ee'")
def thornling_attack(rng, v):
    f = [note("A5"), note("B5"), note("D6"), note("F#5")][v % 4]
    m = Mix()
    m.add(E(whoosh(rng, 0.11, 900, 3200, 4.0, 0.6, air=0.05)))
    m.add(E(strike(rng, modes_wood(rng, V(rng, 900, 0.2), 4, 0.03), 0.08, 0.3, 0.5)), at=0.07, db=-5)
    m.add(E(sing(rng, f * 0.94, f, 0.12, "se", "si", tract=1.3, breath=0.5, attack=0.012, release=0.05)), db=-3)
    m.add(E(leaves(rng, 0.12, 250, 2500)), db=-11)
    return space(soften(m.out()), rng, 0.08, 0.3)


@sound("thornling_thorns", "combat_hit", 4, tonal=True, lufs=-25.0,
       trigger="AbilityTriggered thorns (Thornling returns melee damage)",
       desc="Dry prickle of thorns with one small glassy ping")
def thornling_thorns(rng, v):
    f = [note("F#6"), note("A6"), note("B6"), note("D7")][v % 4]
    m = Mix()
    m.add(E(debris(rng, 0.1, 6, "wood", 1000, 2800, power=1.0, t60=0.02)))
    m.add(E(chime(rng, f, 0.2, 0.12, 0.5)), at=0.02, db=-5)
    m.add(E(noise_hit(rng, 0.03, 1200, 4000, 0.006)), db=-9)
    return space(soften(m.out(), -5.0), rng, 0.10, 0.25)


@sound("thornling_death", "unit_death", 3, tonal=True, trigger="UnitDied, unit thornling",
       desc="Twigs snap, a small voice falls a fifth and fades into leaves")
def thornling_death(rng, v):
    f = [note("A5"), note("F#5"), note("B5")][v % 3]
    m = Mix()
    m.add(E(debris(rng, 0.18, 6, "wood", 700, 2500, power=1.2)))
    m.add(E(sing(rng, f, f * 2 / 3, 0.3, "si", "su", tract=1.3, breath=0.6, attack=0.012, release=0.16)), db=-1)
    m.add(E(leaves(rng, 0.3, 220, 2200)), at=0.05, db=-6)
    return space(soften(m.out()), rng, 0.10, 0.4)


@sound("thornling_spawn", "unit_spawn", 2, tonal=True, trigger="UnitSpawned, unit thornling",
       desc="A sprout pops out of the nest with a rising chirp")
def thornling_spawn(rng, v):
    a, b = [(note("D5"), note("A5")), (note("E5"), note("B5"))][v % 2]
    m = Mix()
    m.add(E(drip(rng, V(rng, 420, 0.1), V(rng, 1000, 0.1), 0.07, 0.05)))
    m.add(E(sing(rng, a, b, 0.18, "su", "si", tract=1.3, breath=0.5, attack=0.02, release=0.08)), at=0.04, db=-1)
    m.add(E(leaves(rng, 0.25, 220, 2500)), db=-7)
    return space(m.out(), rng, 0.08, 0.3)


# ----------------------------------------------------------------------------
# Seedcaster: hollow pops and sap
# ----------------------------------------------------------------------------
def pod_pop(rng, f, level_puff=-4.0):
    m = Mix()
    m.add(E(strike(rng, modes_hollow(rng, f, 0.07), 0.15, 0.6, 0.3)))
    m.add(E(drip(rng, f, f * 2, 0.06, 0.05)), db=-5)
    m.add(E(noise_hit(rng, 0.05, 700, 3000, 0.012, attack=0.001)), db=level_puff)
    return m.out()


@sound("seedcaster_attack", "combat_attack", 5, tonal=True, trigger="ProjectileFired / AttackStarted, unit seedcaster",
       desc="A tuned hollow 'pok' as the pod fires, a puff of air, the seed whistling off")
def seedcaster_attack(rng, v):
    f = [note("D5"), note("E5"), note("F#5"), note("A5"), note("B4")][v % 5]
    m = Mix()
    m.add(pod_pop(rng, f))
    m.add(E(whoosh(rng, 0.12, 1200, 3000, 3.0, 0.2, air=0.05)), at=0.01, db=-8)
    return space(soften(m.out()), rng, 0.07, 0.25)


@sound("seedcaster_impact", "combat_hit", 4, trigger="ProjectileHit, seedcaster seed (small splash)",
       desc="Wet splat, two sap bloops, a puff of pollen and scattering seeds")
def seedcaster_impact(rng, v):
    m = Mix()
    m.add(E(noise_hit(rng, 0.09, 400, 2800, 0.02, attack=0.002, color="pink")))
    for i in range(int(rng.integers(2, 4))):
        m.add(E(drip(rng, V(rng, 500, 0.3), V(rng, 1300, 0.3), 0.07, 0.05)), at=0.01 + rng.uniform(0, 0.08), db=-3)
    m.add(E(noise_hit(rng, 0.14, 2000, 6000, 0.04, attack=0.01)), at=0.01, db=-9)
    m.add(E(debris(rng, 0.12, 5, "wood", 1500, 3500, t60=0.012)), at=0.02, db=-8)
    m.add(E(thump(170, 100, 0.05, 0.012)), db=-7)
    return space(soften(m.out()), rng, 0.07, 0.25)


@sound("seedcaster_death", "unit_death", 3, tonal=True, trigger="UnitDied, unit seedcaster",
       desc="The pod bursts, a voice sinks a fourth, pollen settles")
def seedcaster_death(rng, v):
    f = [note("D5"), note("E5"), note("A4")][v % 3]
    m = Mix()
    m.add(pod_pop(rng, f / 2, -1.0))
    m.add(E(sing(rng, f, f * 0.75, 0.32, "so", "su", tract=1.15, breath=0.55, attack=0.015, release=0.18)), at=0.02, db=-1)
    m.add(E(noise_hit(rng, 0.3, 1800, 6000, 0.08, attack=0.02)), at=0.03, db=-9)
    m.add(E(leaves(rng, 0.3, 200, 2200)), at=0.06, db=-7)
    return space(soften(m.out()), rng, 0.10, 0.4)


@sound("seedcaster_spawn", "unit_spawn", 2, tonal=True, trigger="UnitSpawned, unit seedcaster",
       desc="Two pods pop open a fifth apart and a short 'oh' answers")
def seedcaster_spawn(rng, v):
    a, b = [(note("D4"), note("A4")), (note("E4"), note("B4"))][v % 2]
    m = Mix()
    m.add(pod_pop(rng, a))
    m.add(pod_pop(rng, b), at=0.1)
    m.add(E(sing(rng, b, b, 0.2, "so", tract=1.15, breath=0.5, attack=0.03, release=0.1)), at=0.12, db=-3)
    m.add(E(leaves(rng, 0.3, 200, 2500)), db=-8)
    return space(m.out(), rng, 0.08, 0.3)


# ----------------------------------------------------------------------------
# Mossback Treant: slow, low, creaking
# ----------------------------------------------------------------------------
@sound("mossback_treant_attack", "combat_attack", 4, tonal=True, trigger="AttackStarted, unit mossback_treant",
       desc="A heavy limb swings: low rush of air, bark creaks, a short bass grunt")
def mossback_treant_attack(rng, v):
    f = [note("D2"), note("A2"), note("E2"), note("D2")][v % 4]
    dur = V(rng, 0.32, 0.08)
    m = Mix()
    m.add(E(whoosh(rng, dur, 140, 240, 2.5, 0.6, f_mid=V(rng, 650, 0.15), air=0.05)))
    m.add(E(creak(rng, 0.22, V(rng, 45, 0.2), V(rng, 110, 0.2), res=(170, 300, 520, 880, 1400), t60=0.03)), db=-2)
    m.add(E(sing(rng, f * 1.06, f, 0.26, "bo", "bu", tract=0.85, breath=0.3, attack=0.03, release=0.12)), db=-4)
    m.add(E(leaves(rng, 0.3, 150, 2200, 7000)), db=-9)
    return space(soften(m.out()), rng, 0.07, 0.3)


@sound("mossback_treant_regen", "ability", 3, tonal=True,
       trigger="AbilityTriggered regeneration (Treant starts healing out of combat)",
       desc="Sap rising: two soft glow notes, a small squeak of growing wood, leaves, a low hum")
def mossback_treant_regen(rng, v):
    a, b = [(note("D4"), note("A4")), (note("F#4"), note("B4")), (note("A3"), note("E4"))][v % 3]
    m = Mix()
    m.add(E(glow(rng, a, 0.8, 0.25, 0.4, 0.3, 0.5, 0.3)))
    m.add(E(glow(rng, b, 0.6, 0.2, 0.3, 0.3, 0.4)), at=0.2, db=-2)
    m.add(E(sing(rng, a / 2, a / 2, 0.75, "bu", tract=0.85, breath=0.5, voices=2, attack=0.2, release=0.3)), db=-3)
    m.add(E(creak(rng, 0.3, 90, 160, res=(400, 700, 1100, 1700), t60=0.015)), at=0.1, db=-8)
    m.add(E(leaves(rng, 0.7, 140, 2500, 8000, 0.5)), db=-7)
    m.add(E(drip(rng, 600, 1500, 0.07, 0.05)), at=V(rng, 0.35, 0.2), db=-8)
    return reverb(m.out(), rng, 0.2, 0.8, 0.006, 0.5)


@sound("mossback_treant_death", "unit_death", 3, tonal=True, trigger="UnitDied, unit mossback_treant",
       desc="The trunk cracks, groans down a fifth and falls in a crash of branches and leaves")
def mossback_treant_death(rng, v):
    f = [note("A2"), note("E2"), note("B2")][v % 3]
    m = Mix()
    m.add(E(strike(rng, modes_wood(rng, V(rng, 140, 0.1), 8, 0.12, tilt=0.3), 0.4, 0.3, 0.6)), db=-6)
    m.add(E(creak(rng, 0.55, 120, 25, res=(150, 280, 480, 800, 1250), t60=0.035)), at=0.03, db=-1)
    m.add(E(sing(rng, f, f * 2 / 3, 0.6, "bo", "bu", tract=0.85, breath=0.4, voices=2, attack=0.04, release=0.3)), at=0.05, db=-3)
    m.add(E(thump(85, 42, 0.3, 0.05, drive=1.6)), at=0.5, db=-1)
    m.add(E(debris(rng, 0.4, 10, "wood", 250, 1200)), at=0.5, db=-4)
    m.add(E(leaves(rng, 0.7, 260, 2000, 7000)), at=0.35, db=-5)
    return space(soften(m.out()), rng, 0.12, 0.5)


@sound("mossback_treant_spawn", "unit_spawn", 2, tonal=True, trigger="UnitSpawned, unit mossback_treant",
       desc="Roots pull free of the earth with a long creak and a low hum")
def mossback_treant_spawn(rng, v):
    f = [note("D2"), note("A2")][v % 2]
    m = Mix()
    m.add(E(creak(rng, 0.5, 30, 85, res=(160, 300, 500, 850), t60=0.035)))
    m.add(E(noise_hit(rng, 0.5, 150, 1500, 0.12, attack=0.05, color="pink")), db=-5)
    m.add(E(debris(rng, 0.4, 8, "stone", 400, 1500)), at=0.1, db=-8)
    m.add(E(sing(rng, f, f, 0.6, "bu", "bo", tract=0.85, breath=0.4, voices=2, attack=0.15, release=0.25)), at=0.12, db=-1)
    m.add(E(leaves(rng, 0.5, 180, 2200, 7000)), at=0.3, db=-7)
    return space(m.out(), rng, 0.10, 0.4)


# ----------------------------------------------------------------------------
# Bloom Oracle: clear soprano, chimes
# ----------------------------------------------------------------------------
@sound("bloom_oracle_attack", "combat_attack", 4, tonal=True, trigger="ProjectileFired / AttackStarted, unit bloom_oracle",
       desc="A short sung 'ah', a petal chime an octave above, a quick rising sparkle")
def bloom_oracle_attack(rng, v):
    f = [note("D5"), note("F#5"), note("A5"), note("E5")][v % 4]
    m = Mix()
    m.add(E(sing(rng, f * 0.97, f, 0.3, "sa", "so", tract=1.08, breath=0.45, attack=0.03, release=0.14)))
    m.add(E(chime(rng, f * 2, 0.3, 0.2, 0.5)), at=0.02, db=-2)
    m.add(E(sparkle(rng, above(f * 2, 4, 1), 0.2, 4, 0.08, rise=True)), at=0.05, db=-5)
    m.add(E(whoosh(rng, 0.25, 1200, 4000, 3.0, 0.4, air=0.1)), db=-8)
    return reverb(soften(m.out()), rng, 0.18, 0.6, 0.004, 0.5)


@sound("bloom_oracle_impact", "combat_hit", 3, tonal=True, trigger="ProjectileHit / DamageDealt, attacker bloom_oracle",
       desc="A puff of petals with a few sparkles")
def bloom_oracle_impact(rng, v):
    f = [note("D5"), note("A5"), note("F#5")][v % 3]
    m = Mix()
    m.add(E(noise_hit(rng, 0.1, 900, 4000, 0.025, attack=0.003, color="pink")))
    m.add(E(sparkle(rng, above(note("D6"), 5), 0.15, 4, 0.09)), db=-2)
    m.add(E(glow(rng, f, 0.2, 0.01, 0.15, 0.3, 0.4)), db=-5)
    m.add(E(thump(180, 110, 0.05, 0.012)), db=-8)
    return reverb(soften(m.out()), rng, 0.15, 0.45, 0.004, 0.5)


@sound("bloom_oracle_heal", "ability", 4, tonal=True, trigger="Heal, healer unit bloom_oracle (every 6 s)",
       desc="Three rising chimes over a breathy three-voice 'oh-ah' and a warm glow")
def bloom_oracle_heal(rng, v):
    arps = [("D5", "F#5", "A5"), ("F#5", "A5", "D6"), ("A4", "D5", "F#5"), ("E5", "A5", "B5")]
    arp = [note(s) for s in arps[v % 4]]
    m = Mix()
    for i, f in enumerate(arp):
        m.add(E(chime(rng, f * 2, 0.9, 0.7, 0.8)), at=0.05 + 0.11 * i, db=-1 + 0.5 * i)
    m.add(E(sing(rng, arp[0], arp[0], 0.9, "so", "sa", tract=1.08, breath=0.4, voices=3, attack=0.15, release=0.4)), db=-1)
    m.add(E(glow(rng, arp[0], 0.9, 0.2, 0.4, 0.3, 0.4, 0.3)), db=-6)
    m.add(E(sparkle(rng, [x * 4 for x in arp], 0.5, 6, 0.1)), at=0.3, db=-9)
    return reverb(m.out(), rng, 0.3, 1.2, 0.008, 0.45)


@sound("bloom_oracle_death", "unit_death", 3, tonal=True, trigger="UnitDied, unit bloom_oracle",
       desc="Three chimes tumble down, a sigh falls a fifth, petals drift")
def bloom_oracle_death(rng, v):
    falls = [("A5", "F#5", "D5"), ("D6", "A5", "F#5"), ("B5", "A5", "E5")]
    fall = [note(s) for s in falls[v % 3]]
    m = Mix()
    for i, f in enumerate(fall):
        m.add(E(chime(rng, f * 2, 0.5, 0.3, 0.6)), at=0.07 * i, db=-2 * i)
    m.add(E(sing(rng, fall[0], fall[0] * 2 / 3, 0.45, "sa", "su", tract=1.08, breath=0.6, attack=0.02, release=0.25)), at=0.03, db=1)
    m.add(E(leaves(rng, 0.4, 160, 2600, 8000)), at=0.1, db=-7)
    return reverb(soften(m.out()), rng, 0.2, 0.7, 0.006, 0.5)


@sound("bloom_oracle_spawn", "unit_spawn", 2, tonal=True, trigger="UnitSpawned, unit bloom_oracle",
       desc="A flower opens: a voice blooms from 'oo' to 'ah' with one chime")
def bloom_oracle_spawn(rng, v):
    f = [note("D5"), note("A5")][v % 2]
    m = Mix()
    m.add(E(sing(rng, f, f, 0.4, "su", "sa", tract=1.08, breath=0.45, attack=0.1, release=0.18)))
    m.add(E(chime(rng, f * 2, 0.5, 0.35, 0.7)), at=0.16, db=-3)
    m.add(E(leaves(rng, 0.35, 160, 2600, 8000)), db=-8)
    return reverb(m.out(), rng, 0.2, 0.7, 0.006, 0.5)


# ----------------------------------------------------------------------------
# Elder Walker: the ancient one
# ----------------------------------------------------------------------------
@sound("elder_walker_attack", "heavy", 3, trigger="AttackStarted / DamageDealt, unit elder_walker (stomp)",
       desc="Stomp: a huge hollow thud, bark groaning, earth and stones jumping, the crown shaking")
def elder_walker_attack(rng, v):
    m = Mix()
    m.add(E(thump(V(rng, 72, 0.08), 30, 0.5, 0.07, drive=2.2)))
    m.add(E(strike(rng, modes_hollow(rng, V(rng, 95, 0.1), 0.3), 0.5, 1.5, 0.4)), db=-2)
    m.add(E(strike(rng, modes_wood(rng, V(rng, 180, 0.1), 8, 0.14, tilt=0.3), 0.4, 0.4, 0.5)), db=-3)
    m.add(E(creak(rng, 0.3, 60, 22, res=(120, 220, 380, 640, 1000), t60=0.04)), at=0.02, db=-6)
    m.add(E(noise_hit(rng, 0.5, 150, 1800, 0.12, attack=0.004, color="pink")), db=-6)
    m.add(E(debris(rng, 0.5, 14, "stone", 400, 2500)), at=0.04, db=-7)
    m.add(E(leaves(rng, 0.7, 250, 2000, 7000, 0.2)), at=0.08, db=-8)
    return reverb(m.out(), rng, 0.18, 0.8, 0.004, 0.7)


@sound("elder_walker_uproot", "heavy", 3, tonal=True,
       trigger="AbilityTriggered uproot (Elder Walker tears out an enemy building in its path)",
       desc="Roots strain and snap, masonry and timber break, the ground rumbles, a low choir swells")
def elder_walker_uproot(rng, v):
    f = [note("D2"), note("A2"), note("D2")][v % 3]
    n = n_of(1.2)
    m = Mix()
    m.add(E(creak(rng, 0.9, 18, 70, res=(110, 200, 350, 600, 950, 1500), t60=0.045, rate_mid=40)))
    m.add(E(debris(rng, 1.0, 26, "wood", 200, 1200, power=0.8, t60=0.06)), at=0.15, db=-2)
    m.add(E(debris(rng, 0.9, 20, "stone", 400, 2500, power=0.9)), at=0.3, db=-5)
    m.add(E(F.band(noise(rng, n, "brown"), 40, 250)[:n] * env_hann(n, 0.65, 1.0)), db=-3)
    m.add(E(sing(rng, f, f, 1.2, "bu", "bo", tract=0.8, breath=0.35, voices=3, attack=0.45, release=0.3)), db=-4)
    m.add(E(thump(75, 35, 0.35, 0.06, drive=2.0)), at=0.95, db=-3)
    m.add(E(strike(rng, modes_wood(rng, V(rng, 130, 0.1), 8, 0.15, tilt=0.3), 0.4, 0.3, 0.6)), at=0.95, db=-7)
    return reverb(m.out(), rng, 0.2, 0.9, 0.004, 0.7)


@sound("elder_walker_death", "heavy", 2, tonal=True, trigger="UnitDied, unit elder_walker",
       desc="A giant tree falls: sharp crack, long groan, the crown rushing down, a ground-shaking crash, "
            "branches and leaves, the choir sinking away")
def elder_walker_death(rng, v):
    f = [note("A2"), note("D3")][v % 2]
    m = Mix()
    m.add(E(strike(rng, modes_wood(rng, V(rng, 110, 0.1), 8, 0.18, tilt=0.2), 0.5, 0.25, 0.7)))
    m.add(E(noise_hit(rng, 0.06, 600, 4000, 0.01)), db=-5)
    m.add(E(creak(rng, 0.85, 110, 16, res=(100, 190, 330, 560, 900, 1400), t60=0.05)), at=0.05, db=3)
    m.add(E(sing(rng, f, f * 2 / 3, 1.3, "bo", "bu", tract=0.8, breath=0.4, voices=3, attack=0.1, release=0.6)), at=0.1, db=2)
    m.add(E(whoosh(rng, 0.6, 200, 900, 1.5, 0.85, air=0.2, power=2.0)), at=0.45, db=-4)
    at = 1.02
    m.add(E(thump(68, 28, 0.6, 0.08, drive=2.4)), at=at, db=2)
    m.add(E(strike(rng, modes_hollow(rng, 85, 0.35), 0.6, 1.5, 0.4)), at=at)
    m.add(E(noise_hit(rng, 0.7, 150, 1800, 0.16, attack=0.005, color="pink")), at=at, db=-4)
    m.add(E(debris(rng, 0.8, 24, "wood", 200, 1100, power=1.5, t60=0.07)), at=at + 0.03, db=-1)
    m.add(E(leaves(rng, 1.0, 300, 1800, 7000, 0.15)), at=at, db=-4)
    return reverb(m.out(), rng, 0.2, 1.0, 0.004, 0.7)


@sound("elder_walker_spawn", "heavy", 2, tonal=True, trigger="UnitSpawned, unit elder_walker",
       desc="The Ancient Seed opens: a deep four-part choir chord swells over a slow creak and leaves")
def elder_walker_spawn(rng, v):
    chords = [("D2", "A2", "D3", "F#3"), ("D2", "A2", "E3", "A3")]
    ch = [note(s) for s in chords[v % 2]]
    dur = 1.5
    m = Mix()
    for i, f in enumerate(ch):
        vow = ("bu", "bo") if i < 2 else ("to", "ta")
        m.add(E(sing(rng, f, f, dur, vow[0], vow[1], tract=0.82 if i < 2 else 0.95, breath=0.35, voices=2,
                     attack=0.35 + 0.08 * i, release=0.5)), db=-1.5 * i)
    m.add(E(creak(rng, 0.8, 20, 60, res=(110, 200, 350, 600, 950), t60=0.045)), at=0.05, db=-4)
    m.add(E(leaves(rng, 1.2, 220, 2000, 7000, 0.5)), at=0.2, db=-8)
    m.add(E(thump(70, 35, 0.4, 0.06, drive=1.8)), at=0.75, db=-4)
    return reverb(m.out(), rng, 0.25, 1.3, 0.01, 0.6)


@sound("elder_walker_step", "unit_spawn", 3, trigger="Optional: Elder Walker walk animation footfall (client-side)",
       desc="One heavy footfall: soft low thud, bark creak, a little earth")
def elder_walker_step(rng, v):
    m = Mix()
    m.add(E(thump(V(rng, 85, 0.1), 40, 0.25, 0.04, drive=1.6)))
    m.add(E(strike(rng, modes_hollow(rng, V(rng, 120, 0.1), 0.15), 0.3, 1.5, 0.4)), db=-2)
    m.add(E(noise_hit(rng, 0.2, 200, 1500, 0.05, attack=0.004, color="pink")), db=-5)
    m.add(E(creak(rng, 0.15, 50, 30, res=(150, 280, 480, 800), t60=0.03)), at=0.03, db=-8)
    return space(m.out(), rng, 0.10, 0.4)
