"""Highmark building kit (artist B): pieces shared by the Highmark economy and
military buildings that are not in shapes.py yet.

Everything follows the shapes.py conventions: +Z up, front = -Y, left = +X,
metres, parts returned at a documented origin.  Asset scripts use it with

    from lib import *
    from lib.hm_buildings_kit import *

Nothing here changes the shared library; if a piece proves useful for other
artists it can move into shapes.py later (see the request list in the report).
"""
import json
import math
import os
import random

from mathutils import Vector

from . import palette as pal
from .palette import HM
from .geom import Part, V, box, prism, lathe, sphere, tube, extrude, join, hull
from .shapes import (gable_roof, gable_wall, finial, banner, stone_wall, planks, door, beam)
from .asset import ROOT

__all__ = ['data_footprint', 'timber_house', 'mono_roof', 'banner_pole', 'shutter_window',
           'barrel', 'crate', 'sack', 'hay_bale', 'wheat_sheaf', 'fence_run', 'target',
           'trough', 'striped_awning', 'stall', 'wheel', 'log_pile', 'chimney', 'ground_pad',
           'produce', 'stone_block', 'grain_cart']


# ------------------------------------------------------------------ data ----
def data_footprint(building_id, default=(5.0, 5.0)):
    """Footprint in metres from game/data/buildings.json (cells) and map.json
    (cellSizeMm).  Falls back to `default` if the data is missing."""
    try:
        with open(os.path.join(ROOT, 'game', 'data', 'buildings.json')) as f:
            b = json.load(f)
        with open(os.path.join(ROOT, 'game', 'data', 'map.json')) as f:
            cell = json.load(f)['cellSizeMm'] / 1000.0
        for e in b['buildings']:
            if e['id'] == building_id:
                return (e['footprint']['w'] * cell, e['footprint']['h'] * cell)
    except (OSError, KeyError, ValueError):
        pass
    return default


# ---------------------------------------------------------------- houses ----
def timber_house(a, W, D, cx=0.0, cy=0.0, base_h=0.75, wall_h=1.15, roof_h=1.45, ridge='x',
                 rows=4, overhang=0.30, side_overhang=0.24, ridge_col=None, frame=None,
                 base_sides=('front', 'left', 'right'), blocks=6, seed=3, wall_col=None,
                 roof=True, z0=0.0, braces=True, base_col=None):
    """Stone foot -> plaster storey with timber framing -> team gable roof.
    ridge='x': slopes face the camera (barracks style); ridge='y': the gable
    end faces the front.  Returns a dict of useful heights / faces."""
    frame = frame or HM.wood
    t = 0.14
    top = z0 + base_h + wall_h
    if base_h > 0:
        a.add(stone_wall(W + 0.14, D + 0.14, base_h, bevel=0.06, blocks=blocks, seed=seed,
                         sides=base_sides, col=base_col).move(cx, cy, z0))
    a.add(box(W, D, wall_h + 0.05, col=wall_col or HM.plaster).move(cx, cy, z0 + base_h - 0.02))
    for sx in (-1, 1):
        for sy in (-1, 1):
            a.add(box(t, t, wall_h + 0.06, col=frame).move(sx * (W / 2 - t / 2 + 0.03) + cx,
                                                          cy + sy * (D / 2 - t / 2 + 0.03),
                                                          z0 + base_h - 0.02))
    for sy in (-1, 1):
        a.add(box(W + 0.08, t * 0.8, t, col=frame).move(cx, cy + sy * (D / 2 + 0.01), top - t))
    a.add(box(W + 0.08, t * 0.8, t, col=frame).move(cx, cy - (D / 2 + 0.01), z0 + base_h - 0.03))
    for sx in (-1, 1):
        a.add(box(t * 0.8, D + 0.08, t, col=frame).move(cx + sx * (W / 2 + 0.01), cy, top - t))
    if braces:
        front = cy - D / 2
        for sx in (-1, 1):
            x0 = cx + sx * (W / 2 - 0.12)
            a.add(beam((x0, front - 0.02, z0 + base_h + 0.08),
                       (x0 - sx * min(0.62, W * 0.18), front - 0.02, top - 0.14),
                       t=0.10, col=frame, depth=0.06))
    info = dict(front=cy - D / 2, back=cy + D / 2, top=top, roof_top=top + roof_h)
    if not roof:
        return info
    rc = ridge_col or HM.wood_dark
    if ridge == 'x':
        a.add(gable_roof(W, D, roof_h, overhang=overhang, thick=0.13, rows=rows,
                         side_overhang=side_overhang, ridge_col=rc).move(cx, cy, top))
        for sx in (-1, 1):
            a.add(gable_wall(D - 0.05, roof_h - 0.05, 0.12, wall_col or HM.plaster)
                  .move(cx + sx * (W / 2 - 0.06), cy, top))
            a.add(box(0.16, 0.12, roof_h - 0.25, col=frame).move(cx + sx * (W / 2 + 0.01), cy, top))
    else:
        a.add(gable_roof(D, W, roof_h, overhang=overhang, thick=0.13, rows=rows, ridge='y',
                         side_overhang=side_overhang, ridge_col=rc).move(cx, cy, top))
        for sy in (-1, 1):
            g = extrude([(-W / 2 + 0.05, 0), (W / 2 - 0.05, 0), (0, roof_h - 0.05)], 0.12,
                        wall_col or HM.plaster)
            a.add(g.move(cx, cy + sy * (D / 2 - 0.06), top))
            a.add(box(0.16, 0.12, roof_h - 0.25, col=frame).move(cx, cy + sy * (D / 2 + 0.01), top))
    return info


def mono_roof(w, d, rise, overhang=0.3, side_overhang=0.2, thick=0.12, rows=3, team=True,
              col=None):
    """Lean-to roof sloping down towards the front (-Y).  The high edge sits
    over y=+d/2 at z=rise, the wall plate over y=-d/2 at z=0."""
    out = Part()
    alpha = math.atan2(rise, d)
    S = (d + overhang) / math.cos(alpha)
    step = S / rows
    for i in range(rows):
        slab = box(w + side_overhang * 2, step + (0.07 if i > 0 else 0.0), thick, center=True)
        if team:
            slab.team(1.0 if i % 2 == 0 else 0.82)
        else:
            c = col or HM.wood_light
            slab.color(c if i % 2 == 0 else pal.scale(c, 0.84))
        slab.rot(-4.0, 0, 0)
        slab.move(0, -(i + 0.5) * step + (0.035 if i > 0 else 0.0), thick / 2)
        slab.rot(math.degrees(alpha), 0, 0).move(0, d / 2, rise)
        out.extend(slab)
    out.extend(box(w + side_overhang * 2 + 0.06, thick * 1.6, thick * 1.4, col=HM.wood_dark,
                   center=True).move(0, d / 2 + 0.04, rise + thick * 0.6))
    return out


def banner_pole(a, x, y, h=3.9, side=1, w=0.62, bh=1.25, gold=True):
    """Pole with a gold finial and a hanging team banner flying to `side`
    (+1 = model's left/+X, -1 = right)."""
    a.add(prism(5, 0.055, h, r_top=0.04, col=HM.wood_light).move(x, y, 0))
    a.add(finial(0.24, 0.07).move(x, y, h - 0.02))
    a.add(box(0.07, 0.07, w + 0.24, col=HM.wood_light, center=True).rot(0, 90, 0)
          .move(x + side * (w / 2 + 0.05), y - 0.04, h - 0.28))
    a.add(banner(w, bh, fork=0.22, thick=0.035).move(x + side * (w / 2 + 0.07), y - 0.06, h - 0.32))
    if gold:
        a.add(box(w, 0.045, 0.1, col=HM.gold, center=True)
              .move(x + side * (w / 2 + 0.07), y - 0.065, h - 0.45))


def shutter_window(w=0.46, h=0.5, axis='y', shutters=True, glow=False):
    """Dark window hollow with two shutters.  axis='y': in a wall facing -Y,
    the hollow's face at y=0; axis='x': in a wall facing +X.  Origin at the
    bottom centre of the opening."""
    out = Part()
    hole = box(w, 0.07, h, col=HM.night)
    if glow:
        hole.glow(pal.C('#ffc23d'))
    else:
        hole.no_ao()
    out.extend(hole.move(0, 0.0, 0))
    if shutters:
        for k in (-1, 1):
            out.extend(box(w * 0.44, 0.06, h + 0.02, col=HM.wood_light)
                       .move(k * (w / 2 + w * 0.24), -0.03, -0.01))
    out.extend(box(w + 0.14, 0.12, 0.07, col=HM.wood).move(0, -0.03, -0.07))
    if axis == 'x':
        out.rot(0, 0, 90)
    return out


# ----------------------------------------------------------------- props ----
def barrel(r=0.22, h=0.55, col=None):
    out = lathe([(r * 0.86, 0), (r, h * 0.5), (r * 0.86, h)], 6, col or HM.wood_light)
    for z in (h * 0.18, h * 0.78):
        out.extend(prism(6, r * 0.97, 0.05, col=HM.steel_dark).move(0, 0, z))
    return out


def crate(s=0.45, col=None):
    out = box(s, s, s, col=col or HM.wood_light)
    out.extend(box(s * 1.02, s * 1.02, s * 0.12, col=HM.wood).move(0, 0, s * 0.44))
    return out


def sack(r=0.2, col=None):
    """Grain / flour sack, standing on z=0."""
    return lathe([(r * 0.85, 0), (r, r * 0.6), (r * 0.8, r * 1.5), (r * 0.32, r * 1.85),
                  (r * 0.45, r * 2.05), (0, r * 2.1)], 6, col or HM.cloth, smooth=True, sharp=60)


def hay_bale(w=0.8, d=0.5, h=0.45):
    out = box(w, d, h, bevel=0.04, col=HM.thatch).vary(0.06, 3)
    for k in (-1, 1):
        out.extend(box(0.05, d + 0.02, h + 0.02, col=HM.wood_light).move(k * w * 0.27, 0, -0.01))
    return out


def wheat_sheaf(h=0.75, r=0.14):
    out = lathe([(r * 0.8, 0), (r * 0.45, h * 0.45), (r * 1.15, h * 0.85), (0, h)], 5, HM.thatch)
    out.extend(prism(5, r * 0.52, 0.06, col=HM.wood_light).move(0, 0, h * 0.42))
    return out


def fence_run(p0, p1, posts=None, h=0.8, col=None):
    """Post-and-rail fence from p0 to p1 (x, y) on the ground."""
    col = col or HM.wood_light
    p0, p1 = Vector((p0[0], p0[1], 0)), Vector((p1[0], p1[1], 0))
    L = (p1 - p0).length
    n = posts or max(2, int(L / 1.2) + 1)
    out = Part()
    for i in range(n):
        p = p0 + (p1 - p0) * (i / (n - 1))
        out.extend(box(0.09, 0.09, h, col=HM.wood).move(p.x, p.y, 0))
    for z in (h * 0.42, h * 0.82):
        out.extend(beam(p0 + Vector((0, 0, z)), p1 + Vector((0, 0, z)), t=0.06, col=col, depth=0.06)
                   .move(0, 0, 0))
    return out


def target(r=0.5, n=10, tilt=14.0, legs=True):
    """Archery butt: straw disc, cream ring, team bullseye, on an A-frame
    easel.  Faces -Y, leaning back by `tilt` so the camera sees the rings.
    Origin on the ground below the disc centre."""
    zc = r + 0.32
    disc = prism(n, r, 0.16, col=HM.thatch, start=math.pi / n).vary(0.05, 2)
    ring = prism(n, r * 0.68, 0.03, col=HM.cloth, start=math.pi / n).move(0, 0, 0.16)
    bull = prism(n, r * 0.36, 0.04, col=None, start=math.pi / n).team().move(0, 0, 0.18)
    face = join(disc, ring, bull).rot(90, 0, 0).move(0, 0.08, 0)
    face.rot(-tilt, 0, 0).move(0, 0, zc)
    out = face
    if legs:
        for k in (-1, 1):
            out.extend(beam((k * r * 0.75, -0.08, 0), (k * r * 0.25, 0.12, zc + r * 0.7), t=0.08,
                            col=HM.wood))
        out.extend(beam((0, 0.55, 0), (0, 0.16, zc + r * 0.5), t=0.08, col=HM.wood))
    return out


def trough(w=1.2, d=0.45, h=0.45):
    out = box(w, d, h, col=HM.wood_light)
    out.extend(box(w - 0.12, d - 0.12, 0.02, col=HM.steel_dark).move(0, 0, h - 0.08).no_ao())
    for k in (-1, 1):
        out.extend(box(0.1, d + 0.1, 0.12, col=HM.wood_dark).move(k * (w / 2 - 0.12), 0, 0))
    return out


def striped_awning(w, d, drop=0.35, stripes=5, thick=0.05, valance=0.16):
    """Team-colour awning, striped full / dark (1.0 / 0.62).  Back (high)
    edge on y=+d/2 at z=0, sloping down to the front by `drop`.  Returns the
    part; a scalloped valance hangs at the front edge."""
    out = Part()
    sw = w / stripes
    L = math.hypot(d, drop)
    ang = math.degrees(math.atan2(drop, d))
    for i in range(stripes):
        v = 1.0 if i % 2 == 0 else 0.62
        s = box(sw + 0.002, L, thick, center=True).team(v)
        s.move(-w / 2 + sw * (i + 0.5), 0, 0)
        out.extend(s)
        tri = extrude([(-sw / 2, 0), (sw / 2, 0), (0, -valance)], 0.03, None).team(v * 0.9)
        out.extend(tri.move(-w / 2 + sw * (i + 0.5), -L / 2, -thick / 2))
    out.rot(ang, 0, 0).move(0, 0, -drop / 2)
    return out


def produce(kind, rng, n=5, spread=0.35):
    """A heap of goods for a stall counter, centred on the origin."""
    cols = {'cabbage': [HM.foliage_light, HM.foliage], 'bread': [HM.thatch, HM.gold_dark],
            'pumpkin': [HM.gold_dark, HM.gold], 'cloth': [HM.cloth, HM.plaster]}[kind]
    out = Part()
    for i in range(n):
        x = rng.uniform(-spread, spread)
        y = rng.uniform(-0.1, 0.1)
        r = rng.uniform(0.08, 0.11)
        if kind == 'cloth':
            out.extend(box(0.26, 0.2, 0.06, col=cols[i % 2]).move(x * 0.6, y, i * 0.06))
        else:
            out.extend(sphere(r, 5, 3, cols[i % 2], smooth=False, squash=(1, 1, 0.8))
                       .move(x, y, r * 0.7))
    return out


def stall(w=1.4, d=0.8, h=1.9, goods=('cabbage', 'bread'), seed=0, stripes=5, gold=False):
    """Market stall facing -Y: four posts, counter, goods, striped awning.
    Origin on the ground at the stall centre."""
    rng = random.Random(seed)
    out = Part()
    for sx in (-1, 1):
        for sy in (-1, 1):
            hh = h if sy > 0 else h - 0.28
            out.extend(box(0.08, 0.08, hh, col=HM.wood).move(sx * (w / 2 - 0.05), sy * (d / 2 - 0.05), 0))
    out.extend(box(w, d * 0.7, 0.08, col=HM.wood_light).move(0, -d * 0.12, 0.78))
    out.extend(planks(w - 0.04, 0.76, 4, 0.05, seed=seed).move(0, -d / 2 + 0.07, 0))
    for i, g in enumerate(goods):
        x = (-0.25 + 0.5 * i) * w / max(1, len(goods) - 1) * (1 if len(goods) > 1 else 0)
        out.extend(produce(g, rng, 4, w * 0.15).move(x, -d * 0.12, 0.86))
    aw = striped_awning(w + 0.3, d + 0.5, drop=0.42, stripes=stripes)
    out.extend(aw.move(0, -0.2, h + 0.02))
    if gold:
        out.extend(box(w + 0.32, 0.05, 0.07, col=HM.gold).move(0, -(d + 0.5) / 2 - 0.22, h - 0.44))
    return out


def wheel(r=0.5, width=0.12, spokes=6, n=12, col=None, hub_col=None, teeth=0):
    """Spoked wheel / gear in the XZ plane (axle along Y), centred on the
    origin.  teeth > 0 adds square cogs around the rim."""
    col = col or HM.wood
    out = Part()
    rim_pts = []
    for i in range(n + 1):
        a = 2 * math.pi * i / n
        rim_pts.append(Vector((math.cos(a) * r, 0, math.sin(a) * r)))
    # rim as n flat segments
    for i in range(n):
        p0, p1 = rim_pts[i], rim_pts[i + 1]
        out.extend(beam(p0 * 1.0, p1 * 1.0, t=0.1, col=col, depth=width)
                   .move(0, 0, 0))
    for k in range(spokes):
        a = math.pi * k / spokes
        d = Vector((math.cos(a) * r, 0, math.sin(a) * r))
        out.extend(beam(-d, d, t=0.07, col=col, depth=width * 0.7))
    if teeth:
        for k in range(teeth):
            a = 360.0 * k / teeth
            out.extend(box(0.09, width, 0.13, col=col, center=True).move(0, 0, r + 0.07)
                       .rot(0, a, 0))
    out.extend(prism(6, width * 0.9, width * 1.4, col=hub_col or HM.steel_dark)
               .rot(90, 0, 0).move(0, width * 0.7, 0))
    return out


def log_pile(n=3, length=1.4, r=0.13, col=None):
    """Logs lying along X, stacked 2-1, on the ground."""
    out = Part()
    pos = [(-r * 1.02, r), (r * 1.02, r), (0, r * 2.7)][:n]
    for (y, z) in pos:
        lg = prism(6, r, length, col=col or HM.wood).rot(0, 90, 0).move(-length / 2, y, z)
        lg.paint(lambda c, nrm, old: HM.wood_light if abs(nrm.x) > 0.9 else None)
        out.extend(lg)
    return out


def chimney(w=0.5, h=1.5, cap=True):
    out = box(w, w, h, bevel=0.05, col=HM.stone)
    if cap:
        out.extend(box(w + 0.12, w + 0.12, 0.16, bevel=0.04, col=HM.stone_light).move(0, 0, h - 0.02))
        out.extend(box(w * 0.55, w * 0.55, 0.05, col=HM.night).move(0, 0, h + 0.13).no_ao())
    return out


def ground_pad(w, d, col=None, h=0.06, seed=0, vary=0.05):
    """Thin paving / packed-earth slab so a yard does not read as lawn."""
    return box(w, d, h, col=col or HM.stone_light).vary(vary, seed)


def stone_block(s=0.42, seed=0):
    """Cut stone block for quarry stockpiles (pale, chunky, slightly uneven)."""
    rng = random.Random(seed)
    b = box(s * rng.uniform(1.0, 1.3), s * rng.uniform(0.85, 1.0), s * rng.uniform(0.7, 0.85),
            bevel=0.03, col=rng.choice([HM.stone_light, pal.mix(HM.stone, HM.stone_light, 0.5)]))
    return b.rot(0, 0, rng.uniform(-8, 8))


def grain_cart(length=1.2, seed=0, load='sacks'):
    """Small two-wheeled hand cart, shafts towards -X.  Origin on the ground."""
    out = Part()
    r = 0.3
    out.extend(box(length, 0.7, 0.12, col=HM.wood_light).move(0, 0, r + 0.05))
    for sy in (-1, 1):
        out.extend(box(length, 0.06, 0.22, col=HM.wood).move(0, sy * 0.35, r + 0.15))
        wh = wheel(r - 0.05, 0.06, spokes=3, n=8).move(0.1, sy * 0.42, r)
        out.extend(wh)
        out.extend(beam((-length / 2, sy * 0.25, r + 0.1), (-length / 2 - 0.7, sy * 0.25, 0.25),
                        t=0.06, col=HM.wood))
    if load == 'sacks':
        for i, (x, y) in enumerate(((-0.25, -0.15), (0.2, 0.12), (0.25, -0.18))):
            out.extend(sack(0.16).rot(0, 70, 0).move(x, y, r + 0.3))
    elif load == 'wheat':
        for i, (x, y) in enumerate(((-0.25, -0.12), (0.1, 0.14), (0.3, -0.15))):
            out.extend(wheat_sheaf(0.6, 0.12).rot(0, 80, 0).move(x - 0.2, y, r + 0.27))
    return out
