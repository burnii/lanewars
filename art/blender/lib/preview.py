"""Preview renderer.  For every asset, in art/previews/<kind>/:

    <id>_beauty.png        3/4 view from the game camera pitch
    <id>_sheet.png         front / three-quarter / right / back / left turnaround
    <id>_anim_<clip>.png   frame strip per animation (hit frame marked)
    <id>_game.png          1:1 "as small as on screen" shot, blue vs red

Lighting approximates the game: one warm sun with shadows + cool sky fill,
Standard view transform (no filmic), grass-coloured ground.
"""
import math
import os

import bpy
from mathutils import Vector, Matrix

from . import materials
from . import palette as pal
from .geom import TEAM

GAME_PITCH = 55.0          # camera elevation above the horizon, degrees
GAME_PX_PER_M = 28.0       # on-screen size at 2560x1440 (assumed; see art bible)
SAMPLES = 24


# ------------------------------------------------------------------ scene ---
def setup(res_x, res_y, sky=0.42, sun=2.7):
    sc = bpy.context.scene
    sc.render.engine = 'BLENDER_EEVEE_NEXT'
    sc.eevee.taa_render_samples = SAMPLES
    sc.render.resolution_x = int(res_x)
    sc.render.resolution_y = int(res_y)
    sc.render.resolution_percentage = 100
    sc.render.film_transparent = False
    sc.view_settings.view_transform = 'Standard'
    sc.view_settings.look = 'None'
    sc.render.dither_intensity = 0.0      # dither noise makes the PNGs 3x larger
    sc.render.image_settings.file_format = 'PNG'
    sc.render.image_settings.color_mode = 'RGB'
    sc.render.image_settings.compression = 90
    if sc.world is None:
        sc.world = bpy.data.worlds.new('PreviewWorld')
    w = sc.world
    w.use_nodes = True
    bg = w.node_tree.nodes.get('Background')
    skyc = pal.C('#c9dcf2')
    bg.inputs[0].default_value = (skyc[0], skyc[1], skyc[2], 1.0)
    bg.inputs[1].default_value = sky
    if 'PreviewSun' not in bpy.data.objects:
        ld = bpy.data.lights.new('PreviewSun', 'SUN')
        ld.energy = sun
        ld.color = pal.C('#fff2dc')
        ld.angle = math.radians(0.8)
        lo = bpy.data.objects.new('PreviewSun', ld)
        sc.collection.objects.link(lo)
        # light arrives from the upper front-left of the game camera
        d = Vector((-0.55, -0.50, 1.0)).normalized()
        lo.rotation_euler = d.to_track_quat('Z', 'Y').to_euler()
    if 'PreviewGround' not in bpy.data.objects:
        me = bpy.data.meshes.new('PreviewGround')
        s = 400.0
        me.from_pydata([(-s, -s, 0), (s, -s, 0), (s, s, 0), (-s, s, 0)], [], [(0, 1, 2, 3)])
        me.materials.append(materials.ground_material())
        go = bpy.data.objects.new('PreviewGround', me)
        sc.collection.objects.link(go)
    if 'PreviewCam' not in bpy.data.objects:
        cd = bpy.data.cameras.new('PreviewCam')
        co = bpy.data.objects.new('PreviewCam', cd)
        sc.collection.objects.link(co)
    cam = bpy.data.objects['PreviewCam']
    cam.data.clip_start = 0.1
    cam.data.clip_end = 1000.0
    sc.camera = cam
    return sc, cam


def view_dir(az, el):
    """Unit vector from the subject towards the camera.  az 0 = camera in
    front of the model (-Y), az 90 = at the model's right (-X)."""
    a, e = math.radians(az), math.radians(el)
    return Vector((-math.sin(a) * math.cos(e), -math.cos(a) * math.cos(e), math.sin(e)))


def _corners(objs):
    bpy.context.view_layer.update()
    pts = []
    for o in objs:
        for c in o.bound_box:
            pts.append(o.matrix_world @ Vector(c))
    return pts


def aim_ortho(cam, pts, az, el, res_x, res_y=None, margin=1.10, min_ratio=0.2, max_ratio=0.5):
    """Frame points with an orthographic camera.  With res_y=None the image
    height follows the content.  Returns (res_x, res_y)."""
    d = view_dir(az, el)
    q = (-d).to_track_quat('-Z', 'Y')
    R = q.to_matrix()
    right, up, back = R.col[0], R.col[1], R.col[2]
    xs = [p.dot(right) for p in pts]
    ys = [p.dot(up) for p in pts]
    zs = [p.dot(back) for p in pts]
    w = (max(xs) - min(xs)) * margin
    h = (max(ys) - min(ys)) * margin
    if res_y is None:
        ratio = max(min_ratio, min(max_ratio, h / max(w, 1e-6)))
        res_y = int(round(res_x * ratio / 2) * 2)
    aspect = res_x / float(res_y)
    cam.data.type = 'ORTHO'
    if aspect >= 1:
        cam.data.ortho_scale = max(w, h * aspect)
    else:
        cam.data.ortho_scale = max(h, w / aspect)
    cx, cy = (max(xs) + min(xs)) / 2, (max(ys) + min(ys)) / 2
    cam.location = right * cx + up * cy + back * (max(zs) + 50.0)
    cam.rotation_euler = q.to_euler()
    sc = bpy.context.scene
    sc.render.resolution_x, sc.render.resolution_y = int(res_x), int(res_y)
    return res_x, res_y


def aim_persp(cam, pts, az, el, lens=70.0, margin=1.12):
    d = view_dir(az, el)
    q = (-d).to_track_quat('-Z', 'Y')
    lo = Vector((min(p.x for p in pts), min(p.y for p in pts), min(p.z for p in pts)))
    hi = Vector((max(p.x for p in pts), max(p.y for p in pts), max(p.z for p in pts)))
    c = (lo + hi) / 2
    r = max((p - c).length for p in pts)
    cam.data.type = 'PERSP'
    cam.data.lens = lens
    cam.data.sensor_width = 36.0
    sc = bpy.context.scene
    fov = 2 * math.atan(18.0 / lens)
    if sc.render.resolution_y > sc.render.resolution_x:
        fov = 2 * math.atan(18.0 / lens * sc.render.resolution_x / sc.render.resolution_y)
    dist = r * margin / math.sin(fov / 2)
    cam.location = c + d * dist
    cam.rotation_euler = q.to_euler()


def render(path):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    sc = bpy.context.scene
    sc.render.filepath = path
    bpy.ops.render.render(write_still=True)
    print('PREVIEW %s' % path)


# -------------------------------------------------------------- snapshots ---
_red = {}


def _red_material():
    m = bpy.data.materials.get('TeamColorRed')
    if m is None:
        blue = bpy.data.materials.get(TEAM)
        keep = blue.name if blue else None
        m = materials.team_material(pal.TEAM_RED, name='TeamColorRed')
    return m


def snapshot(asset, clip=None, frame=0, team='blue'):
    """Freeze the asset in a pose into a new mesh datablock (shareable)."""
    if asset.rig is not None:
        asset.rig.show(clip, frame)
    dg = bpy.context.evaluated_depsgraph_get()
    ev = asset.obj.evaluated_get(dg)
    me = bpy.data.meshes.new_from_object(ev, preserve_all_data_layers=True, depsgraph=dg)
    if team == 'red':
        for i, m in enumerate(me.materials):
            if m is not None and m.name == TEAM:
                me.materials[i] = _red_material()
    return me


def place(mesh, loc=(0, 0, 0), rot_z=0.0, bucket=None):
    ob = bpy.data.objects.new('snap', mesh)
    bpy.context.scene.collection.objects.link(ob)
    ob.location = loc
    ob.rotation_euler = (0, 0, math.radians(rot_z))
    if bucket is not None:
        bucket.append(ob)
    return ob


def label(text, loc, size, cam, bucket, color=(1, 1, 1)):
    cu = bpy.data.curves.new('label', 'FONT')
    cu.body = text
    cu.size = size
    cu.align_x = 'CENTER'
    cu.align_y = 'BOTTOM'
    ob = bpy.data.objects.new('label', cu)
    bpy.context.scene.collection.objects.link(ob)
    ob.location = loc
    ob.rotation_euler = cam.rotation_euler
    cu.materials.append(materials.flat_material('Label_%d%d%d' % tuple(int(c * 9) for c in color),
                                                color, emission=1.0))
    bucket.append(ob)
    return ob


def clear(bucket):
    meshes = set()
    for ob in bucket:
        data = ob.data
        bpy.data.objects.remove(ob, do_unlink=True)
        if data is not None and data.users == 0:
            if isinstance(data, bpy.types.Mesh):
                bpy.data.meshes.remove(data)
            elif isinstance(data, bpy.types.Curve):
                bpy.data.curves.remove(data)
    bucket.clear()


def import_glb(path):
    """Import a .glb, return its root objects (used by line-ups and for scale
    references).  Imported materials keep their glTF names."""
    before = set(bpy.data.objects)
    bpy.ops.import_scene.gltf(filepath=path)
    new = [o for o in bpy.data.objects if o not in before]
    return new


# ------------------------------------------------------------------ views ---
def _out(asset, view):
    from .asset import PREVIEWS, KIND_DIR
    return os.path.join(PREVIEWS, KIND_DIR[asset.kind], '%s_%s.png' % (asset.id, view))


def _size(asset):
    lo, hi = asset.stats['bounds_min'], asset.stats['bounds_max']
    return max(hi.x - lo.x, hi.y - lo.y), hi.z


def strip_frames(clip, n=8):
    if clip.loop:
        fr = [round(i * clip.length / n) for i in range(n)]
    else:
        fr = [round(i * clip.length / (n - 1)) for i in range(n)]
    if clip.hit is not None:
        fr.append(clip.hit)
    return sorted(set(fr))


def render_all(asset, quick=False, only=()):
    def want(v):
        if only:
            return any(v.startswith(o) for o in only)
        if quick:
            return v in ('beauty', 'game')
        return True

    asset.obj.hide_render = True
    if asset.arm is not None:
        asset.arm.hide_render = True
    bucket = []
    width, height = _size(asset)
    rest_clip = asset.rig.get_clip('idle') if asset.rig is not None else None

    # -- beauty ---------------------------------------------------------------
    if want('beauty'):
        sc, cam = setup(720, 720)
        place(snapshot(asset, rest_clip, 0), bucket=bucket)
        aim_ortho(cam, _corners(bucket), 38, GAME_PITCH - 10, 720, 720, margin=1.12)
        render(_out(asset, 'beauty'))
        clear(bucket)

    # -- turnaround -------------------------------------------------------------
    if want('sheet'):
        sc, cam = setup(1500, 500)
        me = snapshot(asset, rest_clip, 0)
        gap = max(width, height * 0.6) * 1.25
        el = 14.0
        names = [('front', 0), ('3/4', 45), ('right', 90), ('back', 180), ('left', -90)]
        if asset.kind == 'building':
            names = [('front', 0), ('3/4', 45), ('right', 90), ('back', 180), ('top', None)]
        pts = []
        for i, (nm, rz) in enumerate(names):
            if rz is None:
                continue
            place(me, (i * gap, 0, 0), rz, bucket)
        pts = _corners(bucket)
        if asset.kind == 'building':
            # 5th tile: straight-down plan view, tipped up to face the camera
            ob = place(me, (4 * gap, 0, height * 0.5), 0, bucket)
            ob.rotation_euler = (math.radians(90 - el), 0, 0)
            pts = _corners(bucket)
        aim_ortho(cam, pts, 0, el, 1500, None, margin=1.12)
        lbl = []
        for i, (nm, rz) in enumerate(names):
            label(nm, Vector((i * gap, -width * 0.6 - height * 1.1, 0.0)), height * 0.075, cam, lbl)
        aim_ortho(cam, pts + _corners(lbl), 0, el, 1500, None, margin=1.08)
        render(_out(asset, 'sheet'))
        clear(lbl)
        clear(bucket)

    # -- animation strips -------------------------------------------------------
    if asset.rig is not None:
        for clip in asset.rig.clips:
            if not want('anim_' + clip.name):
                continue
            sc, cam = setup(1600, 440)
            az, el = 62.0, 16.0
            d = view_dir(az, el)
            right = (-d).to_track_quat('-Z', 'Y').to_matrix().col[0]
            frames = strip_frames(clip)
            gap = max(width * 1.15, height * 0.75)
            if clip.name == 'death':
                gap = max(gap, height * 1.15)
            lbl = []
            for i, f in enumerate(frames):
                pos = right * (i * gap)
                place(snapshot(asset, clip, f), pos, 0, bucket)
            pts = _corners(bucket)
            aim_ortho(cam, pts, az, el, 1600, None, margin=1.10)
            toward = Vector((d.x, d.y, 0)).normalized()
            for i, f in enumerate(frames):
                pos = right * (i * gap) + toward * (width * 0.6 + height * 0.5)
                hit = clip.hit is not None and f == clip.hit
                txt = ('HIT f%d' % f) if hit else ('f%d' % f)
                label(txt, pos, height * 0.085, cam, lbl, (1.0, 0.85, 0.2) if hit else (1, 1, 1))
            extra = ''
            if clip.stride:
                extra = '  stride %.2f m/cycle' % clip.stride
            title = '%s  %s  %d frames = %.2f s%s%s' % (
                asset.id, clip.name, clip.length, clip.length / 30.0,
                '  loop' if clip.loop else '', extra)
            aim_ortho(cam, pts + _corners(lbl), az, el, 1600, None, margin=1.06)
            render(_out(asset, 'anim_' + clip.name))
            clear(lbl)
            clear(bucket)
        asset.rig.unshow()

    # -- game size --------------------------------------------------------------
    if want('game'):
        game_shot(asset, bucket)
        clear(bucket)

    asset.obj.hide_render = False
    if asset.arm is not None:
        asset.arm.hide_render = False


def game_camera(cam, res_x, res_y, centre=(0, 0, 0), ppm=GAME_PX_PER_M):
    d = view_dir(0, GAME_PITCH)
    q = (-d).to_track_quat('-Z', 'Y')
    cam.data.type = 'ORTHO'
    cam.data.ortho_scale = res_x / ppm
    cam.location = Vector(centre) + d * 80.0
    cam.rotation_euler = q.to_euler()
    sc = bpy.context.scene
    sc.render.resolution_x, sc.render.resolution_y = res_x, res_y


def _scale_refs(bucket, positions, rot_z):
    """Drop exported militia next to a building as a size reference."""
    from .asset import MODELS
    path = os.path.join(MODELS, 'units', 'militia.glb')
    if not os.path.exists(path):
        return
    for (x, y) in positions:
        objs = import_glb(path)
        roots = [o for o in objs if o.parent is None]
        for r in roots:
            r.rotation_mode = 'XYZ'
            r.location = (x, y, 0)
            r.rotation_euler = (0, 0, math.radians(rot_z))
        bucket.extend(objs)


def game_shot(asset, bucket):
    """1:1 pixels.  World X is the lane; the camera looks from -Y (Godot +Z).
    Blue marches towards +X, red towards -X."""
    res_x, res_y = 960, 420
    sc, cam = setup(res_x, res_y)
    game_camera(cam, res_x, res_y)
    kind = asset.kind
    if kind == 'unit':
        rig = asset.rig
        walk, attack, idle = rig.get_clip('walk'), rig.get_clip('attack'), rig.get_clip('idle')
        for team, sgn, rz in (('blue', -1, 90), ('red', 1, -90)):
            poses = [snapshot(asset, walk, f, team) for f in (0, 6, 12, 18)]
            hitp = snapshot(asset, attack, attack.hit or 0, team)
            windup = snapshot(asset, attack, max(0, (attack.hit or 0) - 5), team)
            idl = snapshot(asset, idle, 0, team)
            # spacing follows the unit's own footprint: a 1.5 m unit keeps the old block of
            # 4 x 3, a wide one (knight, treant, elder walker) gets room and fewer columns
            ext = asset.stats['bounds_max'] - asset.stats['bounds_min']
            sp = max(1.0, max(ext.x, ext.y) / 1.5)
            cols = 4 if sp < 1.15 else max(1, min(4, int(round(4 / sp))))
            k = 0
            for col in range(cols):
                for row in range(3):
                    x = sgn * (3.6 * min(sp, 1.4) + col * 2.3 * sp + (row % 2) * 0.7)
                    y = (row - 1) * 2.2 * min(sp, 2.2) + (col % 2) * 0.4
                    place(poses[k % 4], (x, y, 0), rz, bucket)
                    k += 1
            place(hitp, (sgn * 0.9, -1.2, 0), rz, bucket)
            place(windup, (sgn * 1.1, 1.3, 0), rz, bucket)
            place(idl, (sgn * 14.5, -1.5, 0), rz, bucket)
            place(idl, (sgn * 15.6, 1.0, 0), 0, bucket)
    elif kind == 'building':
        fx = (asset.footprint or (4, 4))[0]
        for team, sgn in (('blue', -1), ('red', 1)):
            me = snapshot(asset, None, 0, team)
            place(me, (sgn * (fx / 2 + 3.0), 0.5, 0), 0, bucket)
        _scale_refs(bucket, [(-1.0, -0.8), (-1.6, 1.2)], 90)
        _scale_refs(bucket, [(1.0, -0.8), (1.6, 1.2)], -90)
    else:
        me = snapshot(asset, None, 0)
        # env or projectile that wears team colour: blue on the left half, red on the right
        teamed = 'TeamColor' in (asset.stats.get('materials') or [])
        me_red = snapshot(asset, None, 0, 'red') if teamed else me
        import random
        rng = random.Random(3)
        for i in range(9):
            x = -13.5 + i * 3.4 + rng.uniform(-0.5, 0.5)
            y = rng.uniform(-2.5, 2.5)
            ob = place(me if i < 5 else me_red, (x, y, 0.0 if kind == 'env' else 1.2),
                       rng.uniform(0, 360), bucket)
        _scale_refs(bucket, [(0.0, -3.5)], 90)
    render(_out(asset, 'game'))
