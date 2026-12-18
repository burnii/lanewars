"""Line-up of everything that exists: every exported .glb re-imported into one
sunny scene.  Missing assets are skipped, so it can be run at any time.

    blender --background --python art/blender/render_lineup.py

Writes into art/previews/:
    lineup_beauty.png   both bases, three-quarter view
    lineup_clash.png    close-up of the armies meeting in the lane
    lineup_verdant.png  close-up of the Verdant Choir base (mature row behind, saplings in front)
    lineup_highmark.png close-up of the Highmark base
    lineup_game.png     game camera (55 degrees, 28 px per metre, 2048 x 1080)

Because it loads the shipped files it also proves the look survives the glTF
round trip.  Highmark plays blue on the left, Verdant Choir red on the right.
"""
import math
import os
import random
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bpy  # noqa: E402
from mathutils import Vector  # noqa: E402
from lib import preview  # noqa: E402
from lib.asset import MODELS, PREVIEWS, reset_scene  # noqa: E402
from lib.glbtools import Imported  # noqa: E402

_cache = {}
bucket = []

HM_BUILDINGS = ['barracks', 'archery_range', 'stable', 'monastery', 'siege_workshop', 'market',
                'guild_hall', 'quarry', 'farm', 'mill', 'bakery']
VD_BUILDINGS = ['bramble_nest', 'pollen_spire', 'root_hollow', 'moonpetal_shrine', 'ancient_seed',
                'sap_well']


def exists(kind, name):
    return os.path.exists(os.path.join(MODELS, kind, name + '.glb'))


def glb(kind, name):
    key = (kind, name)
    if key not in _cache:
        if not exists(kind, name):
            _cache[key] = None
        else:
            try:
                imp = Imported(os.path.join(MODELS, kind, name + '.glb'))
                imp.hide()
                _cache[key] = (imp, {})
            except Exception as ex:              # a half-written file from a running build
                print('LINEUP_SKIP %s/%s: %s' % (kind, name, ex))
                _cache[key] = None
    return _cache[key]


def put(kind, name, loc, rot_z=0.0, anim=None, frame=0, team='blue'):
    """Place one copy.  Returns the placed objects ([] when the asset is missing)."""
    e = glb(kind, name)
    if e is None:
        return []
    imp, snaps = e
    k = (anim, frame, team)
    if k not in snaps:
        try:
            snaps[k] = imp.snapshot(anim, frame, team)
        except Exception:
            snaps[k] = imp.snapshot(None, 0, team)
    return [preview.place(me, loc, rot_z, bucket) for me in snaps[k]]


def row(kind, names, x, y, step, team, gap=0.8):
    """Lay assets out along X starting at x, each centred on its own width."""
    for n in names:
        obs = put(kind, n, (x, y, 0), 0, team=team)
        if not obs:
            continue
        bpy.context.view_layer.update()
        w = max(max(o.dimensions.x for o in obs), 1.0)
        for o in obs:
            o.location.x += step * w / 2
        x += step * (w + gap)
    return x


def squad(name, x, ys, facing, team, clips=('walk',), frames=(0, 6, 12, 18), xs=0.0):
    for i, y in enumerate(ys):
        put('units', name, (x + (i % 2) * xs, y, 0), facing, clips[i % len(clips)],
            frames[i % len(frames)], team)


def main():
    reset_scene()
    preview.setup(1600, 900)
    envs = sorted(f[:-4] for f in os.listdir(os.path.join(MODELS, 'env')) if f.endswith('.glb'))
    projs = sorted(f[:-4] for f in os.listdir(os.path.join(MODELS, 'projectiles')) if f.endswith('.glb'))

    # ---------------- Highmark, blue, marching towards +X ----------------------
    put('buildings', 'highmark_castle', (-31.5, 0.0, 0), 0)
    hm = [b for b in HM_BUILDINGS if exists('buildings', b)]
    for i, b in enumerate(hm):
        put('buildings', b, (-25.5 + (i // 2) * 4.4, 9.0 if i % 2 == 0 else -9.0, 0), 0)
    squad('militia', -2.4, (-3.0, -1.2, 0.6, 2.4), 90, 'blue', ('attack',), (12, 7, 12, 3), xs=-0.5)
    squad('militia', -4.2, (-3.0, -1.2, 0.6, 2.4), 90, 'blue', ('walk',), (0, 5, 10, 15), xs=-0.5)
    squad('longbowman', -7.0, (-3.4, -1.6, 0.2, 2.0, 3.6), 90, 'blue', ('attack',), (10, 12, 4, 16, 10))
    squad('knight', -10.5, (-2.4, 0.4, 3.0), 90, 'blue', ('walk', 'attack'), (4, 12, 14))
    squad('monk', -13.6, (-1.6, 1.8), 90, 'blue', ('cast', 'walk'), (18, 6))
    squad('trebuchet', -17.5, (0.0,), 90, 'blue', ('attack',), (12,))

    # ---------------- Verdant Choir, red, marching towards -X -------------------
    put('buildings', 'verdant_castle', (31.5, -0.5, 0), 0, team='red')
    for i, b in enumerate(VD_BUILDINGS):
        x = 5.5 + i * 4.2
        put('buildings', b, (x, 9.0, 0), 0, team='red')                  # mature row, behind
        put('buildings', b + '_sapling', (x, -9.0, 0), 0, team='red')    # sapling row, in front
    squad('thornling', 1.4, (-3.0, -1.2, 0.6, 2.4), -90, 'red', ('attack',), (8, 12, 5, 12), xs=0.5)
    squad('thornling', 3.1, (-3.0, -1.2, 0.6, 2.4), -90, 'red', ('walk',), (0, 5, 10, 15), xs=0.5)
    squad('seedcaster', 5.6, (-3.4, -1.6, 0.2, 2.0, 3.6), -90, 'red', ('attack',), (8, 12, 4, 14, 10))
    squad('mossback_treant', 9.0, (-2.6, 0.2, 3.0), -90, 'red', ('walk', 'attack', 'walk'), (4, 12, 16))
    squad('bloom_oracle', 12.6, (-1.6, 1.8), -90, 'red', ('cast', 'walk'), (16, 6))
    squad('elder_walker', 17.5, (0.0,), -90, 'red', ('walk',), (8,))

    # ---------------- environment: Highmark set left, Verdant set right, neutral between ---
    hm_env = [e for e in envs if e.startswith('highmark')]
    vd_env = [e for e in envs if e.startswith('verdant')]
    other = [e for e in envs if e not in hm_env and e not in vd_env]
    row('env', hm_env[::2], -2.0, 14.5, -1, 'blue')
    row('env', hm_env[1::2], -2.0, -14.5, -1, 'blue')
    row('env', vd_env[::2], 2.0, 15.0, 1, 'red')
    row('env', vd_env[1::2], 2.0, -15.0, 1, 'red')
    row('env', other[::2], -8.0, 19.5, 1, 'blue', gap=1.2)
    row('env', other[1::2], -8.0, -19.5, 1, 'blue', gap=1.2)

    # projectiles in the air over the lane
    for i, p in enumerate(projs):
        e = glb('projectiles', p)
        if e:
            x = -6.0 + i * 12.0 / max(1, len(projs) - 1)
            for me in e[0].snapshot():
                ob = preview.place(me, (x, -5.6 + (i % 2) * 11.2, 2.4), 90, bucket)
                ob.rotation_euler = (math.radians(10 - 4 * i), 0, math.radians(90 if x < 0 else -90))

    sc, cam = preview.setup(1600, 900)
    bpy.context.view_layer.update()
    preview.aim_ortho(cam, preview._corners(bucket), 16, 40, 1920, 1080, margin=1.02)
    preview.render(os.path.join(PREVIEWS, 'lineup_beauty.png'))

    mid = [o for o in bucket if abs(o.location.x) < 8.0 and abs(o.location.y) < 4.6
           and o.dimensions.z < 3.0]
    if mid:
        preview.aim_ortho(cam, preview._corners(mid), 20, 32, 1400, 700, margin=1.02)
        preview.render(os.path.join(PREVIEWS, 'lineup_clash.png'))

    vd = [o for o in bucket if o.location.x > 4.0 and abs(o.location.y) < 12.5]
    if vd:
        preview.aim_ortho(cam, preview._corners(vd), -24, 36, 1600, 1000, margin=1.02)
        preview.render(os.path.join(PREVIEWS, 'lineup_verdant.png'))
    hmo = [o for o in bucket if o.location.x < -4.0 and abs(o.location.y) < 12.5]
    if hmo:
        preview.aim_ortho(cam, preview._corners(hmo), 24, 36, 1600, 1000, margin=1.02)
        preview.render(os.path.join(PREVIEWS, 'lineup_highmark.png'))

    preview.game_camera(cam, 2048, 1080, centre=(0.0, 0.0, 0))
    preview.render(os.path.join(PREVIEWS, 'lineup_game.png'))


main()
