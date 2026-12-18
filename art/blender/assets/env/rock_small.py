"""Neutral rock, small (~0.45 m).

Recipe: lib/env_kit.py `nt_rocks`.  Scatter advice: docs in the env kit report /
meta.json notes."""
import os
import sys

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..'))
from lib import *  # noqa: E402,F403
from lib import env_kit as K  # noqa: E402


def build(a):
    K.nt_rocks(a, size='small', seed=1)


if __name__ == '__main__':
    run(build, id='rock_small', kind='env', race=None, ao_dist=0.3)
