"""Grain cart - cosmetic Bread-chain traffic between Farm, Mill and Bakery
(GAME_DESIGN.md section 4).  A small pale ox pulling a two-wheeled cart of
grain sacks under a TEAM-COLOUR cover, with a team pennant at the tailboard.

Silhouette idea: long and low, ox in front (-Y here = +Z in Godot), cart
behind; the cover is the one saturated block, visible from the top.

Contract notes (it is neither a unit nor a building):
  * Exported as kind 'env' -> game/assets/models/env/grain_cart.glb.  The unit
    contract would demand attack/death clips it does not have.
  * Origin on the ground between the cart wheels and the ox's front feet
    (model centre), faces +Z in Godot like units.
  * Clips: `idle` (60 f, loop - ox nods, breathes) and `walk` (30 f = 1.0 s,
    loop).  Walk stride = 0.628 m per cycle: the wheels (r 0.40 m, octagonal)
    turn exactly 90 degrees per cycle, so the loop is seamless and the wheels
    never slide.  Client: speed_scale = cart speed / 0.628 m/s.
  * The ox legs are stiff (no knee bone - env rigs are limited to 8 bones);
    diagonal pairs swing, the body dips so the planted hooves stay on the
    ground.  At game size it reads as a plodding ox.
"""
import os
import sys

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..'))
from lib import *  # noqa: E402,F403
from mathutils import Matrix  # noqa: E402

WHEEL_R = 0.40
STRIDE = WHEEL_R * math.pi / 2          # 90 degrees of wheel turn per cycle
WALK = 30
LEG = 0.6                               # hip height above the ground
OX_Y = -0.75                            # ox body centre (front = -Y)
CART_Y = 0.85


def build(a):
    rig = Rig()
    a.rig = rig
    hip_z = LEG
    rig.bone('body', (0, OX_Y, 0.85), (0, OX_Y - 0.4, 0.85), 'root')
    legs = {'leg_FL': (0.19, OX_Y - 0.42), 'leg_FR': (-0.19, OX_Y - 0.42),
            'leg_BL': (0.19, OX_Y + 0.4), 'leg_BR': (-0.19, OX_Y + 0.4)}
    for n, (x, y) in legs.items():
        rig.bone(n, (x, y, hip_z), (x, y, 0.05), 'body')
    neck = Vector((0, OX_Y - 0.62, 0.98))
    rig.bone('head', neck, neck + Vector((0, -0.35, 0)), 'body')
    axle = Vector((0, CART_Y, WHEEL_R))
    rig.bone('wheels', axle, axle + Vector((0, 0, 0.3)), 'root')

    # ---------------------------------------------------------------- ox ---
    OX = shade(HM.plaster, 0.84)          # pale ox: separates from the brown cart
    body = box(0.64, 1.2, 0.6, bevel=0.08, col=OX).move(0, OX_Y, 0.53)
    body.paint(lambda c, n, old: shade(OX, 0.82) if n.z < -0.5 else None)
    a.add(body, 'body')
    a.add(box(0.5, 0.42, 0.16, col=OX).move(0, OX_Y - 0.32, 1.1), 'body')
    for n, (x, y) in legs.items():
        lg = box(0.17, 0.19, hip_z, col=OX, taper=(1.15, 1.15)).move(x, y, 0)
        lg.paint(lambda c, nn, old: HM.leather if c.z < 0.3 else None)
        lg.paint(lambda c, nn, old: HM.wood_dark if c.z < 0.12 else None)
        a.add(lg, n)
    head = box(0.38, 0.42, 0.36, bevel=0.06, col=OX).move(0, neck.y - 0.22, neck.z - 0.24)
    a.add(head, 'head')
    a.add(box(0.3, 0.14, 0.2, col=HM.wood_dark).move(0, neck.y - 0.45, neck.z - 0.24), 'head')
    a.add(box(0.2, 0.05, 0.05, col=HM.night).move(0, neck.y - 0.525, neck.z - 0.12).no_ao(), 'head')
    for s in (-1, 1):
        h = thorn(0.32, 0.06, n=4, bend=-0.35, col=HM.thatch)
        h.rot(0, s * 70, 0).move(s * 0.17, neck.y - 0.18, neck.z + 0.06)
        a.add(h, 'head')
        a.add(box(0.12, 0.05, 0.08, col=shade(OX, 0.85)).rot(0, s * 20, 0)
              .move(s * 0.24, neck.y - 0.1, neck.z - 0.02), 'head')
    a.add(tube([(0, OX_Y + 0.6, 0.98), (0.03, OX_Y + 0.68, 0.7), (0.02, OX_Y + 0.66, 0.5)], 0.03, n=3,
               col=HM.wood_dark, smooth=False), 'body')
    # yoke across the neck
    a.add(box(0.95, 0.12, 0.12, col=HM.wood).move(0, neck.y + 0.05, 1.06), 'body')

    # -------------------------------------------------------------- cart ---
    bed_z = 0.62
    W, D = 1.05, 1.25
    a.add(box(W, D, 0.1, col=HM.wood).move(0, CART_Y, bed_z), 'root')
    for sx in (-1, 1):
        a.add(box(0.06, D, 0.3, col=HM.wood_light).move(sx * (W / 2 - 0.03), CART_Y, bed_z + 0.1), 'root')
        # shafts from the cart to the yoke ends
        a.add(beam((sx * 0.42, CART_Y - D / 2 + 0.1, bed_z + 0.05), (sx * 0.42, neck.y + 0.05, 1.02),
                   t=0.07, col=HM.wood_light), 'root')
    for sy in (-1, 1):
        a.add(box(W, 0.06, 0.3, col=HM.wood_light).move(0, CART_Y + sy * (D / 2 - 0.03), bed_z + 0.1),
              'root')
    a.add(box(0.12, 0.12, bed_z - WHEEL_R + 0.02, col=HM.wood_dark).move(0, CART_Y, WHEEL_R), 'root')
    # cargo: sacks under a team-colour cover
    for i, (x, y) in enumerate(((-0.22, -0.25), (0.24, -0.2), (0.0, 0.3))):
        sk = blob(0.27, 0, 0.1, i, (1.0, 1.2, 0.8), HM.cloth)
        a.add(sk.move(x, CART_Y + y, bed_z + 0.32), 'root')
    cover = box(W - 0.1, D * 0.62, 0.32, col=None, taper=(0.72, 0.8)).team(1.0)
    cover.paint(lambda c, n, old: (0.82, 0.82, 0.82) if abs(n.z) < 0.6 else None)
    a.add(cover.move(0, CART_Y + 0.05, bed_z + 0.34), 'root')
    a.add(box(W - 0.06, 0.06, 0.05, col=HM.thatch).move(0, CART_Y - D * 0.31 + 0.05, bed_z + 0.42),
          'root')
    px, py = W / 2 - 0.08, CART_Y + D / 2 - 0.08
    a.add(prism(5, 0.03, 1.25, col=HM.wood_light).move(px, py, bed_z), 'root')
    a.add(pennant(0.45, 0.24).rot(0, 0, 180).move(px, py, bed_z + 1.1), 'root')
    # wheels: solid plank discs (octagons) with a hub, turning on one bone
    for sx in (-1, 1):
        w = prism(8, WHEEL_R, 0.09, col=HM.wood_light, start=math.pi / 8)
        w.paint(lambda c, n, old: HM.wood if abs(n.z) < 0.5 else None)
        w.move(0, 0, -0.045).rot(0, 90, 0)
        hub = prism(6, 0.08, 0.16, col=HM.wood_dark).move(0, 0, -0.08).rot(0, 90, 0)
        a.add(join(w, hub).move(sx * (W / 2 + 0.08), CART_Y, WHEEL_R), 'wheels')

    # -------------------------------------------------------------- clips ---
    def leg_angle(p, amp):
        p %= 1.0
        if p < 0.5:                       # stance: hoof planted, sweeps back
            return -amp + 2 * amp * (p / 0.5)
        u = (p - 0.5) / 0.5               # swing forward
        e = 0.5 - 0.5 * math.cos(math.pi * u)
        return amp - 2 * amp * e

    amp = math.degrees(math.asin((STRIDE * 0.5 / 2) / LEG))
    walk = rig.clip('walk', WALK, loop=True, stride=STRIDE)
    for f in range(WALK + 1):
        ph = f / WALK
        th = {'leg_FL': leg_angle(ph, amp), 'leg_BR': leg_angle(ph, amp),
              'leg_FR': leg_angle(ph + 0.5, amp), 'leg_BL': leg_angle(ph + 0.5, amp)}
        dip = LEG * (1 - math.cos(math.radians(abs(th['leg_FL']))))
        walk.key(f, 'linear', body_pos=(0, 0, -dip),
                 body=(0, 1.5 * math.sin(2 * math.pi * ph), 0),
                 head=(4.0 * math.sin(4 * math.pi * ph), 0, 0),
                 wheels=(90.0 * f / WALK, 0, 0),
                 **{k: (v, 0, 0) for k, v in th.items()})
    idle = rig.clip('idle', 60, loop=True)
    for f in range(0, 61, 5):
        ph = f / 60.0
        idle.key(f, 'linear', body_pos=(0, 0, -0.012 * (0.5 - 0.5 * math.cos(2 * math.pi * ph))),
                 head=(6.0 * max(0.0, math.sin(2 * math.pi * ph)) ** 2 - 2.0,
                       0, 8.0 * math.sin(2 * math.pi * ph + 1.0)),
                 wheels=(0, 0, 0))
    a.point('overhead', (0, 0, 1.8))
    a.notes = {'use': 'cosmetic Bread-chain cart; loop walk along the path, speed_scale = speed / stride_m',
               'team': 'cover and pennant are TeamColor'}


if __name__ == '__main__':
    run(build, id='grain_cart', kind='env', race='highmark', ao_dist=0.35)
