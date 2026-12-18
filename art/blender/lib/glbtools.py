"""Re-import exported .glb files: used by verify_glb.py (round-trip checks) and
render_lineup.py (pictures made from the shipped files, not from the
generator's in-memory scene)."""
import math
import os

import bpy
from mathutils import Vector

from . import materials
from . import palette as pal


def read_gltf_json(path):
    """The JSON chunk of a .glb, without Blender's importer in between."""
    import json
    import struct
    with open(path, 'rb') as f:
        magic, version, length = struct.unpack('<4sII', f.read(12))
        clen, ctype = struct.unpack('<I4s', f.read(8))
        return json.loads(f.read(clen).decode('utf-8'))


def gltf_stats(path):
    g = read_gltf_json(path)
    tris = 0
    color0 = True
    for m in g.get('meshes', []):
        for p in m['primitives']:
            tris += g['accessors'][p['indices']]['count'] // 3
            color0 = color0 and 'COLOR_0' in p['attributes']
    team = None
    for m in g.get('materials', []):
        if m['name'] == 'TeamColor':
            team = m.get('pbrMetallicRoughness', {}).get('baseColorFactor')
    return {
        'triangles': tris,
        'color0': color0,
        'materials': [m['name'] for m in g.get('materials', [])],
        'animations': {a['name']: max(g['accessors'][s['input']]['max'][0] for s in a['samplers'])
                       for a in g.get('animations', [])},
        'joints': max([len(s['joints']) for s in g.get('skins', [])] or [0]),
        'skins': len(g.get('skins', [])),
        'team_base_color': team,
        'has_textures': bool(g.get('textures') or g.get('images')),
    }


class Imported:
    def __init__(self, path):
        before_o = set(bpy.data.objects)
        before_a = set(bpy.data.actions)
        try:
            bpy.ops.import_scene.gltf(filepath=path, disable_bone_shape=True)
        except TypeError:
            bpy.ops.import_scene.gltf(filepath=path)
        self.path = path
        self.objects = [o for o in bpy.data.objects if o not in before_o]
        # the importer may add an 'Icosphere' helper as a bone display shape
        for o in list(self.objects):
            if o.type == 'MESH' and o.name.split('.')[0] == 'Icosphere':
                self.objects.remove(o)
                bpy.data.objects.remove(o, do_unlink=True)
        self.actions = {a.name.split('.')[0]: a for a in bpy.data.actions if a not in before_a}
        self.meshes = [o for o in self.objects if o.type == 'MESH']
        self.armatures = [o for o in self.objects if o.type == 'ARMATURE']
        self.roots = [o for o in self.objects if o.parent is None]

    def pose(self, anim=None, frame=0):
        for arm in self.armatures:
            ad = arm.animation_data or arm.animation_data_create()
            for tr in ad.nla_tracks:
                tr.mute = True
            act = self.actions.get(anim) if anim else None
            ad.action = act
            if act is not None and hasattr(ad, 'action_slot') and len(act.slots):
                try:
                    ad.action_slot = act.slots[0]
                except Exception:
                    pass
            if act is None:
                for pb in arm.pose.bones:
                    pb.location = (0, 0, 0)
                    pb.rotation_quaternion = (1, 0, 0, 0)
                    pb.rotation_euler = (0, 0, 0)
                    pb.scale = (1, 1, 1)
        bpy.context.scene.frame_set(int(frame))
        bpy.context.view_layer.update()

    def snapshot(self, anim=None, frame=0, team='blue'):
        """Evaluated copies of every mesh in world space (joined list)."""
        self.pose(anim, frame)
        dg = bpy.context.evaluated_depsgraph_get()
        out = []
        for o in self.meshes:
            ev = o.evaluated_get(dg)
            me = bpy.data.meshes.new_from_object(ev, preserve_all_data_layers=True, depsgraph=dg)
            me.transform(o.matrix_world)
            if team == 'red':
                for i, m in enumerate(me.materials):
                    if m is not None and m.name.split('.')[0] == 'TeamColor':
                        me.materials[i] = red_material(m)
            out.append(me)
        return out

    def hide(self):
        for o in self.objects:
            o.hide_render = True

    def world_points(self, anim=None, frame=0):
        pts = []
        for me in self.snapshot(anim, frame):
            pts.extend(v.co.copy() for v in me.vertices)
            bpy.data.meshes.remove(me)
        return pts

    def triangles(self):
        n = 0
        for o in self.meshes:
            o.data.calc_loop_triangles()
            n += len(o.data.loop_triangles)
        return n

    def material_names(self):
        names = []
        for o in self.meshes:
            for m in o.data.materials:
                if m is not None:
                    b = m.name.split('.')[0]
                    if b not in names:
                        names.append(b)
        return names

    def bone_count(self):
        return sum(len(a.data.bones) for a in self.armatures)

    def has_vertex_colors(self):
        return all(len(o.data.color_attributes) > 0 for o in self.meshes)


_red = {}


def red_material(src):
    """Copy of an imported TeamColor material with the base colour swapped."""
    if 'red' in _red:
        return _red['red']
    m = src.copy()
    m.name = 'TeamColorRed'
    c = pal.TEAM_RED
    for n in m.node_tree.nodes:
        if n.type == 'BSDF_PRINCIPLED' and not n.inputs['Base Color'].is_linked:
            n.inputs['Base Color'].default_value = (c[0], c[1], c[2], 1)
        if n.type in ('MIX', 'MIX_RGB'):
            for inp in n.inputs:
                if inp.type == 'RGBA' and not inp.is_linked:
                    inp.default_value = (c[0], c[1], c[2], 1)
        if n.type == 'RGB':
            n.outputs[0].default_value = (c[0], c[1], c[2], 1)
    _red['red'] = m
    return m


def team_base_color(obj_mesh):
    """Base colour factor of the imported TeamColor material (linear rgb)."""
    for m in obj_mesh.data.materials:
        if m is not None and m.name.split('.')[0] == 'TeamColor':
            for n in m.node_tree.nodes:
                if n.type in ('MIX', 'MIX_RGB'):
                    for inp in n.inputs:
                        if inp.type == 'RGBA' and not inp.is_linked:
                            v = inp.default_value
                            if abs(v[0] - v[2]) > 0.05:
                                return (v[0], v[1], v[2])
                if n.type == 'BSDF_PRINCIPLED' and not n.inputs['Base Color'].is_linked:
                    v = n.inputs['Base Color'].default_value
                    return (v[0], v[1], v[2])
    return None
