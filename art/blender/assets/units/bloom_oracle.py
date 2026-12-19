"""Bloom Oracle - Verdant Choir tier 2 healer.  Heals the most wounded ally.

Read at game size: a hovering blossom - a team-colour petal skirt seen from
above as one big rosette, a pale halo of moonpetals turning round its head,
trailing roots instead of legs.  The only Verdant unit that is light and
floats.  Has `cast` (heal at CAST_HIT): a sap orb grows overhead and bursts.
Plain FK Rig (no legs): 13 bones.
"""
import os
import sys

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..'))
from lib import *  # noqa: E402,F403

HOVER = 0.28


def build(a):
    rig = Rig()
    a.rig = rig
    rig.bone('body', (0, 0, 0.95), (0, 0, 1.2), 'root')
    rig.bone('chest', (0, 0, 1.22), (0, 0, 1.55), 'body')
    rig.bone('head', (0, 0, 1.58), (0, 0, 1.9), 'chest')
    rig.bone('halo', (0, 0.02, 1.74), (0, 0.02, 1.95), 'head')
    rig.bone('skirt', (0, 0, 1.02), (0, 0, 0.7), 'body')
    rig.bone('tail1', (0, 0.02, 0.86), (0, 0.06, 0.58), 'body')
    rig.bone('tail2', (0, 0.06, 0.58), (0, 0.12, 0.3), 'tail1')
    rig.bone('orb', (0, -0.34, 1.34), (0, -0.34, 1.5), 'chest')
    SH, EL, WR = {}, {}, {}
    for s, sg in (('L', 1), ('R', -1)):
        SH[s], EL[s], WR[s] = V(sg * 0.17, 0, 1.47), V(sg * 0.30, 0, 1.20), V(sg * 0.36, -0.02, 0.92)
        rig.bone('arm_upper_' + s, SH[s], EL[s], 'chest')
        rig.bone('arm_lower_' + s, EL[s], WR[s], 'arm_upper_' + s)

    # ---- slender bark torso with a glowing sap heart ---------------------------------
    tor = torso([(0.88, 0.13, 0.12), (1.02, 0.18, 0.16), (1.16, 0.125, 0.115), (1.38, 0.215, 0.165),
                 (1.52, 0.195, 0.15), (1.60, 0.09, 0.09)], n=7, col=VD.bark_light, split_z=1.22,
                bone_lo='body', bone_hi='chest', power=2.2)
    a.add(tor)
    a.add(sphere(0.075, 6, 4).glow().move(0, -0.145, 1.40), 'chest')
    for sg in (-1, 1):
        lf = leaf(0.26, 0.15, fold=0.3, droop=0.3, col=VD.leaf_bright, col2=VD.moss)
        a.add(lf.rot(25, 0, sg * -115).move(sg * 0.13, 0.0, 1.50), 'chest')

    # ---- team-colour petal skirt: the top-down read --------------------------------------
    sk = flower(0.98, petals=7, cup=-44.0, core_r=0.02, seed=3, droop=0.16, glow_core=False)
    a.add(sk.move(0, 0, 1.06), 'skirt')
    inner = flower(0.60, petals=5, cup=-62.0, core_r=0.02, seed=6, team=False, col=VD.petal,
                   glow_core=False)
    a.add(inner.rot(0, 0, 36).move(0, 0, 0.98), 'skirt')
    a.add(torso([(1.0, 0.175, 0.155), (1.08, 0.19, 0.17)], n=7, col=VD.leaf, power=2.2), 'body')
    # team-colour mantle over the shoulders (second rosette, seen from above round the head)
    mantle = flower(0.46, petals=6, cup=-18.0, core_r=0.0, seed=11, droop=0.22, glow_core=False)
    a.add(mantle.rot(0, 0, 30).move(0, 0.0, 1.55), 'chest')

    # ---- trailing roots ------------------------------------------------------------------
    def tail_w(v):
        if v.z > 0.80:
            return {'body': 1.0}
        return {'tail1': 1.0} if v.z > 0.52 else {'tail2': 1.0}
    for i, (dx, dy, ln, r) in enumerate(((0, 0.03, 0.66, 0.11), (0.11, -0.02, 0.5, 0.07), (-0.10, 0.0, 0.56, 0.075))):
        t = vine([(dx, dy, 0.92), (dx * 1.3, dy + 0.02, 0.92 - ln * 0.5), (dx * 0.6, dy + 0.14, 0.92 - ln)],
                 r, 0.012, n=4, col=VD.bark if i else VD.bark_light, samples=5)
        a.add(t.weight_fn(tail_w))

    # ---- head, moonpetal halo --------------------------------------------------------------
    hc = V(0, 0, 1.72)
    a.add(sphere(0.195, 8, 6, VD.bark_light, squash=(0.95, 0.95, 1.08)).move(*hc), 'head')
    a.add(sap_eyes(0.072, 0.036, 0.036).move(0, -0.176, hc.z + 0.0), 'head')
    cr = flower(0.36, petals=5, cup=58.0, core_r=0.05, seed=2, team=False, col=VD.petal, droop=-0.1).no_ao()
    a.add(cr.move(0, 0.0, hc.z + 0.13), 'head')
    for k in range(5):
        ang = 2 * math.pi * k / 5
        # big, nearly flat moon petals: the halo has to read as a pale ring from the game camera
        p = leaf(0.46, 0.24, fold=0.2, droop=0.0, col=VD.petal, col2=VD.thorn).color(VD.petal).no_ao()
        p.rot(24, 0, 0).rot(0, 0, math.degrees(ang) - 90)
        a.add(p.move(math.cos(ang) * 0.40, 0.02 + math.sin(ang) * 0.40, 1.98 + 0.05 * (k % 2)), 'halo')

    # ---- thin arms with leaf hands; the sap orb ----------------------------------------------
    for s, sg in (('L', 1), ('R', -1)):
        a.add(limb(SH[s], EL[s], WR[s], 0.06, 0.05, 0.042, 'arm_upper_' + s, 'arm_lower_' + s, n=5,
                   col=VD.bark_light, bulge=1.15))
        hand = leaf(0.26, 0.17, fold=0.3, droop=0.1, col=VD.leaf_bright, col2=VD.moss)
        orient(hand.rot(90, 0, 0), WR[s] - EL[s])
        a.add(hand.move(*WR[s]), 'arm_lower_' + s)
    a.add(sphere(0.15, 8, 5).glow().move(0, -0.34, 1.34), 'orb')

    a.point('overhead', (0, 0, 2.8))
    a.point('projectile_origin', (0, -0.6, 1.4))
    a.point('cast', (0, -0.1, 2.6))

    # =========================================================== animation ====
    HIDE = (0.001,)

    def pose(c, f, ease='smooth', **over):
        k = dict(body_pos=(0, 0, HOVER), body=(4, 0, 0), chest=(0, 0, 0), head=(0, 0, 0), halo=(0, 0, 0),
                 skirt=(0, 0, 0), skirt_scale=(1.0,), tail1=(8, 0, 0), tail2=(10, 0, 0),
                 arm_upper_L=(-22, 0, 0), arm_lower_L=(-50, 0, 0), arm_upper_R=(-22, 0, 0),
                 arm_lower_R=(-50, 0, 0), orb_scale=HIDE, orb_pos=(0, 0, 0))
        k.update(over)
        c.key(f, ease, **k)

    def spin(c, turns, length, extra=None):          # halo keeps turning; keyed every 3 frames
        for f in range(0, length + 1, 3):
            c.key(f, 'linear', halo=(0, 0, 360.0 * turns * f / length))

    c = rig.clip('idle', IDLE_LEN, loop=True)
    pose(c, 0)
    pose(c, 30, body_pos=(0, 0, HOVER + 0.07), body=(1, 0, 0), chest=(-3, 0, 0), head=(-4, 0, 8),
         skirt_scale=(1.06,), tail1=(-4, 0, 6), tail2=(-8, 0, 8), arm_upper_L=(-28, -8, 0),
         arm_upper_R=(-28, 8, 0))
    c.key(46, head=(2, 0, -6))
    c.close_loop()
    spin(c, 1, IDLE_LEN)

    # glide: no feet, so stride is nominal (1.0 m per cycle) - there is nothing to slide
    c = rig.clip('walk', WALK_LEN, loop=True, stride=1.0)
    for f, up in ((0, 0.0), (6, 0.045), (12, 0.0), (18, 0.045), (24, 0.0)):
        sw = math.sin(2 * math.pi * f / WALK_LEN)
        pose(c, f, body_pos=(0, 0, HOVER + up), body=(13, 0, 0), chest=(-4, 0, 4 * sw), head=(-8, 0, 0),
             skirt=(8, 0, 0), skirt_scale=(1.03 + up,), tail1=(34 + 6 * sw, 0, 8 * sw),
             tail2=(22 - 8 * sw, 0, -10 * sw), arm_upper_L=(14 + 6 * sw, -10, 0),
             arm_upper_R=(14 - 6 * sw, 10, 0), arm_lower_L=(-30, 0, 0), arm_lower_R=(-30, 0, 0))
    spin(c, 1, WALK_LEN)

    # weak magic attack: gathers a small orb at the chest and flicks it forward (hit f12)
    c = rig.clip('attack', ATTACK_LEN, hit=ATTACK_HIT)
    pose(c, 0)
    pose(c, 8, 'out', body_pos=(0, 0.05, HOVER + 0.06), body=(-6, 0, 0), chest=(-8, 0, 0),
         arm_upper_L=(-60, 20, 0), arm_upper_R=(-60, -20, 0), arm_lower_L=(-70, 0, 0),
         arm_lower_R=(-70, 0, 0), orb_scale=(0.6,), skirt_scale=(0.94,))
    pose(c, ATTACK_HIT, 'in3', body_pos=(0, -0.10, HOVER), body=(14, 0, 0), chest=(8, 0, 0),
         arm_upper_L=(-95, 10, 0), arm_upper_R=(-95, -10, 0), arm_lower_L=(-8, 0, 0),
         arm_lower_R=(-8, 0, 0), orb_scale=HIDE, orb_pos=(0, -0.35, 0), skirt_scale=(1.1,),
         tail1=(-14, 0, 0))
    c.key(11, 'linear', orb_scale=(0.7,), orb_pos=(0, -0.2, 0))
    c.key(ATTACK_HIT, 'step', orb_scale=HIDE)
    pose(c, 16, 'out', body_pos=(0, -0.08, HOVER), body=(10, 0, 0), arm_upper_L=(-85, 14, 0),
         arm_upper_R=(-85, -14, 0), arm_lower_L=(-12, 0, 0), arm_lower_R=(-12, 0, 0))
    pose(c, ATTACK_LEN)
    spin(c, 1, ATTACK_LEN)

    # cast (heal): rises, arms lift the orb overhead, it bursts at CAST_HIT, petals flare
    c = rig.clip('cast', CAST_LEN, hit=CAST_HIT)
    pose(c, 0)
    pose(c, 8, 'out', body_pos=(0, 0, HOVER - 0.05), body=(8, 0, 0), chest=(6, 0, 0), head=(10, 0, 0),
         arm_upper_L=(-40, 10, 0), arm_upper_R=(-40, -10, 0), arm_lower_L=(-80, 0, 0),
         arm_lower_R=(-80, 0, 0), orb_scale=(0.35,), skirt_scale=(0.9,))
    pose(c, 16, 'smooth', body_pos=(0, 0, HOVER + 0.22), body=(-4, 0, 0), chest=(-10, 0, 0),
         head=(-22, 0, 0), arm_upper_L=(-150, 18, 0), arm_upper_R=(-150, -18, 0),
         arm_lower_L=(-28, 0, 0), arm_lower_R=(-28, 0, 0), orb_scale=(1.25,), orb_pos=(0, 0.28, 0.82),
         skirt_scale=(1.0,), tail1=(-6, 0, 0), tail2=(-10, 0, 0))
    pose(c, CAST_HIT, 'in', body_pos=(0, 0, HOVER + 0.26), body=(-6, 0, 0), chest=(-12, 0, 0),
         head=(-24, 0, 0), arm_upper_L=(-128, -62, 0), arm_upper_R=(-128, 62, 0),
         arm_lower_L=(-8, 0, 0), arm_lower_R=(-8, 0, 0), orb_scale=HIDE, orb_pos=(0, 0.28, 0.95),
         skirt_scale=(1.28,), tail1=(-16, 0, 0), tail2=(-20, 0, 0))
    c.key(17, 'linear', orb_scale=(1.5,), orb_pos=(0, 0.28, 0.9))
    c.key(CAST_HIT, 'step', orb_scale=HIDE)
    pose(c, 24, 'out', body_pos=(0, 0, HOVER + 0.16), arm_upper_L=(-90, -70, 0),
         arm_upper_R=(-90, 70, 0), arm_lower_L=(-14, 0, 0), arm_lower_R=(-14, 0, 0),
         skirt_scale=(1.12,))
    pose(c, CAST_LEN)
    spin(c, 3, CAST_LEN)

    # death: the hover fails, it sinks, petals close and the halo falls still
    c = rig.clip('death', DEATH_LEN)
    pose(c, 0)
    pose(c, 6, 'out', body_pos=(0, 0.06, HOVER + 0.10), body=(-14, 0, 0), chest=(-12, 0, 0),
         head=(-20, 0, 0), arm_upper_L=(-70, -40, 0), arm_upper_R=(-70, 40, 0), skirt_scale=(1.15,))
    fin = dict(body_pos=(0, 0.02, -0.58), body=(26, 0, 9), chest=(34, 0, 8), head=(38, 0, 14),
               halo=(0, 0, 60), skirt=(-10, 0, 0), skirt_scale=(0.62,), tail1=(72, 0, 20),
               tail2=(30, 0, 20), arm_upper_L=(-30, -30, 0), arm_upper_R=(-40, 30, 0),
               arm_lower_L=(-20, 0, 0), arm_lower_R=(-20, 0, 0))
    pose(c, 24, 'in', **fin)
    pose(c, 28, 'out', **dict(fin, body_pos=(0, 0.02, -0.52), chest=(28, 0, 8)))
    pose(c, DEATH_LEN, 'in', **fin)
    c.key(0, halo=(0, 0, 0))


if __name__ == '__main__':
    run(build, id='bloom_oracle', kind='unit', race='verdant')
