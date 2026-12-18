"""Pollen Spire - Verdant Choir tier 1, spawns Seedcasters.

Read at game size: the tallest, thinnest Verdant building - two stalks twisted
round each other, carrying one huge team-colour trumpet flower that points up
and forward like a cannon (the Seedcaster's head, grown to tower size).

Rootgrowth: `pollen_spire.glb` (mature) and `pollen_spire_sapling.glb`
(one short stalk with a closed team bud).
"""
import os
import sys

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..'))
from lib import *  # noqa: E402,F403

FOOT = (4.0, 4.0)


def build(a, sapling=False):
    fx, fy = FOOT
    H = grown(sapling, 5.0, 2.3)

    a.add(mound(grown(sapling, 1.2, 0.9), grown(sapling, 0.85, 0.55), seed=2, col=VD.bark_dark,
                top=VD.bark))
    a.add(ground_roots(grown(sapling, 6, 4), 0.75, 1.85, th=grown(sapling, 0.17, 0.12), seed=4))

    # ---- the twisted stalks ---------------------------------------------------------------
    s1, pts = spiral(H, 0.55, 0.10, turns=1.2, th0=grown(sapling, 0.34, 0.24),
                     th1=grown(sapling, 0.17, 0.10), n=6, samples=12, col=VD.bark, lean=(0.0, 0.25))
    a.add(s1)
    if not sapling:
        s2, pts2 = spiral(H * 0.93, 0.55, 0.12, turns=1.2, th0=0.28, th1=0.13, n=5, samples=12,
                          col=VD.bark_light, lean=(0.0, 0.25))
        s2.rot(0, 0, 180)
        a.add(s2)
        a.add(thorns_on(pts, (0, 0, 2.5), length=0.5, r=0.10, seed=3, every=2, skip=0.1))
        a.add(thorns_on([p.copy() for p in pts2], (0, 0, 2.5), length=0.42, r=0.09, seed=6, every=3,
                        skip=0.0).rot(0, 0, 180))
    top = pts[-1]

    # ---- leaves up the stalk ------------------------------------------------------------------
    for k, ang, ln in ((4, 200, 1.15), (7, 40, 1.0), (9, 130, 0.9), (10, 300, 0.8)) if not sapling else \
            ((6, 210, 0.8), (9, 40, 0.7)):
        p = pts[k]
        lf = leaf(ln, ln * 0.46, fold=0.3, droop=0.35, col=VD.leaf, col2=VD.moss_dark)
        a.add(lf.rot(22, 0, 0).rot(0, 0, ang).move(*p))

    if sapling:
        a.add(bud(0.44, seed=1).rot(12, 0, 0).move(top.x, top.y, top.z - 0.05))
        a.add(sphere(0.14, 6, 4).glow().move(0.45, -0.62, 0.62))
    else:
        # ---- the trumpet: pod cannon ringed with team petals, a loaded seed glowing inside ------
        pod = lathe([(0.0, -0.15), (0.38, 0.0), (0.72, 0.42), (0.76, 0.92), (0.52, 1.34), (0.60, 1.54)],
                    8, VD.bark_light, smooth=False)
        pod.paint(lambda c, n, old: VD.bark if c.z < 0.3 else None).vary(0.07, 5)
        head = join(pod,
                    prism(8, 0.50, 0.03, col=shade(VD.bark_dark, 0.5)).no_ao().move(0, 0, 1.46),
                    sphere(0.36, 8, 5).glow().scale(1, 1, 0.7).move(0, 0, 1.50),
                    flower(1.42, petals=7, cup=38.0, core_r=0.0, seed=4, droop=0.08,
                           glow_core=False).move(0, 0, 1.44))
        for k in range(5):
            ang = k * 1.256 + 0.4
            t = thorn(0.5, 0.11, 4, bend=0.25)
            orient(t, V(math.cos(ang), math.sin(ang), 0.1))
            head.extend(t.move(math.cos(ang) * 0.66, math.sin(ang) * 0.66, 0.6))
        head.rot(40, 0, 0).move(top.x, top.y + 0.15, top.z - 0.25)
        a.add(head)
        # sap lanterns and a low side blossom
        a.add(lantern(0.2, 0.55).move(pts[8].x + 0.45, pts[8].y + 0.1, pts[8].z + 0.2))
        a.add(vine([pts[8], pts[8] + V(0.3, 0.05, 0.3), pts[8] + V(0.45, 0.1, 0.2)], 0.07, 0.04, n=3,
                   samples=3))
        a.add(vine([(-0.7, -0.5, 0.4), (-1.15, -0.8, 1.0), (-1.2, -0.95, 1.5)], 0.13, 0.07, n=4,
                   col=VD.bark_light, samples=4))
        a.add(bloom(0.62, 6, seed=2).rot(34, -18, 0).move(-1.2, -1.0, 1.55))
        a.add(sphere(0.16, 6, 4).glow().move(0.62, -0.8, 0.5))

    a.point('spawn', (0, -fy / 2 - 0.3, 0))
    a.point('overhead', (0, 0, H + grown(sapling, 2.0, 1.2)))


if __name__ == '__main__':
    run(build, id='pollen_spire', kind='building', race='verdant', footprint=FOOT,
        extra={'stage': 'mature', 'sapling_id': 'pollen_spire_sapling'})
    run(lambda a: build(a, sapling=True), id='pollen_spire_sapling', kind='building', race='verdant',
        footprint=FOOT, quick=True, extra={'stage': 'sapling', 'mature_id': 'pollen_spire'})
