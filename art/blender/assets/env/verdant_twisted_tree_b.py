"""Verdant twisted glowing tree b - lower, leaning the other way.

Recipe: lib/env_kit.py `vd_twisted_tree`.  Scatter advice: docs in the env kit report /
meta.json notes."""
import os
import sys

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..'))
from lib import *  # noqa: E402,F403
from lib import env_kit as K  # noqa: E402


def build(a):
    K.vd_twisted_tree(a, height=4.3, seed=3, lean=0.8)


if __name__ == '__main__':
    run(build, id='verdant_twisted_tree_b', kind='env', race='verdant', ao_dist=0.9)
