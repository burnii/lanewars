"""Mossback Treant - Verdant Choir tier 2.  Heavy, regenerates out of combat.

Read at game size: the only wide, low, four-legged Verdant shape - a walking
log with a moss carapace, tusks, and two team blossoms riding on its back.
Extra clip `regen` (loop): the sap heart on its back swells and pulses.
"""
import os
import sys

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..'))
from lib import *  # noqa: E402,F403


def build(a):
    rig = Quadruped(length=1.25, height=1.12, width=0.52, knee=0.5, neck=(0, -0.38, -0.06),
                    head_len=0.5, tail_len=0.35, hip_drop=0.14, feet=0.14)
    a.rig = rig
    J = rig.J
    heart_p = V(0.05, 0.12, 1.66)
    rig.bone('heart', heart_p, heart_p + V(0, 0, 0.2), 'body')

    def spine_w(v):                       # blend chest <-> body <-> hips along the back
        if v.y < -0.35:
            return {'chest': 1.0}
        if v.y > 0.35:
            return {'hips': 1.0}
        return {'body': 1.0}

    # ---- trunk body with a moss carapace --------------------------------------------
    body = blob(0.66, 2, 0.07, seed=6, squash=(1.0, 1.62, 0.84), col=VD.bark)
    body.paint(lambda c, n, old: VD.bark_dark if n.z < -0.4 else (VD.bark_light if n.z > 0.3 else None))
    body.vary(0.07, 3)
    a.add(body.move(0, 0.02, 1.12).weight_fn(spine_w))
    shell = blob(0.60, 2, 0.10, seed=9, squash=(1.08, 1.60, 0.46), col=VD.leaf)
    shell.paint(lambda c, n, old: VD.moss_dark if n.z > 0.86 else None).vary(0.08, 4)
    shell.cut(lambda c, n: n.z < -0.2)
    a.add(shell.move(0, 0.06, 1.50).weight_fn(spine_w))
    for i, (x, y, ln) in enumerate(((0.0, -0.55, 0.30), (-0.05, -0.15, 0.36), (0.42, 0.25, 0.30),
                                    (-0.40, 0.55, 0.32), (0.05, 0.85, 0.30), (-0.52, -0.30, 0.26))):
        t = thorn(ln, 0.07, 4, bend=0.2)
        orient(t, V(x * 0.8, 0.25, 1.0))
        a.add(t.move(x, y, 1.66 - abs(x) * 0.35 - abs(y) * 0.12), 'body' if abs(y) < 0.35 else
              ('chest' if y < 0 else 'hips'))
    # team blossoms on the back, a sapling at the rear, the sap heart
    a.add(bloom(0.46, 6, seed=1).rot(18, -24, 0).move(-0.34, -0.42, 1.74), 'chest')
    a.add(bloom(0.38, 6, seed=2).rot(-14, 26, 0).move(0.36, 0.52, 1.72), 'hips')
    a.add(vine([(0, 0, 0), (0.05, 0.05, 0.3), (-0.04, 0.1, 0.55)], 0.06, 0.03, n=4,
               col=VD.bark_light, samples=4).move(-0.22, 0.78, 1.60), 'hips')
    a.add(canopy(0.30, seed=3).move(-0.26, 0.88, 2.26), 'hips')
    a.add(sphere(0.19, 7, 5, None).glow().move(*heart_p), 'heart')
    a.add(lathe([(0.25, -0.04), (0.20, 0.06)], 7, VD.bark_dark, cap_bottom=False, cap_top=False)
          .move(*heart_p), 'body')

    # ---- head: heavy wedge, tusks, lopsided glowing eyes ------------------------------
    hc = J['neck'] + V(0, -0.20, -0.02)
    a.add(blob(0.34, 1, 0.08, seed=2, squash=(1.0, 1.0, 0.9), col=VD.bark).move(0, -0.62, 1.10), 'neck')
    head = blob(0.36, 2, 0.06, seed=5, squash=(1.02, 1.25, 0.80), col=VD.bark_light)
    head.paint(lambda c, n, old: VD.moss_dark if n.z > 0.8 else (VD.bark_dark if n.z < -0.3 else None))
    a.add(head.vary(0.06, 1).move(*hc), 'head')
    a.add(sap_eyes(0.19, 0.06, 0.08).move(hc.x, hc.y - 0.37, hc.z + 0.08), 'head')
    a.add(box(0.36, 0.08, 0.07, col=VD.bark_dark, center=True).move(hc.x, hc.y - 0.40, hc.z - 0.14), 'head')
    for sg in (-1, 1):
        tk = thorn(0.42, 0.075, 4, bend=-0.45)
        orient(tk, V(sg * 0.35, -1.0, 0.1))
        a.add(tk.move(hc.x + sg * 0.26, hc.y - 0.25, hc.z - 0.16), 'head')
    a.add(leaf(0.3, 0.16, col=VD.leaf_bright, col2=VD.moss).rot(40, 0, 150).move(hc.x + 0.1, hc.y, hc.z + 0.26), 'head')

    # ---- four trunk legs with root toes -------------------------------------------------
    for leg in ('FL', 'FR', 'HL', 'HR'):
        up = ('front_upper_' if leg[0] == 'F' else 'hind_upper_') + leg[1]
        lo = ('front_lower_' if leg[0] == 'F' else 'hind_lower_') + leg[1]
        top, kn, hoof = J['top_' + leg], J['knee_' + leg], J['hoof_' + leg]
        a.add(limb(top + V(0, 0, 0.12), kn, hoof, 0.25, 0.19, 0.17, up, lo, n=6,
                   col=VD.bark, bulge=1.15))
        pad = lathe([(0.25, 0.0), (0.26, 0.07), (0.19, 0.17), (0.0, 0.19)], 6, VD.bark_dark)
        a.add(pad.move(hoof.x, hoof.y, 0), 'foot_' + leg)
        for k in (-1, 0, 1):
            toe = thorn(0.16, 0.06, 3, bend=0.0)
            a.add(toe.rot(-100, 0, k * 38).move(hoof.x + k * 0.12, hoof.y - 0.17 + abs(k) * 0.07, 0.06),
                  'foot_' + leg)
    a.add(vine([(0, 0, 0), (0, 0.2, -0.05), (0.04, 0.34, -0.22)], 0.10, 0.03, n=4, samples=4)
          .move(*J['tail']), 'tail')

    a.point('overhead', (0, 0, 2.7))
    a.point('hit', (0, -1.5, 0.9))

    # =========================================================== animation ====
    c = rig.clip('idle', IDLE_LEN, loop=True)
    c.key(0, body_pos=(0, 0, 0), body=(0, 0, 0), neck=(0, 0, 0), head=(0, 0, 0), tail=(0, 0, 0),
          heart_scale=(1.0,))
    c.key(30, body_pos=(0, 0, -0.035), body=(1.5, 0, 0), neck=(6, 0, 0), head=(3, 0, -9), tail=(0, 0, 14),
          heart_scale=(1.12,))
    c.key(46, head=(-2, 0, 7), tail=(0, 0, -12))
    c.close_loop()

    c = rig.clip('walk', WALK_LEN, loop=True)
    rig.add_gait(c, stride=1.15, gait='walk', lift=0.17, bob=0.03, pitch=1.8, sway=0.035, head_nod=5)
    for f in (0, 6, 12, 18, 24):
        w = 2 * math.pi * f / WALK_LEN
        c.key(f, head=(4 * math.cos(2 * w), 0, 6 * math.sin(w)), tail=(0, 0, 16 * math.sin(w)),
              heart_scale=(1.0,))

    # rear back, then gore forward with the tusks: hit at ATTACK_HIT
    c = rig.clip('attack', ATTACK_LEN, hit=ATTACK_HIT)
    rest = dict(body_pos=(0, 0, 0), body=(0, 0, 0), chest=(0, 0, 0), neck=(0, 0, 0), head=(0, 0, 0),
                tail=(0, 0, 0), foot_FL_pos=(0, 0, 0), foot_FR_pos=(0, 0, 0), heart_scale=(1.0,))
    c.key(0, **rest)
    c.key(8, 'out', **dict(rest, body_pos=(0, 0.14, 0.03), body=(-9, 0, 0), chest=(-6, 0, 0),
                           neck=(-30, 0, 0), head=(-14, 0, 0), tail=(-20, 0, 0),
                           foot_FL_pos=(0, 0.04, 0.26), foot_FR_pos=(0, 0.03, 0.17)))
    c.key(ATTACK_HIT, 'in3', **dict(rest, body_pos=(0, -0.17, -0.15), body=(7, 0, 0), chest=(6, 0, 0),
                                    neck=(26, 0, 0), head=(-22, 0, 0), tail=(18, 0, 0),
                                    foot_FL_pos=(0, -0.16, 0)))
    c.copy_pose(ATTACK_HIT, 15, 'linear')
    c.key(15, body_pos=(0, -0.16, -0.13))
    c.key(23, **dict(rest, body_pos=(0, -0.08, -0.03), neck=(8, 0, 0), foot_FL_pos=(0, -0.10, 0.10)))
    c.key(ATTACK_LEN, **rest)

    # legs give way one side first, crashes onto its belly, head drops
    c = rig.clip('death', DEATH_LEN)
    c.key(0, **rest)
    c.key(6, 'out', **dict(rest, body_pos=(0, 0.08, 0.0), body=(-8, 0, 0), neck=(-22, 0, 0),
                           foot_FL_pos=(0, 0, 0.13), foot_FR_pos=(0, -0.04, 0.16)))
    c.key(16, 'smooth', **dict(rest, body_pos=(0.10, 0.04, -0.28), body=(3, 13, 0), neck=(14, 0, 10),
                               foot_FL_pos=(0.10, -0.10, 0), foot_FR_pos=(-0.04, 0.02, 0),
                               foot_HL_pos=(0.12, 0.08, 0), heart_scale=(0.8,)))
    fin = dict(rest, body_pos=(0.06, 0.0, -0.52), body=(3, 5, 0), neck=(16, 0, 16), head=(-10, 0, 10),
               tail=(30, 0, 0), foot_FL_pos=(0.26, -0.22, 0), foot_FR_pos=(-0.26, -0.16, 0),
               foot_HL_pos=(0.26, 0.20, 0), foot_HR_pos=(-0.24, 0.24, 0), heart_scale=(0.35,))
    c.key(26, 'in', **fin)
    c.key(30, 'out', **dict(fin, body_pos=(0.06, 0.0, -0.47), neck=(10, 0, 16)))
    c.key(DEATH_LEN, 'in', **fin)

    # out-of-combat regeneration: the sap heart swells and pulses (looping overlay clip)
    c = rig.clip('regen', IDLE_LEN, loop=True)
    for f, s, z in ((0, 1.0, 0.0), (10, 1.7, -0.02), (22, 1.15, -0.035), (32, 1.75, -0.02), (46, 1.1, 0.0)):
        c.key(f, heart_scale=(s,), body_pos=(0, 0, z), neck=(4 * (s - 1), 0, 0), head=(0, 0, 0),
              tail=(0, 0, 10 * (s - 1)))
    c.close_loop()


if __name__ == '__main__':
    run(build, id='mossback_treant', kind='unit', race='verdant', ao_dist=0.4)
