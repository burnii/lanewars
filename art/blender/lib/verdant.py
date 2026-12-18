"""Verdant Choir kit: the grown shapes every Verdant building and creature is
assembled from.  All sizes in metres; parts are built at the origin.

Rootgrowth: every Verdant building script takes `sapling=False`.  Use
`bloom(..., sapling=sapling)` for team colour (open rosette when mature, closed
bud as a sapling) and `grown(sapling, mature, young)` to pick sizes.
"""
import math
import random

from mathutils import Vector

from . import palette as pal
from .geom import Part, blob, lathe, sphere, tube, bezier, join
from .palette import VD
from .shapes import leaf, flower, thorn, vine, sap_pod, orient, foliage


def grown(sapling, mature, young):
    return young if sapling else mature


def bud(r=0.25, team=True, sepals=3, seed=0):
    """Closed blossom: base at the origin, tip up.  The sapling's team colour."""
    p = lathe([(r * 0.30, 0.0), (r, r * 0.85), (r * 0.78, r * 1.7), (0.0, r * 2.5)], 6, None,
              smooth=False)
    if team:
        p.team()
        for i, (a, c) in enumerate(zip(p.fa, p.face_centers())):
            if (i % 2) == 0:
                a[0] = (0.84, 0.84, 0.84)
    else:
        p.color(VD.petal)
    for i in range(sepals):
        s = leaf(r * 1.5, r * 0.9, fold=0.3, droop=-0.5, col=VD.leaf, col2=VD.moss_dark)
        s.rot(62, 0, 0).rot(0, 0, 360.0 * i / sepals + 20 * seed)
        p.extend(s)
    return p


def bloom(r=0.6, petals=6, sapling=False, seed=0, cup=20.0, collar=True, droop=0.12):
    """Team-colour blossom facing +Z: open rosette (mature) or bud (sapling),
    with a leaf collar underneath."""
    if sapling:
        out = bud(r * 0.42, seed=seed)
    else:
        out = flower(r, petals=petals, cup=cup, seed=seed, droop=droop, core_r=r * 0.26)
    if collar and not sapling:
        for k in range(3):
            lf = leaf(r * 0.95, r * 0.42, fold=0.25, droop=0.35, col=VD.leaf, col2=VD.moss_dark)
            lf.rot(6, 0, 0).rot(0, 0, 120 * k + 40 * seed).move(0, 0, -r * 0.06)
            out.extend(lf)
    return out


def mound(r=1.3, h=1.2, seed=0, col=None, top=None, jitter=0.07, sub=2, moss=None):
    """Lumpy dome sitting on z=0 (flat base removed)."""
    m = blob(r, sub, jitter, seed, squash=(1.0, 1.0, h / r), col=col or VD.bark_dark)
    m.move(0, 0, h * 0.32)
    m.deform(lambda v: Vector((v.x, v.y, max(0.0, v.z))))
    m.cut(lambda c, n: c.z < 0.03)
    if top is not None:
        m.paint(lambda c, n, old: top if n.z > 0.35 else None)
    if moss is not None:
        m.paint(lambda c, n, old: moss if n.z > 0.9 else None)
    return m.vary(0.08, seed)


def arc_vine(p0, p3, top, th=0.16, col=None, off=(0, 0, 0), n=5, samples=8, taper=0.7):
    """Vine hooped from ground point p0 over height `top` to ground point p3.
    Returns (part, sample points) so thorns and blooms can ride on it."""
    p0, p3, off = Vector(p0), Vector(p3), Vector(off)
    ctrl = [p0, p0 * 0.95 + Vector((0, 0, top * 1.25)) + off,
            p3 * 0.95 + Vector((0, 0, top * 1.25)) + off, p3]
    return vine(ctrl, th, th * taper, n=n, col=col or VD.bark, samples=samples), bezier(ctrl, 10)


def thorns_on(pts, centre, length=0.4, r=0.08, seed=0, every=2, skip=0.2, start=2):
    """Thorns bristling outwards from sample points of a vine."""
    rng = random.Random(seed)
    out = Part()
    centre = Vector(centre)
    for k in range(start, len(pts) - 1, every):
        if rng.random() < skip:
            continue
        d = (pts[k] - centre)
        if d.length < 1e-4:
            d = Vector((0, 0, 1))
        d = d.normalized() + Vector((rng.uniform(-0.4, 0.4), rng.uniform(-0.4, 0.4), 0.15))
        t = thorn(length * rng.uniform(0.8, 1.2), r, 4, bend=0.22)
        orient(t, d)
        out.extend(t.move(*(pts[k] + d.normalized() * r * 0.8)))
    return out


def ground_roots(count=5, r0=1.0, r1=1.8, th=0.16, seed=0, col=None, h=0.35, start=15.0,
                 avoid_front=False):
    """Roots creeping out over the ground from radius r0 to about r1."""
    rng = random.Random(seed)
    out = Part()
    for i in range(count):
        ang = start + 360.0 * i / count + rng.uniform(-10, 10)
        if avoid_front and abs(((ang + 90) + 180) % 360 - 180) < 28:
            ang += 45
        a0 = math.radians(ang)
        d = Vector((math.cos(a0), math.sin(a0), 0))
        side = Vector((-d.y, d.x, 0)) * rng.uniform(-0.3, 0.3) * r0
        L = r1 * rng.uniform(0.88, 1.0)
        out.extend(vine([d * r0 + Vector((0, 0, h)), d * (r0 + L) / 2 + side + Vector((0, 0, h * 0.6)),
                         d * L + side * 1.5 + Vector((0, 0, 0.03))], th, th * 0.25, n=4,
                        col=col or VD.bark, samples=4))
    return out


def lantern(r=0.18, drop=0.4, th=0.035, n=6):
    """Sap pod on a thread: hang point at the origin, pod `drop` below."""
    thread = vine([(0, 0, 0), (0.02, 0, -drop * 0.5), (0, 0, -drop)], th, th * 0.7, n=3,
                  col=VD.bark_light, samples=3)
    return join(thread, sap_pod(r, n=n).move(0, 0, -drop))


def canopy(r=1.0, seed=0, squash=(1.0, 1.0, 0.75), sub=1, dark=True, tone=0.55):
    """Verdant leaf clump (deep cool leaf, lime only on the very top)."""
    return foliage(r, seed=seed, squash=squash, sub=sub, jitter=0.15,
                   col=VD.leaf if dark else VD.moss_dark,
                   col_top=pal.mix(VD.leaf, VD.leaf_bright, tone))


def spiral(height, r0, r1, turns=1.0, th0=0.2, th1=0.06, n=5, samples=12, col=None, lean=(0, 0)):
    """Tapering trunk that corkscrews upwards.  Returns (part, points)."""
    pts = []
    for i in range(samples + 1):
        t = i / samples
        a = 2 * math.pi * turns * t
        r = r0 + (r1 - r0) * t
        pts.append(Vector((math.cos(a) * r + lean[0] * t, math.sin(a) * r + lean[1] * t, height * t)))
    rad = [th0 + (th1 - th0) * (i / samples) for i in range(samples + 1)]
    return tube(pts, rad, n=n, col=col or VD.bark, smooth=True, sharp=55.0), pts


def sap_eyes(spread=0.14, r=0.07, r2=None):
    """Two glowing eyes looking -Y, centred on the origin (lopsided)."""
    out = Part()
    for sg, rr in ((1, r), (-1, r2 or r * 1.25)):
        out.extend(sphere(rr, 6, 4, None, smooth=True).glow().move(sg * spread, 0, 0))
    return out
