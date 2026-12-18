"""Sap glob - Verdant magic projectile.  A glowing amber drop with a fat head
and a whipping tail, two droplets trailing behind.  All Glow (sap).
Points along -Y here (+Z in Godot), origin at its centre."""
import os
import sys

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..'))
from lib import *  # noqa: E402,F403


def build(a):
    drop = lathe([(0.0, -0.22), (0.15, -0.14), (0.17, 0.0), (0.09, 0.18), (0.03, 0.34),
                  (0.0, 0.42)], 6, None, smooth=True, sharp=70).rot(-90, 0, 0)
    drop.deform(lambda v: Vector((v.x + 0.05 * max(0.0, v.y) ** 2 * 6, v.y, v.z)))
    a.add(drop.glow())
    for (x, y, z, r) in ((0.07, 0.52, 0.03, 0.05), (-0.04, 0.66, -0.02, 0.035)):
        a.add(sphere(r, 4, 3, smooth=True).glow().move(x, y, z))


if __name__ == '__main__':
    run(build, id='sap_glob', kind='projectile', race='verdant')
