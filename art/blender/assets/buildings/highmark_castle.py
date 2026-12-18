"""Highmark Castle - the Highmark player's base.

Read at game size: four team-colour tower hats around a tall keep with its own
team roof, crenellated walls, a dark gate facing the lane and banners.
Everything is square and symmetrical: this is the tidy human kingdom.

Value pass (artist B): the castle was all mid-grey stone.  Now it reads in
three value bands - a dark stone base course at the foot of every wall and
tower, mid stone walls, pale caps and merlons - and the warm accents of a
timber hoarding (wooden gallery) round the top of the keep and a timber
upper storey with its own team gable roof on the gatehouse.  Dark timber eave
trims under every team hat, two long team banners on the keep and warmly lit
windows (Glow) in the keep and the gatehouse give the eye places to rest.
The keep is a little lower so the castle keeps its 10.7 m landmark height.
"""
import os
import sys

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..'))
from lib import *  # noqa: E402,F403
from lib.hm_buildings_kit import data_footprint, shutter_window  # noqa: E402

FOOT = data_footprint('highmark_castle', (8.0, 8.0))     # 4 x 4 cells of 2 m


def arrow_slit(h=0.6):
    return box(0.09, 0.08, h, col=HM.night, center=True).no_ao()


def hoarding(w, d, h, posts=3, slots=2):
    """Timber gallery box on top of a wall or tower: plaster panels between
    dark posts, a top and bottom plate, dark shooting slots on the front.
    Centred on x/y, standing on z=0."""
    out = box(w, d, h, col=HM.plaster)
    t = 0.13
    for sx in (-1, 1):
        for sy in (-1, 1):
            out.extend(box(t, t, h + 0.02, col=HM.wood).move(sx * (w / 2 - t / 2 + 0.02),
                                                            sy * (d / 2 - t / 2 + 0.02), 0))
    for z in (0.0, h - 0.12):
        out.extend(box(w + 0.06, d + 0.06, 0.12, col=HM.wood_dark if z == 0 else HM.wood).move(0, 0, z))
    for i in range(1, posts):
        x = -w / 2 + w * i / posts
        out.extend(box(0.1, d + 0.04, h - 0.1, col=HM.wood).move(x, 0, 0.05))
    for i in range(slots):
        x = -w / 2 + w * (i + 0.5) / slots
        out.extend(box(0.12, 0.06, h * 0.45, col=HM.night).no_ao().move(x, -d / 2 - 0.01, h * 0.25))
    return out


def build(a, foot=FOOT):
    fx, fy = foot
    hw = fx / 2 - 1.25                 # tower centres
    hd = fy / 2 - 1.25
    tower_r, tower_h = 0.98, 4.3
    wall_h, wall_t = 2.7, 0.75
    base_h = 0.5                       # dark base course

    # ---- curtain walls ----------------------------------------------------------------
    span_x, span_y = hw * 2 - tower_r, hd * 2 - tower_r
    for sy, side in ((-1, 'front'), (1, 'back')):
        w = stone_wall(span_x, wall_t, wall_h, bevel=0.06, blocks=4, seed=11 + sy,
                       sides=(side,))
        a.add(w.move(0, sy * hd, 0))
        a.add(box(span_x, wall_t + 0.16, base_h, col=HM.stone_dark).move(0, sy * hd, 0))
        a.add(box(span_x, wall_t + 0.22, 0.2, col=HM.stone_light).move(0, sy * hd, wall_h - 0.1))
        a.add(crenellations(span_x - 0.2, 6, md=0.26, mh=0.42).move(0, sy * (hd + wall_t / 2 - 0.03), wall_h + 0.08))
    for sx, side in ((1, 'left'), (-1, 'right')):
        w = stone_wall(wall_t, span_y, wall_h, bevel=0.06, blocks=4, seed=21 + sx, sides=(side,))
        a.add(w.move(sx * hw, 0, 0))
        a.add(box(wall_t + 0.16, span_y, base_h, col=HM.stone_dark).move(sx * hw, 0, 0))
        a.add(box(wall_t + 0.22, span_y, 0.2, col=HM.stone_light).move(sx * hw, 0, wall_h - 0.1))
        a.add(crenellations(span_y - 0.2, 6, md=0.26, mh=0.42).rot(0, 0, 90)
              .move(sx * (hw + wall_t / 2 - 0.03), 0, wall_h + 0.08))
    # courtyard floor so the top view is not grass
    a.add(box(hw * 2, hd * 2, 0.12, col=HM.stone_dark).move(0, 0, 0).vary(0.03, 1))

    # ---- corner towers with team hats ---------------------------------------------------
    k = 0
    for sx in (-1, 1):
        for sy in (-1, 1):
            k += 1
            c = V(sx * hw, sy * hd, 0)
            a.add(round_tower(tower_r, tower_h, n=8, blocks=3, seed=30 + k).move(*c))
            a.add(prism(8, tower_r * 1.13, base_h + 0.1, col=HM.stone_dark, start=math.pi / 8)
                  .move(c.x, c.y, 0))
            a.add(ring_crenellations(tower_r * 0.92 * 1.14 - 0.1, 6, mw=0.42, md=0.24, mh=0.4,
                                     start=30).move(c.x, c.y, tower_h))
            # dark timber eave trim under the hat
            a.add(prism(8, tower_r * 0.80 + 0.2, 0.16, col=HM.wood_dark, start=math.pi / 8)
                  .move(c.x, c.y, tower_h + 0.02))
            a.add(cone_roof(tower_r * 0.80, 1.9, n=8, overhang=0.16).move(c.x, c.y, tower_h + 0.16))
            a.add(finial(0.42, 0.075).move(c.x, c.y, tower_h + 2.02))
            # slit facing outwards
            s = arrow_slit(0.7).move(0, -tower_r * 0.97, 2.5).rot(0, 0, 0 if sy < 0 else 180)
            a.add(s.move(c.x, c.y, 0))
            if sy < 0:                 # front towers fly pennants
                a.add(prism(4, 0.03, 0.95, col=HM.wood_light).move(c.x, c.y, tower_h + 2.34))
                a.add(pennant(0.85, 0.42).rot(0, 0, 180 if sx < 0 else 0)
                      .move(c.x, c.y, tower_h + 3.02))

    # ---- gatehouse: stone gate, timber upper storey with its own team roof --------------------
    gw, gd, gh = 2.5, 1.35, 3.0
    gy = -hd - 0.12
    a.add(box(gw, gd, gh, bevel=0.07, col=HM.stone).move(0, gy, 0))
    a.add(box(gw + 0.14, gd + 0.14, base_h, col=HM.stone_dark).move(0, gy, 0))
    a.add(accent_blocks(gw, gh, 5, seed=5).move(0, gy - gd / 2, 0)
          .cut(lambda c, n: abs(c.x) < 0.85 and c.z < 2.3))
    a.add(box(gw + 0.24, gd + 0.24, 0.22, bevel=0.05, col=HM.stone_light).move(0, gy, gh - 0.1))
    uh = 1.0
    a.add(hoarding(gw + 0.1, gd + 0.1, uh, posts=3, slots=0).move(0, gy, gh + 0.1))
    a.add(shutter_window(0.5, 0.42, glow=True).move(0, gy - (gd + 0.1) / 2 - 0.02, gh + 0.38))
    a.add(gable_roof(gw + 0.1, gd + 0.1, 1.05, overhang=0.22, thick=0.11, rows=3, side_overhang=0.16)
          .move(0, gy, gh + 0.1 + uh))
    for sx in (-1, 1):
        a.add(gable_wall(gd, 1.0, 0.1, HM.plaster).move(sx * (gw / 2 - 0.02), gy, gh + 0.1 + uh))
        a.add(finial(0.4, 0.07).move(sx * (gw / 2 + 0.2), gy, gh + uh + 1.18))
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
    a.add(heater_shield(0.5, 0.6, depth=0.06, curve=0.02).move(0, gy - gd / 2 - 0.08, 2.52))
    # banners either side of the gate
    for sx in (-1, 1):
        bx = sx * (gw / 2 + 0.75)
        a.add(box(0.72, 0.07, 0.09, col=HM.wood).move(bx, -hd - wall_t / 2 - 0.09, wall_h - 0.42))
        a.add(banner(0.62, 1.45, fork=0.25, thick=0.04).move(bx, -hd - wall_t / 2 - 0.10, wall_h - 0.44))
        a.add(box(0.62, 0.05, 0.1, col=HM.gold, center=True).move(bx, -hd - wall_t / 2 - 0.105, wall_h - 0.62))

    # ---- keep -----------------------------------------------------------------------------------
    kw, kh = min(hw, hd) * 2 - 2.3, 4.9
    ky = 0.35
    keep = box(kw, kw, kh, bevel=0.08, col=mix(HM.stone, HM.stone_light, 0.55), taper=(0.94, 0.94))
    a.add(keep.move(0, ky, 0))
    a.add(box(kw + 0.16, kw + 0.16, base_h + 0.2, col=HM.stone_dark).move(0, ky, 0))
    top_w = kw * 0.94
    a.add(box(top_w + 0.34, top_w + 0.34, 0.3, bevel=0.07, col=HM.stone_light).move(0, ky, kh - 0.2))
    for ang in (0, 270):                # faces the game camera sees
        a.add(accent_blocks(kw * 0.9, kh - 1.2, 3, seed=40 + ang, bw=0.55, bh=0.3)
              .move(0, -kw * 0.485, 0.75).rot(0, 0, ang).move(0, ky, 0))
    # timber hoarding (wooden gallery) round the top: the warm band under the team roof
    hh = 0.85
    a.add(hoarding(top_w + 0.5, top_w + 0.5, hh, posts=3, slots=2).move(0, ky, kh + 0.1))
    # one tall glowing window with a sill on the front, slits below
    fy_k = ky - kw * 0.475
    a.add(box(0.62, 0.12, 1.08, col=HM.stone_light).move(0, fy_k - 0.01, 2.85))
    win = box(0.44, 0.1, 0.84, col=None).glow().move(0, fy_k - 0.04, 2.95)
    a.add(win)
    a.add(box(0.06, 0.06, 0.84, col=HM.night).no_ao().move(0, fy_k - 0.1, 2.95))
    a.add(box(0.44, 0.06, 0.06, col=HM.night).no_ao().move(0, fy_k - 0.1, 3.4))
    a.add(box(0.78, 0.22, 0.12, bevel=0.03, col=HM.stone_light).move(0, fy_k - 0.03, 2.8))
    for x in (-0.85, 0.85):
        a.add(arrow_slit(0.7).move(x, fy_k - 0.01, 2.25))
    # two long team banners hanging from the gallery on the keep front
    for sx in (-1, 1):
        x = sx * kw * 0.3
        a.add(banner(0.48, 1.9, fork=0.2, thick=0.04).move(x, ky - (top_w + 0.5) / 2 - 0.05, kh + 0.1))
        a.add(box(0.48, 0.05, 0.08, col=HM.gold, center=True).move(x, ky - (top_w + 0.5) / 2 - 0.08, kh - 0.15))
    # keep roof: steep team pyramid on the gallery with a dark eave trim, gold finial, standard
    rr = (top_w + 0.5) / 2 * math.sqrt(2) * 0.86
    rz = kh + 0.1 + hh
    a.add(prism(4, rr + 0.12, 0.14, col=HM.wood_dark, start=math.pi / 4).move(0, ky, rz - 0.02))
    a.add(cone_roof(rr, 3.5, n=4, overhang=0.2, start=math.pi / 4).move(0, ky, rz + 0.1))
    a.add(finial(0.55, 0.1).move(0, ky, rz + 3.55))
    a.add(prism(4, 0.04, 1.0, col=HM.wood_light).move(0, ky, rz + 4.0))
    a.add(pennant(1.15, 0.58, 0.035).move(0, ky, rz + 4.7))

    a.point('spawn', (0, -fy / 2 - 0.3, 0))
    a.point('overhead', (0, 0, rz + 5.3))
    a.point('hit', (0, -fy / 2 + 0.6, 1.5))


if __name__ == '__main__':
    run(build, id='highmark_castle', kind='building', race='highmark', footprint=FOOT,
        ao_dist=1.4)
