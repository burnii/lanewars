"""Verdant glowbulb - a lantern plant: curled stalk, glowing sap bulb, broad
leaves.  Marks Verdant ground; the only light source colour of the race."""
import os
import sys

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..'))
from lib import *  # noqa: E402,F403


def build(a, height=2.5):
    k = height / 1.7
    st = [(0, 0, 0), (0.05 * k, 0.1 * k, 0.9 * k), (0.15 * k, 0.05 * k, 1.75 * k),
          (-0.38 * k, -0.1 * k, 1.75 * k), (-0.42 * k, -0.12 * k, 1.25 * k)]
    a.add(vine(st, 0.085 * k, 0.03 * k, n=5, col=VD.bark_light, samples=9))
    tip = bezier(st, 9)[-1]
    # no bark shell over the bulb: from the game camera (55 degrees from above) the shell hid
    # the glow.  A small calyx keeps the stalk-to-bulb join readable.
    a.add(sap_pod(0.27 * k, n=7, shell=False).move(tip.x, tip.y, tip.z + 0.02))
    a.add(prism(5, 0.10 * k, 0.07 * k, r_top=0.04 * k, col=VD.bark_dark).move(tip.x, tip.y, tip.z - 0.02))
    for ang, ln, tilt in ((20, 0.75, 38), (140, 0.62, 30), (255, 0.7, 44), (320, 0.45, 22)):
        lf = leaf(ln * k, ln * k * 0.5, fold=0.3, droop=0.35, col=VD.leaf_bright, col2=VD.moss)
        a.add(lf.rot(tilt, 0, 0).rot(0, 0, ang).move(0, 0, 0.06))
    a.add(vine([(0.02, 0.0, 0.5 * k), (0.3 * k, 0.2 * k, 0.9 * k), (0.42 * k, 0.3 * k, 0.72 * k)],
               0.04 * k, 0.015 * k, n=3, col=VD.leaf, samples=4))
    a.add(sap_pod(0.09 * k, n=5, shell=False).move(0.42 * k, 0.3 * k, 0.73 * k))


if __name__ == '__main__':
    run(build, id='verdant_glowbulb', kind='env', race='verdant', ao_dist=0.4)
