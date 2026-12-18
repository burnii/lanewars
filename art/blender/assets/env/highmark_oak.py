"""Highmark oak - a tidy round lane-side tree.  Shape language: a straight
trunk and a few big clean clumps; Highmark nature is pruned."""
import os
import sys

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..'))
from lib import *  # noqa: E402,F403


def build(a, height=4.6, seed=4):
    k = height / 4.6
    trunk = lathe([(0.42 * k, 0.0), (0.26 * k, 0.35 * k), (0.21 * k, 1.5 * k), (0.17 * k, 2.3 * k)],
                  6, HM.wood, smooth=False)
    trunk.paint(lambda c, n, old: HM.wood_dark if c.z < 0.3 * k else None).vary(0.06, seed)
    a.add(trunk)
    a.add(beam((0, 0, 1.55 * k), (0.75 * k, 0.1 * k, 2.35 * k), t=0.16 * k, col=HM.wood))
    a.add(beam((0, 0, 1.75 * k), (-0.6 * k, -0.2 * k, 2.5 * k), t=0.14 * k, col=HM.wood))
    clumps = [((0.0, 0.05, 3.25), 1.25, (1.0, 1.0, 0.86)), ((0.95, 0.15, 2.75), 0.85, (1.0, 1.0, 0.8)),
              ((-0.85, -0.25, 2.85), 0.80, (1.0, 1.0, 0.8)), ((0.1, 0.75, 2.75), 0.75, (1.0, 1.0, 0.8)),
              ((0.2, -0.7, 2.6), 0.62, (1.0, 1.0, 0.8))]
    for i, (p, r, sq) in enumerate(clumps):
        a.add(foliage(r * k, seed=seed + i, squash=sq, sub=1 if r < 1.0 else 2, jitter=0.13)
              .move(p[0] * k, p[1] * k, p[2] * k))


if __name__ == '__main__':
    run(build, id='highmark_oak', kind='env', race='highmark', ao_dist=0.9)
