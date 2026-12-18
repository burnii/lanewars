"""Kit pieces built from the primitives in geom.py.

Everything returns a Part at a documented origin so it can be moved, rotated
and bound to a bone.  Coordinates: +Z up, front = -Y, left = +X.
"""
import math
import random

from mathutils import Vector

from . import palette as pal
from .geom import (Part, box, ering, loft, lathe, prism, sphere, ico, blob, hull, tube, extrude,
                   bezier, join, PALETTE, TEAM, GLOW)
from .palette import HM, VD


# ============================================================== characters ==
def limb(p0, p1, p2, r0, r1, r2, bone_a, bone_b, n=6, col=None, bulge=1.12, flat_y=1.0):
    """Skinned two-segment limb (arm or leg): a tube shoulder -> joint -> wrist.
    The joint ring is weighted half/half and slightly fat, so it keeps its
    volume when it bends."""
    p0, p1, p2 = Vector(p0), Vector(p1), Vector(p2)
    e = 0.22
    a = p1 + (p0 - p1) * e
    b = p1 + (p2 - p1) * e
    t = tube([p0, a, p1, b, p2], [r0, (r0 + r1) / 2 * 1.02, r1 * bulge, (r1 + r2) / 2 * 1.02, r2],
             n=n, col=col, smooth=True, sharp=65.0, flat_y=flat_y)
    w = [{bone_a: 1.0}, {bone_a: 0.85, bone_b: 0.15}, {bone_a: 0.5, bone_b: 0.5},
         {bone_a: 0.15, bone_b: 0.85}, {bone_b: 1.0}]
    t.weights = [dict(w[i // n]) for i in range(len(t.verts))]
    return t


def torso(rings, n=8, col=None, power=3.0, split_z=None, bone_lo='hips', bone_hi='chest',
          blend=0.06, start=None):
    """Lofted body.  rings: [(z, rx, ry), ...] or (z, rx, ry, y_offset).
    Vertices below split_z follow bone_lo, above bone_hi (soft blend)."""
    st = math.pi / n if start is None else start
    rs = []
    for r in rings:
        z, rx, ry = r[0], r[1], r[2]
        cy = r[3] if len(r) > 3 else 0.0
        rs.append(ering(n, rx, ry, z, cy=cy, power=power, start=st))
    p = loft(rs, True, True, col, smooth=True, sharp=50.0)
    if split_z is not None:
        p.weight_z(bone_lo, bone_hi, split_z - blend, split_z + blend)
    return p


def head_ball(r, col=None, seg=8, rings=6, squash=(1.0, 0.95, 0.95)):
    """Head centred on the origin (move it to the head centre)."""
    return sphere(r, seg, rings, col or HM.skin, smooth=True, sharp=70.0, squash=squash)


def eyes(r_head, spread=0.36, height=0.02, size=0.06, col=None, squash_y=0.95, glow=False):
    """Two dark facets sitting on a head of radius r_head, looking -Y."""
    out = Part()
    for sg in (-1, 1):
        x = sg * spread * r_head
        z = height
        y = -math.sqrt(max(1e-6, r_head * r_head - x * x - z * z)) * squash_y - 0.004
        e = box(size * 0.75, 0.02, size, bevel=0.0, col=col or HM.night, center=True)
        e.rot(0, 0, -sg * math.degrees(math.asin(min(0.9, abs(x) / r_head))) * 0.8)
        e.move(x, y, z)
        if glow:
            e.glow()
        else:
            e.no_ao()
        out.extend(e)
    return out


def mitten(r=0.085, col=None):
    """Chunky fist, centred on the origin."""
    return sphere(r, 6, 4, col or HM.skin, smooth=True, sharp=70.0, squash=(0.9, 1.0, 1.05))


def boot(length=0.27, width=0.15, height=0.12, col=None):
    """Foot with the ankle above the origin, toe towards -Y, sole on z=0."""
    b = box(width, length, height, bevel=0.03, col=col or HM.wood_dark, taper=(0.85, 0.72))
    b.move(0, -length * 0.22, 0)
    return b


# ================================================================ Highmark ==
def kettle_helm(r=0.27, brim=0.12, n=10, col=None, painted=True):
    """Brimmed infantry helmet.  Origin = centre of the head it sits on.
    painted=True: the dome is team colour (the read from the game camera),
    the brim and the crown knob stay steel."""
    col = col or HM.steel
    prof = [(r + brim, 0.035), (r + brim * 0.92, 0.075), (r * 1.03, 0.105), (r * 1.0, 0.20),
            (r * 0.74, 0.31), (r * 0.32, 0.375), (0.0, 0.385)]
    p = lathe(prof, n, col, smooth=True, sharp=38.0, cap_bottom=True)
    # dark underside of the brim reads as a shadow line over the face
    p.paint(lambda c, nrm, old: HM.steel_dark if nrm.z < -0.5 else None)
    if painted:
        for a, c in zip(p.fa, p.face_centers()):
            if 0.10 < c.z < 0.36:
                a[0] = (1.0, 1.0, 1.0)
                a[1] = TEAM
        knob = lathe([(0.075, 0.0), (0.05, 0.05), (0.0, 0.07)], 6, col, smooth=False)
        p.extend(knob.move(0, 0, 0.355))
    return p


def heater_shield(w=0.56, h=0.72, depth=0.05, curve=0.07, rim=0.035):
    """Team-colour heater shield facing -Y, centred on the origin."""
    def outline(sw, sh):
        return [(-sw / 2, sh * 0.5), (sw / 2, sh * 0.5), (sw / 2, sh * 0.02),
                (sw * 0.30, -sh * 0.30), (0.0, -sh * 0.5), (-sw * 0.30, -sh * 0.30),
                (-sw / 2, sh * 0.02)]
    back = extrude(outline(w, h), depth, HM.steel_dark)
    face = extrude(outline(w - rim * 2, h - rim * 2), depth, None).team()
    face.move(0, -0.018, 0.004)
    stripe = box(w - rim * 2.4, depth, h * 0.13, col=None, center=True).team(0.72)
    stripe.move(0, -0.026, h * 0.30)
    boss = lathe([(0.085, 0.0), (0.06, 0.045), (0.0, 0.065)], 6, HM.gold, smooth=False)
    boss.rot(90, 0, 0).move(0, -depth / 2 - 0.018, h * 0.05)
    s = join(back, face, stripe, boss)
    s.deform(lambda v: Vector((v.x, v.y + curve * (2 * v.x / w) ** 2, v.z)))
    return s


def round_shield(r=0.34, depth=0.05, n=8):
    rim = prism(n, r, depth, col=HM.wood).rot(90, 0, 0).move(0, depth / 2, 0)
    face = prism(n, r * 0.86, depth, col=None).team().rot(90, 0, 0).move(0, depth / 2 - 0.02, 0)
    boss = lathe([(0.09, 0.0), (0.06, 0.05), (0.0, 0.07)], 6, HM.gold).rot(90, 0, 0)
    boss.move(0, -depth / 2 - 0.02, 0)
    return join(rim, face, boss)


def spear(length=2.0, shaft_r=0.028, head=0.34, head_w=0.11):
    """Vertical spear, butt at the origin, tip up."""
    sh = prism(5, shaft_r, length - head * 0.8, col=HM.wood_light, smooth=True)
    tip = lathe([(shaft_r * 1.5, 0.0), (head_w / 2, head * 0.28), (0.0, head)], 4, HM.steel,
                smooth=False)
    tip.scale(1.0, 0.45, 1.0).move(0, 0, length - head)
    collar = prism(5, shaft_r * 1.7, 0.05, col=HM.gold).move(0, 0, length - head - 0.04)
    return join(sh, tip, collar)


def sword(length=0.85, blade_w=0.085, col=None):
    """Sword pointing +Z, grip centred on the origin."""
    blade = extrude([(-blade_w / 2, 0.09), (blade_w / 2, 0.09), (blade_w / 2, length - 0.12),
                     (0, length), (-blade_w / 2, length - 0.12)], 0.022, col or HM.steel)
    guard = box(0.24, 0.05, 0.045, bevel=0.012, col=HM.gold, center=True).move(0, 0, 0.085)
    grip = prism(5, 0.022, 0.15, col=HM.leather).move(0, 0, -0.075)
    pommel = sphere(0.035, 5, 3, HM.gold).move(0, 0, -0.09)
    return join(blade, guard, grip, pommel)


def longbow(height=1.5, depth=0.22, r=0.024, n=4):
    """Bow standing on Z, grip at the origin, belly towards -Y (the target),
    string plane at y = +depth*0.55.  Returns (bow part, upper tip, lower tip,
    nock point)."""
    h = height / 2
    pts = bezier([(0, depth * 0.55, -h), (0, -depth * 0.25, -h * 0.55), (0, -depth * 0.45, 0),
                  (0, -depth * 0.25, h * 0.55), (0, depth * 0.55, h)], 8)
    rad = [r * (0.55 + 0.75 * (1 - abs(i - 4) / 4.0)) for i in range(9)]
    bow = tube(pts, rad, n=n, col=HM.wood_light, smooth=True, sharp=50, flat_y=1.0)
    bow.paint(lambda c, nrm, old: HM.gold if abs(c.z) > h * 0.86 else None)
    grip = prism(6, r * 1.5, 0.18, col=HM.leather, smooth=True).move(0, -depth * 0.40, -0.09)
    return (join(bow, grip), Vector((0, depth * 0.55, h)), Vector((0, depth * 0.55, -h)),
            Vector((0, depth * 0.55, 0)))


def bowstring(tip_hi, tip_lo, nock, bone_bow, bone_string, r=0.009, col=None):
    """Two thin prisms from the bow tips to the nock; the nock vertices follow
    `bone_string` so translating that bone draws the bow."""
    out = Part()
    for tip in (tip_hi, tip_lo):
        t = tube([tip, nock], r, n=3, col=col or HM.cloth, smooth=False, caps=False)
        t.weights = [{bone_bow: 1.0}] * 3 + [{bone_string: 1.0}] * 3
        t.no_ao()
        out.extend(t)
    return out


def arrow(length=0.8, r=0.014, head=0.11, fletch=0.16, fletch_w=0.055, shaft_n=4):
    """Arrow pointing -Y (forward), centred on the origin."""
    half = length / 2
    shaft = prism(shaft_n, r, length - head * 0.6, col=HM.wood_light).rot(90, 0, 0)
    shaft.move(0, half, 0)
    tip = lathe([(r * 2.6, 0.0), (0.0, head)], 4, HM.steel).rot(90, 0, 0)
    tip.move(0, -half + head, 0)
    fl = Part()
    for k in range(3):
        f = extrude([(0.0, 0.0), (fletch_w, 0.02), (fletch_w, fletch * 0.75), (0.0, fletch)],
                    0.008, HM.cloth)
        # outline is (x, z): stand it on the shaft, running along +Y
        f.rot(-90, 0, 0).move(r * 0.6, half - fletch - 0.02, 0)
        f.rot(0, 90 + k * 120, 0)
        fl.extend(f)
    return join(shaft, tip, fl)


def quiver(length=0.5, r=0.075):
    """Quiver with arrows, origin at its centre, opening up."""
    q = lathe([(r * 0.7, -length / 2), (r, length / 2)], 6, HM.leather, smooth=True)
    band = prism(6, r * 1.08, 0.04, col=HM.gold_dark).move(0, 0, length / 2 - 0.05)
    out = join(q, band)
    for k, (dx, dy) in enumerate(((0.025, 0.0), (-0.02, 0.02), (-0.01, -0.03))):
        sh = prism(3, 0.012, 0.16, col=HM.wood_light).move(dx, dy, length / 2 - 0.02)
        fe = box(0.05, 0.05, 0.11, col=HM.cloth).rot(0, 0, 45 * k).move(dx, dy, length / 2 + 0.10)
        out.extend(sh).extend(fe)
    return out


def banner(w=0.6, h=1.1, fork=0.22, thick=0.03, value=1.0):
    """Hanging team banner: top edge centred on the origin, hangs down -Z,
    faces -Y."""
    o = [(-w / 2, 0), (w / 2, 0), (w / 2, -h), (0, -h + fork), (-w / 2, -h)]
    return extrude(o, thick, None).team(value)


def pennant(length=0.9, h=0.45, thick=0.025):
    """Triangular flag: hoist on the Z axis at the origin, flies towards +X."""
    o = [(0, h / 2), (length, 0.0), (0, -h / 2)]
    return extrude(o, thick, None).team()


def gable_roof(w, d, h, overhang=0.25, thick=0.12, rows=4, ridge='x', team=True, col=None,
               ridge_col=None, side_overhang=None):
    """Pitched roof of stepped shingle courses.  The wall plate (where the
    slope meets the wall line y = +-d/2) is at z=0, the ridge at z=h; the eaves
    hang `overhang` beyond the walls and so dip below z=0.
    ridge='x': ridge runs left-right, slopes face front (-Y) and back.
    ridge='y': gable end faces the front."""
    out = Part()
    so = overhang if side_overhang is None else side_overhang
    alpha = math.atan2(h, d / 2)
    S = (d / 2 + overhang) / math.cos(alpha)
    step = S / rows
    for i in range(rows):
        slab = box(w + so * 2, step + (0.07 if i > 0 else 0.0), thick, center=True)
        if team:
            slab.team(1.0 if i % 2 == 0 else 0.82)
        else:
            c = col or HM.thatch
            slab.color(c if i % 2 == 0 else pal.scale(c, 0.84))
        slab.rot(-4.0, 0, 0)                                   # lower edge kicks up
        slab.move(0, -(i + 0.5) * step + (0.035 if i > 0 else 0.0), thick / 2)
        slab.rot(math.degrees(alpha), 0, 0).move(0, 0, h)
        out.extend(slab)
        out.extend(slab.copy().scale(1, -1, 1))
    cap = box(w + so * 2 + 0.08, thick * 1.7, thick * 1.5, bevel=thick * 0.35,
              col=ridge_col or HM.wood_dark, center=True).move(0, 0, h + thick * 0.8)
    out.extend(cap)
    if ridge == 'y':
        out.rot(0, 0, 90)
    return out


def gable_wall(d, h, thick, col=None):
    """Triangular end wall filling a gable (in the YZ plane, centred, base at
    z=0).  For ridge='x' roofs put one at each x end."""
    p = extrude([(-d / 2, 0), (d / 2, 0), (0, h)], thick, col or HM.plaster)
    p.rot(0, 0, 90)
    return p


def cone_roof(r, h, n=8, overhang=0.18, bands=3, team=True, col=None, start=None):
    """Flared 'witch hat' tower roof, eave at z=0."""
    prof = [(r + overhang, 0.0), (r * 0.80, h * 0.20), (r * 0.48, h * 0.52), (r * 0.20, h * 0.82),
            (0.0, h)]
    p = lathe(prof, n, None, smooth=False, cap_bottom=True,
              start=math.pi / n if start is None else start)
    if team:
        p.team()
        vals = [1.0, 0.84, 1.0, 0.84]
        cs, ns = p.face_centers(), p.face_normals()
        for a, c, nr in zip(p.fa, cs, ns):
            k = min(3, int(c.z / h * 4))
            v = vals[k] if nr.z > -0.5 else 0.6
            a[0] = (v, v, v)
    else:
        p.color(col or HM.wood)
    return p


def finial(h=0.5, r=0.06, col=None):
    return lathe([(r * 0.5, 0), (r * 0.5, h * 0.45), (r, h * 0.62), (0, h)],
                 4, col or HM.gold, cap_bottom=False)


def accent_blocks(w, h, count, seed=0, bw=0.5, bh=0.26, proud=0.035, cols=None, face='front',
                  margin=0.08, bevel=0.0):
    """Scattered stones standing slightly proud of a wall face in the XZ plane
    (wall surface at y=0, blocks stick out towards -Y).  Cheap way to say
    'masonry' without modelling every stone."""
    rng = random.Random(seed)
    cols = cols or [HM.stone_light, HM.stone_dark, HM.stone_light]
    out = Part()
    rows = max(1, int((h - margin * 2) / bh))
    used = set()
    tries = 0
    while len(used) < count and tries < count * 20:
        tries += 1
        r = rng.randrange(rows)
        ncol = max(1, int((w - margin * 2) / bw))
        c = rng.randrange(ncol)
        if (r, c) in used or (r, c - 1) in used or (r, c + 1) in used:
            continue
        used.add((r, c))
        off = (bw / 2 if r % 2 else 0.0)
        x = -w / 2 + margin + c * bw + bw / 2 + off
        if x + bw / 2 > w / 2 - margin * 0.5:
            continue
        z = margin + r * bh + bh / 2
        b = box(bw * rng.uniform(0.78, 0.95), proud * 2, bh * 0.86, bevel=bevel,
                col=rng.choice(cols), center=True)
        b.move(x, 0, z)
        out.extend(b)
    return out


def stone_wall(w, d, h, bevel=0.06, blocks=6, seed=0, col=None, sides=('front',)):
    """Masonry wall block w*d*h standing on z=0 with accent stones."""
    out = box(w, d, h, bevel=bevel, col=col or HM.stone)
    for s in sides:
        if s == 'front':
            out.extend(accent_blocks(w, h, blocks, seed).move(0, -d / 2, 0))
        elif s == 'back':
            out.extend(accent_blocks(w, h, blocks, seed + 1).rot(0, 0, 180).move(0, d / 2, 0))
        elif s == 'left':
            out.extend(accent_blocks(d, h, max(1, round(blocks * d / max(w, d))), seed + 2).rot(0, 0, -90)
                       .move(w / 2, 0, 0))
        elif s == 'right':
            out.extend(accent_blocks(d, h, max(1, round(blocks * d / max(w, d))), seed + 3).rot(0, 0, 90)
                       .move(-w / 2, 0, 0))
    return out


def crenellations(w, count, mw=None, md=0.3, mh=0.4, col=None, bevel=0.0):
    """Row of merlons along X, centred, standing on z=0."""
    out = Part()
    pitch = w / count
    mw = mw or pitch * 0.58
    for i in range(count):
        x = -w / 2 + pitch * (i + 0.5)
        out.extend(box(mw, md, mh, bevel=bevel, col=col or HM.stone_light).move(x, 0, 0))
    return out


def ring_crenellations(r, count, mw=0.3, md=0.26, mh=0.38, col=None, bevel=0.0, start=0.0):
    out = Part()
    for i in range(count):
        a = start + 360.0 * i / count
        m = box(mw, md, mh, bevel=bevel, col=col or HM.stone_light).move(0, -r, 0)
        m.rot(0, 0, a)
        out.extend(m)
    return out


def round_tower(r, h, n=10, taper=0.92, col=None, blocks=7, seed=0, band=True):
    """Stone drum with a corbelled top ring and accent stones.  Top at z=h."""
    col = col or HM.stone
    st = math.pi / n
    p = lathe([(r * 1.10, 0.0), (r * 1.10, 0.28), (r, 0.36), (r * taper, h - 0.42),
               (r * taper * 1.14, h - 0.30), (r * taper * 1.14, h)], n, col, smooth=False,
              start=st)
    p.paint(lambda c, nrm, old: HM.stone_dark if c.z < 0.34 else
            (HM.stone_light if c.z > h - 0.36 else None))
    rng = random.Random(seed)
    for k in range(blocks):
        j = rng.randrange(n)
        a = st + 2 * math.pi * (j + 0.5) / n
        z = rng.uniform(0.6, h - 0.9)
        rr = (r + (r * taper - r) * (z - 0.36) / max(0.1, h - 0.78)) * math.cos(math.pi / n)
        chord = 2 * r * math.sin(math.pi / n)
        b = box(chord * rng.uniform(0.5, 0.8), 0.07, 0.24, bevel=0.0,
                col=rng.choice([HM.stone_light, HM.stone_dark]), center=True)
        b.move(0, -rr, z).rot(0, 0, math.degrees(a) + 90)
        p.extend(b)
    return p


def planks(w, h, n, thick=0.06, cols=None, seed=0, gap=0.012, bevel=0.0, vary_h=0.0):
    """Vertical boards in the XZ plane facing -Y, centred on x, standing on z=0."""
    rng = random.Random(seed)
    cols = cols or [HM.wood, HM.wood_light, HM.wood]
    out = Part()
    pw = w / n
    for i in range(n):
        hh = h - rng.uniform(0, vary_h)
        b = box(pw - gap, thick, hh, bevel=bevel, col=pal.scale(rng.choice(cols),
                                                                rng.uniform(0.9, 1.08)))
        b.move(-w / 2 + pw * (i + 0.5), 0, 0)
        out.extend(b)
    return out


def door(w=0.9, h=1.5, thick=0.08, arch=True):
    """Plank door with iron bands in a dark recess, facing -Y, on z=0."""
    out = planks(w, h, 4, thick, seed=5)
    for z in (h * 0.25, h * 0.72):
        out.extend(box(w * 0.96, thick + 0.02, 0.07, col=HM.night).move(0, -0.006, z))
    knob = box(0.07, 0.05, 0.07, bevel=0.015, col=HM.gold).move(w * 0.30, -thick / 2 - 0.02,
                                                                 h * 0.48)
    out.extend(knob)
    return out


def beam(p0, p1, t=0.12, col=None, depth=None):
    """Square timber between two points."""
    p0, p1 = Vector(p0), Vector(p1)
    d = p1 - p0
    L = d.length
    b = box(t, depth or t, L, col=col or HM.wood)
    q = Vector((0, 0, 1)).rotation_difference(d.normalized())
    b.verts = [q @ v + p0 for v in b.verts]
    return b


# ================================================================== Verdant ==
def leaf(length=0.4, width=0.18, fold=0.25, droop=0.15, widest=0.42, col=None, col2=None,
         blunt=0.0, double=True):
    """Folded leaf / petal: stem at the origin, tip along +Y, lying in XY with
    its upper side towards +Z.  `fold` lifts the edges into a V, `droop` bends
    the tip down, `blunt` > 0 rounds the tip (petals)."""
    col = col or VD.leaf_bright
    hw = width / 2
    p = Part()
    yw = length * widest
    lift = hw * fold
    p.verts = [Vector((0, 0, 0)),                      # 0 stem
               Vector((-hw, yw, lift)),                # 1 left edge
               Vector((0, yw, 0)),                     # 2 spine
               Vector((hw, yw, lift)),                 # 3 right edge
               Vector((0, length, -droop * length))]   # 4 tip
    if blunt > 0:
        yb = length * (1 - blunt * 0.5)
        zb = -droop * length * 0.8
        p.verts[4] = Vector((0, length, -droop * length))
        p.verts += [Vector((-hw * blunt * 1.4, yb, zb + lift * 0.5)),
                    Vector((hw * blunt * 1.4, yb, zb + lift * 0.5))]
        tris = [(0, 2, 1), (0, 3, 2), (1, 2, 5), (2, 6, 3), (2, 4, 5), (2, 6, 4)]
    else:
        tris = [(0, 2, 1), (0, 3, 2), (1, 2, 4), (2, 3, 4)]
    for i, t in enumerate(tris):
        left = i % 2 == 0
        p.add_face(t, col if (left or col2 is None) else col2)
    if double:
        p.double_sided()
    return p


def flower(r=0.3, petals=6, cup=25.0, core_r=None, seed=0, team=True, col=None, glow_core=True,
           droop=0.1, width=None):
    """Open blossom lying in XY facing +Z, centred on the origin.  Petals carry
    the team colour: this is how the Verdant Choir wears its side.  Petals
    just touch their neighbours so the bloom reads as one clean rosette."""
    rng = random.Random(seed)
    out = Part()
    core_r = core_r or r * 0.28
    width = width or (2 * math.pi * r * 0.62 / petals) * 1.12
    for i in range(petals):
        pt = leaf(r, width, fold=0.14, droop=droop, widest=0.62, blunt=0.7)
        if team:
            pt.team(1.0 if i % 2 == 0 else 0.85)
        else:
            pt.color(col or VD.petal)
        pt.rot(cup + rng.uniform(-3, 3), 0, 0)
        pt.rot(0, 0, 360.0 * i / petals)
        out.extend(pt)
    core = sphere(core_r, 6, 3, VD.sap, smooth=True, squash=(1, 1, 0.7)).move(0, 0, core_r * 0.3)
    if glow_core:
        core.glow()
    out.extend(core)
    return out


def thorn(length=0.2, r=0.04, n=4, bend=0.25, col=None):
    """Curved spike: base on the origin, grows along +Z, curls towards -Y."""
    p = lathe([(r, 0.0), (r * 0.62, length * 0.45), (0.0, length)], n, col or VD.thorn,
              smooth=False, cap_bottom=False)
    p.deform(lambda v: Vector((v.x, v.y - bend * length * (v.z / length) ** 2, v.z)))
    return p


def vine(points, r0, r1=None, n=5, col=None, samples=None, smooth=True):
    """Tapering tube through bezier control points."""
    r1 = r0 * 0.5 if r1 is None else r1
    pts = bezier(points, samples or max(4, len(points) * 2))
    k = len(pts) - 1
    rad = [r0 + (r1 - r0) * (i / k) for i in range(k + 1)]
    return tube(pts, rad, n=n, col=col or VD.bark, smooth=smooth, sharp=55.0)


def orient(part, direction, up_axis=(0, 0, 1)):
    """Rotate a part built along +Z so +Z points along `direction`."""
    q = Vector(up_axis).rotation_difference(Vector(direction).normalized())
    part.verts = [q @ v for v in part.verts]
    return part


def sap_pod(r=0.18, n=6, shell=True):
    """Glowing sap drop held in a bark cup, hanging point at the origin."""
    drop = lathe([(0.0, -r * 2.1), (r * 0.8, -r * 1.55), (r, -r * 0.9), (r * 0.6, -r * 0.25),
                  (0.0, 0.0)], n, None, smooth=True, sharp=70).glow()
    if not shell:
        return drop
    cup = lathe([(r * 0.82, -r * 0.5), (r * 0.6, -r * 0.12), (r * 0.15, 0.1)], n, VD.bark_dark,
                smooth=False, cap_bottom=False, cap_top=True)
    return join(drop, cup)


# ============================================================== environment ==
def rock(size=0.6, seed=0, squash=(1.0, 1.0, 0.7), col=None, points=14):
    """Faceted boulder sitting on z=0 (convex hull of a random cloud)."""
    rng = random.Random(seed)
    pts = []
    for _ in range(points):
        v = Vector((rng.uniform(-1, 1), rng.uniform(-1, 1), rng.uniform(-0.55, 1)))
        v = v.normalized() * rng.uniform(0.75, 1.0) * size
        pts.append(Vector((v.x * squash[0], v.y * squash[1], max(0.0, v.z * squash[2]))))
    return hull(pts, col or VD.rock).vary(0.07, seed)


def foliage(r=0.8, seed=0, squash=(1.0, 1.0, 0.8), col=None, col_top=None, sub=1, jitter=0.16):
    """Chunky leaf clump, centred on the origin."""
    col = col or HM.foliage
    p = blob(r, sub, jitter, seed, squash, col)
    lo, hi = p.bounds()
    top = col_top or HM.foliage_light
    p.paint(lambda c, n, old: pal.mix(col, top, max(0.0, min(1.0, 0.5 * n.z + 0.5 *
            (c.z - lo.z) / max(1e-6, hi.z - lo.z)))) if n.z > -0.2 else pal.scale(col, 0.8))
    return p.vary(0.06, seed)
