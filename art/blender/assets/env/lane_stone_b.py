"""Lane-edge stones - a flat stone and a small one.

Recipe: lib/env_kit.py `nt_lane_stone`.  Scatter advice: docs in the env kit report /
meta.json notes."""
import os
import sys

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..'))
from lib import *  # noqa: E402,F403
from lib import env_kit as K  # noqa: E402


def build(a):
    K.nt_lane_stone(a, seed=4, pair=True)


if __name__ == '__main__':
    run(build, id='lane_stone_b', kind='env', race=None, ao_dist=0.3)
