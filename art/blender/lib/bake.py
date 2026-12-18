"""Vertex-colour baking: palette colour x ambient occlusion x height gradient
x sky bias, written to the corner colour attribute 'Col' (glTF COLOR_0).

This is where the "painted miniature" look comes from at zero runtime cost:
flat palette colours get soft contact shadows tinted towards night blue,
a slightly darker base and lighter top.  No image textures anywhere.
"""
import math

from mathutils import Vector
from mathutils.bvhtree import BVHTree

from . import palette as pal
from .geom import TEAM, GLOW

AO_TINT = (0.36, 0.34, 0.50)       # occluded colour = colour * this (cool shadow)
AO_TINT_TEAM = (0.38, 0.38, 0.38)  # team faces stay neutral grey: client multiplies
GLOW_ALBEDO = 0.2


def _hemisphere(n):
    """Cosine-weighted directions around +Z (deterministic)."""
    out = []
    golden = math.pi * (3 - math.sqrt(5))
    for i in range(n):
        u = (i + 0.5) / n
        r = math.sqrt(u)
        a = i * golden
        out.append(Vector((r * math.cos(a), r * math.sin(a), math.sqrt(1 - u))))
    return out


def _basis(n):
    ref = Vector((1, 0, 0)) if abs(n.x) < 0.8 else Vector((0, 1, 0))
    u = (ref - n * ref.dot(n)).normalized()
    return u, n.cross(u)


def bake(mesh, face_attrs, ao_dist=0.35, ao_strength=0.7, gradient=0.10, sky=0.07,
         ground=True, rays=24):
    """mesh: bpy mesh (polygons in the same order as face_attrs).
    Returns flat list of rgba per loop."""
    verts = [v.co.copy() for v in mesh.vertices]
    polys = [tuple(p.vertices) for p in mesh.polygons]
    bvh = BVHTree.FromPolygons(verts, polys, all_triangles=False, epsilon=0.0)
    dirs = _hemisphere(rays)
    zmax = max((v.z for v in verts), default=1.0)
    zmin = min((v.z for v in verts), default=0.0) if not ground else 0.0
    span = max(1e-4, zmax - zmin)
    eps = max(0.002, ao_dist * 0.02)

    # smooth faces share an AO value per vertex -> average of the face normals
    vnorm = [Vector((0, 0, 0)) for _ in verts]
    for p, a in zip(mesh.polygons, face_attrs):
        if a[2]:
            for vi in p.vertices:
                vnorm[vi] += p.normal * p.area

    cache = {}

    def occlusion(vi, n, centre):
        key = (vi, round(n.x, 2), round(n.y, 2), round(n.z, 2))
        if key in cache:
            return cache[key]
        o = verts[vi] + n * eps + (centre - verts[vi]) * 0.08
        u, w = _basis(n)
        occ = 0.0
        for d in dirs:
            dv = u * d.x + w * d.y + n * d.z
            dist = None
            hit = bvh.ray_cast(o, dv, ao_dist)
            if hit[0] is not None:
                dist = hit[3]
            if ground and dv.z < -1e-4:
                t = -o.z / dv.z
                if 0 <= t < ao_dist and (dist is None or t < dist):
                    dist = t
            if dist is not None:
                k = dist / ao_dist
                occ += 1.0 - k * k
        val = occ / len(dirs)
        cache[key] = val
        return val

    out = []
    for p, a in zip(mesh.polygons, face_attrs):
        col, mat, smooth, _sharp, use_ao = a
        centre = p.center
        for vi in p.vertices:
            if mat == GLOW:
                # dark albedo: the colour comes from emission, so it stays
                # saturated instead of washing out to white in sunlight
                out.extend((col[0] * GLOW_ALBEDO, col[1] * GLOW_ALBEDO, col[2] * GLOW_ALBEDO, 1.0))
                continue
            n = p.normal
            if smooth and vnorm[vi].length > 1e-9:
                n = vnorm[vi].normalized()
            occ = occlusion(vi, n, centre) if use_ao else 0.0
            shade = min(1.0, occ * 1.25) * ao_strength
            h = (verts[vi].z - zmin) / span
            h = h * h * (3 - 2 * h)
            g = (1.0 - gradient) + (gradient * 1.35) * h
            g *= 1.0 + sky * n.z
            tint = AO_TINT_TEAM if mat == TEAM else AO_TINT
            rgb = [min(1.0, col[i] * g * (1.0 + (tint[i] - 1.0) * shade)) for i in range(3)]
            out.extend((rgb[0], rgb[1], rgb[2], 1.0))
    return out
