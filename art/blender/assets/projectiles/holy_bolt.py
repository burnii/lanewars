"""Holy bolt - Monk projectile.  A cream-white comet of light: a pointed
lozenge core with a four-ray star at its head and a tapering tail.  The core
is Glow in a warm cream (never the amber of Verdant sap); the star rays and the
collar are lit gold so the shape keeps its hue at any glow strength.  Points along -Y here (+Z in Godot), origin at its centre."""
import os
import sys

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..'))
from lib import *  # noqa: E402,F403


# The client renders Glow as (material emission colour) x (glow energy; 2.6 for this bolt)
# through a filmic tonemapper.  Highmark cream times 2.6 is above 1.0 in all three channels,
# so it came out pure white.  This warm cream keeps its blue channel at about half after the
# multiplication (linear 0.62 / 0.42 / 0.20 -> 1.6 / 1.1 / 0.52), so the bolt stays cream-gold
# however bright it is.  The same colour is the face colour (the dark albedo under the glow).
HOLY = C('#d0ad7a')


def build(a):
    # core: head at -Y, tail streaming to +Y
    core = lathe([(0.0, -0.34), (0.17, -0.2), (0.13, 0.0), (0.05, 0.3), (0.0, 0.5)], 6, None,
                 smooth=True, sharp=70).rot(-90, 0, 0)
    a.add(core.glow(HOLY))
    # four-ray star around the head, facing the flight direction
    for k in range(4):
        ray = lathe([(0.04, 0.0), (0.0, 0.3)], 3, None, smooth=False)
        ray.rot(0, 90, 0).rot(0, 45 + 90 * k, 0).move(0, -0.16, 0)
        a.add(ray.color(mix(HM.gold, HM.cloth, 0.35)).no_ao())   # rays are lit gold, not light: hue survives
    # gold collar ring so it is not one flat blob of light
    ring = tube([Vector((math.cos(t) * 0.15, -0.12, math.sin(t) * 0.15))
                 for t in [i * 2 * math.pi / 8 for i in range(9)]], 0.025, n=3, col=HM.gold,
                smooth=False, caps=False)
    a.add(ring)


if __name__ == '__main__':
    run(build, id='holy_bolt', kind='projectile', race='highmark', glow=HOLY)
