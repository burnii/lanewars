"""Bramble Nest - Verdant Choir tier 1, spawns Thornlings.

Read at game size: a dark woven dome of thorny vines with a glowing hollow,
one tall curling spire, and big team-colour blossoms on top.  Nothing is
straight or symmetrical - the opposite of a Highmark house.
"""
import os
import sys

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..'))
from lib import *  # noqa: E402,F403

FOOT = (4.0, 4.0)


def build(a, foot=FOOT):
    fx, fy = foot
    s = min(fx, fy) / 4.0               # everything scales with the footprint
    rng = random.Random(11)
    C = V(0, 0.1 * s, 0)

    # ---- mound: the dark heart ---------------------------------------------------
    mound = blob(1.32 * s, 2, 0.07, seed=3, squash=(1.08, 1.0, 0.92), col=VD.bark_dark)
    mound.move(0, 0, 0.42 * s)
    mound.deform(lambda v: V(v.x, v.y, max(0.0, v.z)))
    mound.cut(lambda c, n: c.z < 0.03)
    mound.paint(lambda c, n, old: VD.moss_dark if (n.z > 0.9 and c.x < 0.0) else
                (VD.bark if n.z > 0.35 else None))
    mound.vary(0.08, 5)
    a.add(mound.move(*C))

    # ---- woven vines arcing over it, bristling with thorns ----------------------------
    arcs = [(-78, 0.05), (-40, -0.20), (-8, 0.15), (28, -0.1), (62, 0.2), (98, -0.15), (132, 0.1)]
    for i, (ang, skew) in enumerate(arcs):
        a0 = math.radians(ang)
        a1 = a0 + math.pi + skew * 2.2
        r0, r1 = 1.72 * s * rng.uniform(0.92, 1.0), 1.72 * s * rng.uniform(0.9, 1.0)
        p0 = V(math.cos(a0) * r0, math.sin(a0) * r0, 0.0)
        p3 = V(math.cos(a1) * r1, math.sin(a1) * r1, 0.0)
        top = (1.55 + 0.32 * rng.random()) * s
        off = V(rng.uniform(-0.25, 0.25), rng.uniform(-0.25, 0.25), 0) * s
        ctrl = [p0, p0 * 0.95 + V(0, 0, top * 1.25) + off, p3 * 0.95 + V(0, 0, top * 1.25) + off, p3]
        th = (0.15 + 0.05 * rng.random()) * s
        col = VD.bark if i % 2 == 0 else VD.bark_light
        v = vine(ctrl, th, th * 0.7, n=5, col=col, samples=8)
        a.add(v.move(*C))
        pts = bezier(ctrl, 10)
        for k in (2, 4, 6, 8):
            if rng.random() < 0.22:
                continue
            p = pts[k]
            d = (p - V(0, 0, 0.5 * s)).normalized() + V(rng.uniform(-0.4, 0.4), rng.uniform(-0.4, 0.4), 0.15)
            t = thorn(rng.uniform(0.34, 0.52) * s, 0.085 * s, 4, bend=0.22)
            orient(t, d)
            a.add(t.move(*(p + C + d.normalized() * th * 0.5)))

    # ---- the hollow: dark mouth with a sap glow deep inside ---------------------------------
    my = -1.20 * s
    mouth = sphere(0.62 * s, 8, 5, VD.bark_dark, smooth=False, squash=(1.0, 0.45, 1.15))
    mouth.color(shade(VD.bark_dark, 0.55)).no_ao()
    a.add(mouth.move(0.05 * s, my + 0.16 * s, 0.50 * s))
    a.add(sphere(0.17 * s, 6, 4).glow().move(-0.12 * s, my + 0.02 * s, 0.62 * s))
    a.add(sphere(0.11 * s, 6, 4).glow().move(0.22 * s, my + 0.0 * s, 0.50 * s))
    for sg, lean in ((-1, 0.12), (1, -0.2)):
        root = vine([(sg * 0.95 * s, my - 0.45 * s, 0), (sg * 0.9 * s, my - 0.1 * s, 0.9 * s),
                     (sg * 0.45 * s + lean, my + 0.0 * s, 1.5 * s), (lean * s, my + 0.25 * s, 1.38 * s)],
                    0.21 * s, 0.12 * s, n=5, col=VD.bark_light, samples=7)
        a.add(root)
        tf = thorn(0.4 * s, 0.09 * s, 4, bend=0.3)
        orient(tf, V(sg * 0.7, -0.6, 0.5))
        a.add(tf.move(sg * 0.86 * s, my - 0.12 * s, 0.95 * s))

    # ---- the spire: one tall curling tendril with a sap lantern --------------------------------
    sp = [(0.95 * s, 0.85 * s, 0.5 * s), (1.6 * s, 1.1 * s, 2.6 * s), (1.1 * s, 0.7 * s, 5.2 * s),
          (-0.25 * s, 0.25 * s, 4.9 * s), (0.0 * s, 0.3 * s, 3.7 * s)]
    a.add(vine(sp, 0.24 * s, 0.05 * s, n=5, col=VD.bark, samples=11))
    spts = bezier(sp, 11)
    tip = spts[-1]
    a.add(sap_pod(0.22 * s).move(tip.x, tip.y, tip.z + 0.02))
    for k, ang in ((3, 200), (5, 60), (7, 310)):
        p = spts[k]
        t = thorn(0.42 * s, 0.08 * s, 4, bend=0.25)
        orient(t, V(math.cos(math.radians(ang)), math.sin(math.radians(ang)), 0.35))
        a.add(t.move(*p))
    for k, ang in ((6, 150), (8, 20), (9, 250)):
        p = spts[k]
        lf = leaf(0.55 * s, 0.26 * s, fold=0.3, droop=0.3, col=VD.leaf_bright, col2=VD.moss)
        lf.rot(18, 0, 0).rot(0, 0, ang)
        a.add(lf.move(*p))

    # ---- blossoms: the team colour ----------------------------------------------------------------
    blooms = [((-0.42, 0.25, 1.62), 0.98, (26, -12, 0), 7), ((0.80, -0.55, 1.28), 0.62, (40, 22, 0), 6),
              ((-1.15, -0.55, 0.95), 0.50, (38, -34, 0), 6)]
    for i, (pos, r, rot_, n) in enumerate(blooms):
        f = flower(r * s, petals=n, cup=20.0, seed=20 + i, droop=0.12, core_r=r * s * 0.26)
        f.rot(*rot_)
        a.add(f.move(pos[0] * s + C.x, pos[1] * s + C.y, pos[2] * s))
        for k in range(3):                   # leaf collar under each bloom
            lf = leaf(r * s * 0.9, r * s * 0.42, fold=0.25, droop=0.35, col=VD.leaf, col2=VD.moss_dark)
            lf.rot(6, 0, 0).rot(0, 0, 120 * k + 40 * i).rot(*rot_)
            a.add(lf.move(pos[0] * s + C.x, pos[1] * s + C.y, pos[2] * s - 0.06 * s))

    # ---- hanging sap pods and ground roots ----------------------------------------------------------
    for (x, y, z, r) in ((1.42, -0.35, 1.05, 0.17), (-1.3, 0.75, 1.1, 0.15)):
        a.add(sap_pod(r * s).move(x * s, y * s, z * s))
        a.add(vine([(x * s * 0.8, y * s * 0.8, (z + 0.45) * s), (x * s, y * s, (z + 0.3) * s),
                    (x * s, y * s, z * s)], 0.045 * s, 0.03 * s, n=3, col=VD.bark_light, samples=3))
    for ang in (15, 100, 170, 235, 300):
        a0 = math.radians(ang + rng.uniform(-10, 10))
        d = V(math.cos(a0), math.sin(a0), 0)
        L = rng.uniform(1.6, 1.9) * s
        side = V(-d.y, d.x, 0) * rng.uniform(-0.3, 0.3) * s
        a.add(vine([d * 1.0 * s + V(0, 0, 0.35 * s), d * 1.4 * s + side + V(0, 0, 0.22 * s),
                    d * L + side * 1.5 + V(0, 0, 0.03)], 0.16 * s, 0.04 * s, n=4, col=VD.bark,
                   samples=4))

    a.point('spawn', (0, -fy / 2 - 0.3, 0))
    a.point('overhead', (0, 0, 4.9 * s))


if __name__ == '__main__':
    run(build, id='bramble_nest', kind='building', race='verdant', footprint=FOOT)
