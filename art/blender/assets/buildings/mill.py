"""Mill - Highmark support, second link of the bread chain (Farm -> Mill -> Bakery).

Silhouette idea: a WINDMILL - a tapering octagonal tower with a team-colour
cap and four big lattice sails facing the camera (two cream, two team
colour), the tallest economy building.  Nothing else in Highmark is round
and has a cross on its face.
Team colour: the cap (top) and two of the four sail cloths (front, turning).
Bread-chain family marks (shared with Farm and Bakery): straw-coloured ridge
band, light timber, wattle fence, cream sacks and a grain cart.
Work loop (`work`, 5 s, required): the sails turn once (bone "sails").
"""
import os
import sys

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..'))
from lib import *  # noqa: E402,F403
from lib.hm_buildings_kit import *  # noqa: E402,F403

FOOT = data_footprint('mill')               # 4 x 4 m (2 x 2 cells of 2 m)
WORK_LEN = 150
FAMILY_FRAME = HM.wood_light
FAMILY_RIDGE = HM.thatch


def sail(length, width, team):
    """One sail arm along +Z from the hub (origin), in the XZ plane facing
    -Y: a spar, a lattice frame and a cloth (team or cream) on one side."""
    out = Part()
    out.extend(box(0.12, 0.1, length, col=HM.wood))
    r0 = length * 0.22
    cl = box(width, 0.03, length - r0 - 0.05, col=None).move(width / 2 + 0.06, 0.03, r0)
    if team:
        cl.team(1.0)
    else:
        cl.color(HM.cloth)
    out.extend(cl.double_sided())
    for k in range(4):
        z = r0 + (length - r0) * k / 3.0 - (0.04 if k == 3 else 0)
        out.extend(box(width + 0.12, 0.07, 0.05, col=FAMILY_FRAME).move(width / 2 + 0.06, -0.02, z))
    out.extend(box(0.05, 0.07, length - r0, col=FAMILY_FRAME).move(width + 0.1, -0.02, r0))
    return out


def build(a, foot=FOOT):
    fx, fy = foot
    s = min(fx, fy) / 4.0
    R0, R1, H = 1.12 * s, 0.78 * s, 4.25
    ty = 0.25                                   # tower pushed back a little
    # ---- tower ----------------------------------------------------------------------------
    st = math.pi / 8
    tower = lathe([(R0 * 1.06, 0.0), (R0 * 1.06, 0.55), (R0, 0.6), (R1, H)], 8, HM.plaster, start=st)
    tower.paint(lambda c, n, old: HM.stone_dark if c.z < 0.58 else None)
    a.add(tower.move(0, ty, 0))
    # corner timbers + two bands
    for k in range(8):
        ang = st + 2 * math.pi * k / 8
        p0 = V(math.cos(ang) * R0 * 1.0, math.sin(ang) * R0 + ty, 0.6)
        p1 = V(math.cos(ang) * R1 * 1.0, math.sin(ang) * R1 + ty, H)
        a.add(beam(p0, p1, t=0.1, col=FAMILY_FRAME))
    for z, r in ((2.2, R0 + (R1 - R0) * (2.2 - 0.6) / (H - 0.6)),):
        a.add(prism(8, r * 1.07, 0.12, col=FAMILY_FRAME, start=st).move(0, ty, z))
    a.add(prism(8, R1 * 1.12, 0.14, col=FAMILY_RIDGE, start=st).move(0, ty, H - 0.08))
    # door, window, step, sacks
    fr = -R0 * math.cos(st) + ty
    a.add(box(0.8, 0.16, 1.5, bevel=0.03, col=HM.stone_dark).move(0, fr - 0.04, 0))
    a.add(box(0.66, 0.1, 1.38, col=HM.night).no_ao().move(0, fr - 0.1, 0))
    a.add(door(0.62, 1.32, 0.06).move(0, fr - 0.14, 0))
    a.add(shutter_window(0.32, 0.36).rot(-8, 0, 0).move(0.0, fr + (R0 - R1) * 0.55 - 0.05, 2.65))
    a.add(box(1.1, 0.55, 0.1, bevel=0.03, col=HM.stone_light).move(0, fr - 0.35, 0))
    for (x, y, rz, r) in ((0.72, -0.3, 0, 0.18), (0.95, -0.12, 30, 0.16), (-0.72, -0.25, -20, 0.17)):
        a.add(sack(r).rot(0, 0, rz).move(x, fr + y, 0))
    # ---- cap: the team read from above ----------------------------------------------------
    cap = cone_roof(R1 * 1.05, 1.55, n=8, overhang=0.16)
    a.add(cap.move(0, ty, H + 0.06))
    a.add(finial(0.45, 0.07).move(0, ty, H + 1.58))
    # ---- sails ------------------------------------------------------------------------------
    hub = V(0, ty - R1 - 0.42, H - 0.05)
    a.add(prism(6, 0.13, 0.75, col=HM.wood_dark).rot(90, 0, 0).move(0, ty - R1 + 0.25, hub.z))
    rig = Rig()
    rig.bone('sails', tuple(hub), (hub.x, hub.y - 0.3, hub.z))
    a.rig = rig
    L = min(fx / 2 - 0.25, hub.z - 0.45)       # tip circle stays inside the footprint
    blades = Part()
    for k in range(4):
        sl = sail(L, 0.5 * s, team=(k % 2 == 0))
        blades.extend(sl.rot(0, 90 * k, 0))
    blades.extend(prism(8, 0.18, 0.22, col=HM.wood).rot(90, 0, 0).move(0, 0.05, 0))
    blades.extend(lathe([(0.12, 0), (0.0, 0.14)], 6, HM.gold).rot(90, 0, 0).move(0, -0.16, 0))
    a.add(blades.rot(0, 12, 0).move(*hub), 'sails')
    clip = rig.clip('work', WORK_LEN, loop=True)
    for f in range(0, WORK_LEN + 1, 15):
        clip.key(f, 'linear', sails=(0, -360.0 * f / WORK_LEN, 0))

    # ---- yard: grain cart from the farm, wattle fence, banner ---------------------------
    a.add(grain_cart(0.95, load='wheat').rot(0, 0, -15).move(fx / 2 - 0.62, -fy / 2 + 0.62, 0))
    a.add(fence_run((-fx / 2 + 0.15, -fy / 2 + 0.15), (-0.55, -fy / 2 + 0.15), posts=3, h=0.6))
    a.add(fence_run((-fx / 2 + 0.15, -fy / 2 + 0.15), (-fx / 2 + 0.15, -0.6), posts=2, h=0.6))
    a.add(wheat_sheaf(0.6).move(-fx / 2 + 0.55, -fy / 2 + 0.55, 0))
    banner_pole(a, -(fx / 2 - 0.15), ty + 0.9, h=3.4, side=1)

    a.notes['work'] = 'looping, required: sails turn once per loop (bone "sails")'
    a.notes['family'] = 'bread chain: farm -> mill -> bakery share straw ridge band, light timber, wattle fences'
    a.point('spawn', (0, -fy / 2 - 0.3, 0))
    a.point('overhead', (0, 0, H + 2.4))


if __name__ == '__main__':
    run(build, id='mill', kind='building', race='highmark', footprint=FOOT)
