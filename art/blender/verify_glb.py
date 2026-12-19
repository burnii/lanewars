"""Round-trip check of every exported model.

    blender --background --python art/blender/verify_glb.py [-- id ...]

Imports each game/assets/models/**/*.glb into an empty scene and compares it
with its .meta.json and the asset contract (ARCHITECTURE.md section 6):
animation names and lengths, the TeamColor material, vertex colours, material
count, triangle / bone budgets, scale + orientation (posed bounds must match
the generator's bounds axis by axis), nothing below the ground.
Prints one VERIFY line per asset; exits 1 if anything fails.
"""
import glob
import json
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bpy  # noqa: E402
from lib.asset import MODELS, BUDGET, MAX_MATERIALS, OUT, reset_scene  # noqa: E402
from lib.glbtools import Imported, gltf_stats  # noqa: E402
from lib.rig import FPS  # noqa: E402


def check(path):
    meta = json.load(open(os.path.splitext(path)[0] + '.meta.json'))
    kind = meta['kind']
    reset_scene()
    imp = Imported(path)
    bad = []
    g = gltf_stats(path)                      # straight from the file
    tris, bones, mats = g['triangles'], g['joints'], g['materials']
    max_t, max_b = meta.get('budget') or BUDGET[kind]
    if tris != meta['triangles']:
        bad.append('triangles %d != meta %d' % (tris, meta['triangles']))
    if tris > max_t:
        bad.append('triangles %d > %d' % (tris, max_t))
    if bones > max_b:
        bad.append('bones %d > %d' % (bones, max_b))
    if bones != meta['bones']:
        bad.append('bones %d != meta %d' % (bones, meta['bones']))
    if g['skins'] > 1 or len(imp.armatures) > 1:
        bad.append('more than one armature')
    if len(mats) > MAX_MATERIALS:
        bad.append('materials %s' % mats)
    if sorted(mats) != sorted(meta['materials']):
        bad.append('materials %s != meta %s' % (mats, meta['materials']))
    if kind in ('unit', 'building') and 'TeamColor' not in mats:
        bad.append('no TeamColor material')
    if any(m not in ('Palette', 'TeamColor', 'Glow') for m in mats):
        bad.append('unknown material in %s' % mats)
    if not g['color0']:
        bad.append('a primitive has no COLOR_0')
    if g['has_textures']:
        bad.append('contains image textures')
    if 'TeamColor' in mats and g['team_base_color'] is None:
        bad.append('TeamColor has no baseColorFactor')
    anims = meta.get('animations', {})
    if sorted(g['animations']) != sorted(anims) or sorted(imp.actions) != sorted(anims):
        bad.append('animations %s != meta %s' % (sorted(g['animations']), sorted(anims)))
    for name, a in anims.items():
        sec = g['animations'].get(name)
        if sec is not None and abs(sec - a['seconds']) > 0.035:
            bad.append('%s lasts %.3f s, meta says %.3f' % (name, sec, a['seconds']))
    if kind == 'unit':
        for need in ('idle', 'walk', 'attack', 'death'):
            if need not in g['animations']:
                bad.append('missing animation %s' % need)
    # bounds in Godot axes: Blender (x, y, z) -> (x, z, -y)
    pts = imp.world_points('idle' if 'idle' in imp.actions else None, 0)
    lo = [min(p.x for p in pts), min(p.z for p in pts), min(-p.y for p in pts)]
    hi = [max(p.x for p in pts), max(p.z for p in pts), max(-p.y for p in pts)]
    tol = 0.03
    for i, ax in enumerate('xyz'):
        if abs(lo[i] - meta['bounds']['min'][i]) > tol or abs(hi[i] - meta['bounds']['max'][i]) > tol:
            bad.append('bounds %s %.2f..%.2f != meta %.2f..%.2f (scale/orientation)'
                       % (ax, lo[i], hi[i], meta['bounds']['min'][i], meta['bounds']['max'][i]))
    if kind != 'projectile' and lo[1] < -0.03:
        bad.append('below ground %.3f' % lo[1])
    size_kb = os.path.getsize(path) / 1024.0
    print('VERIFY %-22s %-10s tris=%-5d bones=%-3d mats=%-26s anims=%-24s %6.0f kB  %s'
          % (meta['id'], kind, tris, bones, ','.join(mats), ','.join(sorted(imp.actions)) or '-',
             size_kb, 'OK' if not bad else 'FAIL: ' + '; '.join(bad)))
    return dict(id=meta['id'], kind=kind, race=meta.get('race'), triangles=tris, bones=bones,
                materials=mats, animations=sorted(imp.actions), kb=round(size_kb),
                height=meta['height'], ok=not bad, problems=bad)


def main():
    argv = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
    only = [a for a in argv if not a.startswith('--')]
    rows = []
    for path in sorted(glob.glob(os.path.join(MODELS, '*', '*.glb'))):
        if only and os.path.splitext(os.path.basename(path))[0] not in only:
            continue
        rows.append(check(path))
    os.makedirs(OUT, exist_ok=True)
    # a run on a subset must not replace the report of the last full run
    with open(os.path.join(OUT, 'verify_report_subset.json' if only else 'verify_report.json'), 'w') as f:
        json.dump(rows, f, indent=1)
    fails = [r for r in rows if not r['ok']]
    print('VERIFY_SUMMARY %d assets, %d failed' % (len(rows), len(fails)))
    if fails:
        sys.exit(1)


main()
