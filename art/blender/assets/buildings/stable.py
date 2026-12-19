"""Stable - Highmark tier 2, spawns Knights.

Silhouette idea: a long, low stable block with a TALLER hay-loft cross gable in
the middle (a "T" of team roofs from above), three stall doors with horse
heads looking out, and a fenced paddock in front with a water trough.
Team colour: both roofs (top), saddle blankets thrown over the paddock rail
and the banner (front).  Front shows: horse heads over half doors, the loft
door with hay and a hoist beam, a horseshoe over the middle stall.
"""
import os
import sys

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..'))
from lib import *  # noqa: E402,F403
from lib.hm_buildings_kit import *  # noqa: E402,F403
from lib.geom import arc  # noqa: E402

FOOT = data_footprint('stable')             # 5 x 5 m


def shaped_head(col, base, direction, length=0.56):
    """A horse's head that is not a box: lathed along `direction` from `base` with a deep jowl,
    a narrow bridge and a flared, rounded nose; the muzzle is painted dark."""
    k = length / 0.58
    h = lathe([(0.0, -0.02), (0.095, 0.0), (0.135, 0.10), (0.125, 0.22), (0.088, 0.36), (0.082, 0.46),
               (0.094, 0.53), (0.05, 0.58)], 6, col, smooth=True, sharp=50).scale(k, k, k)
    d = V(*direction).normalized()
    orient(h, d)
    h.move(*base)
    b = V(*base)
    h.paint(lambda c, n, old: HM.wood_dark if (c - b).dot(d) > length * 0.80 else None)
    return h


def horse_head(col, mane=None, blaze=True):
    """Horse head + neck looking out of a stall towards -Y.  Origin at the
    base of the neck (on the half door)."""
    out = Part()
    out.extend(tube([(0, 0.10, 0.0), (0, -0.04, 0.34), (0, -0.12, 0.60)], [0.17, 0.14, 0.115], n=6,
                    col=col, smooth=True, sharp=60))
    out.extend(shaped_head(col, (0, -0.10, 0.62), (0, -0.85, -0.53), 0.54))
    for sx in (-1, 1):
        out.extend(box(0.06, 0.05, 0.14, col=col, taper=(0.4, 0.4)).move(sx * 0.07, -0.16, 0.66))
        out.extend(box(0.03, 0.05, 0.05, col=HM.night, center=True).no_ao().move(sx * 0.115, -0.3, 0.58))
    out.extend(box(0.07, 0.36, 0.1, col=mane or HM.wood_dark).rot(-28, 0, 0).move(0, 0.06, 0.48))
    if blaze:
        out.extend(box(0.06, 0.04, 0.22, col=HM.cloth, center=True).rot(32, 0, 0).move(0, -0.47, 0.55))
    return out


def standing_horse(col=None, mane=None):
    """Chunky horse side-on to the camera, head towards -X (viewer's left),
    wearing a team-colour blanket.  Origin on the ground under its belly."""
    col = col or HM.leather
    mane = mane or HM.wood_dark
    out = Part()
    out.extend(sphere(0.33, 8, 5, col, smooth=True, sharp=60, squash=(1.95, 0.82, 0.88)).move(0, 0, 1.05))
    for sx in (-1, 1):
        for sy in (-1, 1):
            leg = box(0.13, 0.13, 0.82, col=col, taper=(0.8, 0.8)).move(sx * 0.45, sy * 0.15, 0)
            out.extend(leg)
            out.extend(box(0.16, 0.16, 0.12, col=HM.wood_dark).move(sx * 0.45, sy * 0.15, 0))
    out.extend(tube([(-0.38, 0, 1.10), (-0.58, 0, 1.45), (-0.74, 0, 1.74)], [0.20, 0.15, 0.115], n=6,
                    col=col, smooth=True, sharp=60))
    out.extend(box(0.1, 0.12, 0.62, col=mane).rot(0, -38, 0).move(-0.42, 0, 1.28))
    out.extend(shaped_head(col, (-0.745, 0, 1.736), (-0.88, 0, -0.47), 0.58))
    for sy in (-1, 1):
        out.extend(box(0.06, 0.06, 0.15, col=col, taper=(0.4, 0.4)).move(-0.82, sy * 0.07, 1.74))
        out.extend(box(0.06, 0.03, 0.05, col=HM.night, center=True).no_ao().move(-0.98, sy * 0.125, 1.68))
    out.extend(box(0.1, 0.1, 0.62, col=mane, taper=(0.6, 0.6)).rot(0, 160, 0).move(0.63, 0, 1.25))
    # blanket: team colour on the back, gold hem
    bl = box(0.72, 0.6, 0.3, col=None, center=True).team().move(0.05, 0, 1.24)
    out.extend(bl)
    out.extend(box(0.74, 0.62, 0.05, col=HM.gold, center=True).move(0.05, 0, 1.08))
    return out


def build(a, foot=FOOT):
    fx, fy = foot
    W, D = fx - 0.55, 1.75
    cy = fy / 2 - D / 2 - 0.45
    base_h, wall_h, roof_h = 0.4, 1.55, 1.15
    info = timber_house(a, W, D, 0, cy, base_h, wall_h, roof_h, rows=3, overhang=0.32,
                        side_overhang=0.17, seed=12, blocks=7, braces=False)
    front, top = info['front'], info['top']

    # ---- hay-loft cross gable in the middle, taller than the stable roof ----------------
    lw, ld = 1.45, D + 0.45
    ly = cy - 0.25
    lz = top
    a.add(box(lw, 0.3, 1.05, col=HM.plaster).move(0, front - 0.12, lz - 0.05))
    for sx in (-1, 1):
        a.add(box(0.14, 0.32, 1.1, col=HM.wood).move(sx * (lw / 2 - 0.05), front - 0.12, lz - 0.08))
    a.add(gable_roof(ld, lw, 1.25, overhang=0.18, thick=0.12, rows=3, ridge='y', side_overhang=0.14)
          .move(0, ly, lz + 1.0))
    gab = extrude([(-lw / 2 + 0.04, 0), (lw / 2 - 0.04, 0), (0, 1.2)], 0.1, HM.plaster)
    a.add(gab.move(0, ly - ld / 2 + 0.06, lz + 1.0))
    # loft door with hay spilling out, hoist beam with a rope and pulley
    a.add(box(0.78, 0.1, 0.82, col=HM.night).no_ao().move(0, front - 0.29, lz + 0.18))
    a.add(box(0.7, 0.12, 0.3, col=HM.thatch).vary(0.08, 4).move(0, front - 0.32, lz + 0.18))
    a.add(box(0.12, 0.12, 0.12, col=HM.thatch).rot(0, 0, 20).move(0.18, front - 0.38, lz + 0.44))
    a.add(box(0.12, 0.9, 0.12, col=HM.wood).move(0, ly - ld / 2 - 0.25, lz + 1.18))
    a.add(prism(6, 0.08, 0.06, col=HM.steel_dark).rot(0, 90, 0).move(-0.03, ly - ld / 2 - 0.62, lz + 1.12))
    a.add(box(0.025, 0.025, 1.1, col=HM.thatch).move(0, ly - ld / 2 - 0.62, lz + 0.05))

    # ---- three stalls: half doors, horses looking out --------------------------------
    stall_x = (-W * 0.33, 0.0, W * 0.33)
    sw = W * 0.24
    horses = ((HM.leather, HM.wood_dark), (HM.wood_dark, HM.night), (HM.wood_light, HM.cloth))
    for i, x in enumerate(stall_x):
        a.add(box(sw, 0.1, 1.55, col=HM.night).no_ao().move(x, front - 0.01, base_h - 0.05))
        a.add(box(sw + 0.16, 0.14, 0.14, col=HM.wood).move(x, front - 0.05, base_h + 1.5))
        for sx in (-1, 1):
            a.add(box(0.12, 0.14, 1.62, col=HM.wood).move(x + sx * (sw / 2 + 0.05), front - 0.05, 0))
        hd = planks(sw - 0.04, 0.9, 3, 0.07, seed=20 + i).move(x, front - 0.08, 0.15)
        a.add(hd)
        a.add(beam((x - sw * 0.4, front - 0.12, 0.25), (x + sw * 0.4, front - 0.12, 0.95), t=0.09,
                   col=HM.wood_dark, depth=0.04))
        a.add(horse_head(horses[i][0], horses[i][1], blaze=(i != 1))
              .rot(0, 0, (-14, 4, 16)[i]).move(x, front - 0.08, 1.05))
    # horseshoe over the middle stall
    shoe = tube(arc((-0.13, 0, 0), (0.13, 0, 0), (0, 0, 0.17), 5), 0.035, n=4, col=HM.steel,
                smooth=False)
    a.add(shoe.move(0, front - 0.14, base_h + 1.66))

    # ---- paddock: fence, trough, blankets, hay ---------------------------------------
    py0, py1 = front - 0.35, -fy / 2 + 0.15
    px = fx / 2 - 0.15
    a.add(fence_run((-px, py1), (-0.7, py1), posts=2))
    a.add(fence_run((0.7, py1), (px, py1), posts=2))
    a.add(fence_run((-px, py1), (-px, py0), posts=2))
    a.add(fence_run((px, py1), (px, py0), posts=2))
    # saddle blankets over the front rail: the knight's caparison colour
    for x in (1.25,):
        bl = extrude([(-0.28, 0.0), (0.28, 0.0), (0.28, -0.5), (-0.28, -0.5)], 0.04, None).team()
        a.add(bl.move(x, py1 - 0.05, 0.72))
        a.add(extrude([(-0.28, 0.0), (0.28, 0.0), (0.28, -0.35), (-0.28, -0.35)], 0.04, None)
              .team(0.85).move(x, py1 + 0.05, 0.72))
        a.add(box(0.58, 0.04, 0.06, col=HM.gold, center=True).move(x, py1 - 0.075, 0.3))
    # the paddock horse: the only long, low shape in Highmark - names the building
    a.add(standing_horse().move(0.45, py1 + 0.58, 0))
    a.add(trough(0.8, 0.4, 0.4).move(-1.2, py1 + 0.62, 0))
    a.add(hay_bale(0.6, 0.4, 0.36).rot(0, 0, 80).move(-1.55, py0 - 0.4, 0))

    banner_pole(a, -(fx / 2 - 0.25), front - 0.55, h=4.0, side=1)

    a.point('spawn', (0, -fy / 2 - 0.3, 0))
    a.point('overhead', (0, 0, lz + 2.4 + 0.8))


if __name__ == '__main__':
    run(build, id='stable', kind='building', race='highmark', footprint=FOOT)
