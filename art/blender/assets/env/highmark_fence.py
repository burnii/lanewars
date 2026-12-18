"""Highmark fence - one 2 m post-and-rail section running along X."""
import os
import sys

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..'))
from lib import *  # noqa: E402,F403


def build(a, length=2.0):
    rng = random.Random(2)
    for x in (-length / 2 + 0.08, 0.0, length / 2 - 0.08):
        h = 0.95 + rng.uniform(-0.04, 0.05)
        a.add(box(0.14, 0.14, h, bevel=0.03, col=HM.wood, taper=(0.8, 0.8)).move(x, 0, 0)
              .rot(rng.uniform(-3, 3), rng.uniform(-3, 3), 0))
    for z, c in ((0.36, HM.wood_light), (0.70, HM.wood_light)):
        a.add(box(length, 0.06, 0.12, col=shade(c, rng.uniform(0.9, 1.05)), center=True)
              .rot(0, rng.uniform(-1.5, 1.5), 0).move(0, -0.07, z))


if __name__ == '__main__':
    run(build, id='highmark_fence', kind='env', race='highmark', ao_dist=0.3)
