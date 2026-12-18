"""Verdant fern clump b - taller, with two lime fiddleheads.

Recipe: lib/env_kit.py `vd_ferns`.  Scatter advice: docs in the env kit report /
meta.json notes."""
import os
import sys

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..'))
from lib import *  # noqa: E402,F403
from lib import env_kit as K  # noqa: E402


def build(a):
    K.vd_ferns(a, seed=5, fronds=5, size=1.15, curls=2)


if __name__ == '__main__':
    run(build, id='verdant_ferns_b', kind='env', race='verdant', ao_dist=0.3)
