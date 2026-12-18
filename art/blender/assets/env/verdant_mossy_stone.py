"""Verdant mossy stone - lichen-grey boulders under a moss cap with a sprout."""
import os
import sys

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..'))
from lib import *  # noqa: E402,F403


def build(a, size=1.0):
    big = rock(0.78 * size, seed=3, squash=(1.1, 0.9, 0.95)).top(VD.moss_dark, 0.86)
    a.add(big.vary(0.05, 1))
    a.add(rock(0.42 * size, seed=8, squash=(1.0, 1.0, 0.8), col=VD.rock_dark).top(VD.moss_dark, 0.9)
          .move(0.72 * size, -0.3 * size, 0))
    a.add(rock(0.28 * size, seed=5, squash=(1.0, 1.0, 0.8)).move(-0.62 * size, -0.42 * size, 0))
    for ang, ln in ((40, 0.36), (200, 0.3)):
        lf = leaf(ln * size, ln * size * 0.45, fold=0.3, droop=0.3, col=VD.leaf_bright, col2=VD.moss)
        a.add(lf.rot(40, 0, 0).rot(0, 0, ang).move(-0.1 * size, 0.1 * size, 0.66 * size))
    a.add(sap_pod(0.07 * size, n=5, shell=False).rot(180, 0, 0).move(-0.1 * size, 0.1 * size, 0.70 * size))


if __name__ == '__main__':
    run(build, id='verdant_mossy_stone', kind='env', race='verdant', ao_dist=0.5)
