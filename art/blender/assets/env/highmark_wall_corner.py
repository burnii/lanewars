"""Highmark field wall corner - square pier with 1.4 m arms along +X and +Y.

Recipe: lib/env_kit.py `hm_wall_corner`.  Scatter advice: docs in the env kit report /
meta.json notes."""
import os
import sys

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..'))
from lib import *  # noqa: E402,F403
from lib import env_kit as K  # noqa: E402


def build(a):
    K.hm_wall_corner(a, seed=3)


if __name__ == '__main__':
    run(build, id='highmark_wall_corner', kind='env', race='highmark', ao_dist=0.4)
