"""Archery Range - Highmark tier 1, spawns Longbowmen.

Silhouette idea: a long, LOW lean-to shooting shed (one team-colour slope
falling towards the camera, no gable, no porch) behind an open yard with two
big round straw targets.  From the game camera that is "one flat blue band +
two pale discs" - nothing like the Barracks' tall gable house.
Team colour: the lean-to roof (top) and the bullseyes + banner (front).
Front shows: open shed with a shooting bench, longbows racked on the back wall.
"""
import os
import sys

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..'))
from lib import *  # noqa: E402,F403
from lib.hm_buildings_kit import *  # noqa: E402,F403

FOOT = data_footprint('archery_range')      # 2x2 cells of 2.5 m = 5 x 5 m


def build(a, foot=FOOT):
    fx, fy = foot
    W = fx - 0.7                       # shed width
    D = fy * 0.36                      # shed depth
    cy = fy / 2 - D / 2 - 0.30
    front, back = cy - D / 2, cy + D / 2
    base_h = 0.45
    eave = 2.05                        # front (low) edge of the roof
    rise = 1.05

    # ---- shed: stone foot along back + sides, plaster back wall, open front --------------
    a.add(stone_wall(W + 0.1, 0.34, base_h, blocks=4, seed=7, sides=('back',)).move(0, back - 0.05, 0))
    for sx in (-1, 1):
        a.add(stone_wall(0.34, D, base_h, blocks=2, seed=8 + sx, sides=('left' if sx > 0 else 'right',))
              .move(sx * (W / 2 - 0.05), cy, 0))
    a.add(box(W - 0.1, 0.22, eave + rise - base_h - 0.1, col=HM.plaster).move(0, back - 0.05, base_h))
    for sx in (-1, 1):
        side = extrude([(-D / 2, 0), (D / 2, 0), (D / 2, eave + rise - base_h - 0.1),
                        (-D / 2, eave - base_h - 0.05)], 0.2, HM.plaster).rot(0, 0, 90)
        a.add(side.move(sx * (W / 2 - 0.05), cy, base_h))
        a.add(beam((sx * (W / 2 + 0.06), front + 0.1, eave - 0.02),
                   (sx * (W / 2 + 0.06), back - 0.05, eave + rise - 0.1), t=0.13, col=HM.wood))
        a.add(beam((sx * (W / 2 + 0.06), front + 0.15, base_h),
                   (sx * (W / 2 + 0.06), back - 0.15, eave + rise * 0.5), t=0.09, col=HM.wood,
                   depth=0.07))
    # dark shed interior floor so the opening reads
    a.add(box(W - 0.3, D - 0.3, 0.05, col=HM.wood_dark).move(0, cy, 0))
    # front posts and the eave beam
    for x in (-W / 2 + 0.05, -W / 6, W / 6, W / 2 - 0.05):
        a.add(box(0.16, 0.16, eave, col=HM.wood).move(x, front + 0.08, 0))
    a.add(box(W + 0.12, 0.16, 0.18, col=HM.wood).move(0, front + 0.08, eave - 0.16))
    # shooting bench / counter between the posts
    a.add(box(W - 0.2, 0.36, 0.08, col=HM.wood_light).move(0, front + 0.12, 0.92))
    a.add(planks(W - 0.3, 0.88, 7, 0.06, seed=4).move(0, front + 0.24, 0))
    # longbows racked on the back wall
    for i in range(5):
        bw, *_ = longbow(1.45, 0.18)
        a.add(bw.rot(0, 0, 180).move(-1.2 + i * 0.6, back - 0.24, base_h + 1.2))
    a.add(box(W - 0.6, 0.1, 0.08, col=HM.wood_dark).move(0, back - 0.2, base_h + 1.7))
    # ---- the lean-to roof: the team read ----------------------------------------------
    a.add(mono_roof(W, D, rise, overhang=0.42, side_overhang=0.14, rows=4).move(0, cy, eave))

    # ---- yard: two targets facing the camera, a hay bank and arrows -----------------
    yard_y = -fy / 2 + 0.95
    for sx, rz in ((1, -12), (-1, 12)):
        tg = target(0.56, 10, tilt=24)
        # arrows stuck in the face
        for k, (dx, dz) in enumerate(((0.12, 0.08), (-0.18, 0.2), (0.25, -0.15))):
            sh = arrow(0.7).rot(-24, 0, 0)
            tg.extend(sh.move(dx, -0.25, 0.88 + dz))
        a.add(tg.rot(0, 0, rz).move(sx * 1.35, yard_y, 0))
    a.add(hay_bale(0.9, 0.5, 0.42).rot(0, 0, 4).move(0.05, -fy / 2 + 0.55, 0))
    a.add(hay_bale(0.7, 0.45, 0.38).rot(0, 0, -6).move(0.1, -fy / 2 + 0.6, 0.42))
    # a quiver barrel at the shed corner
    a.add(barrel(0.22, 0.6).move(-W / 2 + 0.45, front - 0.35, 0))
    for k, (dx, dy) in enumerate(((0.05, 0.0), (-0.07, 0.05), (0.0, -0.07))):
        sh = arrow(0.75).rot(90, 0, 0)
        a.add(sh.rot(0, 8 - k * 8, 0).move(-W / 2 + 0.45 + dx, front - 0.35 + dy, 0.9))

    # ---- banner pole (front-left corner, as on every Highmark building) --------------
    banner_pole(a, -(fx / 2 - 0.25), front - 0.62, h=3.7, side=1)

    a.point('spawn', (0, -fy / 2 - 0.3, 0))
    a.point('overhead', (0, 0, eave + rise + 1.0))


if __name__ == '__main__':
    run(build, id='archery_range', kind='building', race='highmark', footprint=FOOT)
