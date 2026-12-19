"""Environment kit: scatter props, trees and landmarks for both halves of the
field (artist C).  Asset scripts in assets/env/ are thin wrappers around the
builders here, so every variant of a prop shares one recipe and differs only
in its seed / size.

Shape rules (docs/ART_BIBLE.md section 4, applied to dressing):
  * Highmark ground is tidy farmland: straight walls, round pruned trees,
    stacked bales, warm thatch, cream plaster.  Calmer than any unit.
  * Verdant ground is an enchanted forest edge: twisted plum bark, deep cool
    leaf, pale thorns, and small amber glow accents (the only thing on the
    field dressing that may pop a little).
  * Neutral pieces use lichen-grey rock and grass greens close to the ground
    colour so they break up the grass without drawing the eye.
  * Props never carry the team colour.

Budgets (brief for this kit): small scatter <= 150 tris, trees <= 600,
landmarks <= 2,500 (the hard env limit in asset.py is 700, so landmarks over
700 are exported as kind 'building' with no team material - see the
watchtower note in its script).
"""
import json
import math
import os
import random

from mathutils import Vector

from . import palette as pal
from .palette import HM, VD, mix, scale as shade
from .geom import (Part, box, lathe, prism, sphere, ico, blob, hull, tube, extrude, bezier, join,
                   loft, ering, TEAM, GLOW)
from .shapes import (foliage, rock, leaf, thorn, vine, sap_pod, beam, accent_blocks, planks,
                     gable_roof, gable_wall, door)

ROOT = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', '..'))


# ------------------------------------------------------------------- data ---
def cell_m(default=2.0):
    """Build-grid cell edge in metres from game/data/map.json (cellSizeMm)."""
    try:
        with open(os.path.join(ROOT, 'game', 'data', 'map.json')) as f:
            return json.load(f)['cellSizeMm'] / 1000.0
    except (OSError, KeyError, ValueError):
        return default


# ---------------------------------------------------------------- helpers ---
def blade(h, w, lean=(0.0, 0.0), col=None, col_tip=None):
    """One grass blade: a single triangle standing on z=0, both sides."""
    p = Part()
    p.verts = [Vector((-w / 2, 0, 0)), Vector((w / 2, 0, 0)), Vector((lean[0], lean[1], h))]
    p.add_face((0, 1, 2), col or HM.foliage)
    if col_tip is not None:
        p.fa[0][0] = col_tip
    return p.double_sided(0.85)


def pebble(size, seed, col=None, squash=(1.0, 1.0, 0.6), points=8):
    return rock(size, seed=seed, squash=squash, col=col or VD.rock, points=points)


def chunky_ring(n, r_out, r_in, h, col):
    """Open stone drum (well kerb, broken tower): outer wall, flat top, inner
    wall; inner faces look inwards."""
    return lathe([(r_out, 0.0), (r_out, h), (r_in, h), (r_in, 0.05)], n, col, smooth=False,
                 cap_bottom=False, cap_top=False, start=math.pi / n)


# =============================================================== Highmark ===
def hm_birch(a, height=5.0, seed=1):
    """Slim cream trunk with dark bark marks, tall oval crown in lighter,
    yellower greens than the oak - reads as 'another tree' at game size."""
    k = height / 5.0
    rng = random.Random(seed)
    lean = rng.uniform(-0.12, 0.12)
    trunk = lathe([(0.19 * k, 0.0), (0.14 * k, 0.3 * k), (0.12 * k, 2.4 * k), (0.07 * k, 4.0 * k)],
                  5, HM.plaster, smooth=False)
    trunk.paint(lambda c, n, old: HM.stone_dark if c.z < 0.22 * k else None)
    trunk.deform(lambda v: Vector((v.x + lean * (v.z / 4.0) ** 2, v.y, v.z)))
    a.add(trunk)
    for i, z in enumerate((0.7, 1.25, 1.9, 2.5)):
        z *= k
        ang = rng.uniform(0, 2 * math.pi)
        r = 0.135 * k * (1 - z / (5.0 * k))
        m = box(0.16 * k, 0.05, 0.06 * k, col=HM.night, center=True)
        m.rot(0, 0, math.degrees(ang) + 90).move(math.cos(ang) * r + lean * (z / 4.0 / k) ** 2,
                                                 math.sin(ang) * r, z)
        a.add(m.no_ao())
    a.add(beam((lean * 0.3, 0, 2.2 * k), (0.55 * k, 0.1 * k, 2.95 * k), t=0.08 * k, col=HM.plaster))
    top = Vector((lean, 0, 0))
    clumps = [((0.0, 0.0, 3.85), 0.95, (0.85, 0.85, 1.35), 2),
              ((0.55, 0.15, 3.05), 0.58, (1.0, 1.0, 1.1), 1),
              ((-0.45, -0.18, 3.25), 0.55, (1.0, 1.0, 1.15), 1)]
    for i, (p, r, sq, sub) in enumerate(clumps):
        a.add(foliage(r * k, seed=seed * 7 + i, squash=sq, sub=1, jitter=0.12,
                      col=HM.foliage_light, col_top=mix(HM.foliage_light, HM.thatch, 0.35))
              .move(p[0] * k + top.x, p[1] * k, p[2] * k))


def hm_pine(a, height=5.5, seed=2):
    """Straight trunk under four stacked star-skirted cones: the only pointed
    tree, dark and cool so it frames rather than shouts."""
    k = height / 5.5
    rng = random.Random(seed)
    a.add(prism(5, 0.2 * k, 1.3 * k, r_top=0.13 * k, col=HM.wood_dark))
    tiers = [(1.0, 1.55, 1.7), (1.95, 1.25, 1.55), (2.85, 0.95, 1.4), (3.7, 0.62, 1.55)]
    for i, (z, r, h) in enumerate(tiers):
        n = 8
        st = rng.uniform(0, 1)

        def star(v, r=r * k):
            if v.z > 0.01 or (v.x == 0 and v.y == 0):
                return v
            ang = math.atan2(v.y, v.x)
            j = round((ang - st) / (2 * math.pi / n))
            f = 1.0 if j % 2 == 0 else 0.78
            return Vector((v.x * f, v.y * f, v.z + (0.0 if j % 2 == 0 else 0.12 * k)))
        cone = lathe([(r * k, 0.0), (0.0, h * k)], n, HM.foliage, smooth=False, start=st)
        cone.deform(star)
        cone.paint(lambda c, nr, old: (shade(HM.foliage, 0.8) if nr.z < 0 else
                                       mix(HM.foliage, HM.foliage_light, 0.15 + 0.5 * i / 3)))
        a.add(cone.vary(0.05, seed + i).move(0, 0, z * k))


def hm_bush(a, seed=0, size=1.0, berries=False):
    """Pruned round shrub: one lumpy clump and a smaller one."""
    rng = random.Random(seed)
    s = size
    a.add(foliage(0.62 * s, seed=seed, squash=(1.15, 1.0, 0.72), sub=1, jitter=0.14)
          .move(0, 0, 0.36 * s))
    ang = rng.uniform(0, 2 * math.pi)
    a.add(foliage(0.38 * s, seed=seed + 5, squash=(1.0, 1.0, 0.8), sub=0, jitter=0.1)
          .move(math.cos(ang) * 0.62 * s, math.sin(ang) * 0.62 * s, 0.24 * s))
    if berries:
        for i in range(5):
            b = rng.uniform(0, 2 * math.pi)
            z = rng.uniform(0.45, 0.68) * s
            a.add(box(0.09, 0.09, 0.09, col=HM.cloth, center=True).rot(45, 45, 0)
                  .move(math.cos(b) * 0.5 * s, math.sin(b) * 0.42 * s, z).no_ao())


def hm_haybales(a, seed=0):
    """Two round bales on their sides and one stacked on top - farmland
    shorthand.  Straw ends get a darker spiral ring."""
    rng = random.Random(seed)
    spots = [((-0.62, 0.0, 0.0), 0.0), ((0.62, 0.08, 0.0), 6.0), ((0.0, 0.02, 0.86), -4.0)]
    for i, (p, rz) in enumerate(spots):
        r, w = 0.52, 1.0
        b = prism(8, r, w, col=HM.thatch, start=math.pi / 8)
        b.paint(lambda c, n, old: shade(HM.thatch, 0.82) if abs(n.z) > 0.9 else None)
        ring = prism(8, r * 0.55, 0.02, col=shade(HM.thatch, 0.66), start=math.pi / 8, caps=True)
        b.extend(ring.move(0, 0, w - 0.005))
        b.move(0, 0, -w / 2).rot(0, 90, 0).rot(0, 0, rz + rng.uniform(-4, 4))
        b.move(p[0], p[1], p[2] + r * math.cos(math.pi / 8))
        a.add(b.vary(0.05, seed + i))


def hm_wheat(a, length=3.0, rows=5, seed=0):
    """Field patch: dark furrow bed with rows of ripe wheat (thatch) cut as
    zig-zag slabs - reads as a tidy field from above."""
    rng = random.Random(seed)
    depth = rows * 0.42 + 0.2
    a.add(box(length + 0.2, depth, 0.06, col=HM.wood_dark, taper=(0.97, 0.94)))
    for r in range(rows):
        y = -depth / 2 + 0.31 + r * 0.42
        h = 0.62 + rng.uniform(-0.05, 0.05)
        pts = [(-length / 2, 0.0), (length / 2, 0.0)]
        peaks = 5
        top = []
        for i in range(peaks * 2 + 1):
            x = length / 2 - length * i / (peaks * 2)
            z = h + (0.12 if i % 2 == 1 else -0.03) + rng.uniform(-0.04, 0.04)
            top.append((x, z))
        row = extrude(pts + top, 0.2, HM.thatch)
        row.paint(lambda c, n, old: (shade(HM.thatch, 0.86) if n.z > 0.3 else
                                     shade(HM.thatch, 0.82 if n.y < 0 else 0.7)))
        row.deform(lambda v: Vector((v.x, v.y + 0.04 * v.z * (1 if v.y > 0 else -1), v.z)))
        a.add(row.move(rng.uniform(-0.05, 0.05), y, 0.0))


def hm_wall(a, length=2.0, h=0.72, seed=0, broken=False):
    """Dry-stone field wall running along X: tapered body, a row of capstones,
    a few proud accent stones on both faces."""
    rng = random.Random(seed)
    d = 0.5
    if broken:
        # two stubs of different height and a tumble of stones in the gap
        L1, L2 = length * 0.42, length * 0.3
        for x, L, hh in ((-length / 2 + L1 / 2, L1, h), (length / 2 - L2 / 2, L2, h * 0.55)):
            a.add(box(L, d, hh, col=HM.stone, taper=(0.96, 0.8)).vary(0.06, seed).move(x, 0, 0))
            a.add(box(L * 0.9, d * 0.95, 0.13, col=HM.stone_light).rot(0, rng.uniform(-6, 6), 0)
                  .move(x, 0, hh - 0.02))
        for i in range(3):
            a.add(pebble(rng.uniform(0.16, 0.24), seed + i, HM.stone).move(
                rng.uniform(-0.1, 0.35) * length, rng.uniform(-0.5, 0.2), 0))
        return
    # body: a few stacked chunks of slightly different height, depth and
    # tone, so it reads as laid stone rather than one cast block
    n = max(2, round(length / 0.7))
    edges = [-length / 2] + sorted(rng.uniform(-length / 2 + 0.3, length / 2 - 0.3)
                                   for _ in range(n - 1)) + [length / 2]
    for i in range(n):
        x0, x1 = edges[i], edges[i + 1]
        hh = h + rng.uniform(-0.07, 0.04)
        col = shade(HM.stone, rng.uniform(0.8, 0.92))
        a.add(box(x1 - x0 + 0.01, d + rng.uniform(-0.05, 0.03), hh, col=col, taper=(0.98, 0.8))
              .move((x0 + x1) / 2, rng.uniform(-0.02, 0.02), 0))
        # capstones riding each chunk, alternating light / mid grey
        m = max(1, round((x1 - x0) / 0.5))
        for j in range(m):
            cx = x0 + (x1 - x0) * (j + 0.5) / m
            cc = HM.stone if (i + j) % 2 == 0 else shade(HM.stone, 1.08)
            a.add(box((x1 - x0) / m * rng.uniform(0.82, 0.95), d * rng.uniform(0.72, 0.86),
                      rng.uniform(0.11, 0.16), col=cc)
                  .rot(0, rng.uniform(-5, 5), rng.uniform(-6, 6)).move(cx, 0, hh - 0.04))
    # one dark base stone sticking out at the foot, front side
    a.add(box(0.42, 0.14, 0.2, col=HM.stone_dark).move(rng.uniform(-0.4, 0.4) * length,
                                                       -d / 2 - 0.03, 0))


def hm_wall_corner(a, arm=1.4, h=0.72, seed=3):
    """Corner of the field wall: a square pier with an arm along +X and one
    along +Y (rotate in the client to fit any corner)."""
    rng = random.Random(seed)
    a.add(box(0.66, 0.66, h + 0.14, col=HM.stone).vary(0.05, seed))
    a.add(box(0.76, 0.76, 0.14, col=HM.stone_light).move(0, 0, h + 0.1))
    for rz in (0, 90):
        p = Part()
        sub = _Collect()
        hm_wall(sub, length=arm, h=h, seed=seed + rz)
        for q in sub.parts:
            q.move(arm / 2 + 0.3, 0, 0).rot(0, 0, rz)
            a.add(q)


class _Collect:
    """Stand-in for an Asset when a builder is reused inside another one."""

    def __init__(self):
        self.parts = []
        self.points = {}

    def add(self, part, bone=None):
        self.parts.append(part)
        return part

    def point(self, name, pos):
        self.points[name] = Vector(pos)


def hm_well(a, seed=0):
    """Village well: stone kerb, two posts, a small thatch roof, a bucket on
    the rim.  Roof is thatch (never team colour: it is not a building)."""
    r = 0.78
    kerb = chunky_ring(8, r, r - 0.2, 0.78, HM.stone)
    kerb.paint(lambda c, n, old: HM.stone_light if n.z > 0.9 else
               (HM.stone_dark if c.z < 0.2 else None))
    a.add(kerb.vary(0.06, seed))
    a.add(prism(8, r - 0.2, 0.02, col=HM.night, start=math.pi / 8).move(0, 0, 0.45).no_ao())
    for sx in (-1, 1):
        a.add(box(0.14, 0.14, 2.0, col=HM.wood).move(sx * (r - 0.05), 0, 0.0))
    a.add(prism(6, 0.07, 1.7, col=HM.wood_light).rot(0, 90, 0).move(-0.85, 0, 1.45))
    a.add(prism(6, 0.015, 0.6, col=HM.thatch, caps=False).move(0.0, 0.0, 0.88))
    roof = gable_roof(1.5, 1.1, 0.62, overhang=0.18, thick=0.08, rows=2, team=False,
                      col=HM.thatch, ridge_col=HM.wood_dark)
    a.add(roof.move(0, 0, 1.96))
    for sx in (-1, 1):
        a.add(gable_wall(1.0, 0.55, 0.06, HM.wood).move(sx * 0.72, 0, 1.97))
    bucket = prism(6, 0.15, 0.24, r_top=0.18, col=HM.wood_light)
    bucket.paint(lambda c, n, old: HM.steel_dark if 0.08 < c.z < 0.14 and abs(n.z) < 0.5 else None)
    a.add(bucket.move(0.35, -0.55, 0.78))


def hm_signpost(a, seed=0):
    """Crossroads sign: a post with two arrow boards (lane direction)."""
    a.add(box(0.13, 0.13, 2.0, col=HM.wood, taper=(0.85, 0.85)))
    a.add(box(0.22, 0.22, 0.12, col=HM.wood_dark).move(0, 0, 0))
    for z, rz, L in ((1.62, 8, 0.95), (1.25, 172, 0.8)):
        o = [(0.0, -0.11), (L - 0.16, -0.11), (L, 0.0), (L - 0.16, 0.11), (0.0, 0.11)]
        b = extrude(o, 0.05, HM.wood_light)
        b.paint(lambda c, n, old: shade(HM.wood_light, 0.8) if abs(n.y) < 0.5 else None)
        a.add(b.move(-0.06, -0.09, 0).rot(0, 0, rz).move(0, 0, z))
    a.add(lathe([(0.1, 0), (0.0, 0.14)], 4, HM.wood_dark).move(0, 0, 2.0))


def barrel(h=0.9, r=0.33, col=None, n=7):
    col = col or HM.wood
    p = lathe([(r * 0.86, 0.0), (r, h * 0.3), (r, h * 0.7), (r * 0.86, h)], n, col, smooth=True,
              sharp=50)
    p.paint(lambda c, nr, old: (HM.steel_dark if abs(nr.z) < 0.6 and (c.z < h * 0.18 or c.z > h * 0.82)
                                else (HM.wood_light if nr.z > 0.9 else None)))
    return p


def crate(s=0.7, col=None, seed=0):
    col = col or HM.wood_light
    c = box(s, s, s, col=col).vary(0.05, seed)
    c.paint(lambda cc, n, old: shade(col, 1.08) if n.z > 0.9 else None)
    for sgn in (-1, 1):
        c.extend(box(s * 1.02, s * 1.02, 0.08, col=HM.wood).move(0, 0, 0 if sgn < 0 else s - 0.08))
    return c


def hm_barrels(a, seed=0):
    """Two barrels and a crate - market / farmyard clutter."""
    rng = random.Random(seed)
    a.add(barrel().rot(0, 0, rng.uniform(0, 60)).move(-0.38, 0.1, 0))
    a.add(barrel(0.8, 0.3).rot(0, 0, rng.uniform(0, 60)).move(0.32, 0.28, 0))
    a.add(crate(0.6, seed=seed).rot(0, 0, 18).move(0.25, -0.45, 0))


def hm_crates(a, seed=0):
    """Stacked crates with a grain sack leaning on them."""
    a.add(crate(0.75, seed=seed).rot(0, 0, 4).move(-0.4, 0, 0))
    a.add(crate(0.65, seed=seed + 1).rot(0, 0, -10).move(0.38, 0.1, 0))
    a.add(crate(0.6, seed=seed + 2).rot(0, 0, 20).move(-0.32, 0.05, 0.75))
    sack = blob(0.3, 1, 0.08, seed, (0.9, 0.75, 1.25), HM.cloth)
    sack.paint(lambda c, n, old: shade(HM.cloth, 0.86) if n.z < 0 else None)
    a.add(sack.move(0.45, -0.5, 0.33))


def hm_cottage(a, seed=0):
    """Background farmhouse - dressing, not a game building: THATCH roof (game
    buildings have team-colour roofs), no banner, no yard props, low and wide.
    Front (door) faces -Y."""
    W, D, wall_h, roof_h = 3.6, 2.6, 1.5, 1.6
    a.add(box(W + 0.12, D + 0.12, 0.42, col=HM.stone_dark))
    a.add(box(W, D, wall_h, col=HM.plaster).move(0, 0, 0.4))
    t = 0.14
    top = 0.4 + wall_h
    for sx in (-1, 1):
        for sy in (-1, 1):
            a.add(box(t, t, wall_h, col=HM.wood).move(sx * (W / 2 - 0.04), sy * (D / 2 - 0.04), 0.4))
    for sy in (-1, 1):
        a.add(box(W + 0.06, t * 0.8, t, col=HM.wood).move(0, sy * (D / 2 + 0.01), top - t))
    for x in (-0.95, 0.95):
        a.add(beam((x - 0.35, -D / 2 - 0.02, 0.5), (x + 0.35, -D / 2 - 0.02, top - 0.15), t=0.1,
                   col=HM.wood, depth=0.05))
    a.add(door(0.8, 1.25, 0.06).move(0, -D / 2 - 0.03, 0.4))
    for x in (-1.15, 1.15):
        a.add(box(0.5, 0.06, 0.45, col=HM.night).move(x, -D / 2 - 0.02, 1.0))
        a.add(box(0.62, 0.08, 0.08, col=HM.wood_light).move(x, -D / 2 - 0.04, 0.96))
    a.add(gable_roof(W, D, roof_h, overhang=0.38, thick=0.16, rows=3, team=False,
                     col=shade(HM.thatch, 0.86),
                     side_overhang=0.3).move(0, 0, top))
    for sx in (-1, 1):
        a.add(gable_wall(D - 0.04, roof_h - 0.05, 0.1, HM.plaster).move(sx * (W / 2 - 0.05), 0, top))
    a.add(box(0.5, 0.5, 1.9, col=HM.stone).vary(0.06, seed).move(W * 0.3, D * 0.18, top))
    a.add(box(0.6, 0.6, 0.14, col=HM.stone_light).move(W * 0.3, D * 0.18, top + 1.85))
    # woodpile against the left wall
    for i in range(3):
        a.add(prism(6, 0.11, 0.9, col=HM.wood_light).rot(90, 0, 0)
              .move(W / 2 + 0.2, 0.45, 0.1 + i * 0.19).move(0, 0, 0))
        a.add(prism(6, 0.11, 0.9, col=HM.wood).rot(90, 0, 0).move(W / 2 + 0.42, 0.45, 0.1 + i * 0.19))


def hm_flowers(a, seed=0, cols=None):
    """Low leafy clump dotted with small cream / gold blooms.  No red, pink,
    blue or violet flowers anywhere (team hues)."""
    rng = random.Random(seed)
    cols = cols or [HM.cloth, HM.gold, HM.cloth]
    clumps = [foliage(0.42, seed=seed, squash=(1.5, 1.1, 0.42), sub=0, jitter=0.15,
                      col=HM.foliage, col_top=HM.foliage_light),
              foliage(0.3, seed=seed + 3, squash=(1.3, 1.2, 0.45), sub=0, jitter=0.15,
                      col=HM.foliage, col_top=HM.foliage_light).move(0.5, 0.25, 0)]
    domes = []
    for c in clumps:
        lo, hi = c.bounds()
        domes.append(((lo[0] + hi[0]) / 2, (lo[1] + hi[1]) / 2, (hi[0] - lo[0]) / 2, (hi[1] - lo[1]) / 2, hi[2]))
        a.add(c)
    # every bloom grows out of a clump on its own stem (they used to be scattered over a
    # rectangle: some hovered above the leaves, some over bare ground next to them)
    for i in range(9):
        cx, cy, rx, ry, top = domes[0] if i % 3 else domes[1]
        ang, d = rng.uniform(0, 2 * math.pi), math.sqrt(rng.uniform(0.02, 0.62))
        x, y = cx + math.cos(ang) * d * rx, cy + math.sin(ang) * d * ry
        surf = top * math.sqrt(max(0.0, 1.0 - d * d))          # the clump's dome under the bloom
        z = surf + rng.uniform(0.03, 0.09)
        stem = prism(3, 0.014, z - surf * 0.45, col=HM.foliage, caps=False)
        a.add(stem.move(x, y, surf * 0.45))
        f = sphere(0.075, 4, 2, rng.choice(cols), smooth=False, squash=(1, 1, 0.6))
        a.add(f.rot(0, 0, rng.uniform(0, 90)).move(x, y, z).no_ao())


# ================================================================ Verdant ===
def vd_twisted_tree(a, height=5.0, seed=0, lean=0.5):
    """Twisted glowing tree: a plum trunk corkscrewing up, two crooked boughs,
    a cool deep-leaf crown and hanging amber sap pods.  Never symmetric."""
    k = height / 5.0
    rng = random.Random(seed)
    sgn = 1 if seed % 2 == 0 else -1
    pts = []
    for i in range(7):
        t = i / 6.0
        ang = t * 3.0 + seed
        r = 0.28 * k * math.sin(t * math.pi)
        pts.append((math.cos(ang) * r + sgn * lean * k * t * t, math.sin(ang) * r * 0.6,
                    t * 3.6 * k))
    trunk = vine(pts, 0.36 * k, 0.12 * k, n=6, col=VD.bark, samples=9)
    trunk.paint(lambda c, n, old: VD.bark_light if n.z > 0.35 else
                (VD.bark_dark if c.z < 0.3 * k else None))
    a.add(trunk)
    # root flare
    for j in range(3):
        ang = j * 2.1 + seed
        a.add(vine([(0, 0, 0.5 * k), (math.cos(ang) * 0.4 * k, math.sin(ang) * 0.4 * k, 0.15 * k),
                    (math.cos(ang) * 0.75 * k, math.sin(ang) * 0.75 * k, -0.02)],
                   0.16 * k, 0.05 * k, n=4, col=VD.bark, samples=3))
    top = Vector(pts[-1])
    boughs = [(Vector(bezier(pts, 6)[4]), Vector((-sgn * 1.2, 0.3, 0.5)) * k),
              (Vector(bezier(pts, 6)[5]), Vector((sgn * 0.9, -0.4, 0.35)) * k)]
    tips = []
    for base, d in boughs:
        tip = base + d
        mid = base + d * 0.5 + Vector((0, 0, 0.45 * k))
        a.add(vine([base, mid, tip], 0.12 * k, 0.04 * k, n=4, col=VD.bark, samples=4))
        tips.append(tip)
    crowns = [(top + Vector((0, 0, 0.35 * k)), 1.0), (tips[0] + Vector((0, 0, 0.15 * k)), 0.7),
              (tips[1] + Vector((0, 0, 0.12 * k)), 0.6)]
    for i, (c, r) in enumerate(crowns):
        # flat, wide umbrellas of deep cool leaf (never the round Highmark
        # clump) with amber glow-fruit on top, visible from the game camera
        a.add(foliage(r * k * 1.15, seed=seed * 5 + i, squash=(1.2, 1.0, 0.42), sub=1, jitter=0.22,
                      col=shade(VD.leaf, 0.85), col_top=VD.leaf).move(c.x, c.y, c.z))
        for j in range(2 if i else 3):
            fa = (seed * 1.7 + i * 2.1 + j * 2.3)
            fr = r * k * 0.75
            a.add(sphere(0.11 * k, 4, 3, smooth=False).glow()
                  .move(c.x + math.cos(fa) * fr, c.y + math.sin(fa) * fr * 0.85,
                        c.z + r * k * 0.32))
    # hanging glowing pods under the crowns
    for (c, r) in crowns[1:2]:
        hang = c + Vector((0.15 * k, -0.25 * k, -r * k * 0.55))
        a.add(tube([hang + Vector((0, 0, 0.35 * k)), hang], 0.02 * k, n=3, col=VD.leaf,
                   smooth=False, caps=False))
        a.add(sap_pod(0.13 * k, n=5, shell=False).move(hang.x, hang.y, hang.z))
    # one glowing knot-hollow on the trunk, facing the camera side
    hol = Vector(bezier(pts, 6)[2])
    a.add(sphere(0.13 * k, 5, 3, smooth=False, squash=(1, 0.4, 1.3)).glow()
          .move(hol.x, hol.y - 0.26 * k, hol.z))
    for i in range(3):
        b = Vector(bezier(pts, 6)[1 + i])
        a.add(thorn(0.28 * k, 0.05 * k, bend=0.3).rot(80, 0, rng.uniform(-60, 60) + 120 * i)
              .move(b.x, b.y, b.z))


def mushroom(stem_h, cap_r, seed=0, tilt=(0, 0), n=7):
    rng = random.Random(seed)
    stem = lathe([(cap_r * 0.32, 0.0), (cap_r * 0.24, stem_h * 0.5), (cap_r * 0.2, stem_h)], 6,
                 VD.thorn, smooth=True, sharp=60, cap_bottom=False)
    cap = lathe([(cap_r, 0.0), (cap_r * 0.92, cap_r * 0.32), (cap_r * 0.55, cap_r * 0.62),
                 (0.0, cap_r * 0.72)], n, VD.bark, smooth=True, sharp=60, cap_bottom=False)
    cap.paint(lambda c, nr, old: (VD.thorn if rng.random() < 0.18 and c.z > cap_r * 0.2 else
                                  VD.bark_light if c.z > cap_r * 0.5 else None))
    gills = lathe([(cap_r * 0.98, 0.0), (cap_r * 0.2, cap_r * 0.18)], n, None, cap_bottom=False,
                  cap_top=False).glow()
    gills.faces = [tuple(reversed(f)) for f in gills.faces]
    head = join(cap, gills).move(0, 0, stem_h - cap_r * 0.08)
    m = join(stem, head)
    m.rot(tilt[0], tilt[1], 0)
    return m


def vd_mushrooms(a, seed=0, big=True):
    """Giant mushroom cluster: pale stems, dark plum-brown caps with bone
    spots, faintly glowing gills underneath."""
    if big:
        spec = [((0, 0), 2.4, 1.05, (0, -6)), ((0.95, 0.35), 1.6, 0.72, (-8, 14)),
                ((-0.75, 0.5), 1.15, 0.55, (6, -16)), ((0.35, -0.75), 0.7, 0.36, (-14, 8))]
    else:
        spec = [((0, 0), 1.05, 0.5, (0, -8)), ((0.5, 0.2), 0.65, 0.34, (-12, 16)),
                ((-0.3, -0.25), 0.4, 0.22, (10, -10))]
    for i, ((x, y), h, r, tilt) in enumerate(spec):
        a.add(mushroom(h, r, seed + i, tilt, n=7 if r > 0.5 else 6).move(x, y, 0))


def fern_frond(length, seed=0, col=VD.leaf, col2=VD.moss):
    lf = leaf(length, length * 0.32, fold=0.35, droop=0.45, widest=0.35, col=col, col2=col2)
    return lf


def vd_ferns(a, seed=0, fronds=7, size=1.0, curls=0):
    """Fern clump: a ring of drooping fronds, deep leaf with a moss underside;
    optional curled fiddleheads in lime (the race's new-growth accent)."""
    rng = random.Random(seed)
    for i in range(fronds):
        ang = 360.0 * i / fronds + rng.uniform(-14, 14)
        L = size * rng.uniform(0.75, 1.0)
        f = fern_frond(L, seed + i)
        a.add(f.rot(rng.uniform(32, 52), 0, 0).rot(0, 0, ang).move(0, 0, 0.05))
    for j in range(curls):
        ang = rng.uniform(0, 2 * math.pi)
        x, y = math.cos(ang) * 0.12, math.sin(ang) * 0.12
        h = size * 0.75
        pts = [(x, y, 0), (x * 1.5, y * 1.5, h * 0.7), (x * 2.5, y * 2.5, h),
               (x * 3.5, y * 3.5, h * 0.85), (x * 2.6, y * 2.6, h * 0.72)]
        a.add(vine(pts, 0.035 * size, 0.02 * size, n=3, col=VD.leaf_bright, samples=5))


def vd_root_arch(a, seed=0):
    """Root arch: three great roots heave out of the ground and dive back in,
    one glowing pod hanging under the tallest loop.  A landmark you can see
    through - it frames the field instead of walling it."""
    rng = random.Random(seed)
    loops = [((-2.0, 0.2), (2.1, -0.1), 2.5, 0.34),
             ((-1.3, -0.5), (1.0, 0.55), 1.55, 0.26),
             ((-2.6, 0.6), (-0.6, 1.0), 1.1, 0.2)]
    peak = None
    for i, (p0, p1, h, r) in enumerate(loops):
        a0, a1 = Vector((p0[0], p0[1], -0.1)), Vector((p1[0], p1[1], -0.1))
        mid = (a0 + a1) / 2
        side = Vector((0, rng.uniform(-0.3, 0.3), 0))
        pts = [a0, a0 + Vector((0.2, 0, h * 0.8)), mid + side + Vector((0, 0, h * 1.25)),
               a1 + Vector((-0.25, 0, h * 0.85)), a1]
        rt = vine(pts, r, r * 0.55, n=6, col=VD.bark, samples=10)
        rt.paint(lambda c, n, old: VD.bark_light if n.z > 0.55 else
                 (VD.bark_dark if n.z < -0.3 else None))
        a.add(rt)
        if i == 0:
            peak = bezier(pts, 10)[5]
        for j in range(2):
            q = bezier(pts, 10)[3 + j * 4]
            a.add(thorn(0.32, 0.06, bend=0.25).rot(rng.uniform(-30, 30), rng.uniform(-40, 40), 0)
                  .move(q.x, q.y, q.z + r * 0.8))
    # moss only as small caps on the crown of the big loop
    a.add(foliage(0.32, seed=seed, squash=(1.6, 1.0, 0.35), sub=0, col=VD.moss_dark,
                  col_top=VD.moss).move(peak.x + 0.3, peak.y, peak.z + 0.3))
    a.add(tube([peak + Vector((0.05, 0, 0)), peak + Vector((0.05, 0, -0.75))], 0.025, n=3,
               col=VD.leaf, smooth=False, caps=False))
    a.add(sap_pod(0.17, n=6).move(peak.x + 0.05, peak.y, peak.z - 0.72))
    for ang, ln in ((30, 0.5), (150, 0.42), (260, 0.45)):
        lf = leaf(ln, ln * 0.45, fold=0.3, droop=0.3, col=VD.leaf, col2=VD.moss)
        a.add(lf.rot(30, 0, 0).rot(0, 0, ang).move(1.9, -0.1, 0.05))


def petal_bits(n, radius, seed, z_fn=None, skip=None, want=None):
    """Loose cream petals lying flat (single-sided, facing up).  skip(x, y)
    rejects a spot (inside a rock); `want` caps how many are kept."""
    rng = random.Random(seed)
    out = Part()
    kept = 0
    for i in range(n):
        ang = rng.uniform(0, 2 * math.pi)
        r = radius * math.sqrt(rng.uniform(0.15, 1.0))
        x, y = math.cos(ang) * r, math.sin(ang) * r
        if (skip and skip(x, y)) or (want is not None and kept >= want):
            continue
        kept += 1
        z = z_fn(x, y) if z_fn else 0.012
        p = leaf(0.16, 0.1, fold=0.1, droop=0.0, widest=0.55, col=VD.petal, blunt=0.6,
                 double=False)
        p.rot(rng.uniform(-8, 8), 0, rng.uniform(0, 360)).move(x, y, z + 0.012)
        out.extend(p.no_ao())
    return out


def vd_stone(a, seed=0, size=1.0, petals=6):
    """Petal-strewn mossy stone: lichen-grey rock, moss cap, fallen cream
    petals around it.  Variants of verdant_mossy_stone (no glow here - glow
    stays rare so it keeps its meaning)."""
    rng = random.Random(seed)
    big = rock(0.62 * size, seed=seed + 11, squash=(1.2, 0.95, 0.75), col=VD.rock, points=12)
    a.add(big.top(VD.moss_dark, 0.82).vary(0.05, seed))
    a.add(rock(0.3 * size, seed=seed + 3, squash=(1, 1, 0.7), col=VD.rock_dark, points=9)
          .move(0.62 * size, -0.28 * size, 0))
    # fallen petals tucked against the foot of the big stone (they used to be scattered up to
    # 1.5 m around it and read as stray scraps): each one touches the rock's outline
    lo, hi = big.bounds()
    cx, cy, rx, ry = (lo[0] + hi[0]) / 2, (lo[1] + hi[1]) / 2, (hi[0] - lo[0]) / 2, (hi[1] - lo[1]) / 2
    out, kept, tries = Part(), 0, 0
    while kept < petals and tries < petals * 8:
        tries += 1
        ang = rng.uniform(0, 2 * math.pi)
        k = rng.uniform(0.96, 1.12)
        x, y = cx + math.cos(ang) * rx * k, cy + math.sin(ang) * ry * k
        if (x - 0.62 * size) ** 2 + (y + 0.28 * size) ** 2 < (0.36 * size) ** 2:
            continue                                   # not under the small stone
        kept += 1
        p = leaf(0.16, 0.1, fold=0.1, droop=0.0, widest=0.55, col=VD.petal, blunt=0.6, double=False)
        out.extend(p.rot(rng.uniform(-8, 8), 0, rng.uniform(0, 360)).move(x, y, 0.024).no_ao())
    a.add(out)


def vd_glowflowers(a, seed=0, count=3):
    """Glowing flowers: curled lime stalks, each ending in a leaf cup that
    holds a small amber light.  The brightest dressing on the field: use
    sparingly (accents, not carpets)."""
    rng = random.Random(seed)
    for i in range(count):
        ang = 2 * math.pi * i / count + rng.uniform(-0.4, 0.4)
        d = rng.uniform(0.15, 0.35)
        h = rng.uniform(0.75, 1.15)
        base = Vector((math.cos(ang) * d * 0.3, math.sin(ang) * d * 0.3, 0))
        tip = Vector((math.cos(ang) * d, math.sin(ang) * d, h))
        pts = [base, base + Vector((0, 0, h * 0.6)), tip + Vector((-math.cos(ang) * 0.12, 0, 0.1)), tip]
        a.add(vine(pts, 0.03, 0.018, n=3, col=VD.leaf_bright, samples=4))
        cup = lathe([(0.0, 0.0), (0.17, 0.16)], 4, VD.leaf, smooth=False, cap_bottom=False,
                    cap_top=False).double_sided(0.7)
        a.add(cup.rot(0, 0, 45 * i).move(tip.x, tip.y, tip.z - 0.02))
        a.add(sphere(0.1, 4, 3, smooth=False).glow().move(tip.x, tip.y, tip.z + 0.11))
    for ang in (40, 200):
        lf = leaf(0.36, 0.16, fold=0.3, droop=0.35, col=VD.leaf, col2=VD.moss)
        a.add(lf.rot(35, 0, 0).rot(0, 0, ang + seed * 30).move(0, 0, 0.03))


def vd_hanging_vines(a, seed=0):
    """A crooked bough arching from a stump to the ground, curtained with
    hanging vines and leaves; one small glowing pod.  Open, see-through."""
    rng = random.Random(seed)
    stump = lathe([(0.42, 0.0), (0.3, 0.3), (0.26, 0.9), (0.22, 1.1)], 6, VD.bark, smooth=False)
    stump.paint(lambda c, n, old: VD.bark_dark if n.z > 0.9 else None)
    a.add(stump)
    pts = [(0.0, 0, 0.8), (0.4, 0, 2.6), (1.6, 0.1, 3.1), (2.8, -0.1, 2.3), (3.2, 0.1, -0.1)]
    b = vine(pts, 0.22, 0.1, n=5, col=VD.bark, samples=9)
    b.paint(lambda c, n, old: VD.bark_light if n.z > 0.5 else None)
    a.add(b)
    curve = bezier(pts, 9)
    for i, j in enumerate((3, 4, 5, 6)):
        top = curve[j]
        L = rng.uniform(1.0, 1.9)
        sway = rng.uniform(-0.15, 0.15)
        hang = [top, top + Vector((sway, 0.05, -L * 0.5)), top + Vector((sway * 2, -0.05, -L))]
        a.add(vine(hang, 0.035, 0.02, n=3, col=VD.leaf, samples=3))
        for t in (0.55, 1.0):
            q = top + Vector((sway * 2 * t, 0, -L * t))
            lf = leaf(0.26, 0.13, fold=0.3, droop=0.5, col=VD.leaf_bright if t > 0.9 else VD.moss,
                      col2=VD.leaf)
            a.add(lf.rot(-60, 0, rng.uniform(0, 360)).move(q.x, q.y, q.z))
    q = curve[5]
    a.add(sap_pod(0.11, n=5, shell=False).move(q.x + 0.1, q.y, q.z - 0.6))
    a.add(tube([q + Vector((0.1, 0, 0)), q + Vector((0.1, 0, -0.6))], 0.018, n=3, col=VD.leaf,
               smooth=False, caps=False))


# ================================================================ neutral ===
def nt_rocks(a, size='small', seed=0):
    """Lichen-grey boulders in three sizes.  Small = one stone, medium = a
    stone and a pebble, large = a group of three."""
    rng = random.Random(seed)
    if size == 'small':
        a.add(rock(0.38, seed=seed, squash=(1.2, 1.0, 0.7), points=9).top(VD.rock, 0.9))
    elif size == 'medium':
        a.add(rock(0.75, seed=seed + 1, squash=(1.15, 1.0, 0.75), points=12))
        a.add(rock(0.3, seed=seed + 2, squash=(1, 1, 0.7), col=VD.rock_dark, points=8)
              .move(0.75, -0.35, 0))
    else:
        a.add(rock(1.35, seed=seed + 4, squash=(1.1, 0.95, 0.9), points=14))
        a.add(rock(0.8, seed=seed + 5, squash=(1, 1, 0.8), col=VD.rock_dark, points=11)
              .move(1.35, 0.6, 0))
        a.add(rock(0.45, seed=seed + 6, squash=(1, 1, 0.7), points=9).move(-1.2, -0.75, 0))
        a.add(foliage(0.35, seed=seed, squash=(1.5, 1.0, 0.3), sub=0, col=VD.moss_dark,
                      col_top=HM.foliage).move(0.1, 0.0, 1.05))


def nt_grass(a, seed=0, blades=5, h=0.42, cols=None):
    """Grass tuft: a fan of single-triangle blades (2 tris each with the back
    face).  Scatter by the hundred."""
    rng = random.Random(seed)
    cols = cols or (HM.foliage, HM.foliage_light)
    for i in range(blades):
        ang = 2 * math.pi * i / blades + rng.uniform(-0.3, 0.3)
        hh = h * rng.uniform(0.65, 1.0)
        out = rng.uniform(0.08, 0.2)
        # blade built in the XZ plane leaning towards +Y, then turned so +Y
        # points away from the tuft centre
        b = blade(hh, 0.09, (rng.uniform(-0.03, 0.03), out), col=cols[i % len(cols)])
        b.move(0, 0.04, 0).rot(0, 0, math.degrees(ang) - 90)
        a.add(b)


def nt_lane_stone(a, seed=0, pair=False):
    """Low half-sunk stone that marks the lane edge: wide and flat (under
    0.3 m) so it never hides a unit."""
    a.add(rock(0.55, seed=seed + 20, squash=(1.3, 0.9, 0.42), col=VD.rock_dark, points=13)
          .top(VD.rock, 0.85))
    if pair:
        a.add(rock(0.24, seed=seed + 21, squash=(1.2, 1, 0.55), col=VD.rock_dark, points=7)
              .move(0.6, 0.15, 0))
