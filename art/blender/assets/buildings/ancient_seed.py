"""Ancient Seed - Verdant Choir tier 3, spawns Elder Walkers.

Read at game size: one giant pale seed standing on end in a claw of roots,
split by glowing cracks - something very big is about to come out of it.  A
sprout with a team blossom has already broken through the top.

Rootgrowth: `ancient_seed.glb` (mature) and `ancient_seed_sapling.glb`
(a smaller, still closed seed with a single hairline crack and a team bud).
"""
import os
import sys

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..'))
from lib import *  # noqa: E402,F403

FOOT = (4.0, 4.0)
PROFILE = [(0.0, 0.25), (0.78, 0.62), (1.30, 1.6), (1.42, 2.55), (1.12, 3.65), (0.55, 4.45), (0.0, 4.75)]
FLAT = 0.82


def build(a, sapling=False):
    fx, fy = FOOT
    k = grown(sapling, 1.0, 0.56)                  # seed size
    husk = mix(VD.bark_light, VD.thorn, 0.45)

    def radius(z):
        z /= k
        for (r0, z0), (r1, z1) in zip(PROFILE, PROFILE[1:]):
            if z0 <= z <= z1:
                return (r0 + (r1 - r0) * (z - z0) / (z1 - z0)) * k
        return 0.0

    def surf(z, ang, out=1.03):
        r = radius(z) * out
        an = math.radians(ang)
        return V(math.cos(an) * r, math.sin(an) * r * FLAT, z)

    # ---- the seed --------------------------------------------------------------------------
    seed = lathe(PROFILE, 9, husk, smooth=False)
    seed.paint(lambda c, n, old: VD.bark if c.z < 1.1 else (mix(husk, VD.thorn, 0.4) if c.z > 3.4 else None))
    seed.vary(0.08, 4)
    a.add(seed.scale(k, k * FLAT, k))
    # ribs down the husk
    for ang in (20, 160, 200, 340):
        pts = [surf(z * k, ang, 1.01) for z in (0.7, 1.6, 2.6, 3.6, 4.4)]
        a.add(tube(pts, 0.09 * k, n=3, col=VD.bark).flat())

    # ---- glowing cracks ------------------------------------------------------------------------
    def crack(path, th):
        a.add(tube([surf(z * k, ang) for z, ang in path], th * k, n=3).glow())
    if sapling:
        crack([(1.9, -92), (2.3, -84), (2.7, -95), (3.1, -88)], 0.06)
    else:
        crack([(0.9, -96), (1.5, -80), (2.0, -98), (2.6, -78), (3.1, -94), (3.7, -82), (4.2, -90)], 0.10)
        crack([(2.0, -98), (2.3, -122), (2.9, -134), (3.3, -150)], 0.07)
        crack([(2.6, -78), (2.8, -54), (2.5, -34), (2.7, -16)], 0.07)
        crack([(1.4, 84), (2.0, 98), (2.7, 82), (3.3, 96)], 0.08)
        a.add(sphere(0.42, 7, 4).glow().scale(1, 0.4, 1.3).move(*surf(2.05, -98, 0.93)))

    # ---- the root claw holding it -----------------------------------------------------------------
    n_root = grown(sapling, 6, 4)
    for i in range(n_root):
        ang = 360.0 * i / n_root + grown(sapling, 30, 45)
        if abs((ang + 90 + 180) % 360 - 180) < 25:
            ang += 28
        an = math.radians(ang)
        d = V(math.cos(an), math.sin(an), 0)
        hz = (1.7 + 0.5 * (i % 2)) * k
        grip = surf(hz, ang, 1.06)
        v = vine([d * 1.68, d * 1.62 + V(0, 0, hz * 0.75), grip + d * 0.25 + V(0, 0, 0.3 * k), grip],
                 0.26 * (0.7 + 0.3 * k), 0.10, n=5, col=VD.bark_dark if i % 2 else VD.bark, samples=6)
        a.add(v)
        t = thorn(0.45 * (0.6 + 0.4 * k), 0.10, 4, bend=0.25)
        orient(t, d + V(0, 0, 0.5))
        a.add(t.move(*(d * 1.6 + V(0, 0, hz * 0.6))))
    a.add(mound(1.45, 0.5, seed=3, col=VD.bark_dark, top=VD.bark, sub=1))

    # ---- the sprout through the top ---------------------------------------------------------------
    top = V(0, 0, 4.6 * k)
    if sapling:
        a.add(bud(0.40, seed=2).move(0, 0, top.z - 0.05))
        for sg in (-1, 1):
            a.add(bud(0.26, seed=sg + 2).move(sg * 1.2, -1.05, 0.02))   # seated on the ground
    else:
        tip = top + V(0.25, -0.2, 1.25)
        a.add(vine([top - V(0, 0, 0.4), top + V(0.3, 0.1, 0.6), tip], 0.22, 0.12, n=5, col=VD.leaf,
                   samples=4))
        for ang, ln in ((30, 1.25), (150, 1.1), (265, 1.0)):
            lf = leaf(ln, ln * 0.45, fold=0.3, droop=0.35, col=VD.leaf, col2=VD.moss_dark)
            a.add(lf.rot(24, 0, 0).rot(0, 0, ang).move(top.x + 0.15, top.y, top.z + 0.45))
        a.add(bloom(1.0, 7, seed=3, cup=18.0).rot(24, 0, 0).move(tip.x, tip.y - 0.05, tip.z + 0.05))
        for (x, y, z, r, rot_) in ((-1.35, -1.25, 0.95, 0.5, (36, -30, 0)), (1.4, 0.9, 1.3, 0.48, (0, 40, 0))):
            a.add(vine([(x * 0.8, y * 0.8, 0.2), (x, y, z * 0.6), (x, y, z)], 0.11, 0.07, n=4,
                       col=VD.bark_light, samples=3))
            a.add(bloom(r, 6, seed=5).rot(*rot_).move(x, y, z + 0.05))
        a.add(lantern(0.2, 0.45).move(1.2, -1.2, 1.55))
        a.add(vine([(1.5, -1.3, 0), (1.5, -1.35, 1.2), (1.2, -1.2, 1.55)], 0.08, 0.05, n=3, samples=4))

    a.point('spawn', (0, -fy / 2 - 0.3, 0))
    a.point('overhead', (0, 0, grown(sapling, 6.8, 3.6)))


if __name__ == '__main__':
    run(build, id='ancient_seed', kind='building', race='verdant', footprint=FOOT,
        extra={'stage': 'mature', 'sapling_id': 'ancient_seed_sapling'})
    run(lambda a: build(a, sapling=True), id='ancient_seed_sapling', kind='building', race='verdant',
        footprint=FOOT, quick=True, extra={'stage': 'sapling', 'mature_id': 'ancient_seed'})
