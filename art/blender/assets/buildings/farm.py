"""Farm - Highmark support, first link of the bread chain (Farm -> Mill -> Bakery).

Silhouette idea: a FIELD - golden rows of wheat and a dark ploughed strip in
a wattle fence, with a small gable-fronted barn at the back-left and a round
haystack.  From above it is the only flat, striped-gold Highmark building.
Team colour: the barn roof (top), the scarecrow's coat and hat in the field,
the banner.  Bread-chain family marks (shared with Mill and Bakery): straw
ridge caps, light timber, wattle fences, cream sacks and wheat sheaves.
"""
import os
import sys

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..'))
from lib import *  # noqa: E402,F403
from lib.hm_buildings_kit import *  # noqa: E402,F403

FOOT = data_footprint('farm')               # 5 x 5 m
FAMILY_FRAME = HM.wood_light
FAMILY_RIDGE = HM.thatch


def wheat_row(length, n, seed, h=0.55, w=0.28):
    """One tidy row of standing wheat along Y: a straw ridge with a bristle of
    golden ears along its top (two staggered lines of small spikes)."""
    rng = random.Random(seed)
    out = box(w, length, h * 0.62, col=HM.thatch, taper=(0.85, 0.99)).move(0, 0, 0)
    out.move(0, 0, 0)
    step = length / n
    for i in range(n * 2):
        y = -length / 2 + step * (i * 0.5 + 0.25)
        x = (w * 0.2) * (1 if i % 2 else -1)
        hh = h * rng.uniform(0.38, 0.5)
        spike = lathe([(w * 0.22, 0.0), (0.0, hh)], 4, HM.gold if i % 3 else HM.gold_dark,
                      start=rng.uniform(0, 1.5), cap_bottom=False)
        out.extend(spike.move(x, y, h * 0.56))
    return out.vary(0.04, seed)


def scarecrow():
    out = Part()
    out.extend(box(0.07, 0.07, 1.65, col=HM.wood).move(0, 0, 0))
    out.extend(box(0.95, 0.06, 0.06, col=HM.wood, center=True).move(0, 0, 1.25))
    coat = box(0.42, 0.24, 0.6, col=None, taper=(1.25, 1.1)).team().move(0, 0, 0.75)
    out.extend(coat)
    for sx in (-1, 1):
        out.extend(box(0.3, 0.18, 0.16, col=None, center=True).team(0.82).move(sx * 0.33, 0, 1.25))
        out.extend(sphere(0.07, 5, 3, HM.thatch, smooth=False).move(sx * 0.5, 0, 1.25))
    out.extend(sphere(0.17, 6, 4, HM.cloth, smooth=False).move(0, 0, 1.5))
    hat = lathe([(0.3, 0), (0.28, 0.04), (0.13, 0.06), (0.11, 0.24), (0.0, 0.3)], 6, None).team(0.9)
    out.extend(hat.move(0, 0, 1.58))
    return out


def build(a, foot=FOOT):
    fx, fy = foot
    # ---- barn, gable to the front -------------------------------------------------------
    W, D = fx * 0.43, fy * 0.42
    bx, by = -fx / 2 + W / 2 + 0.38, fy / 2 - D / 2 - 0.32
    info = timber_house(a, W, D, bx, by, 0.32, 1.35, 1.4, ridge='y', rows=4, overhang=0.2,
                        side_overhang=0.2, frame=FAMILY_FRAME, ridge_col=FAMILY_RIDGE, seed=81,
                        blocks=4, braces=False, base_sides=('front', 'right'))
    front, top = info['front'], info['top']
    # barn doors with the X brace, hay loft opening above
    a.add(box(1.0, 0.08, 1.45, col=HM.night).no_ao().move(bx, front - 0.01, 0.0))
    for sx in (-1, 1):
        dd = planks(0.48, 1.4, 3, 0.06, seed=82 + sx, cols=[HM.wood_light, HM.wood])
        dd.extend(beam((-0.21, -0.05, 0.1), (0.21, -0.05, 1.3), t=0.07, col=HM.wood, depth=0.03))
        a.add(dd.rot(0, 0, sx * 35).move(bx + sx * 0.5, front - 0.2, 0.0))
    a.add(box(0.5, 0.08, 0.45, col=HM.night).no_ao().move(bx, front - 0.05, top + 0.1))
    a.add(box(0.42, 0.1, 0.2, col=HM.thatch).vary(0.08, 3).move(bx, front - 0.08, top + 0.1))
    a.add(box(0.1, 0.5, 0.1, col=FAMILY_FRAME).move(bx, front - 0.22, top + 0.75))

    # ---- the field: wheat rows + a ploughed strip inside a wattle fence -----------------
    fx0, fx1 = -fx / 2 + 0.2, fx / 2 - 0.12
    fy0, fy1 = -fy / 2 + 0.15, fy / 2 - 0.15
    field_x0 = bx + W / 2 + 0.42
    n_rows = 4
    rows_x = [field_x0 + (fx1 - 0.3 - field_x0) * i / (n_rows - 1) for i in range(n_rows)]
    L = fy1 - fy0 - 0.5
    for i, x in enumerate(rows_x):
        a.add(wheat_row(L, 6, seed=90 + i, h=0.55, w=0.3).move(x, (fy0 + fy1) / 2, 0))
    a.add(box(rows_x[-1] - rows_x[0] + 0.5, L + 0.2, 0.06, col=HM.wood).vary(0.04, 4)
          .move((rows_x[0] + rows_x[-1]) / 2, (fy0 + fy1) / 2, 0))
    # ploughed strip in front of the barn
    for k in range(3):
        a.add(box(W + 0.1, 0.22, 0.12, col=HM.wood_dark if k % 2 else HM.wood, bevel=0.03)
              .move(bx, -fy / 2 + 0.35 + k * 0.25, 0))
    # wattle fence round the field
    a.add(fence_run((field_x0 - 0.28, fy0), (fx1, fy0), posts=3, h=0.6))
    a.add(fence_run((fx1, fy0), (fx1, fy1), posts=3, h=0.6))
    a.add(fence_run((field_x0 - 0.28, fy0), (field_x0 - 0.28, -0.4), posts=2, h=0.6))
    a.add(scarecrow().rot(0, 0, -15).move((rows_x[1] + rows_x[2]) / 2, -0.2, 0))

    # ---- haystack, sheaves and sacks at the barn ------------------------------------------
    hs = lathe([(0.36, 0), (0.4, 0.3), (0.3, 0.65), (0.1, 0.9), (0.0, 0.97)], 8, HM.thatch).vary(0.06, 4)
    a.add(hs.move(-fx / 2 + 0.45, -fy / 2 + 1.45, 0))
    a.add(box(0.06, 0.06, 0.25, col=HM.wood).move(-fx / 2 + 0.45, -fy / 2 + 1.45, 0.9))
    for i, (x, y) in enumerate(((0.05, -0.3), (-0.3, -0.45))):
        a.add(wheat_sheaf(0.62).rot(0, 0, i * 40).move(bx + 0.55 + x, front - 0.32 + y, 0))
    a.add(sack(0.16).move(bx - 0.15, front - 0.62, 0))

    banner_pole(a, -(fx / 2 - 0.12), front - 0.15, h=3.4, side=1)

    a.point('spawn', (bx, -fy / 2 - 0.3, 0))
    a.point('overhead', (0, 0, top + 2.4))
    a.notes['family'] = 'bread chain: farm -> mill -> bakery share straw ridge caps, light timber, wattle fences'


if __name__ == '__main__':
    run(build, id='farm', kind='building', race='highmark', footprint=FOOT)
