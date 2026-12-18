"""Market and Guild Hall share one layout (artist B).

The Guild Hall is an upgrade of a Market placed on the same cells, so it is
built by the same function with `rich=True`: the merchant house grows a
jettied upper storey, a steeper roof with gold finials and dormers, the
stalls get gold trim and finer goods, the yard is paved.  Same footprint,
same stall positions, same sign: "the market, grown richer".
"""
import math
import random

from .palette import HM
from .geom import box, prism, extrude, join, lathe, sphere
from .shapes import gable_roof, cone_roof, planks, door, beam, finial, heater_shield
from .rig import Rig
from .hm_buildings_kit import (timber_house, banner_pole, shutter_window, barrel, crate, sack,
                               stall, ground_pad, striped_awning)

SIGN_LEN = 60          # 2 s swinging-sign loop


def coin_sign(r=0.26, gold=True):
    """Round hanging sign with a coin on it, hangs from the origin, faces -Y."""
    out = box(0.04, 0.04, 0.16, col=HM.steel_dark).move(0, 0, -0.16)
    face = prism(8, r, 0.06, col=HM.wood_light, start=math.pi / 8).rot(90, 0, 0).move(0, 0.03, -0.16 - r)
    coin = prism(8, r * 0.55, 0.05, col=HM.gold, start=math.pi / 8).rot(90, 0, 0).move(0, -0.02, -0.16 - r)
    out.extend(face).extend(coin)
    if gold:
        out.extend(prism(8, r * 1.1, 0.04, col=HM.gold_dark, start=math.pi / 8).rot(90, 0, 0)
                   .move(0, 0.06, -0.16 - r))
    return out


def build_market(a, foot, rich=False):
    fx, fy = foot
    rng = random.Random(5)
    # ---- the merchant house -----------------------------------------------------------
    W, D = fx - 0.9, fy * 0.4
    cx, cy = 0.0, fy / 2 - D / 2 - 0.5
    if not rich:
        info = timber_house(a, W, D, cx, cy, 0.6, 1.3, 1.45, rows=4, overhang=0.3, side_overhang=0.2,
                            seed=51, blocks=6)
        top = info['top']
        roof_top = info['roof_top']
    else:
        # ground storey in pale stone, jettied plaster upper storey, steep roof
        g_h, u_h, roof_h = 1.55, 1.2, 1.85
        a.add(box(W + 0.14, D + 0.14, g_h, bevel=0.05, col=HM.stone_light).move(cx, cy, 0))
        a.add(box(W + 0.22, D + 0.22, 0.3, bevel=0.04, col=HM.stone_dark).move(cx, cy, 0))
        jet = 0.22
        info = timber_house(a, W + 0.3, D + jet, cx, cy - jet / 2, 0.0, u_h, roof_h, rows=5,
                            overhang=0.28, side_overhang=0.16, z0=g_h, ridge_col=HM.gold_dark,
                            braces=True)
        top, roof_top = info['top'], info['roof_top']
        a.add(box(W + 0.42, D + jet + 0.12, 0.16, col=HM.wood).move(cx, cy - jet / 2, g_h - 0.06))
        # carved brackets under the jetty
        for x in (-W / 2 + 0.2, -W / 6, W / 6, W / 2 - 0.2):
            a.add(beam((cx + x, cy - D / 2 + 0.05, g_h - 0.55), (cx + x, cy - D / 2 - jet, g_h - 0.06),
                       t=0.1, col=HM.wood))
        # gilded ridge finials and a gold band
        for sx in (-1, 1):
            a.add(finial(0.6, 0.09).move(cx + sx * (W / 2 + 0.3), cy - jet / 2, roof_top + 0.12))
        a.add(box(W + 0.34, 0.06, 0.1, col=HM.gold).move(cx, cy - D / 2 - jet - 0.03, top - 0.2))
        # lantern turret on the ridge: the guild's landmark, gold vane on top
        ty = cy - jet / 2
        tz = roof_top - 0.55
        tw = 0.95
        a.add(box(tw, tw, 1.25, col=HM.plaster).move(cx, ty, tz))
        for sx in (-1, 1):
            for sy in (-1, 1):
                a.add(box(0.12, 0.12, 1.27, col=HM.wood).move(cx + sx * (tw / 2 - 0.04),
                                                             ty + sy * (tw / 2 - 0.04), tz))
        a.add(box(tw + 0.12, tw + 0.12, 0.12, col=HM.gold_dark).move(cx, ty, tz + 1.2))
        for ang in (0, 90, 180, 270):
            w = shutter_window(0.34, 0.42, shutters=False, glow=True).move(0, -tw / 2 - 0.01, tz + 0.6)
            a.add(w.rot(0, 0, ang, pivot=(0, 0, 0)).move(cx, ty, 0))
        a.add(cone_roof(tw * 0.78, 1.35, n=4, overhang=0.14, start=math.pi / 4).move(cx, ty, tz + 1.3))
        a.add(finial(0.55, 0.08).move(cx, ty, tz + 2.6))
        a.add(heater_shield(0.34, 0.4, depth=0.04, curve=0.01).move(cx, ty - tw / 2 - 0.12, tz + 0.2))
        # upper windows (warm light: the counting room)
        for x in (-W * 0.36, W * 0.36):
            a.add(shutter_window(0.42, 0.5, glow=True).move(cx + x, cy - D / 2 - jet - 0.04, g_h + 0.35))
        # arches in the stone ground storey
        for x in (-W * 0.3, W * 0.3):
            ar = extrude([(-0.42, 0), (0.42, 0), (0.42, 0.95), (0.22, 1.18), (0, 1.24), (-0.22, 1.18),
                          (-0.42, 0.95)], 0.1, HM.night).no_ao()
            a.add(ar.move(cx + x, cy - D / 2 - 0.08, 0.3))
    front = cy - D / 2
    # door + the shop window with goods
    a.add(box(1.05, 0.14, 1.6, bevel=0.04, col=HM.stone_dark if not rich else HM.stone).move(cx, front - 0.05, 0))
    a.add(box(0.86, 0.1, 1.45, col=HM.night).no_ao().move(cx, front - 0.1, 0))
    a.add(door(0.8, 1.4, 0.07).move(cx, front - 0.15, 0))
    if not rich:
        for x in (-W * 0.32, W * 0.32):
            a.add(shutter_window(0.55, 0.5).move(cx + x, front - 0.04, 0.95))
            a.add(box(0.75, 0.3, 0.07, col=HM.wood_light).move(cx + x, front - 0.15, 0.82))
    # ---- the yard: paving + two stalls --------------------------------------------------
    yard_d = fy / 2 + front - 0.1
    if rich:
        a.add(ground_pad(fx - 0.24, yard_d, col=HM.stone_light, h=0.07, seed=7, vary=0.07)
              .move(0, -fy / 2 + 0.12 + yard_d / 2, 0))
    else:
        a.add(ground_pad(fx - 0.5, yard_d - 0.2, col=HM.stone, h=0.05, seed=7, vary=0.06)
              .move(0, -fy / 2 + 0.3 + (yard_d - 0.2) / 2, 0))
    goods = (('cabbage', 'pumpkin'), ('bread', 'cloth')) if not rich else (('cloth', 'cloth'), ('pumpkin', 'bread'))
    sw = fx * 0.3
    for i, sx in enumerate((-1, 1)):
        s = stall(sw, 0.72, 1.95 if not rich else 2.05, goods[i], seed=10 + i, gold=rich,
                  stripes=5)
        a.add(s.rot(0, 0, sx * -8).move(sx * fx * 0.25, -fy / 2 + 0.95, 0))
    # ---- the sign post between the stalls; the coin sign swings in the `work` loop --------
    px, py = 0.0, -fy / 2 + 0.3
    post_col = HM.wood if not rich else HM.stone_light
    if not rich:
        a.add(box(0.12, 0.12, 2.35, col=post_col).move(px, py, 0))
    else:
        a.add(box(0.2, 0.2, 2.35, bevel=0.03, col=post_col).move(px, py, 0))
        a.add(box(0.36, 0.36, 0.3, bevel=0.03, col=HM.stone).move(px, py, 0))
        a.add(finial(0.35, 0.07).move(px, py, 2.35))
    sx0, sy0, sz0 = px + 0.42, py, 2.18
    a.add(box(0.6, 0.07, 0.07, col=HM.wood_dark if not rich else HM.gold_dark).move(px + 0.27, py, sz0))
    rig = Rig()
    rig.bone('sign', (sx0, sy0, sz0), (sx0, sy0, sz0 - 0.3))
    a.rig = rig
    clip = rig.clip('work', SIGN_LEN, loop=True)
    for f, ang in ((0, 8.0), (15, 0.0), (30, -8.0), (45, 0.0), (60, 8.0)):
        clip.key(f, 'smooth', sign=(ang, 0, 0))
    a.add(coin_sign(0.27 if not rich else 0.31, gold=rich).move(sx0, sy0, sz0), 'sign')
    # barrels, crates, sacks (market) / strongbox (guild)
    a.add(barrel(0.2, 0.52).move(-fx / 2 + 0.45, front - 0.55, 0))
    a.add(crate(0.38).rot(0, 0, 10).move(fx / 2 - 0.35, front - 0.32, 0))
    if not rich:
        a.add(crate(0.3).rot(0, 0, -15).move(fx / 2 - 0.35, front - 0.32, 0.38))
        a.add(sack(0.16).move(-0.3, -fy / 2 + 0.35, 0))
        a.add(sack(0.14).rot(0, 0, 40).move(-0.08, -fy / 2 + 0.6, 0))
    else:
        chest = box(0.5, 0.36, 0.36, bevel=0.03, col=HM.wood_dark)
        for x in (-0.15, 0.15):
            chest.extend(box(0.07, 0.39, 0.39, col=HM.gold).move(x, 0, 0))
        chest.extend(box(0.5, 0.36, 0.07, col=HM.gold_dark).move(0, 0, 0.36))
        a.add(chest.rot(0, 0, 8).move(-0.3, -fy / 2 + 0.45, 0))
    banner_pole(a, -(fx / 2 - 0.12), front - 0.2, h=3.9 if not rich else 4.6, side=1,
                w=0.62 if not rich else 0.7, bh=1.25 if not rich else 1.45)

    a.point('spawn', (0, -fy / 2 - 0.3, 0))
    a.point('overhead', (0, 0, roof_top + 1.0))
    a.notes['work'] = 'looping: the coin sign swings on its post (bone "sign")'
