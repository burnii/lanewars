"""Highmark Castle - the Highmark player's base.

Read at game size: four team-colour tower hats around a tall keep with its own
team roof, pale crenellated walls, a dark gate facing the lane and banners.
Everything is square and symmetrical: this is the tidy human kingdom.
"""
import os
import sys

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..'))
from lib import *  # noqa: E402,F403

FOOT = (8.0, 8.0)


def arrow_slit(h=0.6):
    return box(0.09, 0.08, h, col=HM.night, center=True).no_ao()


def build(a, foot=FOOT):
    fx, fy = foot
    hw = fx / 2 - 1.25                 # tower centres
    hd = fy / 2 - 1.25
    tower_r, tower_h = 0.98, 4.3
    wall_h, wall_t = 2.7, 0.75

    # ---- curtain walls ----------------------------------------------------------
    span_x, span_y = hw * 2 - tower_r, hd * 2 - tower_r
    for sy, side in ((-1, 'front'), (1, 'back')):
        w = stone_wall(span_x, wall_t, wall_h, bevel=0.06, blocks=4, seed=11 + sy,
                       sides=(side,))
        a.add(w.move(0, sy * hd, 0))
        a.add(box(span_x, wall_t + 0.22, 0.2, col=HM.stone_light).move(0, sy * hd, wall_h - 0.1))
        a.add(crenellations(span_x - 0.2, 6, md=0.26, mh=0.42).move(0, sy * (hd + wall_t / 2 - 0.03), wall_h + 0.08))
    for sx, side in ((1, 'left'), (-1, 'right')):
        w = stone_wall(wall_t, span_y, wall_h, bevel=0.06, blocks=4, seed=21 + sx, sides=(side,))
        a.add(w.move(sx * hw, 0, 0))
        a.add(box(wall_t + 0.22, span_y, 0.2, col=HM.stone_light).move(sx * hw, 0, wall_h - 0.1))
        a.add(crenellations(span_y - 0.2, 6, md=0.26, mh=0.42).rot(0, 0, 90)
              .move(sx * (hw + wall_t / 2 - 0.03), 0, wall_h + 0.08))
    # courtyard floor so the top view is not grass
    a.add(box(hw * 2, hd * 2, 0.12, col=HM.stone_dark).move(0, 0, 0).vary(0.03, 1))

    # ---- corner towers with team hats ---------------------------------------------
    k = 0
    for sx in (-1, 1):
        for sy in (-1, 1):
            k += 1
            c = V(sx * hw, sy * hd, 0)
            a.add(round_tower(tower_r, tower_h, n=8, blocks=3, seed=30 + k).move(*c))
            a.add(ring_crenellations(tower_r * 0.92 * 1.14 - 0.1, 6, mw=0.42, md=0.24, mh=0.4,
                                     start=30).move(c.x, c.y, tower_h))
            a.add(cone_roof(tower_r * 0.80, 1.9, n=8, overhang=0.16).move(c.x, c.y, tower_h + 0.12))
            a.add(finial(0.42, 0.075).move(c.x, c.y, tower_h + 1.98))
            # slit facing outwards
            s = arrow_slit(0.7).move(0, -tower_r * 0.97, 2.5).rot(0, 0, 0 if sy < 0 else 180)
            a.add(s.move(c.x, c.y, 0))
            if sy < 0:                 # front towers fly pennants
                a.add(prism(4, 0.03, 0.95, col=HM.wood_light).move(c.x, c.y, tower_h + 2.3))
                a.add(pennant(0.85, 0.42).rot(0, 0, 180 if sx < 0 else 0)
                      .move(c.x, c.y, tower_h + 2.98))

    # ---- gatehouse ----------------------------------------------------------------------
    gw, gd, gh = 2.5, 1.35, 3.55
    gy = -hd - 0.12
    a.add(box(gw, gd, gh, bevel=0.07, col=HM.stone).move(0, gy, 0))
    a.add(accent_blocks(gw, gh, 5, seed=5).move(0, gy - gd / 2, 0)
          .cut(lambda c, n: abs(c.x) < 0.85 and c.z < 2.3))
    a.add(box(gw + 0.24, gd + 0.24, 0.22, bevel=0.05, col=HM.stone_light).move(0, gy, gh - 0.1))
    a.add(crenellations(gw, 5, md=0.26, mh=0.42).move(0, gy - gd / 2 - 0.02, gh + 0.1))
    for sx in (-1, 1):
        a.add(crenellations(gd, 2, md=0.26, mh=0.42).rot(0, 0, 90).move(sx * (gw / 2 + 0.02), gy, gh + 0.1))
    # arch: dark recess, stone surround, plank gate with iron bands, raised portcullis teeth
    arch = [(-0.72, 0), (0.72, 0), (0.72, 1.45), (0.5, 1.9), (0, 2.08), (-0.5, 1.9), (-0.72, 1.45)]
    surround = [(x * 1.22, z * 1.08 if z > 0 else 0) for x, z in arch]
    a.add(extrude(surround, 0.16, HM.stone_light).move(0, gy - gd / 2 - 0.02, 0))
    a.add(extrude(arch, 0.2, HM.night).move(0, gy - gd / 2 - 0.04, 0).no_ao())
    gate = planks(1.36, 1.62, 5, 0.08, seed=9)
    for z in (0.35, 1.2):
        gate.extend(box(1.36, 0.1, 0.09, col=HM.night).move(0, -0.01, z))
    a.add(gate.move(0, gy - gd / 2 - 0.10, 0))
    for i in range(5):
        a.add(box(0.07, 0.07, 0.36, col=HM.steel_dark, taper=(0.3, 0.3)).rot(180, 0, 0)
              .move(-0.5 + i * 0.25, gy - gd / 2 - 0.12, 2.0 - abs(i - 2) * 0.06))
    a.add(heater_shield(0.6, 0.72, depth=0.06, curve=0.02).move(0, gy - gd / 2 - 0.08, 2.75))
    # banners either side of the gate
    for sx in (-1, 1):
        bx = sx * (gw / 2 + 0.75)
        a.add(box(0.72, 0.07, 0.09, col=HM.wood).move(bx, -hd - wall_t / 2 - 0.09, wall_h - 0.42))
        a.add(banner(0.62, 1.45, fork=0.25, thick=0.04).move(bx, -hd - wall_t / 2 - 0.10, wall_h - 0.44))
        a.add(box(0.62, 0.05, 0.1, col=HM.gold, center=True).move(bx, -hd - wall_t / 2 - 0.105, wall_h - 0.62))

    # ---- keep -----------------------------------------------------------------------------
    kw, kh = min(hw, hd) * 2 - 2.3, 5.9
    ky = 0.35
    keep = box(kw, kw, kh, bevel=0.08, col=mix(HM.stone, HM.stone_light, 0.55), taper=(0.94, 0.94))
    a.add(keep.move(0, ky, 0))
    a.add(box(kw * 0.94 + 0.34, kw * 0.94 + 0.34, 0.3, bevel=0.07, col=HM.stone_light).move(0, ky, kh - 0.2))
    for ang in (0, 90, 180, 270):
        a.add(crenellations(kw * 0.94 + 0.2, 4, md=0.28, mh=0.45)
              .move(0, -(kw * 0.94 / 2 + 0.05), kh + 0.1).rot(0, 0, ang).move(0, ky, 0))
        a.add(accent_blocks(kw * 0.9, kh - 1.2, 3, seed=40 + ang, bw=0.55, bh=0.3)
              .move(0, -kw * 0.485, 0.6).rot(0, 0, ang).move(0, ky, 0))
    # one tall window with a sill on the front of the keep, slits below
    a.add(box(0.46, 0.1, 0.85, col=HM.night).no_ao().move(0, ky - kw * 0.475, 3.95))
    a.add(box(0.7, 0.2, 0.12, bevel=0.03, col=HM.stone_light).move(0, ky - kw * 0.475, 3.84))
    a.add(box(0.62, 0.16, 0.12, col=HM.stone_light).move(0, ky - kw * 0.472, 4.82))
    for x in (-0.85, 0.85):
        a.add(arrow_slit(0.7).move(x, ky - kw * 0.485, 3.0))
    # keep roof: steep team pyramid with gold finial and the big standard
    rr = kw * 0.94 / 2 * math.sqrt(2) * 0.86
    a.add(cone_roof(rr, 3.0, n=4, overhang=0.2, start=math.pi / 4).move(0, ky, kh + 0.12))
    a.add(finial(0.55, 0.1).move(0, ky, kh + 3.05))
    a.add(prism(4, 0.04, 1.3, col=HM.wood_light).move(0, ky, kh + 3.5))
    a.add(pennant(1.25, 0.62, 0.035).move(0, ky, kh + 4.45))

    a.point('spawn', (0, -fy / 2 - 0.3, 0))
    a.point('overhead', (0, 0, kh + 5.1))
    a.point('hit', (0, -fy / 2 + 0.6, 1.5))


if __name__ == '__main__':
    run(build, id='highmark_castle', kind='building', race='highmark', footprint=FOOT,
        ao_dist=1.4)
