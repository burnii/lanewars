"""Barracks - Highmark tier 1, spawns Militia.

Read at game size: one big team-colour gable roof, stone foot, plaster and
timber above, and military props in the front yard (spear rack, training
dummy, banner).  The door faces the front (-Y here, +Z in Godot = the camera).
"""
import os
import sys

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..'))
from lib import *  # noqa: E402,F403

FOOT = (4.0, 4.0)          # footprint on the ground (x, z) - override from data later


def build(a, foot=FOOT):
    fx, fy = foot
    W, D = fx - 0.9, fy - 1.75          # house body
    cy = fy / 2 - D / 2 - 0.50          # pushed to the back, yard in front
    front = cy - D / 2
    base_h, wall_h, roof_h = 0.75, 1.15, 1.45
    top = base_h + wall_h

    # ---- stone foot ---------------------------------------------------------
    a.add(stone_wall(W + 0.14, D + 0.14, base_h, bevel=0.07, blocks=6, seed=3,
                     sides=('front', 'left', 'right')).move(0, cy, 0))
    # ---- plaster storey with timber framing ------------------------------------
    a.add(box(W, D, wall_h + 0.05, col=HM.plaster).move(0, cy, base_h - 0.02))
    t = 0.14
    for sx in (-1, 1):
        for sy in (-1, 1):
            a.add(box(t, t, wall_h + 0.06, col=HM.wood).move(sx * (W / 2 - t / 2 + 0.03),
                                                           cy + sy * (D / 2 - t / 2 + 0.03),
                                                           base_h - 0.02))
    for sy in (-1, 1):
        a.add(box(W + 0.08, t * 0.8, t, col=HM.wood).move(0, cy + sy * (D / 2 + 0.01), top - t))
        a.add(box(W + 0.08, t * 0.8, t, col=HM.wood).move(0, cy + sy * (D / 2 + 0.01), base_h - 0.03))
    for sx in (-1, 1):
        a.add(box(t * 0.8, D + 0.08, t, col=HM.wood).move(sx * (W / 2 + 0.01), cy, top - t))
        # front diagonal braces
        x0 = sx * (W / 2 - 0.12)
        a.add(beam((x0, front - 0.02, base_h + 0.08), (x0 - sx * 0.62, front - 0.02, top - 0.14),
                   t=0.10, col=HM.wood, depth=0.06))
        a.add(box(0.10, 0.06, wall_h - 0.1, col=HM.wood).move(sx * 0.62, front - 0.02, base_h + 0.04))
    # side windows with shutters
    for sx in (-1, 1):
        a.add(box(0.07, 0.46, 0.5, col=HM.night).move(sx * (W / 2 + 0.005), cy + 0.1, base_h + 0.38))
        for k in (-1, 1):
            a.add(box(0.06, 0.2, 0.52, col=HM.wood_light).move(sx * (W / 2 + 0.03),
                                                              cy + 0.1 + k * 0.34, base_h + 0.37))

    # ---- the roof: the team-colour read ----------------------------------------
    a.add(gable_roof(W, D, roof_h, overhang=0.34, thick=0.13, rows=4, side_overhang=0.26)
          .move(0, cy, top))
    for sx in (-1, 1):
        a.add(gable_wall(D - 0.05, roof_h - 0.05, 0.12, HM.plaster).move(sx * (W / 2 - 0.06), cy, top))
        a.add(box(0.16, 0.12, roof_h - 0.25, col=HM.wood).move(sx * (W / 2 + 0.01), cy, top))
    # chimney
    a.add(box(0.5, 0.5, 1.5, bevel=0.05, col=HM.stone).move(W * 0.27, cy + D * 0.22, top + 0.25))
    a.add(box(0.62, 0.62, 0.16, bevel=0.04, col=HM.stone_light).move(W * 0.27, cy + D * 0.22, top + 1.7))

    # ---- door, lintel, sign -------------------------------------------------------
    a.add(box(1.25, 0.16, 1.62, bevel=0.05, col=HM.stone_dark).move(0, front - 0.03, 0))
    a.add(box(0.98, 0.1, 1.42, col=HM.night).move(0, front - 0.09, 0))
    a.add(door(0.94, 1.38, 0.07).move(0, front - 0.13, 0))
    a.add(box(1.5, 0.2, 0.17, bevel=0.04, col=HM.wood).move(0, front - 0.06, 1.6))
    # porch: a cross gable over the door carries the unit emblem towards the camera
    pw, pd, ph = 1.9, 1.15, 0.78
    pz = 1.72
    pyc = front - pd / 2 + 0.15
    a.add(gable_roof(pd, pw, ph, overhang=0.16, thick=0.11, rows=2, ridge='y', side_overhang=0.10)
          .move(0, pyc, pz))
    gab = extrude([(-pw / 2 + 0.04, 0), (pw / 2 - 0.04, 0), (0, ph - 0.04)], 0.10, HM.plaster)
    a.add(gab.move(0, pyc - pd / 2 + 0.05, pz))
    a.add(box(pw - 0.05, 0.14, 0.14, col=HM.wood).move(0, pyc - pd / 2 + 0.05, pz - 0.12))
    for sg in (-1, 1):
        a.add(box(0.13, 0.13, pz - 0.1, col=HM.wood).move(sg * (pw / 2 - 0.16), pyc - pd / 2 + 0.05, 0))
        a.add(beam((sg * (pw / 2 - 0.16), pyc - pd / 2 + 0.05, pz - 0.55),
                   (sg * (pw / 2 - 0.55), pyc - pd / 2 + 0.05, pz - 0.10), t=0.09, col=HM.wood))
    sign = heater_shield(0.44, 0.52, depth=0.05, curve=0.02)
    a.add(sign.move(0, pyc - pd / 2 - 0.03, pz + 0.26))

    # ---- yard: steps, spear rack, training dummy, banner ----------------------------
    a.add(box(1.7, 1.0, 0.10, bevel=0.03, col=HM.stone_light).move(0, front - 0.52, 0))
    rx = W / 2 - 0.42                       # spear rack, right of the door (viewer's left is +X)
    yy = front - 0.62
    for k in (-1, 1):
        a.add(box(0.09, 0.09, 1.05, col=HM.wood_dark).move(rx + k * 0.5, yy, 0))
    a.add(box(1.16, 0.07, 0.08, col=HM.wood).move(rx, yy, 0.92))
    a.add(box(1.16, 0.07, 0.08, col=HM.wood).move(rx, yy, 0.30))
    for i, dx in enumerate((-0.33, -0.05, 0.25)):
        sp = spear(1.75, 0.022, head=0.26, head_w=0.09).rot(-9, 0, 0)
        a.add(sp.move(rx + dx, yy - 0.26, 0.0))
    a.add(round_shield(0.27, 0.05, 8).rot(-14, 0, 0).move(rx + 0.05, yy - 0.12, 0.5))

    dx_, dy_ = -(W / 2 - 0.25), front - 0.95   # training dummy on the other side
    a.add(box(0.11, 0.11, 1.25, col=HM.wood_dark).move(dx_, dy_, 0))
    a.add(box(0.9, 0.09, 0.09, col=HM.wood).move(dx_, dy_, 0.98))
    a.add(prism(7, 0.24, 0.52, r_top=0.2, col=HM.thatch).move(dx_, dy_, 0.62).vary(0.1, 1))
    a.add(sphere(0.17, 6, 4, HM.thatch).move(dx_, dy_, 1.34))
    a.add(prism(6, 0.19, 0.12, r_top=0.15, col=HM.steel).move(dx_, dy_, 1.42))

    px, py = -(fx / 2 - 0.3), cy - D / 2 + 0.25  # banner pole at the front-left corner
    a.add(prism(5, 0.055, 3.9, r_top=0.04, col=HM.wood_light).move(px, py, 0))
    a.add(finial(0.24, 0.07).move(px, py, 3.88))
    a.add(box(0.07, 0.07, 0.86, col=HM.wood_light).rot(0, 90, 0).move(px - 0.02, py - 0.04, 3.62))
    a.add(banner(0.62, 1.25, fork=0.22, thick=0.035).move(px + 0.38, py - 0.06, 3.58))
    a.add(box(0.62, 0.045, 0.1, col=HM.gold, center=True).move(px + 0.38, py - 0.065, 3.45))

    a.point('spawn', (0, -fy / 2 - 0.3, 0))
    a.point('overhead', (0, 0, top + roof_h + 0.9))


if __name__ == '__main__':
    run(build, id='barracks', kind='building', race='highmark', footprint=FOOT)
