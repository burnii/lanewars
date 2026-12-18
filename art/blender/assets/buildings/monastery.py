"""Monastery - Highmark tier 2, spawns Monks.

Silhouette idea: the BELL TOWER - a slim stone tower with an open belfry and a
tall, steep team-colour spire, the second-tallest Highmark shape after the
castle.  Beside it a steep chapel whose gable end faces the camera, with a
round, warmly lit window.  A walled herb garden in front.
Team colour: the chapel roof and the spire (top), banner (front).
Front shows: arched door, glowing round window, gold bell in the belfry.
"""
import os
import sys

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..'))
from lib import *  # noqa: E402,F403
from lib.hm_buildings_kit import *  # noqa: E402,F403

FOOT = data_footprint('monastery')          # 5 x 5 m


def arch_outline(w, h, spring):
    """Round-headed opening (x, z), base on z=0."""
    pts = [(-w / 2, 0), (w / 2, 0), (w / 2, spring)]
    for k in range(1, 4):
        a = math.pi * k / 4
        pts.append((w / 2 * math.cos(a), spring + (h - spring) * math.sin(a)))
    pts.append((-w / 2, spring))
    return pts


def build(a, foot=FOOT):
    fx, fy = foot
    # ---- chapel: gable end to the front ------------------------------------------------
    W, D = fx * 0.48, fy * 0.66
    cx, cy = -fx / 2 + W / 2 + 0.42, fy / 2 - D / 2 - 0.32
    base_h, wall_h, roof_h = 0.6, 1.85, 2.0
    info = timber_house(a, W, D, cx, cy, base_h, wall_h, roof_h, ridge='y', rows=4,
                        overhang=0.26, side_overhang=0.22, seed=21, blocks=5, braces=False,
                        base_sides=('front', 'right'), frame=HM.wood)
    front, top = info['front'], info['top']
    # buttresses along the visible (right, -X) side
    for y in (cy - D * 0.25, cy + D * 0.25):
        a.add(box(0.32, 0.36, base_h + wall_h * 0.75, col=HM.stone, taper=(0.6, 1.0))
              .move(cx - W / 2 - 0.1, y, 0))
    # tall narrow side windows
    for y in (cy - D * 0.02,):
        w = extrude(arch_outline(0.34, 0.9, 0.6), 0.08, HM.night).no_ao()
        a.add(w.rot(0, 0, 90).move(cx - W / 2 - 0.02, y, base_h + 0.55))
    # arched door with a stone surround
    sur = extrude(arch_outline(1.2, 1.9, 1.3), 0.14, HM.stone_light)
    a.add(sur.move(cx, front - 0.05, 0))
    a.add(extrude(arch_outline(0.92, 1.72, 1.2), 0.1, HM.night).no_ao().move(cx, front - 0.11, 0))
    dr = planks(0.86, 1.2, 4, 0.06, seed=31)
    a.add(dr.move(cx, front - 0.16, 0))
    a.add(box(0.06, 0.05, 0.08, col=HM.gold).move(cx + 0.22, front - 0.2, 0.62))
    a.add(box(1.4, 0.6, 0.1, bevel=0.03, col=HM.stone_light).move(cx, front - 0.32, 0))
    # round window in the gable: warm candle light
    rw = 0.36
    a.add(prism(8, rw + 0.1, 0.12, col=HM.stone_light, start=math.pi / 8).rot(90, 0, 0)
          .move(cx, front - 0.02, top + 0.62))
    a.add(prism(8, rw, 0.1, start=math.pi / 8).glow().rot(90, 0, 0).move(cx, front - 0.06, top + 0.62))
    for ang in (0, 90):
        a.add(box(0.05, 0.05, rw * 2, col=HM.night, center=True).no_ao().rot(0, ang, 0)
              .move(cx, front - 0.13, top + 0.62))
    a.add(finial(0.45, 0.07).move(cx, front - 0.12, top + roof_h + 0.05))

    # ---- bell tower ----------------------------------------------------------------------
    tw, th = 1.1, 4.5
    tx, ty = fx / 2 - tw / 2 - 0.3, fy / 2 - tw / 2 - 0.45
    tower = box(tw, tw, th, bevel=0.05, col=HM.stone, taper=(0.9, 0.9))
    tower.paint(lambda c, n, old: HM.stone_dark if c.z < 0.45 else None)
    a.add(tower.move(tx, ty, 0))
    a.add(box(tw + 0.12, tw + 0.12, 0.45, col=HM.stone_dark).move(tx, ty, 0))
    for ang in (0, 90, 180, 270):
        ab = accent_blocks(tw * 0.9, th - 1.6, 3, seed=50 + ang, bw=0.4, bh=0.26)
        a.add(ab.move(0, -tw * 0.47, 0.5).rot(0, 0, ang).move(tx, ty, 0))
    # belfry: open on every side, a gold bell inside
    bz = th - 0.05
    bh = 1.1
    for sx in (-1, 1):
        for sy in (-1, 1):
            a.add(box(0.24, 0.24, bh, col=HM.stone_light).move(tx + sx * (tw * 0.45 - 0.12),
                                                              ty + sy * (tw * 0.45 - 0.12), bz))
    a.add(box(tw * 0.9, tw * 0.9, 0.12, col=HM.stone_light).move(tx, ty, bz - 0.04))
    a.add(box(tw * 0.8, tw * 0.8, 0.05, col=HM.night).no_ao().move(tx, ty, bz + 0.08))
    a.add(box(tw * 0.98, tw * 0.98, 0.18, bevel=0.03, col=HM.stone_light).move(tx, ty, bz + bh))
    bell = lathe([(0.3, 0.0), (0.27, 0.06), (0.2, 0.2), (0.17, 0.45), (0.08, 0.55), (0, 0.56)],
                 8, HM.gold, smooth=True, sharp=50)
    a.add(bell.move(tx, ty, bz + 0.3))
    a.add(box(0.06, 0.06, 0.25, col=HM.wood_dark).move(tx, ty, bz + 0.85))
    a.add(box(tw * 0.8, 0.1, 0.1, col=HM.wood_dark).move(tx, ty, bz + 1.0))
    # steep team spire
    sp = cone_roof(tw * 0.62, 2.5, n=4, overhang=0.18, start=math.pi / 4)
    a.add(sp.move(tx, ty, bz + bh + 0.16))
    a.add(finial(0.55, 0.08).move(tx, ty, bz + bh + 2.62))

    # ---- herb garden in front (low stone wall, beds, a well) ---------------------------
    gx, gy = fx / 2 - 0.88, -fy / 2 + 0.9
    gw, gd = 1.55, 1.5
    for sy in (-1, 1):
        a.add(box(gw, 0.2, 0.36, col=HM.stone_light).move(gx, gy + sy * gd / 2, 0))
    a.add(box(0.2, gd, 0.36, col=HM.stone_light).move(gx + gw / 2 - 0.1, gy, 0))
    a.add(box(0.2, gd * 0.55, 0.36, col=HM.stone_light).move(gx - gw / 2 + 0.1, gy + gd * 0.22, 0))
    a.add(ground_pad(gw - 0.3, gd - 0.3, col=HM.wood, h=0.08, seed=3).move(gx, gy, 0))
    for i, (dx, dy) in enumerate(((-0.3, -0.3), (0.3, -0.3), (-0.3, 0.3), (0.3, 0.3))):
        f = foliage(0.26, seed=60 + i, squash=(1.1, 1.0, 0.6),
                    col=HM.foliage if i % 2 else HM.foliage_light, col_top=HM.foliage_light)
        a.add(f.move(gx + dx, gy + dy, 0.2))
    # banner pole by the door
    banner_pole(a, -(fx / 2 - 0.18), -fy / 2 + 0.2, h=3.8, side=1)
    # a few sacks / a bench by the door

    a.point('spawn', (cx, -fy / 2 - 0.3, 0))
    a.point('overhead', (0, 0, bz + bh + 3.4))


if __name__ == '__main__':
    run(build, id='monastery', kind='building', race='highmark', footprint=FOOT)
