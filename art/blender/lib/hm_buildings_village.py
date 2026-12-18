"""Highmark village check (artist B): every Highmark building re-imported
from its exported .glb into one scene, at game size and in a close view.

    blender --background --python art/blender/lib/hm_buildings_village.py

Writes art/previews/buildings/highmark_village_game.png (game camera, 1:1
pixels, the size a player sees) and highmark_village_beauty.png.  The bread
chain stands together (Farm - Mill - Bakery), the military buildings in one
row so they can be told apart side by side, Market next to its upgrade.
"""
import os
import sys

sys.path.insert(0, os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), '..')))
import bpy  # noqa: E402
from lib import preview  # noqa: E402
from lib.asset import MODELS, PREVIEWS, reset_scene  # noqa: E402
from lib.glbtools import Imported  # noqa: E402

_cache = {}
bucket = []


def put(kind, name, loc, rot_z=0.0, anim=None, frame=0, team='blue'):
    key = (kind, name)
    if key not in _cache:
        path = os.path.join(MODELS, kind, name + '.glb')
        if not os.path.exists(path):
            print('VILLAGE missing', path)
            _cache[key] = None
        else:
            imp = Imported(path)
            imp.hide()
            _cache[key] = (imp, {})
    e = _cache[key]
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
    preview.setup(1600, 900)
    put('buildings', 'highmark_castle', (-15.0, 0.0, 0))
    # military row (back)
    for i, b in enumerate(('barracks', 'archery_range', 'stable', 'monastery', 'siege_workshop')):
        put('buildings', b, (-7.0 + i * 5.0, 6.0, 0))
    # economy row (middle): market, its upgrade, quarry
    put('buildings', 'market', (-7.0, 0.5, 0))
    put('buildings', 'guild_hall', (-2.0, 0.5, 0))
    put('buildings', 'quarry', (3.0, 0.5, 0))
    # bread chain (front), cells next to each other
    put('buildings', 'farm', (-7.0, -5.0, 0))
    put('buildings', 'mill', (-3.0, -5.0, 0), anim='work', frame=20)
    put('buildings', 'bakery', (1.0, -5.0, 0))
    put('env', 'highmark_oak', (8.5, 0.0, 0), 40)
    put('env', 'highmark_oak', (6.5, -5.5, 0), 160)
    for i in range(4):
        put('env', 'highmark_fence', (-9.5 + i * 2.0, -7.6, 0))
    for i, (x, y) in enumerate(((7.0, -2.5), (8.2, -3.2), (9.4, -2.4), (10.6, -3.1), (11.8, -2.6))):
        put('units', 'militia', (x, y, 0), 90, 'walk', (i * 5) % 24)
    for i, (x, y) in enumerate(((7.4, 2.6), (8.6, 3.1))):
        put('units', 'longbowman', (x, y, 0), 90, 'idle', 0)

    sc, cam = preview.setup(1600, 900)
    preview.aim_ortho(cam, preview._corners(bucket), 16, 42, 1600, 900, margin=1.03)
    preview.render(os.path.join(PREVIEWS, 'buildings', 'highmark_village_beauty.png'))
    preview.game_camera(cam, 1100, 620, centre=(-2.5, 0.6, 0))
    preview.render(os.path.join(PREVIEWS, 'buildings', 'highmark_village_game.png'))


main()
