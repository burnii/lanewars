"""Siege Workshop - Highmark tier 3, spawns Trebuchets.

Silhouette idea: a BIG WOODEN TREADWHEEL CRANE (a 2 m wheel facing the camera,
a timber gantry and a jib) standing over a half-built trebuchet frame in the
yard; a low open-fronted workshop shed behind.  From above: a team roof band,
a tall timber gantry and a skeleton of beams - no other building is that
"open".
Team colour: the shed roof and the canvas tarp over the stacked parts (top),
the banner (front).
Work loop (`work`, 4 s): the treadwheel turns once, the small cog meshing with
it turns the other way 3x as fast.
"""
import os
import sys

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..'))
from lib import *  # noqa: E402,F403
from lib.hm_buildings_kit import *  # noqa: E402,F403

FOOT = data_footprint('siege_workshop')     # 5 x 5 m
WORK_LEN = 120


def build(a, foot=FOOT):
    fx, fy = foot
    # ---- treadwheel position (needed by the rig first) -------------------------------
    wr = 0.8
    wx, wy, wz = -fx / 2 + 0.95, -0.5, wr + 0.18
    gx, gz = wx + wr + 0.08, wz + 0.62          # small cog, meshing at the top right
    gr = 0.3
    rig = Rig()
    rig.bone('wheel', (wx, wy, wz), (wx, wy + 0.3, wz))
    rig.bone('cog', (gx, wy - 0.2, gz), (gx, wy + 0.1, gz))
    a.rig = rig
    clip = rig.clip('work', WORK_LEN, loop=True)
    for f in range(0, WORK_LEN + 1, 15):
        t = f / WORK_LEN
        clip.key(f, 'linear', wheel=(0, -360.0 * t, 0), cog=(0, 360.0 * 3 * t, 0))

    # ---- workshop shed at the back -------------------------------------------------------
    W, D = fx - 0.55, 1.5
    cy = fy / 2 - D / 2 - 0.42
    info = timber_house(a, W, D, 0, cy, 0.35, 1.75, 1.2, rows=3, overhang=0.3, side_overhang=0.18,
                        seed=41, blocks=5, braces=False, base_sides=('left', 'right'))
    front, top = info['front'], info['top']
    # wide open bay with big doors folded back, dark inside, a gear on the wall
    a.add(box(W * 0.62, 0.1, 1.75, col=HM.night).no_ao().move(0.35, front - 0.01, 0.0))
    for sx in (-1, 1):
        a.add(planks(0.62, 1.7, 3, 0.06, seed=43 + sx).rot(0, 0, sx * 70)
              .move(0.35 + sx * (W * 0.31 + 0.12), front - 0.3, 0.02))
    a.add(box(W * 0.66, 0.16, 0.18, col=HM.wood).move(0.35, front - 0.06, 1.72))
    a.add(wheel(0.36, 0.06, spokes=3, n=8, teeth=10, col=HM.wood_light).move(-W * 0.34, front - 0.08, 1.2))
    # timber and planks leaning on the shed
    for i in range(4):
        a.add(box(0.12, 0.1, 1.9, col=(HM.wood_light, HM.wood)[i % 2]).rot(-14, 0, 0)
              .move(W / 2 - 0.3 - i * 0.17, front - 0.42, 0))

    # ---- treadwheel crane ------------------------------------------------------------------
    whl = wheel(wr, 0.16, spokes=4, n=12, col=HM.wood_light, hub_col=HM.steel_dark)
    # treads across the rim (what the workers walk on)
    for k in range(12):
        ang = 360.0 * (k + 0.5) / 12
        whl.extend(box(0.08, 0.5, 0.05, col=HM.wood, center=True).move(0, 0, wr - 0.02)
                   .rot(0, ang, 0))
    a.add(whl.move(wx, wy, wz), 'wheel')
    cog = wheel(gr, 0.08, spokes=2, n=6, teeth=8, col=HM.wood, hub_col=HM.gold_dark)
    a.add(cog.move(gx, wy - 0.12, gz), 'cog')
    # gantry: A-frames in front of and behind the wheel, an axle, the mast and jib
    for sy in (-1, 1):
        y = wy + sy * 0.38
        for sx in (-1, 1):
            a.add(beam((wx + sx * 0.66, y, 0.07), (wx, y, wz + 0.12), t=0.13, col=HM.wood))
    a.add(box(0.1, 0.95, 0.1, col=HM.steel_dark, center=True).move(wx, wy + 0.04, wz))
    mx = wx + 0.55
    a.add(box(0.18, 0.18, 3.9, col=HM.wood).move(mx, wy + 0.42, 0))
    jx, jy = mx + 1.45, -fy / 2 + 0.95
    a.add(beam((mx, wy + 0.42, 2.9), (jx, jy, 3.55), t=0.14, col=HM.wood_light))
    a.add(beam((mx, wy + 0.42, 1.8), ((mx + jx) / 2, (wy + 0.42 + jy) / 2, 3.2), t=0.1, col=HM.wood))
    a.add(box(0.26, 0.26, 0.12, col=HM.gold_dark).move(mx, wy + 0.42, 3.88))
    a.add(prism(6, 0.1, 0.1, col=HM.steel_dark).rot(90, 0, 0).move(jx, jy + 0.05, 3.48))
    a.add(box(0.03, 0.03, 1.0, col=HM.thatch).move(jx, jy, 2.5))
    hook = box(0.12, 0.06, 0.2, col=HM.steel_dark).move(jx, jy, 2.35)
    a.add(hook)

    # ---- the half-built trebuchet --------------------------------------------------------
    tx, ty = 0.8, -0.95
    L = 2.0
    for sy in (-1, 1):
        a.add(box(L, 0.18, 0.2, col=HM.wood).move(tx, ty + sy * 0.45, 0))
    for x in (-L / 2 + 0.15, 0.0, L / 2 - 0.15):
        a.add(box(0.16, 1.05, 0.16, col=HM.wood_light).move(tx + x, ty, 0.2))
    for sy in (-1, 1):
        y = ty + sy * 0.4
        a.add(beam((tx - 0.55, y, 0.2), (tx, y, 1.8), t=0.15, col=HM.wood_light))
        a.add(beam((tx + 0.55, y, 0.2), (tx, y, 1.8), t=0.15, col=HM.wood_light))
    a.add(box(0.12, 1.0, 0.12, col=HM.steel_dark, center=True).move(tx, ty, 1.72))
    # the throwing arm, not yet mounted: hanging in a sling from the crane hook
    arm = box(0.16, 0.16, 1.8, col=HM.wood, center=True).rot(0, 74, 0)
    a.add(arm.move(jx, jy, 2.22))
    a.add(box(0.03, 0.03, 0.3, col=HM.thatch).move(jx, jy, 2.08))
    # counterweight box on the ground, iron banded
    cw = box(0.62, 0.58, 0.55, bevel=0.03, col=HM.wood_dark)
    for z in (0.12, 0.46):
        cw.extend(box(0.65, 0.61, 0.06, col=HM.steel_dark).move(0, 0, z))
    a.add(cw.rot(0, 0, 12).move(fx / 2 - 0.45, -fy / 2 + 0.42, 0))
    # tarp over stacked parts: team canvas, tied with rope
    tarp = box(0.85, 0.65, 0.55, bevel=0.08, col=None, taper=(0.82, 0.8)).team()
    tarp.extend(box(0.92, 0.72, 0.13, col=None).team(0.82))
    a.add(tarp.rot(0, 0, -6).move(-0.15, -fy / 2 + 0.45, 0))
    a.add(box(0.05, 0.7, 0.57, col=HM.thatch).rot(0, 0, -6).move(-0.02, -fy / 2 + 0.45, 0))
    a.add(log_pile(3, 0.95, 0.11).move(-fx / 2 + 0.7, -fy / 2 + 0.35, 0))

    banner_pole(a, fx / 2 - 0.2, front - 0.45, h=3.9, side=-1)

    a.notes['work'] = 'looping: treadwheel (bone "wheel") turns once, cog (bone "cog") 3x the other way'
    a.point('spawn', (0.8, -fy / 2 - 0.3, 0))
    a.point('overhead', (0, 0, 4.7))


if __name__ == '__main__':
    run(build, id='siege_workshop', kind='building', race='highmark', footprint=FOOT)
