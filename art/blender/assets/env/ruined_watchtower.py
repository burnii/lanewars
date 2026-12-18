"""Ruined watchtower - the neutral landmark in the middle of the field.

Silhouette idea: a hollow stone drum whose rim breaks away towards the camera
(tall at the back, low and jagged at the front), so from the game camera you
look *into* the ruin instead of at a wall.  Broken floor beams poke through
the wall, ivy climbs one side, rubble spills out at the foot.

Placement: beside the lane at the midline, on the FAR edge (Godot -Z, top of
the screen) so its 6.5 m height never hides units.  Footprint about
4.6 x 4.6 m incl. rubble.  Neutral palette: Highmark stone (it was a border
tower of the kingdom) going green with moss and ivy.
"""
import os
import sys

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..'))
from lib import *  # noqa: E402,F403
from lib.env_kit import pebble  # noqa: E402

N = 10
H = 6.5
R_OUT, R_IN = 1.6, 1.22


def rim_height(ang, j):
    """Broken rim: 1.0 at the back (+Y), down to ~0.42 at the front (-Y),
    with a jagged per-stone offset."""
    back = 0.5 + 0.5 * math.sin(ang)            # 1 at +Y, 0 at -Y
    jag = ((j * 37) % 7) / 7.0 - 0.5
    h = H * (0.40 + 0.60 * back ** 1.6) + jag * 1.1
    course = 0.55                                # broken along the stone courses
    return min(H, max(2.2, round(h / course) * course))


def build(a):
    rng = random.Random(7)
    st = math.pi / N
    # plinth ring, then the wall as N separate stone segments, each broken
    # off at its own course height -> a stepped, jagged rim
    drum = lathe([(R_OUT * 1.12, 0.0), (R_OUT * 1.12, 0.4), (R_OUT * 1.0, 0.55)], N, HM.stone,
                 smooth=False, cap_bottom=False, cap_top=False, start=st)
    step = 2 * math.pi / N
    for j in range(N):
        a0, a1 = st + j * step, st + (j + 1) * step
        am = (a0 + a1) / 2
        top = rim_height(am, j)
        rings = []
        for z in (0.5, top):
            rings.append([Vector((math.cos(a0) * R_OUT, math.sin(a0) * R_OUT, z)),
                          Vector((math.cos(a1) * R_OUT, math.sin(a1) * R_OUT, z)),
                          Vector((math.cos(a1) * R_IN, math.sin(a1) * R_IN, z)),
                          Vector((math.cos(a0) * R_IN, math.sin(a0) * R_IN, z))])
        seg = loft(rings, cap_start=False, cap_end=True, col=HM.stone)
        drum.extend(seg)
    drum.paint(lambda c, n, old: (VD.moss_dark if n.z > 0.8 and c.z > 1.0 else
                                  HM.stone_dark if c.z < 0.42 else
                                  shade(HM.stone_dark, 0.85) if (n.x * c.x + n.y * c.y) < 0 else
                                  HM.stone_light if 2.6 < c.z < 3.0 else None))
    a.add(drum.vary(0.05, 3))
    # remaining merlons on the high back rim
    for ang in (70, 95, 120):
        r = math.radians(ang)
        z = rim_height(r, 0) - 0.15
        a.add(box(0.5, 0.42, 0.55, col=HM.stone_light).rot(0, 0, ang - 90)
              .move(math.cos(r) * (R_OUT + R_IN) / 2, math.sin(r) * (R_OUT + R_IN) / 2, z))
    # arrow slits and the dark doorway
    for ang, z in ((-160, 1.9), (30, 4.4), (150, 4.0)):
        r = math.radians(ang)
        a.add(box(0.16, 0.1, 0.7, col=HM.night).rot(0, 0, ang + 90)
              .move(math.cos(r) * R_OUT * 0.99, math.sin(r) * R_OUT * 0.99, z).no_ao())
    a.add(box(0.95, 0.14, 1.5, col=HM.night).move(0.0, -R_OUT * 1.04, 0.0).no_ao())
    a.add(box(1.15, 0.2, 0.2, col=HM.stone_light).move(0.0, -R_OUT * 1.06, 1.48))
    # a few proud stones
    for ang, z in ((-60, 1.6), (-105, 2.3), (20, 1.2), (-150, 1.0)):
        r = math.radians(ang)
        a.add(box(0.45, 0.1, 0.24, col=HM.stone_light if z > 1.5 else HM.stone_dark)
              .rot(0, 0, ang + 90).move(math.cos(r) * R_OUT * 1.0, math.sin(r) * R_OUT * 1.0, z))
    # broken floor beams poking through the wall
    for ang, z, ln, tilt in ((-25, 1.75, 0.9, -8), (190, 1.8, 0.7, 12), (40, 3.7, 0.9, 0)):
        r = math.radians(ang)
        p0 = Vector((math.cos(r) * (R_IN - 0.35), math.sin(r) * (R_IN - 0.35), z))
        p1 = Vector((math.cos(r) * (R_OUT + ln), math.sin(r) * (R_OUT + ln), z + tilt * 0.02))
        a.add(beam(p0, p1, t=0.2, col=HM.wood_dark))
    # collapsed upper floor heaped inside the drum (seen over the low front)
    a.add(blob(1.05, 1, 0.25, 5, (1.0, 1.0, 0.55), HM.stone_dark).vary(0.08, 2).move(0, 0.1, 0.3))
    # rubble spilling out at the front-right foot
    for i, (x, y, s) in enumerate(((1.3, -1.6, 0.42), (1.9, -0.9, 0.34), (0.6, -2.1, 0.3),
                                   (2.2, -1.8, 0.22), (-1.4, -1.7, 0.28))):
        a.add(pebble(s, 40 + i, HM.stone if i % 2 else HM.stone_light, squash=(1.2, 1.0, 0.7),
                     points=8).move(x, y, 0))
    a.add(box(0.7, 0.45, 0.4, col=HM.stone).rot(0, 8, 28).move(1.5, -2.3, 0.0))
    # ivy up the left side (front-left), ending in leafy clumps
    ivy = [(-1.45, -0.6, 0.0), (-1.7, -0.3, 1.6), (-1.6, 0.2, 3.0), (-1.55, 0.6, 4.6)]
    a.add(vine(ivy, 0.08, 0.05, n=4, col=HM.wood_dark, samples=6))
    for (x, y, z, r) in ((-1.75, -0.4, 1.3, 0.42), (-1.7, 0.15, 2.9, 0.5), (-1.6, 0.6, 4.4, 0.45),
                         (-1.2, -1.2, 0.35, 0.4)):
        a.add(foliage(r, seed=int(z * 10), squash=(0.7, 1.2, 1.0), sub=0, col=HM.foliage,
                      col_top=HM.foliage_light).move(x, y, z))
    a.point('overhead', (0, 0, H + 0.6))


if __name__ == '__main__':
    run(build, id='ruined_watchtower', kind='env', race=None, ao_dist=1.2)
