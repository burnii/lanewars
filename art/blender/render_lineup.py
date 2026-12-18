"""Style-lock line-up: every exported .glb re-imported into one sunny scene.

    blender --background --python art/blender/render_lineup.py

Writes art/previews/lineup_beauty.png (close three-quarter view) and
art/previews/lineup_game.png (game camera, 1:1 pixels).  Because it loads the
shipped files it also proves the look survives the glTF round trip.
Highmark plays blue on the left, Verdant Choir red on the right.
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


def glb(kind, name):
    key = (kind, name)
    if key not in _cache:
        path = os.path.join(MODELS, kind, name + '.glb')
        if not os.path.exists(path):
            _cache[key] = None
        else:
            imp = Imported(path)
            imp.hide()
            _cache[key] = (imp, {})
    return _cache[key]


def put(kind, name, loc, rot_z=0.0, anim=None, frame=0, team='blue'):
    e = glb(kind, name)
    if e is None:
        return
    imp, snaps = e
    k = (anim, frame, team)
    if k not in snaps:
        snaps[k] = imp.snapshot(anim, frame, team)
    for me in snaps[k]:
        preview.place(me, loc, rot_z, bucket)


def main():
    reset_scene()
    rng = random.Random(5)
    preview.setup(1600, 900)

    # ---------------- Highmark, blue, marching towards +X ----------------------
    put('buildings', 'highmark_castle', (-17.5, 3.5, 0))
    put('buildings', 'barracks', (-9.5, 6.0, 0))
    put('buildings', 'barracks', (-10.5, -6.0, 0))
    put('env', 'highmark_oak', (-13.5, -9.5, 0), 20)
    put('env', 'highmark_oak', (-5.5, 9.0, 0), 140)
    put('env', 'highmark_oak', (-22.0, -6.0, 0), 250)
    for i in range(5):
        put('env', 'highmark_fence', (-15.0 + i * 2.0, 10.6, 0))
    k = 0
    for col in range(4):
        for row in range(4):
            x = -2.4 - col * 1.7 - (row % 2) * 0.5
            y = -3.0 + row * 1.8 + rng.uniform(-0.2, 0.2)
            if col == 0:
                put('units', 'militia', (x, y, 0), 90, 'attack', (12, 7, 12, 3)[row])
            else:
                put('units', 'militia', (x, y, 0), 90, 'walk', (k * 5) % 24)
            k += 1
    for i in range(6):
        x = -10.2 - (i % 2) * 1.3
        y = -3.2 + i * 1.35
        put('units', 'longbowman', (x, y, 0), 90, 'attack', (10, 12, 4, 16, 10, 0)[i])
    for (x, y, z, pitch) in ((-6.0, 0.4, 2.3, 12), (-2.5, -1.2, 2.6, 0), (0.2, 1.6, 2.1, -14)):
        e = glb('projectiles', 'arrow')
        if e:
            for me in e[0].snapshot():
                ob = preview.place(me, (x, y, z), 90, bucket)
                ob.rotation_euler = (math.radians(pitch), 0, math.radians(90))

    # ---------------- Verdant Choir, red, marching towards -X -------------------
    put('buildings', 'bramble_nest', (9.5, 6.0, 0), 0, team='red')
    put('buildings', 'bramble_nest', (15.0, -1.0, 0), 0, team='red')
    put('buildings', 'bramble_nest', (10.0, -7.0, 0), 0, team='red')
    for (x, y, r) in ((5.5, 9.5, 0), (13.5, -9.0, 120), (18.5, 6.5, 230), (20.0, -5.0, 40)):
        put('env', 'verdant_glowbulb', (x, y, 0), r)
    for (x, y, r) in ((12.5, 10.0, 0), (5.0, -9.5, 90), (19.5, 1.5, 200)):
        put('env', 'verdant_mossy_stone', (x, y, 0), r)
    k = 0
    for col in range(4):
        for row in range(4):
            x = 1.4 + col * 1.6 + (row % 2) * 0.5
            y = -3.0 + row * 1.8 + rng.uniform(-0.2, 0.2)
            if col == 0:
                put('units', 'thornling', (x, y, 0), -90, 'attack', (8, 12, 5, 12)[row], 'red')
            else:
                put('units', 'thornling', (x, y, 0), -90, 'walk', (k * 5) % 24, 'red')
            k += 1

    sc, cam = preview.setup(1600, 900)
    preview.aim_ortho(cam, preview._corners(bucket), 16, 38, 1600, 900, margin=1.03)
    preview.render(os.path.join(PREVIEWS, 'lineup_beauty.png'))

    # close-up on the clash in the middle
    mid = [o for o in bucket if abs(o.location.x) < 8.5 and abs(o.location.y) < 4.5
           and o.dimensions.z < 3.0]
    preview.aim_ortho(cam, preview._corners(mid), 20, 32, 1400, 700, margin=1.02)
    preview.render(os.path.join(PREVIEWS, 'lineup_clash.png'))

    preview.game_camera(cam, 1280, 720, centre=(-1.0, 0.5, 0))
    preview.render(os.path.join(PREVIEWS, 'lineup_game.png'))


main()
