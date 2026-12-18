"""Highmark field wall, broken - two stubs and tumbled stones (2 m, same axis as highmark_wall).

Recipe: lib/env_kit.py `hm_wall`.  Scatter advice: docs in the env kit report /
meta.json notes."""
import os
import sys

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..'))
from lib import *  # noqa: E402,F403
from lib import env_kit as K  # noqa: E402


def build(a):
    K.hm_wall(a, length=2.0, seed=5, broken=True)


if __name__ == '__main__':
    run(build, id='highmark_wall_broken', kind='env', race='highmark', ao_dist=0.4)
