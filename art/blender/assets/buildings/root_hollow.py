"""Root Hollow - Verdant Choir tier 2, spawns Mossback Treants.

Read at game size: the widest, lowest Verdant building - the hollow stump of a
giant tree with a jagged rim, a root-arch den at the front with two eyes
glowing in the dark, and a moss shell with a big team blossom on its back
(the Mossback's carapace, at building size).

Rootgrowth: `root_hollow.glb` (mature) and `root_hollow_sapling.glb`
(a low young stump, closed team buds, no shell).
"""
import os
import sys

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..'))
from lib import *  # noqa: E402,F403

FOOT = (4.0, 4.0)


def build(a, sapling=False):
    fx, fy = FOOT
    rng = random.Random(5)
    hz = grown(sapling, 1.0, 0.55)                 # the stump's height factor
    top = 2.1 * hz
    bark = grown(sapling, VD.bark, VD.bark_light)

    # ---- the stump -------------------------------------------------------------------------
    stump = lathe([(1.78, 0.0), (1.56, 0.45), (1.36, 1.25), (1.42, 1.95), (1.30, 2.12), (1.12, 2.02)],
                  10, bark, smooth=False, cap_top=False)
    stump.deform(lambda v: V(v.x * (1 + 0.07 * math.sin(v.z * 3 + math.atan2(v.y, v.x) * 3)),
                             v.y * (1 + 0.07 * math.cos(v.z * 2 + math.atan2(v.y, v.x) * 2)), v.z))
    stump.paint(lambda c, n, old: VD.bark_dark if c.z < 0.5 else None).vary(0.09, 2)
    a.add(stump.scale(1, 1, hz).move(0, 0.12, 0))
    a.add(prism(10, 1.2, 0.04, col=shade(VD.bark_dark, 0.45)).no_ao().move(0, 0.12, top * 0.86))
    # jagged rim: splinters of the broken trunk
    for i in range(9):
        ang = math.radians(i * 40 + rng.uniform(-8, 8))
        if abs(i - 6.75) < 0.6:
            continue
        ln = rng.uniform(0.45, 1.15) * grown(sapling, 1.0, 0.5)
        sp = thorn(ln, 0.26, 4, bend=0.12).color(VD.bark_light if i % 2 else VD.bark)
        orient(sp, V(math.cos(ang) * 0.18, math.sin(ang) * 0.18, 1.0))
        a.add(sp.move(math.cos(ang) * 1.24, 0.12 + math.sin(ang) * 1.24, top * 0.93))

    # ---- the den: root arch, dark mouth, eyes ---------------------------------------------------
    my = -1.30
    mh = grown(sapling, 1.0, 0.62)
    mouth = sphere(0.80, 8, 5, None, smooth=False, squash=(1.0, 0.42, 1.25 * mh))
    mouth.color(shade(VD.bark_dark, 0.5)).no_ao()
    a.add(mouth.move(0, my + 0.26, 0.55 * mh))
    if not sapling:
        a.add(sap_eyes(0.26, 0.11, 0.15).move(0.05, my - 0.02, 0.78))
    else:
        a.add(sphere(0.12, 6, 4).glow().move(0.05, my + 0.0, 0.42))
    for sg, lean in ((-1, 0.14), (1, -0.18)):
        root = vine([(sg * 1.25, my - 0.30, 0), (sg * 1.15, my - 0.15, 1.1 * mh),
                     (sg * 0.55 + lean, my - 0.05, 1.9 * mh), (lean, my + 0.2, 1.75 * mh)],
                    0.27, 0.15, n=5, col=VD.bark_light if not sapling else VD.bark, samples=7)
        a.add(root)
        t = thorn(0.5 * mh, 0.11, 4, bend=0.3)
        orient(t, V(sg * 0.7, -0.6, 0.5))
        a.add(t.move(sg * 1.08, my - 0.2, 1.2 * mh))

    # ---- the back: moss shell, blossoms, a sapling tree -----------------------------------------
    if not sapling:
        shell = blob(1.3, 2, 0.10, seed=9, squash=(1.05, 0.95, 0.50), col=VD.leaf)
        shell.paint(lambda c, n, old: VD.moss_dark if n.z > 0.86 else None).vary(0.08, 4)
        shell.cut(lambda c, n: n.z < -0.15)
        a.add(shell.rot(-10, 0, 0).move(0.05, 0.62, top + 0.02))
        for (x, y, ln) in ((0.7, 0.2, 0.5), (-0.75, 0.5, 0.55), (0.2, 1.3, 0.5), (-0.3, 0.1, 0.4)):
            t = thorn(ln, 0.11, 4, bend=0.2)
            orient(t, V(x * 0.5, 0.2, 1.0))
            a.add(t.move(x, y + 0.2, top + 0.5 - abs(x) * 0.25))
        a.add(bloom(0.95, 7, seed=1).rot(22, 8, 0).move(0.1, 0.55, top + 0.74))
        a.add(bloom(0.60, 6, seed=2).rot(38, -30, 0).move(-1.3, -0.72, top * 0.86))
        a.add(vine([(1.0, 1.05, top - 0.1), (1.2, 1.15, top + 0.7), (1.05, 1.1, top + 1.3)], 0.13, 0.06,
                   n=4, col=VD.bark_light, samples=4))
        a.add(canopy(0.62, seed=3).move(1.05, 1.1, top + 1.62))
        a.add(lantern(0.19, 0.5).move(1.55, -0.55, 1.75))
        a.add(vine([(1.25, -0.3, 1.9), (1.45, -0.45, 1.95), (1.55, -0.55, 1.75)], 0.06, 0.04, n=3,
                   samples=3))
    else:
        a.add(bud(0.40, seed=1).rot(-14, 0, 0).move(0.2, 1.1, top * 0.95))
        a.add(bud(0.32, seed=2).rot(20, -24, 0).move(-1.25, -0.55, top * 0.9))
        a.add(vine([(0.9, 0.9, top - 0.1), (1.0, 1.0, top + 0.4), (0.95, 0.95, top + 0.75)], 0.08, 0.04,
                   n=4, col=VD.bark_light, samples=3))
        for ang in (40, 220):
            a.add(leaf(0.5, 0.24, col=VD.leaf_bright, col2=VD.moss).rot(25, 0, ang)
                  .move(0.95, 0.95, top + 0.72))
    a.add(ground_roots(grown(sapling, 6, 4), 1.45, 1.92, th=0.24, seed=7, h=0.4, start=35.0,
                       avoid_front=True))

    a.point('spawn', (0, -fy / 2 - 0.3, 0))
    a.point('overhead', (0, 0, top + grown(sapling, 2.2, 1.2)))


if __name__ == '__main__':
    run(build, id='root_hollow', kind='building', race='verdant', footprint=FOOT,
        extra={'stage': 'mature', 'sapling_id': 'root_hollow_sapling'})
    run(lambda a: build(a, sapling=True), id='root_hollow_sapling', kind='building', race='verdant',
        footprint=FOOT, quick=True, extra={'stage': 'sapling', 'mature_id': 'root_hollow'})
