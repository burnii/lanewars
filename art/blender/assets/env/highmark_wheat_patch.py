"""Highmark wheat patch - 3 m x 2.3 m field strip, five rows of ripe wheat on a dark furrow bed.

Recipe: lib/env_kit.py `hm_wheat`.  Scatter advice: docs in the env kit report /
meta.json notes."""
import os
import sys

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..'))
from lib import *  # noqa: E402,F403
from lib import env_kit as K  # noqa: E402


def build(a):
    K.hm_wheat(a, length=3.0, rows=5, seed=1)


if __name__ == '__main__':
    run(build, id='highmark_wheat_patch', kind='env', race='highmark', ao_dist=0.4)
