"""Generic building states (artist C): construction sites, ruins and debris.

All sizes derive from the footprint `F` in metres = cells x cell size, the
cell size read from game/data/map.json (lib.env_kit.cell_m).  Scripts in
assets/buildings/ named construction_*, ruin_*, debris_* are thin wrappers.

Construction sites carry a `build` clip (not looping, 60 frames = 2.0 s).
The client never plays it: it sets the animation position to
`progress x 2.0 s` (progress 0..1 from the simulation) and pauses, so the
site assembles itself as the building is constructed.  Pieces grow from their
own base (each stage is a bone scaled 0.001 -> 1, staggered).  The rest pose
(no animation applied) is the finished site, which is what previews and
bounds use.

Team colour (kind 'building' needs a TeamColor material and the player must
be able to read whose site / ruin it is):
  * Highmark site: a team tarp over the plank stack (top view) and a pennant,
    both present at progress 0; a hanging banner on the scaffold later.
  * Verdant site: a closed team-colour bud around the glowing seed (top view),
    present at progress 0, opening as the site grows.
  * Ruins: burnt / wilted remains of the team roof or rosette, darkened
    (team value 0.5-0.6) so a ruin reads as dead but still owned.
"""
import math
import random

from mathutils import Vector

from . import palette as pal
from .palette import HM, VD, mix, scale as shade
from .geom import Part, box, lathe, prism, sphere, blob, hull, tube, extrude, loft, join, TEAM
from .shapes import (beam, leaf, thorn, vine, flower, pennant, banner, gable_roof, rock, foliage,
                     sap_pod)
from .rig import Rig
from .env_kit import cell_m, pebble

BUILD_LEN = 60          # frames of the scrubbed `build` clip (2.0 s at 30 fps)
GROW = 7                # frames one piece takes to grow in


def footprint(n):
    c = cell_m()
    return (n * c, n * c)


def _grow(clip, bone, start, length=GROW):
    clip.key(0, 'linear', **{bone + '_scale': (0.001,)})
    if start > 0:
        clip.key(start, 'linear', **{bone + '_scale': (0.001,)})
    clip.key(min(BUILD_LEN, start + length), 'out', **{bone + '_scale': (1.0,)})
    clip.key(BUILD_LEN, 'linear', **{bone + '_scale': (1.0,)})


def _notes(a, n, extra=None):
    a.notes = {
        'state': 'construction',
        'cells': n,
        'build_clip': 'build: do not play; set position = progress (0..1) x seconds, paused. '
                      'Rest pose = finished site.',
    }
    if extra:
        a.notes.update(extra)


# ============================================================ Highmark site ===
def construction_highmark(a, n):
    """Timber frame on a stone course, corner scaffold with a ladder, rafters
    going up, a tarp-covered plank stack (team colour) and a pennant."""
    F = footprint(n)[0]
    k = F / 5.0                                  # 1.0 for a 2x2 site at 2.5 m cells
    kh = k ** 0.55                               # heights grow slower than the footprint
    rng = random.Random(n)
    W, D = F * 0.62, F * 0.46
    cy = F * 0.12
    front, back = cy - D / 2, cy + D / 2
    base_h = 0.35
    Hf = 1.75 * kh                               # post height above the stone course
    top = base_h + Hf
    roof_h = 1.35 * kh
    t = 0.16 * kh

    rig = Rig()
    a.rig = rig
    clip = rig.clip('build', BUILD_LEN, loop=False)

    def bone(name, head, start, length=GROW):
        rig.bone(name, head, Vector(head) + Vector((0, 0, 0.3)), 'root')
        _grow(clip, name, start, length)
        return name

    # ---- always there: stone course, materials, team tarp, pennant -----------
    for (x, y, w, d) in ((0, front, W + 0.3, 0.34), (0, back, W + 0.3, 0.34),
                         (-W / 2, cy, 0.34, D), (W / 2, cy, 0.34, D)):
        a.add(box(w, d, base_h, col=HM.stone_dark).vary(0.06, int(x * 10 + y)).move(x, y, 0), 'root')
    a.add(box(W, D, 0.06, col=HM.wood_dark).move(0, cy, base_h - 0.04), 'root')   # floor boards
    px, py = -F * 0.30, -F * 0.36
    for i in range(4):
        a.add(box(1.5 * k, 0.24, 0.1, col=shade(HM.wood_light, rng.uniform(0.9, 1.05)))
              .rot(0, 0, rng.uniform(-4, 4)).move(px, py + (i % 2) * 0.27 - 0.13, (i // 2) * 0.1), 'root')
    tarp = box(1.45 * k, 0.72, 0.16, col=None, taper=(0.92, 0.85)).team(1.0)
    tarp.paint(lambda c, nrm, old: (0.82, 0.82, 0.82) if abs(nrm.z) < 0.5 else None)
    a.add(tarp.move(px + 0.08 * k, py, 0.2), 'root')
    for i in range(3):
        a.add(box(0.5, 0.4, 0.3, col=HM.stone_light if i != 1 else HM.stone)
              .rot(0, 0, rng.uniform(-10, 10))
              .move(F * 0.3 + (i % 2) * 0.45, -F * 0.37 + (i // 2) * 0.1, (i // 2) * 0.3), 'root')
    pole_x, pole_y = F / 2 - 0.25, -F / 2 + 0.25
    a.add(prism(5, 0.05, 2.7 * kh, col=HM.wood_light).move(pole_x, pole_y, 0), 'root')
    a.add(pennant(0.8, 0.42).rot(0, 0, 180).move(pole_x, pole_y, 2.7 * kh - 0.3), 'root')

    # ---- corner posts, each grows up from its foot -------------------------------
    corners = [(-W / 2, front), (W / 2, front), (W / 2, back), (-W / 2, back)]
    for i, (x, y) in enumerate(corners):
        b = bone('post_%d' % i, (x, y, base_h), i * 3)
        a.add(box(t, t, Hf, col=HM.wood).move(x, y, base_h), b)
    for side, y, s0 in (('f', front, 12), ('b', back, 15)):
        b = bone('posts_%s' % side, (0, y, base_h), s0)
        for x in (-W / 6, W / 6):
            a.add(box(t * 0.85, t * 0.85, Hf, col=HM.wood).move(x, y, base_h), b)
    # ---- wall plates + mid rails + braces: each side grows from one end ----------
    for i, (p0, p1) in enumerate(zip(corners, corners[1:] + corners[:1])):
        b = bone('plate_%d' % i, (p0[0], p0[1], top), 18 + i * 3)
        a.add(beam((p0[0], p0[1], top - t / 2), (p1[0], p1[1], top - t / 2), t=t, col=HM.wood), b)
        a.add(beam((p0[0], p0[1], base_h + Hf * 0.5), (p1[0], p1[1], base_h + Hf * 0.5), t=t * 0.7,
                   col=HM.wood_light), b)
        if i % 2 == 0:              # long sides get a diagonal brace
            m = Vector(p0) + (Vector(p1) - Vector(p0)) * 0.28
            a.add(beam((p0[0], p0[1], base_h + 0.1), (m.x, m.y, top - t), t=t * 0.6, col=HM.wood), b)
    # ---- scaffold on the front-left corner, ladder, team banner ----------------
    sx0, sx1 = -W / 2 - 0.15, -W / 2 + 1.3 * k
    sy = front - 0.55
    b = bone('scaffold', (sx0, sy, 0), 26, 9)
    for x in (sx0, sx1):
        a.add(prism(5, 0.055, top + 0.7, col=HM.wood_light).move(x, sy, 0), b)
        a.add(prism(5, 0.055, top + 0.4, col=HM.wood_light).move(x, sy + 0.45, 0), b)
    for z in (base_h + Hf * 0.5, top - 0.05):
        a.add(box(sx1 - sx0 + 0.2, 0.55, 0.06, col=HM.wood_light).move((sx0 + sx1) / 2, sy + 0.22, z), b)
        a.add(box(sx1 - sx0 + 0.1, 0.05, 0.05, col=HM.wood).move((sx0 + sx1) / 2, sy - 0.03, z + 0.5), b)
    a.add(beam((sx0, sy, 0.2), (sx1, sy, top - 0.1), t=0.06, col=HM.wood), b)
    a.add(banner(0.62 * k, 0.8 * kh, fork=0.18, thick=0.03, value=0.92)
          .move((sx0 + sx1) / 2, sy - 0.07, top + 0.42), b)
    ladder_x = sx1 + 0.35
    lb = [Vector((ladder_x - 0.2, sy - 0.55, 0)), Vector((ladder_x + 0.2, sy - 0.55, 0))]
    for p in lb:
        a.add(beam(p, p + Vector((0, 0.5, top - 0.05)), t=0.06, col=HM.wood_light), b)
    for r in range(4):
        f = (r + 0.6) / 4.5
        a.add(box(0.44, 0.05, 0.05, col=HM.wood_light).move(ladder_x, sy - 0.55 + 0.5 * f,
                                                            (top - 0.05) * f), b)
    # ---- rafters (pairs across the depth) and the ridge --------------------------
    xs = [-W / 2 + 0.1, 0.0, W / 2 - 0.1] if n < 4 else [-W / 2 + 0.1, -W / 6, W / 6, W / 2 - 0.1]
    for i, x in enumerate(xs):
        b = bone('rafter_%d' % i, (x, cy, top), 36 + i * 4)
        ridge = Vector((x, cy, top + roof_h))
        a.add(beam((x, front - 0.15, top - 0.1), ridge, t=t * 0.8, col=HM.wood), b)
        a.add(beam((x, back + 0.15, top - 0.1), ridge, t=t * 0.8, col=HM.wood), b)
        a.add(beam((x, front + D * 0.25, top + roof_h * 0.45), (x, back - D * 0.25, top + roof_h * 0.45),
                   t=t * 0.6, col=HM.wood_light), b)
    b = bone('ridge', (xs[0], cy, top + roof_h), 52)
    a.add(beam((xs[0] - 0.2, cy, top + roof_h + 0.05), (xs[-1] + 0.2, cy, top + roof_h + 0.05),
               t=t * 0.9, col=HM.wood_dark), b)
    # a few roof battens on the front slope - the last thing to appear
    for j, f in enumerate((0.35, 0.7)):
        z = top - 0.05 + roof_h * f
        y = front - 0.1 + (cy - front) * f
        a.add(beam((xs[0] - 0.1, y - 0.08, z + 0.1), (xs[-1] + 0.1, y - 0.08, z + 0.1), t=0.08,
                   col=HM.wood_light), b)

    a.point('spawn', (0, -F / 2 + 0.3, 0))
    a.point('overhead', (0, cy, top + roof_h + 0.8))
    _notes(a, n, {'race': 'highmark'})


# ============================================================= Verdant site ===
def construction_verdant(a, n):
    """A mound of dark soil with a glowing seed, held in a closed team-colour
    bud, and curling lime tendrils sprouting out of the mound."""
    F = footprint(n)[0]
    k = F / 5.0
    kh = k ** 0.6
    rng = random.Random(10 + n)
    R = F * 0.33

    rig = Rig()
    a.rig = rig
    clip = rig.clip('build', BUILD_LEN, loop=False)

    def bone(name, head, start, length=GROW):
        rig.bone(name, head, Vector(head) + Vector((0, 0, 0.3)), 'root')
        _grow(clip, name, start, length)
        return name

    # ---- mound + stones (always) ---------------------------------------------
    mound = blob(R, 2, 0.12, n, (1.15, 1.0, 0.36), VD.bark_dark)
    mound.paint(lambda c, nrm, old: VD.bark if nrm.z > 0.55 else None)
    mound.deform(lambda v: Vector((v.x, v.y, max(0.0, v.z))))   # rigged: no automatic clamp
    a.add(mound.vary(0.06, n), 'root')
    for i in range(5 + n):
        ang = i * 2 * math.pi / (5 + n) + rng.uniform(-0.2, 0.2)
        r = R * rng.uniform(1.05, 1.25)
        a.add(pebble(rng.uniform(0.18, 0.3) * kh, n * 10 + i, VD.rock_dark if i % 2 else VD.rock)
              .move(math.cos(ang) * r * 1.1, math.sin(ang) * r, 0), 'root')
    top = R * 0.36 * 0.95
    # ---- the seed, in a cracked shell ------------------------------------------
    seed_r = 0.34 * kh
    a.add(sphere(seed_r, 7, 5, smooth=True, squash=(1.0, 1.0, 1.25)).glow()
          .move(0, 0, top + seed_r * 0.9), 'root')
    # broken husk collar around the seed's foot
    husk = lathe([(seed_r * 1.25, 0.0), (seed_r * 1.05, seed_r * 0.55)], 7, VD.bark_light,
                 smooth=False, cap_bottom=False, cap_top=False).double_sided(0.55)
    a.add(husk.move(0, 0, top - 0.02), 'root')
    # ---- team bud: five petal bones, closed around the seed at progress 0,
    # leaning open as the site grows.  Rest pose = open (finished site).
    from mathutils import Matrix
    petals = 5
    open_cup, closing = 42.0, 36.0
    for i in range(petals):
        phi = 360.0 * i / petals + 17.0
        pr = math.radians(phi)
        base = Vector((math.cos(pr) * seed_r * 0.55, math.sin(pr) * seed_r * 0.55, top))
        bn = 'petal_%d' % i
        rig.bone(bn, base, base + Vector((0, 0, 0.3)), 'root')
        # tilt about the petal's own tangent axis: + = towards the seed
        axis = Vector((-math.sin(pr), math.cos(pr), 0.0))
        e = Matrix.Rotation(math.radians(-closing), 3, axis).to_euler('XYZ')
        clip.key(0, 'linear', **{bn: tuple(math.degrees(x) for x in e)})
        clip.key(BUILD_LEN, 'smooth', **{bn: (0.0, 0.0, 0.0)})
        pt = leaf(1.05 * kh, 0.62 * kh, fold=0.22, droop=0.05, widest=0.6, blunt=0.7)
        pt.team(1.0 if i % 2 == 0 else 0.85)
        pt.rot(open_cup, 0, 0).rot(0, 0, phi - 90).move(base.x, base.y, base.z)
        a.add(pt, bn)
    # ---- tendrils curling out of the mound ---------------------------------------
    count = 4 + 2 * n
    for i in range(count):
        ang = i * 2 * math.pi / count + rng.uniform(-0.25, 0.25)
        d0 = R * rng.uniform(0.45, 0.8)
        base = Vector((math.cos(ang) * d0 * 1.15, math.sin(ang) * d0, top * 0.6))
        out = Vector((math.cos(ang), math.sin(ang), 0))
        side = Vector((-out.y, out.x, 0)) * (1 if i % 2 else -1)
        h = rng.uniform(0.9, 1.8) * kh
        L = rng.uniform(0.6, 1.1) * kh
        pts = [base, base + out * L * 0.3 + Vector((0, 0, h * 0.6)),
               base + out * L + side * 0.3 + Vector((0, 0, h)),
               base + out * L * 1.25 + side * 0.55 + Vector((0, 0, h * 0.8)),
               base + out * L * 1.0 + side * 0.5 + Vector((0, 0, h * 0.62))]
        bn = bone('tendril_%d' % i, base, 6 + int(i * 44 / count), 10)
        a.add(vine(pts, 0.07 * kh, 0.025 * kh, n=4, col=VD.leaf_bright if i % 3 else VD.bark_light,
                   samples=6), bn)
        tip = pts[1] + (pts[2] - pts[1]) * 0.4
        lf = leaf(0.36 * kh, 0.18 * kh, fold=0.3, droop=0.3, col=VD.leaf_bright, col2=VD.moss)
        a.add(lf.rot(30, 0, math.degrees(ang) - 90).move(tip.x, tip.y, tip.z), bn)
        if i % 3 == 0:
            a.add(thorn(0.2 * kh, 0.04 * kh, bend=0.3).rot(60, 0, math.degrees(ang) + 90)
                  .move(pts[1].x, pts[1].y, pts[1].z), bn)
    # ---- saplings at two corners on larger sites ---------------------------------
    if n >= 3:
        for j, (x, y) in enumerate(((-F * 0.36, F * 0.3), (F * 0.34, -F * 0.32))):
            bn = bone('sapling_%d' % j, (x, y, 0), 40 + j * 6, 10)
            a.add(vine([(x, y, 0), (x + 0.1, y, 0.7 * kh), (x - 0.15, y + 0.05, 1.3 * kh)],
                       0.07 * kh, 0.03 * kh, n=4, col=VD.bark, samples=4), bn)
            for ang in (0, 140, 250):
                lf = leaf(0.4 * kh, 0.2 * kh, fold=0.3, droop=0.25, col=VD.leaf_bright, col2=VD.moss)
                a.add(lf.rot(35, 0, ang).move(x - 0.15, y + 0.05, 1.25 * kh), bn)
    a.point('spawn', (0, -F / 2 + 0.3, 0))
    a.point('overhead', (0, 0, top + 1.9 * kh))
    _notes(a, n, {'race': 'verdant'})


# ============================================================ Highmark ruin ===
def ruin_highmark(a, n):
    """What is left of a Highmark building: a broken stone foot, rubble,
    charred beams, and a fallen slab of the burnt team roof (team value 0.5)
    lying across the rubble - the owner still reads from the top."""
    F = footprint(n)[0]
    k = F / 5.0
    rng = random.Random(30 + n)
    W, D = F * 0.66, F * 0.5
    cy = F * 0.08
    # broken foot walls: short pieces of random height along the perimeter
    for side in range(4):
        horiz = side % 2 == 0
        L = W if horiz else D
        segs = max(4, round(L / 0.55))
        for j in range(segs):
            if rng.random() < 0.3:
                continue                    # a gap
            f = (j + 0.5) / segs
            h = rng.uniform(0.15, 0.7) * (1.0 if side != 0 else 0.55)   # front kept low
            w = L / segs * rng.uniform(0.8, 1.0)
            col = HM.stone if rng.random() < 0.6 else HM.stone_dark
            if horiz:
                x, y = -L / 2 + L * f, cy + (-D / 2 if side == 0 else D / 2)
                p = box(w, 0.4, h, col=col, taper=(0.9, 0.85))
            else:
                x, y = (-W / 2 if side == 1 else W / 2), cy - L / 2 + L * f
                p = box(0.4, w, h, col=col, taper=(0.85, 0.9))
            p.paint(lambda c, nrm, old: shade(HM.stone_light, 0.85) if nrm.z > 0.9 and h > 0.4 else None)
            a.add(p.vary(0.07, side * 10 + j).rot(0, rng.uniform(-3, 3), 0).move(x, y, 0))
    # rubble heaps inside (stone + pale plaster chunks)
    for h in range(2 + n):
        hx = rng.uniform(-W * 0.32, W * 0.32)
        hy = cy + rng.uniform(-D * 0.3, D * 0.3)
        a.add(blob(0.75 * k ** 0.7, 1, 0.3, h, (1.2, 1.0, 0.42), HM.stone_dark).vary(0.1, h)
              .move(hx, hy, 0.0))
        for i in range(4):
            c = [HM.stone, HM.stone_light, HM.plaster, HM.stone][i]
            a.add(pebble(rng.uniform(0.18, 0.32), 100 * n + 10 * h + i, c, squash=(1.2, 1.0, 0.75),
                         points=7).move(hx + rng.uniform(-0.7, 0.7), hy + rng.uniform(-0.6, 0.6),
                                        rng.uniform(0.0, 0.18)))
    # the fallen roof slab: two courses of burnt team shingles, tilted
    # two broken pieces, burnt dark (team value 0.45) with a charred edge
    for j, (dx, dy, rz, tilt) in enumerate(((0.12, 0.15, -12, (-10, 14)), (-0.22, -0.1, 25, (12, -8)))):
        slab = gable_roof(W * (0.42 - 0.12 * j), 1.3 * k ** 0.7, 0.45, overhang=0.1, thick=0.12,
                          rows=2, team=True)
        slab.cut(lambda c, nrm: c.y > 0.02)        # keep one slope only
        for fa in slab.fa:
            if fa[1] == TEAM:
                fa[0] = tuple(v * 0.45 for v in fa[0])
        slab.rot(0, 0, rz).rot(tilt[0], tilt[1], 0).move(W * dx, cy + D * dy, 0.35 - 0.1 * j)
        a.add(slab)
    # charred beams, leaning
    for i in range(2 + n):
        x = rng.uniform(-W * 0.45, W * 0.45)
        y = cy + rng.uniform(-D * 0.45, D * 0.45)
        ang = rng.uniform(0, 2 * math.pi)
        L = rng.uniform(1.4, 2.3) * k ** 0.6
        p0 = Vector((x, y, 0.0))
        p1 = p0 + Vector((math.cos(ang) * L * 0.8, math.sin(ang) * L * 0.5, L * rng.uniform(0.2, 0.5)))
        p1.x = max(-F / 2 + 0.2, min(F / 2 - 0.2, p1.x))
        p1.y = max(-F / 2 + 0.2, min(F / 2 - 0.2, p1.y))
        bm = beam(p0, p1, t=0.17, col=HM.wood_dark)
        bm.paint(lambda c, nrm, old: HM.night if c.z > p1.z * 0.7 else None)
        a.add(bm)
    # one corner post still standing, snapped at the top
    px, py = -W / 2, cy + D / 2
    a.add(box(0.2, 0.2, 1.7 * k ** 0.5, col=HM.wood_dark).move(px, py, 0.0))
    a.add(box(0.2, 0.2, 0.2, col=HM.night).rot(30, 0, 0).move(px, py, 1.7 * k ** 0.5 - 0.06))
    a.point('overhead', (0, cy, 2.2))
    a.notes = {'state': 'ruin', 'race': 'highmark', 'cells': n}


# ============================================================= Verdant ruin ===
def ruin_verdant(a, n):
    """Withered husk: a split, hollow trunk stump with bone-pale splinters,
    splintered roots lying flat, a wilted team rosette on the ground and a
    dead (non-glowing) sap pod.  No glow anywhere: the life has gone out."""
    F = footprint(n)[0]
    k = F / 5.0
    kh = k ** 0.6
    rng = random.Random(40 + n)
    # split stump: separate staves broken at different heights, a gap at the front
    N = 9
    R_out, R_in = 0.95 * kh, 0.68 * kh
    step = 2 * math.pi / N
    for j in range(N):
        a0, a1 = j * step + 0.2, (j + 1) * step + 0.2
        am = (a0 + a1) / 2
        if -2.2 < math.atan2(math.sin(am), math.cos(am)) < -1.2:
            continue                                         # the split, facing the camera
        h = (rng.uniform(0.6, 1.9) + 0.6 * (0.5 + 0.5 * math.sin(am))) * kh
        rings = []
        for z, s in ((0.0, 1.12), (h, 0.9)):
            rings.append([Vector((math.cos(a0) * R_out * s, math.sin(a0) * R_out * s, z)),
                          Vector((math.cos(a1) * R_out * s, math.sin(a1) * R_out * s, z)),
                          Vector((math.cos(a1) * R_in * s, math.sin(a1) * R_in * s, z)),
                          Vector((math.cos(a0) * R_in * s, math.sin(a0) * R_in * s, z))])
        stave = loft(rings, cap_start=False, cap_end=True, col=VD.bark_dark)
        stave.paint(lambda c, nrm, old: VD.thorn if nrm.z > 0.9 else
                    (VD.bark if (nrm.x * c.x + nrm.y * c.y) > 0 and c.z > h * 0.5 else None))
        a.add(stave)
        if j % 2 == 0:
            sp = thorn(0.45 * kh, 0.07 * kh, n=3, bend=-0.1, col=VD.thorn)
            a.add(sp.rot(rng.uniform(-12, 12), rng.uniform(-12, 12), 0)
                  .move(math.cos(am) * (R_out + R_in) / 2 * 0.9, math.sin(am) * (R_out + R_in) / 2 * 0.9,
                        h - 0.05))
    a.add(prism(8, R_in * 1.02, 0.05, col=VD.bark_dark).move(0, 0, 0.0))
    # splintered roots radiating out, lying low; broken tips are pale
    count = 4 + n
    for i in range(count):
        ang = i * 2 * math.pi / count + rng.uniform(-0.3, 0.3)
        out = Vector((math.cos(ang), math.sin(ang), 0))
        L = (F / 2 - R_out * 0.7 - 0.4) * rng.uniform(0.7, 1.0)
        p0 = out * R_out * 0.7 + Vector((0, 0, 0.35 * kh))
        pts = [p0, p0 + out * L * 0.45 + Vector((0, 0, 0.25 * kh)), p0 + out * L + Vector((0, 0, -0.15))]
        a.add(vine(pts, 0.2 * kh, 0.09 * kh, n=5, col=VD.bark, samples=5))
        tip = pts[-1]
        a.add(thorn(0.3 * kh, 0.08 * kh, n=3, bend=0.0, col=VD.thorn)
              .rot(0, 90, 0).rot(0, 0, math.degrees(ang)).move(tip.x - out.x * 0.1, tip.y - out.y * 0.1,
                                                               max(0.06, tip.z)))
    # wilted team rosette lying on the ground in front of the stump
    rose = flower(0.85 * kh, petals=6, cup=-8.0, core_r=0.12, seed=n, team=True, glow_core=False,
                  droop=0.45)
    for fa in rose.fa:
        if fa[1] == TEAM:
            fa[0] = tuple(v * 0.6 for v in fa[0])
        else:
            fa[0] = VD.sap_deep
    a.add(rose.rot(-14, 6, 20).move(F * 0.18, -F * 0.24, 0.12))
    # a second one on larger sizes
    if n >= 3:
        r2 = flower(0.7 * kh, petals=5, cup=-5.0, core_r=0.1, seed=n + 3, team=True, glow_core=False,
                    droop=0.5)
        for fa in r2.fa:
            fa[0] = tuple(v * 0.55 for v in fa[0]) if fa[1] == TEAM else VD.sap_deep
        a.add(r2.rot(10, -8, 0).move(-F * 0.28, F * 0.22, 0.1))
    # dead sap pod (no glow) and dry leaves
    pod = sap_pod(0.24 * kh, n=6, shell=True)
    for fa in pod.fa:
        fa[1] = 'Palette'
        fa[4] = True
        fa[0] = VD.sap_deep if fa[0] == VD.sap else fa[0]
    a.add(pod.rot(80, 0, 30).move(-F * 0.22, -F * 0.22, 0.22 * kh))
    for i in range(5 + 2 * n):
        ang = rng.uniform(0, 2 * math.pi)
        r = F * rng.uniform(0.2, 0.36)
        lf = leaf(0.32, 0.16, fold=0.2, droop=-0.1, col=VD.bark_light, col2=shade(VD.bark_light, 0.8))
        a.add(lf.rot(rng.uniform(-10, 10), 0, rng.uniform(0, 360))
              .move(math.cos(ang) * r, math.sin(ang) * r * 0.9, 0.02))
    a.point('overhead', (0, 0, 2.6 * kh))
    a.notes = {'state': 'ruin', 'race': 'verdant', 'cells': n}


# ================================================================== debris ===
def debris_stone(a):
    rng = random.Random(5)
    pts = [Vector((rng.uniform(-1, 1) * 0.24, rng.uniform(-1, 1) * 0.18, rng.uniform(-1, 1) * 0.15))
           for _ in range(9)]
    p = hull(pts, HM.stone).vary(0.08, 1)
    p.paint(lambda c, n, old: HM.stone_light if n.z > 0.6 else None)
    lo, hi = p.bounds()
    a.add(p.move(*(-(lo + hi) / 2)))


def debris_plank(a):
    o = [(-0.45, -0.045), (0.34, -0.045), (0.45, -0.01), (0.37, 0.0), (0.43, 0.045), (-0.45, 0.045)]
    p = extrude(o, 0.18, HM.wood_light)
    p.paint(lambda c, n, old: HM.wood if abs(n.y) < 0.5 and abs(n.z) < 0.5 else None)
    a.add(p.rot(90, 0, 0))
    a.add(box(0.05, 0.19, 0.095, col=HM.night, center=True).move(-0.2, 0, 0).no_ao())


def debris_shingle(a):
    s = box(0.5, 0.32, 0.07, col=None, center=True).team(1.0)
    s.paint(lambda c, n, old: (0.82, 0.82, 0.82) if abs(n.z) < 0.5 else None)
    a.add(s.rot(0, 0, 0))
    a.add(box(0.5, 0.06, 0.08, col=HM.wood_dark, center=True).move(0, 0.16, -0.02))


def debris_bark(a):
    o = [(-0.3, -0.12), (0.22, -0.14), (0.32, -0.02), (0.25, 0.1), (0.3, 0.16), (-0.25, 0.12)]
    p = extrude(o, 0.06, VD.bark)
    p.paint(lambda c, n, old: VD.bark_light if n.y > 0.5 else None)
    p.deform(lambda v: Vector((v.x, v.y - 0.6 * v.z * v.z, v.z)))       # curl
    a.add(p.rot(90, 0, 0))
    a.add(thorn(0.16, 0.035, n=3, bend=0.2).rot(0, 0, 0).move(0.05, 0, 0.0))


def debris_petal(a):
    p = leaf(0.42, 0.28, fold=0.25, droop=0.25, widest=0.6, blunt=0.7).team(0.9)
    lo, hi = p.bounds()
    a.add(p.move(*(-(lo + hi) / 2)))
