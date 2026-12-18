"""Seed pod - Seedcaster projectile (pierce, small splash).  A hard bark
pod with lime seams, four pale thorn spikes at the nose and a tuft of cream
seed fluff at the back.  Points along -Y here (+Z in Godot), centred."""
import os
import sys

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..'))
from lib import *  # noqa: E402,F403


def build(a):
    pod = lathe([(0.0, -0.3), (0.1, -0.2), (0.14, 0.0), (0.1, 0.17), (0.0, 0.24)], 6, VD.bark_light,
                smooth=True, sharp=60, start=0.0)
    # alternating bark / moss staves, like a beech nut
    pod.paint(lambda c, n, old: VD.moss if int((math.atan2(c.y, c.x) + math.pi) / (math.pi / 3)) % 2
              else None)
    a.add(pod.rot(-90, 0, 0))
    for k in range(4):
        t = thorn(0.17, 0.035, n=3, bend=0.0).rot(62, 0, 0).rot(0, 90 * k + 45, 0)
        a.add(t.move(0, -0.2, 0))
    for k in range(3):
        f = leaf(0.2, 0.1, fold=0.2, droop=-0.2, col=VD.petal, blunt=0.5)
        a.add(f.rot(25, 0, 0).rot(0, 120 * k, 0).move(0, 0.22, 0))


if __name__ == '__main__':
    run(build, id='seed_pod', kind='projectile', race='verdant')
