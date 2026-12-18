"""Generic combat sounds, keyed by attack type and target material.

These are the sounds that play dozens of times per second in late game: all are short,
dipped around 3 kHz, band-limited to 8 kHz by the category, and built from a body (wood,
plate, stone, flesh) plus a small transient rather than from bright noise."""
import numpy as np

from lwsynth import *  # noqa: F401,F403
from .common import V, space, soften, quiver, scale, HIGHMARK_NOTES


# ----------------------------------------------------------------------------
# melee impacts by target material
# ----------------------------------------------------------------------------
@sound("hit_melee_shield", "combat_hit", 5,
       trigger="DamageDealt, melee attacker, target material 'shield'",
       desc="Blade or spear on a wooden shield with an iron boss: woody knock, short metal rattle")
def hit_melee_shield(rng, v):
    m = Mix()
    f0 = V(rng, 250, 0.14)
    m.add(E(strike(rng, modes_wood(rng, f0, 7, 0.085, tilt=0.35), 0.3, V(rng, 0.35, 0.2), 0.4)))
    m.add(E(strike(rng, modes_wood(rng, f0 * V(rng, 2.6, 0.1), 5, 0.05, tilt=0.3), 0.2, 0.25, 0.5)), db=-3)
    m.add(E(strike(rng, modes_plate(rng, V(rng, 900, 0.15), 8, 5500, 0.14, tilt=0.0), 0.25, 0.2, 0.3)), at=0.001, db=-5)
    m.add(E(noise_hit(rng, 0.05, 400, 3000, 0.010, color="pink")), db=-7)
    m.add(E(click(rng, 1.2, 1500, 5000)), db=-6)
    m.add(E(thump(V(rng, 150, 0.1), 85, 0.07, 0.015, drive=1.0)), db=-9)
    return space(soften(m.out()), rng, 0.08, 0.25)


@sound("hit_melee_metal", "combat_hit", 5,
       trigger="DamageDealt, melee attacker, target material 'metal' (plate armour)",
       desc="Blade on plate armour: damped clank with a short blade ring")
def hit_melee_metal(rng, v):
    m = Mix()
    f0 = V(rng, 700, 0.16)
    m.add(E(strike(rng, modes_plate(rng, f0, 16, 6500, V(rng, 0.15, 0.2), alpha=0.45, tilt=-0.1), 0.4, 0.16, 0.3)))
    m.add(E(strike(rng, modes_plate(rng, f0 * 2.9, 4, 7000, 0.26, alpha=0.3, tilt=0.0), 0.4, 0.15, 0.1)), db=-9)
    m.add(E(strike(rng, modes_hollow(rng, V(rng, 330, 0.15), 0.06), 0.15, 0.8, 0.5)), db=-6)
    m.add(E(noise_hit(rng, 0.03, 800, 4000, 0.006)), db=-9)
    m.add(E(click(rng, 1.0, 2000, 6500)), db=-10)
    m.add(E(thump(170, 100, 0.06, 0.012)), db=-11)
    return space(soften(m.out(), -4.0), rng, 0.09, 0.3)


@sound("hit_melee_flesh", "combat_hit", 5,
       trigger="DamageDealt, melee attacker, target material 'flesh' (cloth, leather, soft plants)",
       desc="Dull thud with a soft smack and a little cloth")
def hit_melee_flesh(rng, v):
    m = Mix()
    m.add(E(noise_hit(rng, 0.07, 300, 1500, V(rng, 0.013, 0.2), color="pink")))
    m.add(E(strike(rng, modes_hollow(rng, V(rng, 300, 0.15), 0.05), 0.12, 1.2, 0.6)), db=-1)
    m.add(E(thump(V(rng, 190, 0.12), V(rng, 90, 0.1), 0.09, 0.014, drive=1.6)), db=-4)
    m.add(E(noise_hit(rng, 0.06, 1500, 4500, 0.010)), at=0.002, db=-8)
    m.add(E(cloth(rng, 0.12, 400, 3000, 0.15)), db=-9)
    return space(m.out(), rng, 0.06, 0.22)


@sound("hit_melee_wood", "combat_hit", 5,
       trigger="DamageDealt, melee attacker, target material 'wood' (bark, treants, siege frames)",
       desc="Hollow woody knock with a crack and a few splinters")
def hit_melee_wood(rng, v):
    m = Mix()
    f0 = V(rng, 270, 0.16)
    m.add(E(strike(rng, modes_hollow(rng, f0, 0.10), 0.3, 0.6, 0.4)))
    m.add(E(strike(rng, modes_wood(rng, f0 * 2.3, 6, 0.06, tilt=0.3), 0.2, 0.3, 0.5)), db=-2)
    m.add(E(noise_hit(rng, 0.03, 900, 4000, 0.005)), db=-4)
    m.add(E(debris(rng, 0.09, int(rng.integers(3, 6)), "wood", 900, 3000)), at=0.008, db=-7)
    m.add(E(thump(140, 80, 0.07, 0.015)), db=-9)
    return space(soften(m.out()), rng, 0.08, 0.25)


@sound("hit_melee_stone", "combat_hit", 4,
       trigger="DamageDealt, melee attacker, target material 'stone' (Highmark buildings, castle)",
       desc="Dry stone tock with a blade chip and falling grit")
def hit_melee_stone(rng, v):
    m = Mix()
    m.add(E(strike(rng, modes_stone(rng, 24, 500, 4500, 0.06), 0.18, 0.2, 0.6)))
    m.add(E(strike(rng, modes_hollow(rng, V(rng, 430, 0.15), 0.06), 0.15, 0.5, 0.5)), db=-4)
    m.add(E(strike(rng, modes_plate(rng, V(rng, 2400, 0.2), 3, 6000, 0.07, tilt=0.0), 0.12, 0.2, 0.2)), db=-6)
    m.add(E(debris(rng, 0.16, int(rng.integers(4, 8)), "stone", 1200, 4000)), at=0.015, db=-6)
    m.add(E(click(rng, 0.8, 2000, 7000)), db=-7)
    m.add(E(thump(150, 90, 0.05, 0.01)), db=-10)
    return space(soften(m.out(), -4.0), rng, 0.10, 0.28)


@sound("swing_whoosh", "combat_attack", 4,
       trigger="AttackStarted, any melee unit without its own attack sound",
       desc="Weapon swing: band-passed air sweep up and down")
def swing_whoosh(rng, v):
    dur = V(rng, 0.22, 0.15)
    m = Mix()
    m.add(E(whoosh(rng, dur, V(rng, 350, 0.2), V(rng, 500, 0.2), 3.5, 0.55, f_mid=V(rng, 1700, 0.2), air=0.1)))
    m.add(E(whoosh(rng, dur, 150, 250, 2.0, 0.5, f_mid=500, air=0.0)), db=-7)
    return m.out()


# ----------------------------------------------------------------------------
# ranged
# ----------------------------------------------------------------------------
def _bow(rng, f0, slap_db=-7.0, whoosh_db=-9.0, t60=0.22):
    m = Mix()
    tw = ks_pluck(rng, f0, 0.36, bright=0.45, t60=V(rng, t60, 0.2), pick=0.3)
    # the string goes slack as the arrow leaves: pitch sags a few percent in the first 60 ms
    ratio = 1.0 + 0.07 * np.exp(-t_of(len(tw)) / 0.03)
    tw = varispeed(tw, ratio)
    m.add(E(tw))
    m.add(E(noise_hit(rng, 0.04, 1200, 4500, 0.006)), db=slap_db)
    m.add(E(strike(rng, modes_wood(rng, V(rng, 340, 0.1), 4, 0.05), 0.15, 0.6, 0.3)), at=0.002, db=-4)
    m.add(E(whoosh(rng, 0.16, 900, 3200, 3.0, 0.3, air=0.1)), at=0.012, db=whoosh_db)
    return m.out()


@sound("bow_release", "combat_attack", 5,
       trigger="ProjectileFired, Pierce attack from a bow (generic)",
       desc="Bow twang (Karplus-Strong string going slack), limb knock, arrow leaving")
def bow_release(rng, v):
    return space(soften(_bow(rng, V(rng, 112, 0.1))), rng, 0.06, 0.25)


@sound("arrow_impact_flesh", "combat_hit", 4,
       trigger="ProjectileHit, arrow, target material 'flesh'",
       desc="Soft 'thup' and a short shaft quiver")
def arrow_impact_flesh(rng, v):
    m = Mix()
    m.add(E(noise_hit(rng, 0.04, 500, 2200, 0.008, color="pink")))
    m.add(E(strike(rng, modes_hollow(rng, V(rng, 360, 0.15), 0.04), 0.1, 0.9, 0.6)), db=-2)
    m.add(E(thump(V(rng, 200, 0.1), 110, 0.06, 0.012, drive=1.5)), db=-5)
    m.add(E(quiver(rng, V(rng, 230, 0.1), V(rng, 38, 0.15))), at=0.004, db=-6)
    return space(m.out(), rng, 0.05, 0.2)


@sound("arrow_impact_wood", "combat_hit", 4,
       trigger="ProjectileHit, arrow, target material 'wood' or 'shield'",
       desc="'Thock' into wood with the shaft humming")
def arrow_impact_wood(rng, v):
    m = Mix()
    m.add(E(strike(rng, modes_wood(rng, V(rng, 420, 0.15), 6, 0.07, tilt=0.4), 0.2, 0.35, 0.4)))
    m.add(E(click(rng, 1.0, 1500, 5000)), db=-9)
    m.add(E(thump(170, 105, 0.05, 0.012)), db=-8)
    m.add(E(quiver(rng, V(rng, 240, 0.1), V(rng, 42, 0.15), 0.2, 0.045)), at=0.004, db=-4)
    return space(soften(m.out()), rng, 0.07, 0.22)


@sound("arrow_impact_metal", "combat_hit", 4,
       trigger="ProjectileHit, arrow, target material 'metal'",
       desc="Glancing 'tink' off plate and the shaft clattering away")
def arrow_impact_metal(rng, v):
    m = Mix()
    m.add(E(strike(rng, modes_plate(rng, V(rng, 1300, 0.2), 7, 7000, 0.11, alpha=0.4, tilt=0.2), 0.25, 0.18, 0.2)))
    m.add(E(strike(rng, modes_hollow(rng, V(rng, 380, 0.15), 0.04), 0.1, 0.6, 0.5)), db=-5)
    m.add(E(click(rng, 0.7, 2500, 7000)), db=-10)
    m.add(E(strike(rng, modes_wood(rng, V(rng, 900, 0.2), 3, 0.03), 0.08, 0.3, 0.5)), at=V(rng, 0.035, 0.3), db=-6)
    return space(soften(m.out(), -5.0), rng, 0.08, 0.25)


@sound("arrow_impact_stone", "combat_hit", 3,
       trigger="ProjectileHit, arrow, target material 'stone'",
       desc="Stone tick and the shaft bouncing off")
def arrow_impact_stone(rng, v):
    m = Mix()
    m.add(E(strike(rng, modes_stone(rng, 14, 900, 5000, 0.035), 0.1, 0.2, 0.6)))
    m.add(E(click(rng, 0.7, 2000, 6500)), db=-9)
    m.add(E(thump(170, 110, 0.04, 0.01)), db=-9)
    at = V(rng, 0.04, 0.3)
    m.add(E(strike(rng, modes_wood(rng, V(rng, 800, 0.2), 3, 0.035), 0.08, 0.3, 0.5)), at=at, db=-3)
    m.add(E(strike(rng, modes_wood(rng, V(rng, 1000, 0.2), 3, 0.03), 0.08, 0.3, 0.5)), at=at + V(rng, 0.05, 0.3), db=-8)
    return space(soften(m.out(), -4.0), rng, 0.08, 0.25)


# ----------------------------------------------------------------------------
# magic and healing (tonal: notes from the shared key, no random pitch in playback)
# ----------------------------------------------------------------------------
@sound("magic_cast", "combat_attack", 4, tonal=True,
       trigger="ProjectileFired / AttackStarted, Magic attack (generic)",
       desc="Glassy FM bell that scoops up into its note, a quick rising run of sparkles, airy sweep")
def magic_cast(rng, v):
    base = [note("D5"), note("E5"), note("A5"), note("B4")][v % 4]
    run = [f for f in scale(HIGHMARK_NOTES, 5, 7) if f >= base * 0.99][:6]
    n = n_of(0.4)
    t = t_of(n)
    f = base * cents(-220.0 * np.exp(-t / 0.05))
    idx = 3.2 * np.exp(-t / 0.1) + 0.5
    m = Mix()
    m.add(E(fm(f, 3.5, idx) * env_hann(n, 0.22, 1.0)))
    m.add(E(fm(f * 2.0, 1.41, idx * 0.7) * env_hann(n, 0.3, 1.3)), db=-5)
    m.add(E(np.sin(phase(f * 0.5)) * env_hann(n, 0.3)), db=-9)
    m.add(E(sparkle(rng, run, 0.22, 6, 0.1, rise=True)), at=0.04, db=-2)
    m.add(E(whoosh(rng, 0.38, 900, 4500, 3.0, 0.45, air=0.2)), db=-5)
    x = chorus(m.out(), rng, 2, 1.5, 7.0, 0.9, 0.4)
    return reverb(soften(x), rng, 0.16, 0.5, 0.004, 0.6)


@sound("magic_impact", "combat_hit", 4, tonal=True,
       trigger="ProjectileHit / DamageDealt, Magic attack (generic)",
       desc="Soft folded blip, a puff, and a few sparkles from the key")
def magic_impact(rng, v):
    notes = scale(HIGHMARK_NOTES, 6, 6)
    n = n_of(0.12)
    f = glide(V(rng, 950, 0.1), V(rng, 300, 0.1), n, tau=0.03)
    blip = wavefold(np.sin(phase(f)) * env_perc(n, 0.002, 0.03), 1.3) * env_perc(n, 0.001, 0.035)
    m = Mix()
    m.add(norm(blip))
    m.add(noise_hit(rng, 0.2, 700, 3200, 0.04, attack=0.003, color="pink"), db=-7)
    m.add(thump(115, 70, 0.1, 0.02), db=-6)
    for i in range(5):
        fq = notes[int(rng.integers(len(notes)))]
        m.add(chime(rng, fq, 0.25, 0.14, 0.4), at=0.01 + rng.uniform(0, 0.17), db=rng.uniform(-18, -11))
    return reverb(soften(m.out()), rng, 0.16, 0.45, 0.004, 0.6)


@sound("heal", "ability", 4, tonal=True,
       trigger="Heal (generic fallback when the healer has no own sound)",
       desc="Warm glow swell, two rising chimes and a soft shimmer")
def heal(rng, v):
    pairs = [("D5", "A5"), ("A4", "D5"), ("E5", "A5"), ("D5", "B5")]
    a, b = [note(s) for s in pairs[v % 4]]
    m = Mix()
    m.add(E(glow(rng, a, 0.7, 0.12, 0.35, octave=0.5, fifth=0.25)), db=-3)
    m.add(E(chime(rng, a * 2, 0.6, 0.45, 0.5)), at=0.03)
    m.add(E(chime(rng, b * 2, 0.7, 0.5, 0.5)), at=0.16, db=1)
    m.add(E(sparkle(rng, [a * 4, b * 4, a * 6], 0.4, 5, 0.1)), at=0.2, db=-8)
    m.add(E(whoosh(rng, 0.5, 1500, 5000, 4.0, 0.6, air=0.1)), db=-9)
    return reverb(m.out(), rng, 0.22, 0.8, 0.006, 0.5)


# ----------------------------------------------------------------------------
# siege and heavy impacts
# ----------------------------------------------------------------------------
def siege_release(rng, size=1.0):
    """Counterweight siege engine firing. size scales pitch down / length up."""
    m = Mix()
    m.add(E(creak(rng, 0.28, V(rng, 30, 0.2), V(rng, 75, 0.2), res=np.array((220, 410, 680, 1100, 1700)) / size, t60=0.03)), db=-4)
    m.add(E(whoosh(rng, 0.5 * size, 120, 300, 2.2, 0.35, f_mid=700 / size, air=0.08)), at=0.12, db=-2)
    m.add(E(noise_hit(rng, 0.05, 1000, 4000, 0.008)), at=0.2, db=-12)
    m.add(E(strike(rng, modes_hollow(rng, V(rng, 120, 0.1) / size, 0.25), 0.5, 1.2, 0.4)), at=0.26)
    m.add(E(strike(rng, modes_wood(rng, V(rng, 310, 0.1) / size, 6, 0.12, tilt=0.4), 0.3, 0.5, 0.4)), at=0.262, db=-3)
    m.add(E(thump(80, 45, 0.3, 0.05, drive=1.5)), at=0.26, db=-3)
    m.add(E(debris(rng, 0.3, 7, "wood", 300, 1200)), at=0.3, db=-8)
    return m.out()


@sound("siege_launch", "heavy", 3,
       trigger="ProjectileFired, Siege attack (generic)",
       desc="Frame creak, arm swoosh, beam slam and counterweight thud")
def siege_launch(rng, v):
    return reverb(siege_release(rng), rng, 0.12, 0.5, 0.004, 0.7)


def boulder(rng, size=1.0):
    m = Mix()
    m.add(E(thump(V(rng, 95, 0.1) / size, 40 / size, 0.4 * size, 0.06, drive=2.0)))
    m.add(E(strike(rng, modes_stone(rng, 30, 250, 4000, 0.09), 0.35, 0.3, 0.7)), db=-1)
    m.add(E(strike(rng, modes_hollow(rng, V(rng, 210, 0.15) / size, 0.12), 0.3, 0.8, 0.5)), db=-3)
    m.add(E(click(rng, 1.5, 1000, 5000)), db=-12)
    m.add(E(noise_hit(rng, 0.6, 200, 2200, 0.13, attack=0.004, color="pink")), db=-5)
    m.add(E(debris(rng, 0.7 * size, int(26 * size), "stone", 500, 3500)), at=0.03, db=-4)
    return m.out()


@sound("boulder_impact", "heavy", 4,
       trigger="ProjectileHit, Siege projectile",
       desc="Deep boom, stone crack, earth and a scatter of rubble")
def boulder_impact(rng, v):
    return reverb(boulder(rng), rng, 0.18, 0.7, 0.004, 0.7)


@sound("knight_charge_impact", "heavy", 3,
       trigger="DamageDealt with the Knight's charge (first hit, double damage)",
       desc="Short rush of air, then a heavy crash of plate on shield with a low punch")
def knight_charge_impact(rng, v):
    m = Mix()
    m.add(E(whoosh(rng, 0.14, 300, 1200, 2.0, 0.85, air=0.1)), db=-9)
    at = 0.1
    m.add(E(strike(rng, modes_plate(rng, V(rng, 480, 0.1), 18, 6500, 0.3, alpha=0.45, tilt=0.0), 0.6, 0.2, 0.3)), at=at)
    m.add(E(strike(rng, modes_wood(rng, V(rng, 210, 0.1), 7, 0.11, tilt=0.4), 0.3, 0.4, 0.4)), at=at, db=-1)
    m.add(E(thump(V(rng, 110, 0.1), 48, 0.3, 0.04, drive=2.0)), at=at, db=-2)
    m.add(E(noise_hit(rng, 0.12, 400, 3000, 0.03, color="pink")), at=at, db=-6)
    m.add(E(debris(rng, 0.25, 8, "metal", 900, 3000)), at=at + 0.02, db=-8)
    m.add(E(thump(140, 70, 0.08, 0.015)), at=at + 0.06, db=-9)
    return reverb(soften(m.out()), rng, 0.12, 0.5, 0.004, 0.7)
