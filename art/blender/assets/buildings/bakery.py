"""Bakery - Highmark support, last link of the bread chain (Farm -> Mill -> Bakery).

Silhouette idea: a cosy timber house with a big round STONE BREAD OVEN built
onto its side, its tall chimney rising higher than the roof, and the oven
mouth glowing.  From above: a team roof + a grey dome + a tall chimney.
Team colour: the house roof (top), banner (front).
Front shows: glowing oven mouth, a counter of loaves, flour sacks, a peel.
Bread-chain family marks (shared with Farm and Mill): straw ridge cap, light
timber, wattle fence, cream sacks, wheat.
"""
import os
import sys

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..'))
from lib import *  # noqa: E402,F403
from lib.hm_buildings_kit import *  # noqa: E402,F403
from lib.geom import arc  # noqa: E402

FOOT = data_footprint('bakery')             # 4 x 4 m
FAMILY_FRAME = HM.wood_light
FAMILY_RIDGE = HM.thatch


def loaf(r=0.13, seed=0):
    rng = random.Random(seed)
    b = sphere(r, 6, 4, HM.thatch, smooth=True, squash=(1.4, 0.9, 0.62))
    b.paint(lambda c, n, old: HM.gold_dark if n.z > 0.55 else None)
    return b.rot(0, 0, rng.uniform(-30, 30))


def build(a, foot=FOOT):
    fx, fy = foot
    # ---- the house --------------------------------------------------------------------------
    W, D = fx * 0.6, fy * 0.43
    cx, cy = fx / 2 - W / 2 - 0.3, fy / 2 - D / 2 - 0.42
    info = timber_house(a, W, D, cx, cy, 0.55, 1.3, 1.35, rows=4, overhang=0.28, side_overhang=0.2,
                        frame=FAMILY_FRAME, ridge_col=FAMILY_RIDGE, seed=101, blocks=4,
                        base_sides=('front', 'left'))
    front, top = info['front'], info['top']
    # door on the left of the front, the shop window with a counter on the right
    dx = cx + W * 0.27
    a.add(box(0.86, 0.14, 1.55, bevel=0.04, col=HM.stone_dark).move(dx, front - 0.05, 0))
    a.add(box(0.7, 0.1, 1.42, col=HM.night).no_ao().move(dx, front - 0.1, 0))
    a.add(door(0.66, 1.36, 0.06).move(dx, front - 0.14, 0))
    wx = cx - W * 0.18
    a.add(box(0.9, 0.08, 0.6, col=HM.night).no_ao().move(wx, front - 0.02, 0.85))
    a.add(box(1.05, 0.5, 0.09, col=HM.wood_light).move(wx, front - 0.24, 0.8))
    a.add(planks(1.0, 0.8, 4, 0.05, seed=102).move(wx, front - 0.45, 0))
    for i, x in enumerate((-0.32, -0.05, 0.22)):
        a.add(loaf(0.13, i).move(wx + x, front - 0.28, 0.93))
    a.add(loaf(0.11, 5).move(wx + 0.1, front - 0.2, 1.04))
    # hanging bread sign: a gold pretzel-ish ring on a bracket
    a.add(box(0.06, 0.45, 0.06, col=HM.wood_dark).move(dx + 0.55, front - 0.2, 1.95))
    ring = tube(arc((-0.14, 0, 0), (0.14, 0, 0), (0, 0, 0.2), 6) +
                arc((0.14, 0, 0), (-0.14, 0, 0), (0, 0, -0.2), 6)[1:], 0.04, n=4, col=HM.gold,
                smooth=False, caps=False)
    a.add(ring.move(dx + 0.55, front - 0.4, 1.72))

    # ---- the bread oven: stone dome on the right side, glowing mouth ------------------------
    ox, oy = -fx / 2 + 0.78, cy - 0.15
    orr = 0.72
    dome = lathe([(orr, 0.0), (orr, 0.35), (orr * 0.9, 0.75), (orr * 0.6, 1.05), (orr * 0.22, 1.2),
                  (0.0, 1.22)], 8, HM.stone, start=math.pi / 8).vary(0.05, 3)
    dome.paint(lambda c, n, old: HM.stone_dark if c.z < 0.3 else None)
    a.add(dome.move(ox, oy, 0))
    mouth = [(-0.3, 0), (0.3, 0), (0.3, 0.25), (0.15, 0.42), (0.0, 0.46), (-0.15, 0.42), (-0.3, 0.25)]
    sur = extrude([(x * 1.45, z * 1.3) for x, z in mouth], 0.2, HM.stone_light)
    a.add(sur.move(ox, oy - orr + 0.02, 0.32))
    a.add(extrude(mouth, 0.12, None).glow().move(ox, oy - orr - 0.06, 0.36))
    a.add(box(0.8, 0.4, 0.32, bevel=0.03, col=HM.stone_dark).move(ox, oy - orr + 0.05, 0))
    # tall chimney behind the dome, higher than the roof ridge
    ch_h = top + 1.35 + 0.7
    a.add(chimney(0.5, ch_h).move(ox, oy + orr * 0.55, 0))
    a.add(box(0.36, 0.36, 0.08, col=HM.night).no_ao().move(ox, oy + orr * 0.55, ch_h + 0.08))
    # firewood and the baker's peel
    a.add(log_pile(3, 0.8, 0.09).rot(0, 0, 90).move(-fx / 2 + 0.25, oy - orr - 0.55, 0))
    a.add(beam((ox + 0.55, oy - orr - 0.2, 0.02), (ox + 0.65, oy - orr + 0.1, 1.6), t=0.05,
               col=HM.wood_light))
    a.add(box(0.28, 0.04, 0.34, col=HM.wood_light).move(ox + 0.55, oy - orr - 0.22, 0.0))

    # ---- yard: flour sacks, wheat, wattle fence, banner -----------------------------------
    for (x, y, rz, r) in ((0.55, -1.45, 0, 0.19), (0.85, -1.3, 30, 0.17), (0.7, -1.7, -20, 0.16)):
        a.add(sack(r).rot(0, 0, rz).move(x, y, 0))
    a.add(wheat_sheaf(0.6).move(1.35, -1.55, 0))
    a.add(fence_run((-0.2, -fy / 2 + 0.12), (fx / 2 - 0.12, -fy / 2 + 0.12), posts=3, h=0.6))
    a.add(fence_run((fx / 2 - 0.12, -fy / 2 + 0.12), (fx / 2 - 0.12, front - 0.4), posts=2, h=0.6))
    banner_pole(a, -(fx / 2 - 0.15), -fy / 2 + 0.25, h=3.4, side=1)

    a.notes['family'] = 'bread chain: farm -> mill -> bakery share straw ridge caps, light timber, wattle fences'
    a.notes['glow'] = 'oven mouth (Glow material) - pulse it in the client for a fire flicker'
    a.point('spawn', (dx, -fy / 2 - 0.3, 0))
    a.point('overhead', (0, 0, ch_h + 0.8))


if __name__ == '__main__':
    run(build, id='bakery', kind='building', race='highmark', footprint=FOOT)
