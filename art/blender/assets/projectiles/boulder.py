"""Boulder - Trebuchet projectile.  A chunky faceted stone (0.8 m) bound with
a rope cross so it reads as 'thrown on purpose', not a loose rock.  Centred on
its middle; the travel direction is -Y here (+Z in Godot) but a boulder has
no front - the client may tumble it."""
import os
import sys

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..'))
from lib import *  # noqa: E402,F403


def build(a, r=0.4):
    rng = random.Random(9)
    pts = []
    for _ in range(14):
        v = Vector((rng.uniform(-1, 1), rng.uniform(-1, 1), rng.uniform(-1, 1))).normalized()
        pts.append(v * r * rng.uniform(0.82, 1.0))
    a.add(hull(pts, HM.stone).vary(0.08, 2))
    for rz in (0,):
        band = tube([Vector((math.cos(t) * r * 0.97, 0, math.sin(t) * r * 0.97))
                     for t in [i * 2 * math.pi / 8 for i in range(9)]], 0.035, n=3,
                    col=HM.thatch, smooth=False, caps=False)
        a.add(band.rot(0, 0, rz + 20))


if __name__ == '__main__':
    run(build, id='boulder', kind='projectile', race='highmark')
