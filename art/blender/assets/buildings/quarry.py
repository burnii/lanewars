"""Quarry - Highmark economy, produces Stone (stores at most 5).

Silhouette idea: a grey rock outcrop cut into pale stepped benches, a wooden
derrick crane swinging over a pallet of cut blocks, a small team-roofed tool
shed.  From above: a pale-and-grey stepped mass + a tall boom - nothing else
in Highmark is made of raw rock.
Team colour: the tool-shed roof and the canvas over the tools (top), banner.

Stockpile: five cut blocks on the pallet, each rigidly bound to its own bone
`stone_1` .. `stone_5` (bottom row 1-3, top row 4-5).  The client shows the
stored amount by scaling the bones of the missing stones to 0 (Skeleton3D
set_bone_pose_scale) - listed in meta.json under notes.stone_nodes.
Work loop (`work`, 4 s): the derrick slews out over the pallet and back with
a block hanging from its rope.
"""
import os
import sys

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..'))
from lib import *  # noqa: E402,F403
from lib.hm_buildings_kit import *  # noqa: E402,F403

FOOT = data_footprint('quarry')             # 5 x 5 m
WORK_LEN = 120
STONES = 5


def build(a, foot=FOOT):
    fx, fy = foot
    rig = Rig()
    a.rig = rig

    # ---- quarry floor --------------------------------------------------------------------
    a.add(ground_pad(fx - 0.3, fy - 0.6, col=HM.stone, h=0.05, seed=2, vary=0.06).move(0, 0.15, 0))
    # ---- the outcrop: a dark rough rock mass with two pale cut benches in front ------------
    ox = -0.45
    back_y = fy / 2 - 0.3
    rocks = [((-1.1, 1.05), 0.8, 2, 2.1), ((-0.05, 1.08), 0.85, 5, 2.5), ((0.75, 1.0), 0.62, 8, 1.8),
             ((-1.4, 0.35), 0.48, 11, 1.5), ((-0.75, 0.7), 0.55, 21, 1.4)]
    for (x, y), sz, sd, sq in rocks:
        r = rock(sz, sd, squash=(1.0, 0.85, sq), col=HM.stone_dark)
        r.paint(lambda c, n, old: mix(HM.stone, HM.stone_dark, 0.4) if n.z > 0.55 else None)
        a.add(r.move(x, y, 0))
    for i, (w, d, h, yf) in enumerate(((2.35, 0.62, 0.45, -0.1), (1.85, 0.58, 0.92, 0.38))):
        b = box(w, d, h, bevel=0.03, col=HM.stone_light).vary(0.04, 10 + i)
        b.paint(lambda c, n, old: HM.stone if abs(n.x) > 0.7 else None)
        a.add(b.move(ox + i * 0.1, yf + d / 2, 0))
    # drill marks on the cut face
    for k in range(4):
        a.add(box(0.05, 0.03, 0.28, col=HM.stone_dark).no_ao().move(ox - 0.6 + k * 0.4, 0.36, 0.5))
    # loose chips + a wedge and pick on the bench
    for i, (x, y) in enumerate(((-1.6, -0.25), (-1.3, -0.5), (0.2, -0.4))):
        a.add(rock(0.18, 30 + i, col=HM.stone).move(x, y, 0))
    a.add(beam((-1.1, -0.02, 0.47), (-0.6, 0.12, 0.72), t=0.05, col=HM.wood_light))
    a.add(box(0.32, 0.06, 0.08, col=HM.steel_dark, center=True).move(-0.6, 0.12, 0.74))

    # ---- tool shed (team roof) -----------------------------------------------------------
    sx_, sy_ = fx / 2 - 0.75, fy / 2 - 0.97
    timber_house(a, 1.15, 1.1, sx_, sy_, 0.3, 1.25, 0.85, rows=2, overhang=0.2, side_overhang=0.12,
                 seed=71, blocks=2, braces=False, base_sides=('front',))
    a.add(box(0.55, 0.08, 1.1, col=HM.night).no_ao().move(sx_, sy_ - 0.56, 0.3))
    a.add(planks(0.5, 1.05, 3, 0.05, seed=72).rot(0, 0, 60).move(sx_ - 0.38, sy_ - 0.76, 0.3))

    # bigger canvas: the quarry was grey stone with almost no team colour seen from above
    tarp = box(1.1, 0.85, 0.5, bevel=0.07, col=None, taper=(0.8, 0.78)).team()
    tarp.extend(box(1.16, 0.9, 0.1, col=None).team(0.82))
    a.add(tarp.rot(0, 0, 8).move(fx / 2 - 0.72, 0.25, 0))
    a.add(box(0.05, 0.65, 0.47, col=HM.thatch).rot(0, 0, 8).move(fx / 2 - 0.42, 0.25, 0))
    # ---- pallet with the stockpile: stone_1..stone_5 --------------------------------------
    px, py = -0.8, -fy / 2 + 0.75
    a.add(box(1.55, 0.9, 0.14, col=HM.wood_light).move(px, py, 0))
    for k in (-1, 0, 1):
        a.add(box(0.12, 0.95, 0.1, col=HM.wood).move(px + k * 0.66, py, 0))
    bs = 0.44
    slots = [(-0.5, 0.0, 0.14), (0.0, 0.0, 0.14), (0.5, 0.0, 0.14),
             (-0.25, 0.02, 0.14 + bs * 0.78), (0.25, -0.02, 0.14 + bs * 0.78)]
    for i, (dx, dy, z) in enumerate(slots[:STONES]):
        name = 'stone_%d' % (i + 1)
        rig.bone(name, (px + dx, py + dy, z), (px + dx, py + dy, z + 0.3))
        blk = stone_block(bs, seed=i + 1)
        lo, hi = blk.bounds()
        blk.move(0, 0, -lo.z)
        a.add(blk.move(px + dx, py + dy, z), name)

    # ---- derrick crane: mast + boom, slews in the work loop --------------------------------
    dx0, dy0 = fx / 2 - 0.75, -0.55
    rig.bone('derrick', (dx0, dy0, 0), (dx0, dy0, 0.5))
    a.add(box(0.7, 0.7, 0.3, col=HM.stone_dark).move(dx0, dy0, 0))
    der = box(0.18, 0.18, 3.1, col=HM.wood).move(0, 0, 0.3)
    der.extend(box(0.26, 0.26, 0.12, col=HM.gold_dark).move(0, 0, 3.38))
    tip = V(-1.95, -0.7, 2.85)
    der.extend(beam((0, 0, 0.7), tip, t=0.14, col=HM.wood_light))
    der.extend(beam((0, 0, 3.3), tip, t=0.03, col=HM.thatch))
    der.extend(box(0.03, 0.03, 0.85, col=HM.thatch).move(tip.x, tip.y, tip.z - 0.85))
    hang = box(0.42, 0.34, 0.3, bevel=0.03, col=HM.stone_light).move(tip.x, tip.y, tip.z - 1.2)
    der.extend(hang)
    der.extend(box(0.46, 0.05, 0.05, col=HM.thatch).move(tip.x, tip.y, tip.z - 0.92))
    der.extend(box(0.035, 0.035, 0.9, col=HM.wood_light).move(0, 0, 3.4))
    der.extend(pennant(1.05, 0.52).rot(0, 0, 180).move(0, 0, 4.0))
    # a team-colour canvas sling round the hanging block
    der.extend(box(0.46, 0.38, 0.14, col=None).team(0.9).move(tip.x, tip.y, tip.z - 1.12))
    # windlass on the mast
    der.extend(wheel(0.28, 0.05, spokes=2, n=6, col=HM.wood).rot(0, 0, 90).move(0.18, 0, 1.0))
    a.add(der.move(dx0, dy0, 0), 'derrick')
    clip = rig.clip('work', WORK_LEN, loop=True)
    clip.key(0, 'smooth', derrick=(0, 0, 0))
    clip.key(15, 'smooth', derrick=(0, 0, 0))
    clip.key(60, 'smooth', derrick=(0, 0, -28))
    clip.key(75, 'smooth', derrick=(0, 0, -28))
    clip.key(120, 'smooth', derrick=(0, 0, 0))

    banner_pole(a, -(fx / 2 - 0.15), -0.55, h=3.5, side=1)

    a.notes['stone_nodes'] = ['stone_%d' % (i + 1) for i in range(STONES)]
    a.notes['stone_nodes_usage'] = ('bones; show N stored stones by scaling bones stone_(N+1)..'
                                    'stone_5 to 0; stone_1-3 bottom row, 4-5 top row')
    a.notes['work'] = 'looping: the derrick slews over the pallet and back (bone "derrick")'
    a.point('spawn', (0, -fy / 2 - 0.3, 0))
    a.point('overhead', (0, 0, 4.5))


if __name__ == '__main__':
    run(build, id='quarry', kind='building', race='highmark', footprint=FOOT)
