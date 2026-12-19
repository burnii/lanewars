"""Moonpetal Shrine - Verdant Choir tier 2, spawns Bloom Oracles.

Read at game size: the only pale Verdant building - a ring of tall cream
"moon petals" standing open like a lotus round a glowing sap pool, a team
rosette lying between them, and a sap moon held up over the middle.

Rootgrowth: `moonpetal_shrine.glb` (mature) and `moonpetal_shrine_sapling.glb`
(the petals still closed into one pale bud, team buds round its foot).
"""
import os
import sys

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..'))
from lib import *  # noqa: E402,F403

FOOT = (4.0, 4.0)


def moon_petal(ln, width, flare, shade_k, cup=0.34):
    """One standing moon petal, built lying along +Y with its inside facing +Z.

    A real petal surface instead of a flat kite: five points across a cupped section, six
    rows along a spoon-shaped outline, a belly that swells outwards and a tip that flares
    out (`flare` > 0, open flower) or curls in (`flare` < 0, closed bud).  Smooth-shaded, so
    it reads as a curved shell; cream at the tip, warmer at the foot; a rib down the back."""
    from lib.geom import PALETTE
    rows = ((0.0, 0.42), (0.22, 0.86), (0.45, 1.0), (0.68, 0.80), (0.88, 0.42))
    xs = (-1.0, -0.55, 0.0, 0.55, 1.0)
    p = Part()

    def zc(t):                                    # the petal's back line
        return -0.10 * ln * math.sin(math.pi * min(1.0, t * 1.15)) - flare * ln * max(0.0, t - 0.55) ** 2 * 2.2
    for t, k in rows:
        w = width * 0.5 * k
        for x in xs:
            p.verts.append(V(x * w, t * ln, zc(t) + cup * w * (x * x)))
    tip = len(p.verts)
    p.verts.append(V(0, ln, zc(1.0)))
    base = VD.petal if shade_k == 0 else mix(VD.petal, VD.thorn, 0.55)

    def col(t):
        return mix(mix(VD.thorn, VD.bark_light, 0.25), base, min(1.0, 0.35 + t * 1.3))
    for r in range(len(rows) - 1):
        for c in range(4):
            i = r * 5 + c
            p.faces.append((i, i + 1, i + 6, i + 5))
            p.fa.append([col((rows[r][0] + rows[r + 1][0]) / 2), PALETTE, True, 75.0, False])
    last = (len(rows) - 1) * 5
    for c in range(4):
        p.faces.append((last + c, last + c + 1, tip))
        p.fa.append([col(0.95), PALETTE, True, 75.0, False])
    p.double_sided(under=0.90)
    rib = tube([(0, 0.0, zc(0.0) - 0.04), (0, ln * 0.45, zc(0.45) - 0.05), (0, ln * 0.9, zc(0.9) - 0.02)],
               [0.085, 0.06, 0.02], n=3, col=mix(VD.thorn, VD.bark_light, 0.35), smooth=False)
    p.extend(rib.no_ao())
    return p


def build(a, sapling=False):
    fx, fy = FOOT

    # ---- root dais with the pool ---------------------------------------------------------
    dais = lathe([(1.72, 0.0), (1.62, 0.26), (1.22, 0.44), (1.0, 0.40)], 10, VD.bark_dark,
                 smooth=False, cap_top=False)
    dais.paint(lambda c, n, old: VD.bark if n.z > 0.4 else None).vary(0.08, 3)
    a.add(dais)
    a.add(prism(10, 1.02, 0.04, col=VD.bark_dark).move(0, 0, 0.34))
    a.add(ground_roots(grown(sapling, 6, 4), 1.4, 1.8, th=0.16, seed=3, h=0.28, start=30.0,
                       avoid_front=True))

    if not sapling:
        # team rosette lying open on the dais; its core is the glowing pool
        a.add(flower(1.62, petals=6, cup=24.0, core_r=0.0, seed=2, droop=0.10, glow_core=False)
              .rot(0, 0, 30).move(0, 0, 0.42))
        a.add(prism(10, 0.80, 0.06).glow().move(0, 0, 0.44))
        # the moon petals: six tall cream petals, tips flaring outwards
        for k in range(6):
            ln = 3.5 if k % 2 == 0 else 2.9
            p = moon_petal(ln, ln * 0.46, 0.20, k % 2)
            p.rot(80 if k % 2 == 0 else 74, 0, 0).move(0, 0.70, 0.38).rot(0, 0, 60 * k)
            a.add(p)
        # the sap moon on three thin stems
        for k in range(3):
            ang = math.radians(120 * k + 90)
            c, s = math.cos(ang), math.sin(ang)
            a.add(vine([(c * 0.62, s * 0.62, 0.4), (c * 0.75, s * 0.75, 1.3), (c * 0.5, s * 0.5, 2.0),
                        (c * 0.2, s * 0.2, 2.2)], 0.07, 0.045, n=4, col=VD.bark_light, samples=6))
        a.add(sphere(0.46, 8, 6).glow().move(0, 0, 2.42))
        a.add(lathe([(0.42, -0.16), (0.50, 0.0), (0.42, 0.08)], 8, VD.bark_light, cap_bottom=False,
                    cap_top=False).move(0, 0, 2.30))
        for (x, y) in ((1.45, -1.3), (-1.5, -1.15)):            # small moon flowers by the path
            a.add(flower(0.34, petals=5, cup=30.0, seed=7, team=False, col=VD.petal).move(x, y, 0.3))
            a.add(vine([(x, y, 0), (x, y, 0.3)], 0.05, 0.04, n=3, samples=2))
    else:
        a.add(sphere(0.5, 8, 4).glow().scale(1, 1, 0.3).move(0, 0, 0.42))
        for k in range(5):                                       # closed pale bud
            p = moon_petal(2.3, 1.25, -0.22, k % 2, cup=0.5)
            p.rot(80, 0, 0).move(0, 0.55, 0.38).rot(0, 0, 72 * k)
            a.add(p)
        for k in range(3):
            ang = math.radians(120 * k - 30)
            a.add(bud(0.34, seed=k).rot(0, 0, 0).move(math.cos(ang) * 1.28, math.sin(ang) * 1.28, 0.36))

    a.point('spawn', (0, -fy / 2 - 0.3, 0))
    a.point('overhead', (0, 0, grown(sapling, 4.6, 3.3)))


if __name__ == '__main__':
    run(build, id='moonpetal_shrine', kind='building', race='verdant', footprint=FOOT,
        extra={'stage': 'mature', 'sapling_id': 'moonpetal_shrine_sapling'})
    run(lambda a: build(a, sapling=True), id='moonpetal_shrine_sapling', kind='building',
        race='verdant', footprint=FOOT, quick=True,
        extra={'stage': 'sapling', 'mature_id': 'moonpetal_shrine'})
