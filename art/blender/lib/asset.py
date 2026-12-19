"""Asset = parts (+ optional rig) -> one mesh object -> budget check -> .glb
+ sidecar .meta.json -> preview renders.

An asset script looks like:

    import os, sys
    sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..'))
    from lib import *

    def build(a):
        a.add(box(1, 1, 1, bevel=0.05).color(HM.stone))

    if __name__ == '__main__':
        run(build, id='crate', kind='env', race='highmark')
"""
import json
import os
import sys
import time

import bmesh
import bpy
from mathutils import Vector

from . import bake as bake_mod
from . import materials
from . import palette as pal
from .geom import Part, PALETTE, TEAM, GLOW
from .rig import FPS

ROOT = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', '..'))
MODELS = os.path.join(ROOT, 'game', 'assets', 'models')
PREVIEWS = os.path.join(ROOT, 'art', 'previews')
OUT = os.path.join(ROOT, 'out', 'art')

KIND_DIR = {'unit': 'units', 'building': 'buildings', 'env': 'env', 'projectile': 'projectiles'}

# (max triangles, max bones).  Units/buildings are the contract in
# ARCHITECTURE.md section 6; env/projectile limits are set by the art bible.
BUDGET = {'unit': (1500, 24), 'building': (4000, 24), 'env': (700, 8), 'projectile': (120, 0)}
MAX_MATERIALS = 4
# What we actually aim for (several hundred units on screen).
# Named budget classes for assets that are not an ordinary member of their kind (the kind
# still decides the output folder): run(..., budget='landmark').  A (triangles, bones) tuple
# is the per-asset override agreed with the art lead (knight, trebuchet, elder_walker).
BUDGET_CLASS = {
    'landmark': (1500, 8),     # env: one-off scenery the eye is meant to stop on (ruined tower)
    'prop': (700, 16),         # env: small animated prop with its own skeleton (grain cart)
    'debris': (160, 0),        # a single piece of rubble thrown by the client
}
TARGET = {'unit': 1000, 'building': 3000, 'env': 500, 'projectile': 80}

AO_DIST = {'unit': 0.24, 'building': 1.1, 'env': 0.6, 'projectile': 0.1}


class BudgetError(Exception):
    pass


class Asset:
    def __init__(self, id, kind, race=None, footprint=None, ao_dist=None, ao_strength=0.6,
                 gradient=None, glow=None, ground=True, budget=None, extra=None):
        assert kind in KIND_DIR, kind
        self.id = id
        self.kind = kind
        self.race = race
        self.footprint = footprint          # (x, z) metres on the ground, buildings
        self.ao_dist = ao_dist or AO_DIST[kind]
        self.ao_strength = ao_strength
        self.gradient = gradient if gradient is not None else (0.12 if kind != 'projectile' else 0.0)
        self.glow = glow or pal.GLOW_SAP
        self.ground = ground and kind != 'projectile'
        self.parts = []
        self.rig = None
        self.points = {}                    # named attach points (Blender coords)
        self.notes = {}
        self.budget_class = budget if isinstance(budget, str) else None
        if isinstance(budget, str):
            budget = BUDGET_CLASS[budget]
        self.budget = budget                # (triangles, bones) override agreed with the art lead
        self.extra = dict(extra or {})      # extra top-level meta.json fields (stage, mature_id ...)
        self.obj = None
        self.arm = None
        self.stats = {}

    # ----------------------------------------------------------- build -----
    def add(self, part, bone=None):
        """Add a Part.  With a rig, `bone` binds every vertex rigidly to that
        bone unless the part already carries weights."""
        if part is None:
            return None
        # a named bone is recorded even when the rig is only attached later in the script
        # (otherwise the part silently ends up on `root` and its clip moves nothing)
        if part.weights is None and (self.rig is not None or bone is not None):
            part.weight(bone or 'root')
        self.parts.append(part)
        return part

    def point(self, name, pos):
        self.points[name] = Vector(pos)

    @property
    def tris(self):
        return sum(p.tris for p in self.parts)

    # --------------------------------------------------------- finalize ----
    def finalize(self):
        verts, faces, fa, weights = [], [], [], []
        for p in self.parts:
            off = len(verts)
            verts.extend(p.verts)
            w = p.weights if p.weights is not None else [None] * len(p.verts)
            weights.extend(w)
            for f, a in zip(p.faces, p.fa):
                if len(set(f)) < 3:
                    continue
                faces.append(tuple(i + off for i in f))
                fa.append(a)
        # static models: anything poking under the ground is flattened onto it
        # (vine ends, root tips, rock bottoms) - cheaper than modelling it right
        if self.rig is None and self.ground:
            verts = [Vector((v.x, v.y, max(0.0, v.z))) for v in verts]
        # drop degenerate faces
        keep_f, keep_a = [], []
        for f, a in zip(faces, fa):
            n = Vector((0, 0, 0))
            for k in range(len(f)):
                p0, p1 = verts[f[k]], verts[f[(k + 1) % len(f)]]
                n += p0.cross(p1)
            if n.length > 1e-9:
                keep_f.append(f)
                keep_a.append(a)
        faces, fa = keep_f, keep_a

        mesh = bpy.data.meshes.new(self.id)
        mesh.from_pydata([tuple(v) for v in verts], [], faces)
        mesh.update()

        used = []
        for name in (PALETTE, TEAM, GLOW):
            if any(a[1] == name for a in fa):
                used.append(name)
        makers = {PALETTE: materials.palette_material,
                  TEAM: materials.team_material,
                  GLOW: lambda: materials.glow_material(self.glow)}
        for name in used:
            mesh.materials.append(makers[name]())
        for poly, a in zip(mesh.polygons, fa):
            poly.material_index = used.index(a[1])
            poly.use_smooth = bool(a[2])

        # sharp edges between smooth faces
        bm = bmesh.new()
        bm.from_mesh(mesh)
        bm.faces.ensure_lookup_table()
        for e in bm.edges:
            lf = e.link_faces
            if len(lf) == 2 and lf[0].smooth and lf[1].smooth:
                lim = min(fa[lf[0].index][3], fa[lf[1].index][3])
                try:
                    ang = lf[0].normal.angle(lf[1].normal)
                except ValueError:
                    ang = 0.0
                if ang * 57.29578 > lim:
                    e.smooth = False
        bm.to_mesh(mesh)
        bm.free()
        mesh.update()

        cols = bake_mod.bake(mesh, fa, ao_dist=self.ao_dist, ao_strength=self.ao_strength,
                             gradient=self.gradient, ground=self.ground)
        attr = mesh.color_attributes.new(materials.ATTR, 'FLOAT_COLOR', 'CORNER')
        attr.data.foreach_set('color', cols)
        mesh.color_attributes.active_color = attr
        mesh.color_attributes.render_color_index = 0

        obj = bpy.data.objects.new(self.id, mesh)
        bpy.context.scene.collection.objects.link(obj)
        self.obj = obj

        bones = 0
        if self.rig is not None:
            arm = self.rig.build_armature(self.id)
            self.arm = arm
            groups = {n: obj.vertex_groups.new(name=n) for n in self.rig.bones}
            for i, w in enumerate(weights):
                if not w:
                    w = {'root': 1.0}
                tot = sum(w.values()) or 1.0
                for bn, val in w.items():
                    if bn not in groups:
                        raise KeyError('part weighted to unknown bone %r' % bn)
                    groups[bn].add([i], val / tot, 'REPLACE')
            mod = obj.modifiers.new('Armature', 'ARMATURE')
            mod.object = arm
            obj.parent = arm
            self.rig.bake_clips()
            bones = len(self.rig.bones)

        pv = verts
        if self.rig is not None and self.rig.get_clip('idle') is not None:
            # measure units in their idle pose, not the rest pose
            self.rig.show(self.rig.get_clip('idle'), 0)
            dg = bpy.context.evaluated_depsgraph_get()
            ev = obj.evaluated_get(dg)
            tmp = bpy.data.meshes.new_from_object(ev, depsgraph=dg)
            pv = [v.co.copy() for v in tmp.vertices]
            bpy.data.meshes.remove(tmp)
            self.rig.unshow()
        # how deep does any pose dip under the ground?  (death may rest on it)
        self.sink = {}
        self.reach = None                   # largest |x|, |y| over every animated frame
        if self.rig is not None:
            rx = ry = 0.0
            for c in self.rig.clips:
                worst = (0.0, 0)
                for f in range(0, c.length + 1, 2):
                    self.rig.show(c, f)
                    dg = bpy.context.evaluated_depsgraph_get()
                    tmp = bpy.data.meshes.new_from_object(obj.evaluated_get(dg), depsgraph=dg)
                    z = min(v.co.z for v in tmp.vertices)
                    if self.kind == 'building':
                        rx = max(rx, max(abs(v.co.x) for v in tmp.vertices))
                        ry = max(ry, max(abs(v.co.y) for v in tmp.vertices))
                    bpy.data.meshes.remove(tmp)
                    if z < worst[0]:
                        worst = (z, f)
                self.sink[c.name] = worst
            self.rig.unshow()
            self.reach = (rx, ry)
        lo = Vector((min(v.x for v in pv), min(v.y for v in pv), min(v.z for v in pv)))
        hi = Vector((max(v.x for v in pv), max(v.y for v in pv), max(v.z for v in pv)))
        mesh.calc_loop_triangles()
        self.stats = {
            'triangles': len(mesh.loop_triangles),
            'bones': bones,
            'materials': used,
            'bounds_min': lo, 'bounds_max': hi,
        }
        return obj

    # ------------------------------------------------------------ checks ---
    def check(self):
        s = self.stats
        max_t, max_b = self.budget or BUDGET[self.kind]
        problems = []
        if s['triangles'] > max_t:
            problems.append('triangles %d > %d' % (s['triangles'], max_t))
        if s['bones'] > max_b:
            problems.append('bones %d > %d' % (s['bones'], max_b))
        if len(s['materials']) > MAX_MATERIALS:
            problems.append('materials %d > %d' % (len(s['materials']), MAX_MATERIALS))
        if self.kind in ('unit', 'building') and TEAM not in s['materials']:
            problems.append('no TeamColor material')
        if self.kind in ('unit', 'building', 'env') and s['bounds_min'].z < -0.02:
            problems.append('geometry below the ground: z=%.3f' % s['bounds_min'].z)
        if self.footprint and self.kind == 'building':
            fx, fz = self.footprint
            lo, hi = s['bounds_min'], s['bounds_max']
            if max(abs(lo.x), abs(hi.x)) > fx / 2 + 0.01 or max(abs(lo.y), abs(hi.y)) > fz / 2 + 0.01:
                problems.append('does not fit footprint %.1fx%.1f (x %.2f..%.2f, y %.2f..%.2f)'
                                % (fx, fz, lo.x, hi.x, lo.y, hi.y))
        reach = getattr(self, 'reach', None)
        if self.footprint and self.kind == 'building' and reach:
            fx, fz = self.footprint
            if reach[0] > fx / 2 + 0.01 or reach[1] > fz / 2 + 0.01:
                self._anim_reach = ('an animated part leaves the footprint %.1fx%.1f (reaches x %.2f, y %.2f)'
                                    % (fx, fz, reach[0], reach[1]))
        if self.rig is not None:
            names = [c.name for c in self.rig.clips]
            if self.kind == 'unit':
                for need in ('idle', 'walk', 'attack', 'death'):
                    if need not in names:
                        problems.append('missing animation %r' % need)
        warn = []
        if self.rig is not None:
            for c in self.rig.clips:
                e = self.rig.ik_error.get(c.name, 0.0)
                if e > 0.004:
                    msg = ('clip %s: foot IK target out of reach by %.3f m (the foot slides)'
                           % (c.name, e))
                    (problems if c.loop else warn).append(msg)
        for name, (z, f) in getattr(self, 'sink', {}).items():
            lim = -0.10 if name == 'death' else -0.035
            if z < lim:
                warn.append('clip %s: geometry %.2f m under the ground at frame %d' % (name, -z, f))
        if getattr(self, '_anim_reach', None):
            warn.append(self._anim_reach)
        if not self.budget and s['triangles'] > TARGET[self.kind]:
            warn.append('triangles %d above the %d target' % (s['triangles'], TARGET[self.kind]))
        return problems, warn

    # ------------------------------------------------------------ export ---
    def glb_path(self):
        return os.path.join(MODELS, KIND_DIR[self.kind], self.id + '.glb')

    def export(self):
        path = self.glb_path()
        os.makedirs(os.path.dirname(path), exist_ok=True)
        for o in bpy.context.scene.objects:
            o.select_set(False)
        self.obj.select_set(True)
        if self.arm is not None:
            self.arm.select_set(True)
            bpy.context.view_layer.objects.active = self.arm
        else:
            bpy.context.view_layer.objects.active = self.obj
        bpy.context.scene.render.fps = FPS
        bpy.context.scene.frame_set(0)
        kw = dict(filepath=path, export_format='GLB', use_selection=True, export_yup=True,
                  export_apply=False, export_normals=True, export_tangents=False,
                  export_texcoords=False, export_materials='EXPORT',
                  export_vertex_color='MATERIAL', export_all_vertex_colors=False,
                  export_cameras=False, export_lights=False, export_extras=False,
                  export_animations=self.rig is not None, export_skins=True)
        if self.rig is not None:
            kw.update(export_animation_mode='NLA_TRACKS', export_force_sampling=True,
                      export_optimize_animation_size=True, export_anim_slide_to_zero=True,
                      export_influence_nb=4, export_def_bones=False,
                      export_rest_position_armature=True, export_frame_range=False)
        bpy.ops.export_scene.gltf(**kw)
        self.write_meta()
        return path

    def meta(self):
        s = self.stats

        def g(v):   # Blender (x, y, z) -> Godot (x, z, -y)
            return [round(v.x, 4), round(v.z, 4), round(-v.y, 4)]

        lo, hi = s['bounds_min'], s['bounds_max']
        m = {
            'id': self.id, 'kind': self.kind, 'race': self.race,
            'triangles': s['triangles'], 'bones': s['bones'], 'materials': s['materials'],
            'height': round(hi.z, 3),
            'bounds': {'min': [round(lo.x, 3), round(lo.z, 3), round(-hi.y, 3)],
                       'max': [round(hi.x, 3), round(hi.z, 3), round(-lo.y, 3)]},
        }
        if self.footprint:
            m['footprint'] = list(self.footprint)
        if self.points:
            m['points'] = {k: g(v) for k, v in self.points.items()}
        if self.rig is not None:
            an = {}
            for c in self.rig.clips:
                d = {'frames': c.length, 'seconds': round(c.length / FPS, 4), 'loop': c.loop}
                if c.hit is not None:
                    d['hit_seconds'] = round(c.hit / FPS, 4)
                    d['hit_fraction'] = round(c.hit / c.length, 4)
                if c.stride is not None:
                    d['stride_m'] = round(c.stride, 4)
                an[c.name] = d
            m['fps'] = FPS
            m['animations'] = an
        if self.notes:
            m['notes'] = self.notes
        if self.budget:
            m['budget'] = list(self.budget)
        if self.budget_class:
            m['budget_class'] = self.budget_class
        m.update(self.extra)
        return m

    def write_meta(self):
        path = os.path.splitext(self.glb_path())[0] + '.meta.json'
        with open(path, 'w', newline='\n') as f:
            json.dump(self.meta(), f, indent=2)
            f.write('\n')


def reset_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    sc = bpy.context.scene
    sc.render.fps = FPS
    sc.frame_start = 0
    sc.frame_end = 60
    return sc


def parse_args():
    argv = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
    return {
        'no_preview': '--no-preview' in argv,
        'quick': '--quick' in argv,          # beauty + game-size only
        'no_export': '--no-export' in argv,
        'force': '--force' in argv,
        'only': [a.split('=', 1)[1] for a in argv if a.startswith('--only=')],
    }


def run(build, id, kind, race=None, quick=False, **opts):
    """Entry point of every asset script.  May be called several times in one
    script (variants such as <id>_sapling).  quick=True renders only the beauty
    and game-size previews for this asset."""
    args = parse_args()
    t0 = time.time()
    reset_scene()
    a = Asset(id, kind, race, **opts)
    build(a)
    a.finalize()
    problems, warn = a.check()
    s = a.stats
    print('ASSET %s kind=%s tris=%d bones=%d materials=%s height=%.2f'
          % (id, kind, s['triangles'], s['bones'], ','.join(s['materials']), s['bounds_max'].z))
    for w in warn:
        print('ASSET_WARN %s: %s' % (id, w))
    for p in problems:
        print('ASSET_ERROR %s: %s' % (id, p))
    if problems and not args['force']:
        raise SystemExit(2)
    if not args['no_export']:
        a.export()
        print('ASSET_EXPORTED %s' % a.glb_path())
    if not args['no_preview']:
        from . import preview
        preview.render_all(a, quick=args['quick'] or quick, only=args['only'])
    print('ASSET_DONE %s %.1fs' % (id, time.time() - t0))
    return a
