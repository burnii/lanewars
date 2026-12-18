"""Verdant giant mushroom cluster - pale stems, dark spotted caps, glowing gills.

Recipe: lib/env_kit.py `vd_mushrooms`.  Scatter advice: docs in the env kit report /
meta.json notes."""
import os
import sys

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..'))
from lib import *  # noqa: E402,F403
from lib import env_kit as K  # noqa: E402


def build(a):
    K.vd_mushrooms(a, seed=1, big=True)


if __name__ == '__main__':
    run(build, id='verdant_mushrooms_a', kind='env', race='verdant', ao_dist=0.6)
