"""Arrow - Longbowman projectile.  Points along -Y here = +Z in Godot, origin
at its centre.  Slightly oversized (0.9 m) so it survives the camera distance."""
import os
import sys

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..'))
from lib import *  # noqa: E402,F403


def build(a):
    a.add(arrow(0.9, r=0.018, head=0.14, fletch=0.2, fletch_w=0.07))


if __name__ == '__main__':
    run(build, id='arrow', kind='projectile', race='highmark')
