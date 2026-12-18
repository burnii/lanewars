"""Thorn - small Verdant projectile (thrown spines).  One bone-pale curved
thorn with a dark bark knot at its base.  Oversized (0.55 m) so it survives
the camera distance.  Points along -Y here (+Z in Godot), origin at its centre."""
import os
import sys

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..'))
from lib import thorn as thorn_shape  # noqa: E402
from lib import *  # noqa: E402,F403


def build(a):
    t = thorn_shape(0.5, 0.075, n=5, bend=0.18)
    t.move(0, 0, -0.25).rot(90, 0, 0)          # tip (+Z) -> -Y
    a.add(t)
    knot = sphere(0.085, 5, 3, VD.bark_dark, smooth=False, squash=(1, 0.8, 1)).move(0, 0.25, 0.0)
    a.add(knot)


if __name__ == '__main__':
    run(build, id='thorn', kind='projectile', race='verdant')
