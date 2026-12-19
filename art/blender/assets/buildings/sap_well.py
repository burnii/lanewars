"""Sap Well - Verdant Choir economy building (raises income, drips Sap).

Read at game size: a wide glowing amber pool in a ring of roots - the biggest
glow in the Verdant base - under a root arch with a fat drip pod and a team
blossom on top.

`work` animation (60 frames, loop) - the library's example of a building clip:
the pod swells, a drop falls into the pool, the pool pulses.  Bones: `pod`,
`drop`, `pool` under `root`; everything else is static on `root`.

Rootgrowth: `sap_well.glb` (mature) and `sap_well_sapling.glb` (small pool,
one hooked sprout with a team bud).  Both have `work`.
"""
import os
import sys

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..'))
from lib import *  # noqa: E402,F403

FOOT = (4.0, 4.0)
WORK_LEN = 60


def grounded(part):
    """Rigged assets are not clamped to the ground by finalize: do it here."""
    return part.deform(lambda v: V(v.x, v.y, max(0.0, v.z)))


def build(a, sapling=False):
    fx, fy = FOOT
    R = grown(sapling, 1.0, 0.62)                 # pool size
    pool_z = 0.44
    hang = grown(sapling, V(0, 0.12, 2.42), V(-0.2, 0.55, 1.55))        # where the pod hangs from
    pod_p = hang + V(0, 0, grown(sapling, -0.78, -0.22))
    drop_p = hang + V(0, 0, grown(sapling, -1.18, -0.46))

    # the rig must exist before parts are added to its bones
    rig = Rig()
    a.rig = rig
    rig.bone('pool', (0, 0, pool_z), (0, 0, pool_z + 0.4), 'root')
    rig.bone('pod', pod_p + V(0, 0, 0.3), pod_p, 'root')
    rig.bone('drop', drop_p, drop_p + V(0, 0, 0.2), 'root')

    # ---- root ring and the pool --------------------------------------------------------------
    ring = lathe([(1.80 * R, 0.0), (1.74 * R, 0.34), (1.46 * R, 0.62), (1.22 * R, 0.58), (1.16 * R, 0.30)],
                 10, VD.bark, smooth=False, cap_top=False, cap_bottom=False)
    ring.deform(lambda v: V(v.x, v.y, v.z * (1 + 0.22 * math.sin(math.atan2(v.y, v.x) * 3 + 1))))
    ring.paint(lambda c, n, old: VD.bark_dark if c.z < 0.25 else (VD.bark_light if n.z > 0.5 else None))
    a.add(ring.vary(0.09, 2))
    a.add(prism(10, 1.2 * R, 0.05, col=shade(VD.sap_deep, 0.5)).no_ao().move(0, 0, pool_z - 0.12))
    # liquid, not a lamp: in engine one flat Glow disc read as a yellow plate.  The pool is now
    # rings of lit amber (Palette) darkening to the rim, and only the middle is Glow.
    a.add(prism(10, 1.10 * R, 0.03, col=shade(VD.sap_deep, 0.55)).no_ao().move(0, 0, pool_z - 0.10), 'pool')
    a.add(prism(10, 0.94 * R, 0.03, col=shade(VD.sap_deep, 0.85)).no_ao().rot(0, 0, 18)
          .move(0.02 * R, 0.0, pool_z - 0.07), 'pool')
    a.add(prism(9, 0.76 * R, 0.03, col=mix(VD.sap_deep, VD.sap, 0.55)).no_ao().rot(0, 0, 7)
          .move(0.04 * R, 0.03 * R, pool_z - 0.04), 'pool')
    a.add(prism(8, 0.52 * R, 0.03).glow().rot(0, 0, 12).move(0.07 * R, 0.05 * R, pool_z - 0.01), 'pool')
    for (x, y, r) in ((-0.62, -0.38, 0.10), (0.58, -0.50, 0.07), (-0.30, 0.66, 0.08)):   # glints
        a.add(prism(5, r * R, 0.02).glow().move(x * R, y * R, pool_z - 0.015), 'pool')
    a.add(grounded(ground_roots(grown(sapling, 6, 5), 1.55 * R, 1.8 * (0.5 + 0.5 * R), th=0.18, seed=5,
                                h=0.3, start=20.0)))
    for i, ang in enumerate((35, 150, 265) if not sapling else (60, 240)):   # pale thorns on the rim
        an = math.radians(ang)
        t = thorn(0.5, 0.11, 4, bend=0.25)
        orient(t, V(math.cos(an) * 0.6, math.sin(an) * 0.6, 1.0))
        a.add(t.move(math.cos(an) * 1.5 * R, math.sin(an) * 1.5 * R, 0.6))

    if not sapling:
        # ---- the arch with the drip pod ----------------------------------------------------------
        arch, pts = arc_vine((-1.55, 0.25, 0), (1.55, 0.05, 0), top=2.45, th=0.27, col=VD.bark,
                             off=(0, 0.1, 0), n=6, samples=9)
        a.add(grounded(arch))
        a.add(thorns_on(pts, (0, 0, 0.8), length=0.5, r=0.10, seed=2, every=2, skip=0.0))
        arch2, pts2 = arc_vine((0.5, 1.7, 0), (-0.25, -0.1, 2.5), top=1.5, th=0.18, col=VD.bark_light,
                               n=5, samples=6, taper=0.6)
        a.add(grounded(arch2))
        a.add(vine([hang + V(0, 0, 0.25), hang + V(0.02, 0, -0.25), hang + V(0, 0, -0.5)], 0.07, 0.05,
                   n=3, col=VD.bark_light, samples=3))
        a.add(sap_pod(0.36, n=7).move(hang.x, hang.y, hang.z - 0.78), 'pod')
        a.add(sphere(0.13, 6, 4).glow().move(hang.x, hang.y, hang.z - 1.18), 'drop')
        a.add(bloom(0.95, 7, seed=1).rot(30, 6, 0).move(0.05, -0.05, 3.22))
        a.add(bloom(0.55, 6, seed=4).rot(30, 40, 0).move(1.32, 0.85, 0.95))
        for (x, y, r) in ((-1.5, -1.05, 0.2), (1.25, -1.3, 0.16)):          # sap gourds
            a.add(sap_pod(r).move(x, y, r * 2.3))
    else:
        ctrl = [(-0.5, 1.05, 0.3), (-0.55, 0.95, 1.4), (-0.35, 0.7, 1.85), hang]
        a.add(vine(ctrl, 0.15, 0.07, n=5, col=VD.bark_light, samples=6))
        sp = bezier(ctrl, 10)
        crest = max(sp, key=lambda q: q.z)             # the bud grows from the crest of the hook
        a.add(sap_pod(0.2, n=6).move(hang.x, hang.y, hang.z - 0.22), 'pod')
        a.add(sphere(0.09, 6, 4).glow().move(hang.x, hang.y, hang.z - 0.46), 'drop')
        a.add(bud(0.38, seed=1).rot(-10, 0, 0).move(crest.x, crest.y + 0.03, crest.z - 0.02))
        a.add(bud(0.26, seed=2).move(0.72, -0.56, 0.55))
        a.add(leaf(0.55, 0.26, col=VD.leaf_bright, col2=VD.moss).rot(20, 0, 200).move(*sp[4]))

    # ---- `work` ------------------------------------------------------------------------------
    fall = -(drop_p.z - pool_z)
    HIDE = (0.001,)
    c = rig.clip('work', WORK_LEN, loop=True)
    c.key(0, pool_scale=(1.0,), pool_pos=(0, 0, 0), pod_scale=(1.0,), pod=(0, 0, 0), drop_scale=HIDE,
          drop_pos=(0, 0, 0))
    c.key(10, 'smooth', pod_scale=(1.22,), drop_scale=(0.8,))
    c.key(16, 'smooth', pod_scale=(1.3,), drop_scale=(1.7,), drop_pos=(0, 0, -0.10))
    c.key(19, 'out', pod_scale=(0.9,), pod=(0, 7, 0), drop_pos=(0, 0, -0.18))
    c.key(27, 'in', drop_pos=(0, 0, fall), drop_scale=(1.5,), pool_scale=(1.0,), pool_pos=(0, 0, 0),
          pod=(0, -4, 0))
    c.key(28, 'step', drop_scale=HIDE)
    c.key(33, 'out', pool_scale=(1.09,), pool_pos=(0, 0, 0.07), pod_scale=(1.0,), pod=(0, 2, 0))
    c.key(44, 'smooth', pool_scale=(0.98,), pool_pos=(0, 0, -0.02), pod=(0, 0, 0))
    c.key(54, 'smooth', pool_scale=(1.0,), pool_pos=(0, 0, 0), drop_pos=(0, 0, 0))
    c.close_loop()

    a.point('spawn', (0, -fy / 2 - 0.3, 0))
    a.point('overhead', (0, 0, grown(sapling, 4.4, 2.8)))


if __name__ == '__main__':
    run(build, id='sap_well', kind='building', race='verdant', footprint=FOOT,
        extra={'stage': 'mature', 'sapling_id': 'sap_well_sapling'})
    run(lambda a: build(a, sapling=True), id='sap_well_sapling', kind='building', race='verdant',
        footprint=FOOT, quick=True, extra={'stage': 'sapling', 'mature_id': 'sap_well'})
