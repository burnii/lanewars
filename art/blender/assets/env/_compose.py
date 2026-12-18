"""Set-dressing compositions and the env kit overview, rendered from the
exported .glb files (not from generator scenes).  Not an asset: the leading
underscore keeps build_all.py from treating it as one.

    blender --background --python art/blender/assets/env/_compose.py -- kit
    blender --background --python art/blender/assets/env/_compose.py -- highmark
    blender --background --python art/blender/assets/env/_compose.py -- verdant
    blender --background --python art/blender/assets/env/_compose.py -- states

Writes art/previews/env/env_kit_overview.png, env_compose_highmark_corner.png,
env_compose_verdant_corner.png (+ _close variants) and
art/previews/buildings/building_states_overview.png.

Field geometry comes from game/data/map.json the same way the client's
BattlefieldLayout does it: build zone = zoneCols x cell deep along the lane,
field width = zoneRows x cell, units stay within laneHalfWidthMm of the
centre line.  Blender X = along the lane, Blender Y = across (camera at -Y,
i.e. Godot +Z is the near edge of the screen).
"""
import json
import math
import os
import random
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(HERE, '..', '..'))
import bpy  # noqa: E402
from lib import preview  # noqa: E402
from lib.asset import MODELS, PREVIEWS, ROOT, reset_scene  # noqa: E402
from lib.glbtools import Imported  # noqa: E402

_cache = {}
bucket = []


def glb(kind, name):
    key = (kind, name)
    if key not in _cache:
        path = os.path.join(MODELS, kind, name + '.glb')
        if not os.path.exists(path):
            print('COMPOSE missing %s/%s' % (kind, name))
            _cache[key] = None
        else:
            imp = Imported(path)
            imp.hide()
            _cache[key] = (imp, {})
    return _cache[key]


def put(kind, name, loc, rot_z=0.0, anim=None, frame=0, team='blue', s=1.0):
    e = glb(kind, name)
    if e is None:
        return
    imp, snaps = e
    k = (anim, frame, team)
    if k not in snaps:
        snaps[k] = imp.snapshot(anim, frame, team)
    for me in snaps[k]:
        ob = preview.place(me, loc, rot_z, bucket)
        ob.scale = (s, s, s)


def field():
    with open(os.path.join(ROOT, 'game', 'data', 'map.json')) as f:
        m = json.load(f)
    cell = m['cellSizeMm'] / 1000.0
    return dict(cell=cell, zone=m['zoneCols'] * cell, width=m['zoneRows'] * cell,
                lane=m['laneLengthMm'] / 1000.0,
                half=m.get('steering', {}).get('laneHalfWidthMm', 6000) / 1000.0,
                castle=m.get('castleCell', {'x': 0, 'y': 3}))


def scatter(rng, names, n, x0, x1, y0, y1, smin=0.85, smax=1.2, avoid=()):
    for _ in range(n):
        for _try in range(20):
            x, y = rng.uniform(x0, x1), rng.uniform(y0, y1)
            if not any(ax0 <= x <= ax1 and ay0 <= y <= ay1 for (ax0, ax1, ay0, ay1) in avoid):
                break
        put('env', rng.choice(names), (x, y, 0), rng.uniform(0, 360), s=rng.uniform(smin, smax))


# ------------------------------------------------------------------ kit ---
KIT = [
    ['highmark_oak', 'highmark_birch', 'highmark_pine', 'highmark_cottage', 'highmark_well',
     'highmark_signpost'],
    ['highmark_bush_a', 'highmark_bush_b', 'highmark_haybales', 'highmark_wheat_patch',
     'highmark_wall', 'highmark_wall_corner', 'highmark_wall_broken', 'highmark_fence',
     'highmark_barrels', 'highmark_crates', 'highmark_flowers_a', 'highmark_flowers_b'],
    ['verdant_twisted_tree_a', 'verdant_twisted_tree_b', 'verdant_mushrooms_a', 'verdant_root_arch',
     'verdant_hanging_vines', 'verdant_glowbulb'],
    ['verdant_mushrooms_b', 'verdant_ferns_a', 'verdant_ferns_b', 'verdant_stone_a',
     'verdant_stone_b', 'verdant_mossy_stone', 'verdant_glowflowers'],
    ['ruined_watchtower', 'rock_large', 'rock_medium', 'rock_small', 'lane_stone_a',
     'lane_stone_b', 'grass_tuft_a', 'grass_tuft_b', 'grass_tuft_c'],
]


def kit():
    y = 0.0
    for row in KIT:
        x = 0.0
        depth = 0.0
        for name in row:
            meta = os.path.join(MODELS, 'env', name + '.meta.json')
            if not os.path.exists(meta):
                continue
            b = json.load(open(meta))['bounds']
            w = b['max'][0] - b['min'][0]
            d = b['max'][2] - b['min'][2]
            x += w / 2 + 0.6
            put('env', name, (x - (b['max'][0] + b['min'][0]) / 2, y, 0))
            x += w / 2 + 0.6
            depth = max(depth, d)
        y += depth + 1.8
    sc, cam = preview.setup(1800, 1100)
    preview.aim_ortho(cam, preview._corners(bucket), 15, 40, 1800, 1100, margin=1.03)
    preview.render(os.path.join(PREVIEWS, 'env', 'env_kit_overview.png'))


# ------------------------------------------------------------ buildings ---
def states():
    x = 0.0
    names = []
    for race in ('highmark', 'verdant'):
        for kind in ('construction', 'ruin'):
            for n in (2, 3, 4):
                names.append('%s_%s_%dx%d' % (kind, race, n, n))
    y = 0.0
    for i, name in enumerate(names):
        meta = os.path.join(MODELS, 'buildings', name + '.meta.json')
        if not os.path.exists(meta):
            continue
        b = json.load(open(meta))
        w = b['footprint'][0]
        col = i % 3
        if col == 0 and i:
            y += 12.0
            x = 0.0
        team = 'blue' if 'highmark' in name else 'red'
        put('buildings', name, (x + w / 2, y, 0), 0, team=team)
        x += w + 2.0
    put('units', 'militia', (-1.5, 0, 0), 0)
    put('units', 'thornling', (-1.5, 24, 0), 0, team='red')
    sc, cam = preview.setup(1800, 1300)
    preview.aim_ortho(cam, preview._corners(bucket), 20, 42, 1800, 1300, margin=1.03)
    preview.render(os.path.join(PREVIEWS, 'buildings', 'building_states_overview.png'))


# -------------------------------------------------------- compositions ---
def clusters(rng, names, x0, x1, yc, depth, step=(3.5, 6.0), size=(2, 5), spread=1.4, skip=0.2):
    """Edge band: irregular clumps of 2-5 props, gaps between them."""
    x = x0
    while x < x1:
        if rng.random() > skip:
            for _ in range(rng.randint(*size)):
                put('env', rng.choice(names),
                    (x + rng.uniform(-spread, spread), yc + rng.uniform(-depth, depth) * 0.5, 0),
                    rng.uniform(0, 360), s=rng.uniform(0.8, 1.2))
        x += rng.uniform(*step)


def army(rng, x0, sgn, team, unit, ranged=None, rows=4, cols=4, anim='walk'):
    rz = 90 if sgn > 0 else -90
    k = 0
    for c in range(cols):
        for r in range(rows):
            x = x0 - sgn * (c * 1.7 + (r % 2) * 0.5)
            y = -2.7 + r * 1.8 + rng.uniform(-0.2, 0.2)
            if c == 0:
                put('units', unit, (x, y, 0), rz, 'attack', (12, 7, 12, 3)[r], team)
            else:
                put('units', unit, (x, y, 0), rz, 'walk', (k * 5) % 24, team)
            k += 1
    if ranged:
        for i in range(5):
            put('units', ranged, (x0 - sgn * (8.5 + (i % 2) * 1.3), -3.0 + i * 1.5, 0), rz,
                'attack', (10, 12, 4, 16, 10)[i], team)


def highmark_corner():
    """Player 0 (Highmark, blue) back corner: castle, build zone with two
    barracks, a construction site and a ruin, the lane start with the front
    line, and the farmland dressing around the field edges."""
    F = field()
    rng = random.Random(11)
    W, Z, H = F['width'], F['zone'], F['half']
    yl, yh = -W / 2, W / 2                      # field edges (across)
    # zone x in [-Z, 0], lane from 0 on
    cx = -Z + (F['castle']['x'] + 2) * F['cell']
    cy = yl + (F['castle']['y'] + 2) * F['cell']
    put('buildings', 'highmark_castle', (cx, cy, 0))
    put('buildings', 'barracks', (-17.5, 6.25, 0))
    put('buildings', 'archery_range', (-17.5, -6.25, 0))
    put('buildings', 'construction_highmark_2x2', (-10.0, 6.25, 0))
    put('buildings', 'ruin_highmark_2x2', (-10.0, -6.25, 0))
    put('env', 'grain_cart', (-13.6, 1.5, 0), -90, 'walk', 6)
    army(rng, 9.0, 1, 'blue', 'militia', 'longbowman')
    army(rng, 11.0, -1, 'red', 'thornling', rows=4, cols=2)
    # ---- far edge (top of the screen): tall things are allowed here
    trees = ['highmark_oak', 'highmark_birch', 'highmark_pine']
    x = -Z - 6
    while x < 24:
        put('env', rng.choice(trees), (x, yh + rng.uniform(2.5, 6.0), 0), rng.uniform(0, 360),
            s=rng.uniform(0.85, 1.15))
        x += rng.uniform(3.5, 6.0)
    put('env', 'highmark_cottage', (-24.0, yh + 4.0, 0), 0)
    put('env', 'highmark_well', (-19.0, yh + 2.6, 0), 20)
    put('env', 'highmark_wheat_patch', (-6.0, yh + 2.0, 0), 0)
    put('env', 'highmark_wheat_patch', (-2.6, yh + 2.0, 0), 0)
    put('env', 'highmark_haybales', (2.0, yh + 2.2, 0), 30)
    for i in range(6):
        put('env', 'highmark_fence', (-15.0 + i * 2.0, yh + 0.8, 0))
    put('env', 'highmark_signpost', (1.5, yh + 0.6, 0), -20)
    # ---- near edge (bottom of the screen): only low props, they sit in
    # front of the field and must not hide units
    for i in range(9):
        put('env', 'highmark_wall' if i % 4 != 2 else 'highmark_wall_broken',
            (-30.0 + i * 2.0, yl - 1.0, 0), 0)
    put('env', 'highmark_wall_corner', (-31.3, yl - 1.0, 0), 0)
    clusters(rng, ['highmark_bush_a', 'highmark_bush_b', 'highmark_flowers_a', 'highmark_flowers_b',
                   'highmark_bush_a', 'rock_small'], -12, 24, yl - 2.2, 2.4)
    put('env', 'highmark_barrels', (-11.0, yl - 2.6, 0), 20)
    put('env', 'highmark_crates', (-9.5, yl - 2.9, 0), -10)
    put('env', 'highmark_haybales', (6.0, yl - 3.4, 0), 70)
    # ---- behind the castle
    put('env', 'highmark_pine', (-Z - 3.0, -4.0, 0), 0, s=1.1)
    put('env', 'highmark_oak', (-Z - 4.0, 5.0, 0), 50)
    put('env', 'highmark_haybales', (-Z - 2.5, -9.0, 0), 80)
    # ---- inside the field: lane-edge stones and grass, nothing taller
    x = 1.0
    while x < 24:
        for sy in (-1, 1):
            put('env', rng.choice(['lane_stone_a', 'lane_stone_b']),
                (x + rng.uniform(-0.5, 0.5), sy * (H + 1.3 + rng.uniform(0, 0.5)), 0),
                rng.uniform(0, 360))
        x += rng.uniform(1.6, 2.8)
    scatter(rng, ['grass_tuft_a', 'grass_tuft_b'], 140, -Z - 6, 24, yl - 3, yh + 3,
            avoid=[(cx - 5.5, cx + 5.5, cy - 5.5, cy + 5.5)])
    scatter(rng, ['rock_small', 'highmark_flowers_a'], 5, -Z, 24, H + 2, yh - 1)
    render_compose('highmark', (-9.0, 0.0, 0))


def verdant_corner():
    """Player 1 (Verdant, red) back corner, mirrored: lane end on the left,
    build zone to the right."""
    F = field()
    rng = random.Random(23)
    W, Z, H = F['width'], F['zone'], F['half']
    yl, yh = -W / 2, W / 2
    cx = Z - (F['castle']['x'] + 2) * F['cell']
    cy = yl + (F['castle']['y'] + 2) * F['cell']
    if glb('buildings', 'verdant_castle') is not None:
        put('buildings', 'verdant_castle', (cx, cy, 0), 0, team='red')
    put('buildings', 'bramble_nest', (17.5, 6.25, 0), 0, team='red')
    put('buildings', 'bramble_nest', (17.5, -6.25, 0), 0, team='red')
    put('buildings', 'construction_verdant_2x2', (10.0, 6.25, 0), 0, team='red')
    put('buildings', 'ruin_verdant_2x2', (10.0, -6.25, 0), 0, team='red')
    army(rng, -9.0, -1, 'red', 'thornling', 'seedcaster')
    army(rng, -11.0, 1, 'blue', 'militia', rows=4, cols=2)
    far = ['verdant_twisted_tree_a', 'verdant_twisted_tree_b', 'verdant_mushrooms_a']
    x = -24.0
    while x < Z + 6:
        put('env', rng.choice(far), (x, yh + rng.uniform(2.5, 6.0), 0), rng.uniform(0, 360),
            s=rng.uniform(0.85, 1.15))
        x += rng.uniform(4.0, 6.5)
    put('env', 'verdant_root_arch', (6.0, yh + 2.8, 0), 0)
    put('env', 'verdant_hanging_vines', (22.0, yh + 2.5, 0), 0)
    put('env', 'verdant_glowbulb', (-3.0, yh + 1.5, 0), 40)
    put('env', 'verdant_glowbulb', (13.0, yh + 1.2, 0), 160)
    clusters(rng, ['verdant_ferns_a', 'verdant_ferns_b', 'verdant_ferns_a', 'verdant_mushrooms_b',
                   'verdant_stone_b', 'verdant_stone_a', 'grass_tuft_c'], -24, Z + 6, yl - 2.2, 2.6,
             step=(2.5, 4.5), size=(3, 6))
    for x in (-12.0, 4.0, 21.0):
        put('env', 'verdant_glowflowers', (x, yl - 1.6, 0), rng.uniform(0, 360))
    put('env', 'verdant_twisted_tree_a', (Z + 3.5, -3.0, 0), 0)
    put('env', 'verdant_mushrooms_a', (Z + 3.0, 6.0, 0), 0)
    x = -24.0
    while x < -1:
        for sy in (-1, 1):
            put('env', rng.choice(['lane_stone_a', 'lane_stone_b', 'verdant_stone_b']),
                (x + rng.uniform(-0.5, 0.5), sy * (H + 1.3 + rng.uniform(0, 0.5)), 0),
                rng.uniform(0, 360))
        x += rng.uniform(1.6, 2.8)
    scatter(rng, ['grass_tuft_c', 'grass_tuft_a'], 140, -24, Z + 6, yl - 3, yh + 3,
            avoid=[(cx - 5.5, cx + 5.5, cy - 5.5, cy + 5.5)])
    scatter(rng, ['verdant_ferns_a', 'rock_small', 'verdant_glowflowers'], 5, -24, Z, H + 2, yh - 1)
    render_compose('verdant', (9.0, 0.0, 0))


def midfield():
    """Lane middle: the ruined watchtower on the far edge where the two
    halves meet, a clash in front of it."""
    F = field()
    rng = random.Random(31)
    W, H = F['width'], F['half']
    yl, yh = -W / 2, W / 2
    put('env', 'ruined_watchtower', (1.0, yh + 2.4, 0), 0)
    put('env', 'rock_large', (5.5, yh + 2.0, 0), 40)
    put('env', 'rock_medium', (-3.5, yh + 1.4, 0), 200)
    put('env', 'highmark_oak', (-12.0, yh + 4.0, 0), 0)
    put('env', 'highmark_wall_broken', (-8.0, yh + 1.2, 0), 0)
    put('env', 'verdant_twisted_tree_b', (12.0, yh + 4.0, 0), 0)
    put('env', 'verdant_mushrooms_b', (9.0, yh + 1.5, 0), 0)
    army(rng, -1.0, 1, 'blue', 'militia', 'longbowman')
    army(rng, 1.0, -1, 'red', 'thornling', 'seedcaster')
    clusters(rng, ['highmark_bush_a', 'highmark_flowers_a', 'rock_small'], -22, 0, yl - 2.2, 2.4)
    clusters(rng, ['verdant_ferns_a', 'verdant_stone_b', 'rock_small'], 2, 22, yl - 2.2, 2.4)
    for x in [i * 2.2 - 21 for i in range(20)]:
        for sy in (-1, 1):
            put('env', rng.choice(['lane_stone_a', 'lane_stone_b']),
                (x + rng.uniform(-0.5, 0.5), sy * (H + 1.3 + rng.uniform(0, 0.5)), 0),
                rng.uniform(0, 360))
    scatter(rng, ['grass_tuft_a', 'grass_tuft_b'], 70, -24, 0, yl - 3, yh + 3)
    scatter(rng, ['grass_tuft_c', 'grass_tuft_a'], 70, 0, 24, yl - 3, yh + 3)
    sc, cam = preview.setup(1600, 900)
    preview.game_camera(cam, 1600, 900, centre=(0, 2.0, 0))
    preview.render(os.path.join(PREVIEWS, 'env', 'env_compose_midfield.png'))


def render_compose(name, centre):
    sc, cam = preview.setup(1600, 900)
    preview.game_camera(cam, 1600, 900, centre=centre)
    preview.render(os.path.join(PREVIEWS, 'env', 'env_compose_%s_corner.png' % name))
    # a closer look at the field edge at 2x pixels per metre
    preview.game_camera(cam, 1400, 800, centre=(centre[0] * 0.3, 9.5, 0), ppm=56.0)
    preview.render(os.path.join(PREVIEWS, 'env', 'env_compose_%s_close.png' % name))


def main():
    argv = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else ['kit']
    reset_scene()
    preview.setup(1600, 900)
    what = argv[0]
    {'kit': kit, 'highmark': highmark_corner, 'verdant': verdant_corner, 'states': states, 'mid': midfield}[what]()


main()
