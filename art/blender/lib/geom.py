"""Mesh building blocks.

A `Part` is a small polygon soup with per-face colour / material / shading
flags and optional per-vertex bone weights.  Primitives return Parts; Parts are
transformed, coloured and then handed to `Asset.add()`.

Coordinates are Blender's:  +Z up, the model FRONT looks down -Y, the model's
LEFT is +X.  (glTF export turns -Y into Godot's +Z.)  Units are metres.
"""
import math
import random

import bmesh
from mathutils import Vector, Matrix, Euler

from . import palette as pal

PALETTE = 'Palette'
TEAM = 'TeamColor'
GLOW = 'Glow'

FWD = Vector((0, -1, 0))
BACK = Vector((0, 1, 0))
LEFT = Vector((1, 0, 0))
RIGHT = Vector((-1, 0, 0))
UP = Vector((0, 0, 1))


def V(x=0.0, y=0.0, z=0.0):
    return Vector((x, y, z))


def rot_matrix(rx=0.0, ry=0.0, rz=0.0):
    """Euler XYZ in degrees -> 3x3 matrix.  rx>0 pitches the top forward (-Y),
    ry>0 rolls the top to the model's left (+X), rz>0 yaws to the left."""
    return Euler((math.radians(rx), math.radians(ry), math.radians(rz)), 'XYZ').to_matrix()


class Part:
    def __init__(self):
        self.verts = []      # [Vector]
        self.faces = []      # [tuple of vertex indices]
        self.fa = []         # per face: [colour(lin rgb), material, smooth, sharp_deg, ao]
        self.weights = None  # per vertex: {bone: weight} or None

    # ------------------------------------------------------------ basics ---
    def copy(self):
        p = Part()
        p.verts = [v.copy() for v in self.verts]
        p.faces = list(self.faces)
        p.fa = [list(a) for a in self.fa]
        p.weights = None if self.weights is None else [dict(w) for w in self.weights]
        return p

    def add_face(self, idx, col=None, mat=PALETTE, smooth=False, sharp=40.0):
        self.faces.append(tuple(idx))
        self.fa.append([col or pal.WHITE, mat, smooth, sharp, True])

    def extend(self, other):
        off = len(self.verts)
        if self.weights is not None or other.weights is not None:
            if self.weights is None:
                self.weights = [{} for _ in self.verts]
            ow = other.weights if other.weights is not None else [{} for _ in other.verts]
            self.weights.extend(dict(w) for w in ow)
        self.verts.extend(v.copy() for v in other.verts)
        self.faces.extend(tuple(i + off for i in f) for f in other.faces)
        self.fa.extend(list(a) for a in other.fa)
        return self

    def __add__(self, other):
        return self.copy().extend(other)

    @property
    def tris(self):
        return sum(len(f) - 2 for f in self.faces)

    def bounds(self):
        xs = [v.x for v in self.verts]
        ys = [v.y for v in self.verts]
        zs = [v.z for v in self.verts]
        return Vector((min(xs), min(ys), min(zs))), Vector((max(xs), max(ys), max(zs)))

    def center(self):
        lo, hi = self.bounds()
        return (lo + hi) / 2

    # -------------------------------------------------------- transforms ---
    def transform(self, m):
        """m: 4x4 Matrix."""
        self.verts = [m @ v for v in self.verts]
        if m.to_3x3().determinant() < 0:
            self.faces = [tuple(reversed(f)) for f in self.faces]
        return self

    def move(self, x=0.0, y=0.0, z=0.0):
        d = Vector((x, y, z))
        self.verts = [v + d for v in self.verts]
        return self

    def at(self, p):
        return self.move(p[0], p[1], p[2])

    def rot(self, rx=0.0, ry=0.0, rz=0.0, pivot=None):
        r = rot_matrix(rx, ry, rz)
        if pivot is None:
            self.verts = [r @ v for v in self.verts]
        else:
            pv = Vector(pivot)
            self.verts = [r @ (v - pv) + pv for v in self.verts]
        return self

    def scale(self, sx, sy=None, sz=None, pivot=None):
        sy = sx if sy is None else sy
        sz = sx if sz is None else sz
        pv = Vector(pivot) if pivot is not None else Vector((0, 0, 0))
        self.verts = [Vector(((v.x - pv.x) * sx + pv.x, (v.y - pv.y) * sy + pv.y,
                              (v.z - pv.z) * sz + pv.z)) for v in self.verts]
        if sx * sy * sz < 0:
            self.faces = [tuple(reversed(f)) for f in self.faces]
        return self

    def mirror(self):
        """Mirror across the YZ plane (left <-> right).  Swaps _L/_R weights."""
        self.scale(-1, 1, 1)
        if self.weights is not None:
            def sw(n):
                if n.endswith('_L'):
                    return n[:-2] + '_R'
                if n.endswith('_R'):
                    return n[:-2] + '_L'
                return n
            self.weights = [{sw(k): w for k, w in d.items()} for d in self.weights]
        return self

    def mirrored(self):
        return self.copy().mirror()

    def deform(self, fn):
        """fn(Vector) -> Vector, applied to every vertex."""
        self.verts = [Vector(fn(v)) for v in self.verts]
        return self

    def jitter(self, amount, seed=0, axes=(1, 1, 1)):
        rng = random.Random(seed)
        out = []
        for v in self.verts:
            out.append(v + Vector(((rng.random() * 2 - 1) * amount * axes[0],
                                   (rng.random() * 2 - 1) * amount * axes[1],
                                   (rng.random() * 2 - 1) * amount * axes[2])))
        self.verts = out
        return self

    # ------------------------------------------------- colour / material ---
    def color(self, col):
        for a in self.fa:
            a[0] = col
            if a[1] != PALETTE:
                a[1] = PALETTE
        return self

    def material(self, mat):
        for a in self.fa:
            a[1] = mat
        return self

    def team(self, value=1.0):
        """Put the whole part on the TeamColor material.  `value` (<=1) is a
        grey multiplier baked into the vertex colour, for two-tone team areas."""
        for a in self.fa:
            a[0] = (value, value, value)
            a[1] = TEAM
        return self

    def glow(self, col=None):
        for a in self.fa:
            a[0] = col or pal.GLOW_SAP
            a[1] = GLOW
            a[4] = False
        return self

    def no_ao(self):
        for a in self.fa:
            a[4] = False
        return self

    def smooth(self, sharp=40.0):
        for a in self.fa:
            a[2] = True
            a[3] = sharp
        return self

    def flat(self):
        for a in self.fa:
            a[2] = False
        return self

    def vary(self, amount=0.08, seed=0):
        """Random per-face value shift - makes faceted stone / foliage lively."""
        rng = random.Random(seed)
        for a in self.fa:
            f = 1.0 + (rng.random() * 2 - 1) * amount
            a[0] = tuple(min(1.0, c * f) for c in a[0])
        return self

    def face_centers(self):
        out = []
        for f in self.faces:
            c = Vector((0, 0, 0))
            for i in f:
                c += self.verts[i]
            out.append(c / len(f))
        return out

    def face_normals(self):
        out = []
        for f in self.faces:
            n = Vector((0, 0, 0))
            for k in range(len(f)):
                a = self.verts[f[k]]
                b = self.verts[f[(k + 1) % len(f)]]
                n += Vector(((a.y - b.y) * (a.z + b.z), (a.z - b.z) * (a.x + b.x),
                             (a.x - b.x) * (a.y + b.y)))
            out.append(n.normalized() if n.length > 1e-12 else Vector((0, 0, 1)))
        return out

    def paint(self, fn):
        """fn(center, normal, current_colour) -> colour or None, per face."""
        cs = self.face_centers()
        ns = self.face_normals()
        for a, c, n in zip(self.fa, cs, ns):
            r = fn(c, n, a[0])
            if r is not None:
                a[0] = r
        return self

    def cut(self, fn):
        """Remove faces where fn(center, normal) is true (openings, undersides)."""
        cs, ns = self.face_centers(), self.face_normals()
        keep = [i for i in range(len(self.faces)) if not fn(cs[i], ns[i])]
        self.faces = [self.faces[i] for i in keep]
        self.fa = [self.fa[i] for i in keep]
        return self

    def top(self, col, min_nz=0.45):
        """Recolour upward-facing faces (moss on rocks, snow, worn tops)."""
        return self.paint(lambda c, n, old: col if n.z >= min_nz else None)

    def gradient(self, col_lo, col_hi, axis=2):
        lo, hi = self.bounds()
        span = max(1e-6, hi[axis] - lo[axis])
        return self.paint(lambda c, n, old: pal.mix(col_lo, col_hi, (c[axis] - lo[axis]) / span))

    # ------------------------------------------------------------ weights --
    def weight(self, bone):
        self.weights = [{bone: 1.0} for _ in self.verts]
        return self

    def weight_fn(self, fn):
        """fn(Vector) -> {bone: weight}."""
        self.weights = [dict(fn(v)) for v in self.verts]
        return self

    def weight_z(self, bone_lo, bone_hi, z0, z1):
        """Blend from bone_lo (below z0) to bone_hi (above z1)."""
        def fn(v):
            if z1 <= z0:
                t = 1.0 if v.z >= z0 else 0.0
            else:
                t = max(0.0, min(1.0, (v.z - z0) / (z1 - z0)))
            if t <= 0.0:
                return {bone_lo: 1.0}
            if t >= 1.0:
                return {bone_hi: 1.0}
            return {bone_lo: 1.0 - t, bone_hi: t}
        return self.weight_fn(fn)

    # ------------------------------------------------------- bmesh bridge --
    def to_bmesh(self):
        bm = bmesh.new()
        bv = [bm.verts.new(v) for v in self.verts]
        for f in self.faces:
            try:
                bm.faces.new([bv[i] for i in f])
            except ValueError:
                pass
        bm.normal_update()
        return bm

    @staticmethod
    def from_bmesh(bm, col=None, mat=PALETTE, smooth=False, sharp=40.0):
        p = Part()
        bm.verts.index_update()
        p.verts = [v.co.copy() for v in bm.verts]
        for f in bm.faces:
            p.add_face([v.index for v in f.verts], col, mat, smooth, sharp)
        bm.free()
        return p

    def bevel(self, offset, segments=1):
        """Chamfer every edge.  Keeps the attributes of the first face."""
        a0 = self.fa[0] if self.fa else [pal.WHITE, PALETTE, False, 40.0, True]
        bm = self.to_bmesh()
        bmesh.ops.bevel(bm, geom=bm.edges[:], offset=offset, segments=segments,
                        affect='EDGES', profile=0.5, clamp_overlap=True)
        q = Part.from_bmesh(bm, a0[0], a0[1], a0[2], a0[3])
        self.verts, self.faces, self.fa = q.verts, q.faces, q.fa
        self.weights = None
        return self

    def double_sided(self, under=0.8):
        """Add back faces on their own vertices (two faces may not share the
        same vertex set), a little darker so undersides read as undersides."""
        nv, nf = len(self.verts), len(self.faces)
        self.verts.extend(v.copy() for v in self.verts[:nv])
        if self.weights is not None:
            self.weights.extend(dict(w) for w in self.weights[:nv])
        for i in range(nf):
            self.faces.append(tuple(nv + k for k in reversed(self.faces[i])))
            a = list(self.fa[i])
            a[0] = tuple(c * under for c in a[0])
            self.fa.append(a)
        return self

    def weld(self, dist=1e-4):
        a0 = [list(a) for a in self.fa]
        bm = self.to_bmesh()
        if len(bm.faces) != len(a0):
            bm.free()
            return self
        lay = bm.faces.layers.int.new('i')
        for i, f in enumerate(bm.faces):
            f[lay] = i
        bmesh.ops.remove_doubles(bm, verts=bm.verts[:], dist=dist)
        bm.verts.index_update()
        self.verts = [v.co.copy() for v in bm.verts]
        self.faces = [tuple(v.index for v in f.verts) for f in bm.faces]
        self.fa = [a0[f[lay]] for f in bm.faces]
        self.weights = None
        bm.free()
        return self


def join(*parts):
    out = Part()
    for p in parts:
        if p is not None:
            out.extend(p)
    return out


# ================================================================ primitives
def box(w, d, h, bevel=0.0, col=None, center=False, taper=None, seg=1):
    """Box w(x) * d(y) * h(z), standing on z=0 unless center=True.
    taper=(tx, ty) scales the top face (chunky stylised forms)."""
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    for v in bm.verts:
        top = v.co.z > 0
        sx = taper[0] if (taper and top) else 1.0
        sy = taper[1] if (taper and top) else 1.0
        v.co = Vector((v.co.x * w * sx, v.co.y * d * sy, v.co.z * h))
    if bevel > 0:
        bmesh.ops.bevel(bm, geom=bm.edges[:], offset=bevel, segments=seg,
                        affect='EDGES', profile=0.5, clamp_overlap=True)
    p = Part.from_bmesh(bm, col)
    if not center:
        p.move(0, 0, h / 2)
    return p


def ering(n, rx, ry=None, z=0.0, cx=0.0, cy=0.0, power=2.0, start=0.0):
    """Super-ellipse ring of n points, counter-clockwise seen from +Z.
    power 2 = ellipse, 3-5 = rounded box."""
    ry = rx if ry is None else ry
    pts = []
    for i in range(n):
        a = start + 2 * math.pi * i / n
        c, s = math.cos(a), math.sin(a)
        e = 2.0 / power
        x = math.copysign(abs(c) ** e, c) * rx
        y = math.copysign(abs(s) ** e, s) * ry
        pts.append(Vector((cx + x, cy + y, z)))
    return pts


def loft(rings, cap_start=True, cap_end=True, col=None, smooth=False, sharp=40.0):
    """Skin consecutive rings (each a list of Vectors, same count, wound
    counter-clockwise when looking back from the end towards the start)."""
    p = Part()
    n = len(rings[0])
    for r in rings:
        p.verts.extend(Vector(v) for v in r)
    for i in range(len(rings) - 1):
        a, b = i * n, (i + 1) * n
        for j in range(n):
            k = (j + 1) % n
            p.add_face((a + j, a + k, b + k, b + j), col, PALETTE, smooth, sharp)
    if cap_start:
        p.add_face(tuple(reversed(range(n))), col, PALETTE, smooth, sharp)
    if cap_end:
        b = (len(rings) - 1) * n
        p.add_face(tuple(range(b, b + n)), col, PALETTE, smooth, sharp)
    return p


def lathe(profile, n=8, col=None, smooth=False, sharp=40.0, cap_bottom=True, cap_top=True,
          start=0.0):
    """Revolve profile [(radius, z), ...] (bottom to top) around Z.
    A radius of 0 at either end closes the shape with a fan."""
    p = Part()
    rows = []
    for r, z in profile:
        if r <= 1e-9:
            rows.append([len(p.verts)])
            p.verts.append(Vector((0, 0, z)))
        else:
            row = []
            for j in range(n):
                a = start + 2 * math.pi * j / n
                row.append(len(p.verts))
                p.verts.append(Vector((r * math.cos(a), r * math.sin(a), z)))
            rows.append(row)
    for i in range(len(rows) - 1):
        lo, hi = rows[i], rows[i + 1]
        if len(lo) == 1 and len(hi) == 1:
            continue
        for j in range(n):
            k = (j + 1) % n
            if len(lo) == 1:
                p.add_face((lo[0], hi[k], hi[j]), col, PALETTE, smooth, sharp)
            elif len(hi) == 1:
                p.add_face((lo[j], lo[k], hi[0]), col, PALETTE, smooth, sharp)
            else:
                p.add_face((lo[j], lo[k], hi[k], hi[j]), col, PALETTE, smooth, sharp)
    if cap_bottom and len(rows[0]) > 1:
        p.add_face(tuple(reversed(rows[0])), col, PALETTE, smooth, sharp)
    if cap_top and len(rows[-1]) > 1:
        p.add_face(tuple(rows[-1]), col, PALETTE, smooth, sharp)
    return p


def prism(n, r, h, r_top=None, col=None, smooth=False, start=0.0, caps=True):
    """n-sided cylinder / cone frustum standing on z=0."""
    r_top = r if r_top is None else r_top
    return lathe([(r, 0.0), (r_top, h)], n, col, smooth, cap_bottom=caps, cap_top=caps,
                 start=start)


def sphere(r, seg=8, rings=5, col=None, smooth=True, sharp=60.0, squash=(1, 1, 1)):
    """UV sphere centred on the origin."""
    prof = []
    for i in range(rings + 1):
        a = -math.pi / 2 + math.pi * i / rings
        prof.append((0.0 if i in (0, rings) else r * math.cos(a), r * math.sin(a)))
    p = lathe(prof, seg, col, smooth, sharp)
    if squash != (1, 1, 1):
        p.scale(*squash)
    return p


def ico(r, sub=1, col=None, smooth=False):
    bm = bmesh.new()
    bmesh.ops.create_icosphere(bm, subdivisions=sub, radius=r)
    return Part.from_bmesh(bm, col, PALETTE, smooth)


def blob(r, sub=2, jitter=0.15, seed=0, squash=(1, 1, 1), col=None, smooth=False):
    """Lumpy faceted ball: foliage clumps, boulders, bramble knots."""
    p = ico(r, sub, col, smooth)
    rng = random.Random(seed)
    p.verts = [v * (1.0 + (rng.random() * 2 - 1) * jitter) for v in p.verts]
    p.scale(*squash)
    return p


def hull(points, col=None, smooth=False):
    """Convex hull of a point cloud - crisp faceted rocks and crystals."""
    bm = bmesh.new()
    for pt in points:
        bm.verts.new(pt)
    res = bmesh.ops.convex_hull(bm, input=bm.verts[:])
    junk = list({g for g in res.get('geom_interior', []) + res.get('geom_unused', [])
                 if isinstance(g, bmesh.types.BMVert)})
    if junk:
        bmesh.ops.delete(bm, geom=junk, context='VERTS')
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    return Part.from_bmesh(bm, col, PALETTE, smooth)


def _frames(path):
    """Parallel-transport frames along a polyline: [(tangent, u, v)] with
    u x v = tangent."""
    n = len(path)
    tans = []
    for i in range(n):
        if i == 0:
            t = path[1] - path[0]
        elif i == n - 1:
            t = path[-1] - path[-2]
        else:
            t = (path[i + 1] - path[i]).normalized() + (path[i] - path[i - 1]).normalized()
        tans.append(t.normalized())
    t0 = tans[0]
    ref = Vector((1, 0, 0)) if abs(t0.x) < 0.9 else Vector((0, 1, 0))
    u = (ref - t0 * ref.dot(t0)).normalized()
    out = []
    for i, t in enumerate(tans):
        if i > 0:
            u = (u - t * u.dot(t))
            if u.length < 1e-6:
                ref = Vector((1, 0, 0)) if abs(t.x) < 0.9 else Vector((0, 1, 0))
                u = ref - t * ref.dot(t)
            u.normalize()
        v = t.cross(u)
        out.append((t, u.copy(), v))
    return out


def tube(path, radius, n=6, col=None, smooth=True, sharp=50.0, caps=True, flat_y=1.0,
         start=0.0):
    """Sweep an n-gon along a polyline.  radius: float or one per point.
    flat_y squashes the cross-section along its second axis (ribbons, limbs)."""
    path = [Vector(p) for p in path]
    rad = radius if isinstance(radius, (list, tuple)) else [radius] * len(path)
    fr = _frames(path)
    rings = []
    for (t, u, v), c, r in zip(fr, path, rad):
        ring = []
        for j in range(n):
            a = start + 2 * math.pi * j / n
            ring.append(c + u * (math.cos(a) * r) + v * (math.sin(a) * r * flat_y))
        rings.append(ring)
    return loft(rings, caps, caps, col, smooth, sharp)


def extrude(outline, depth, col=None, bevel=0.0):
    """Extrude a 2D outline [(x, z), ...] (counter-clockwise seen from the
    front, i.e. looking along +Y) into a slab centred on y=0, `depth` thick.
    Shields, banners, blades, leaves, arrowheads."""
    p = Part()
    n = len(outline)
    for x, z in outline:
        p.verts.append(Vector((x, -depth / 2, z)))
    for x, z in outline:
        p.verts.append(Vector((x, depth / 2, z)))
    # seen from the front (-Y side, looking +Y) x increases to the LEFT of the
    # viewer's right hand rule; fix winding with recalc below.
    p.add_face(tuple(range(n)), col)
    p.add_face(tuple(reversed(range(n, 2 * n))), col)
    for j in range(n):
        k = (j + 1) % n
        p.add_face((j, n + j, n + k, k), col)
    bm = p.to_bmesh()
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    if bevel > 0:
        bmesh.ops.bevel(bm, geom=bm.edges[:], offset=bevel, segments=1, affect='EDGES',
                        profile=0.5, clamp_overlap=True)
    return Part.from_bmesh(bm, col)


def arc(p0, p1, bulge, n=6):
    """Points on a bowed line from p0 to p1; `bulge` is a Vector offset of the
    midpoint (quadratic bezier)."""
    p0, p1 = Vector(p0), Vector(p1)
    ctrl = (p0 + p1) / 2 + Vector(bulge) * 2.0
    out = []
    for i in range(n + 1):
        t = i / n
        out.append(p0 * (1 - t) ** 2 + ctrl * (2 * t * (1 - t)) + p1 * t ** 2)
    return out


def bezier(pts, n=8):
    """Sample a bezier curve of any degree through control points."""
    pts = [Vector(p) for p in pts]
    out = []
    for i in range(n + 1):
        t = i / n
        q = pts
        while len(q) > 1:
            q = [q[k] * (1 - t) + q[k + 1] * t for k in range(len(q) - 1)]
        out.append(q[0])
    return out
