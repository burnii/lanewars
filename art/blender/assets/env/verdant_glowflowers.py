"""Verdant glowing flowers - lime stalks with leaf cups holding amber lights.

Recipe: lib/env_kit.py `vd_glowflowers`.  Scatter advice: docs in the env kit report /
meta.json notes."""
import os
import sys

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..'))
from lib import *  # noqa: E402,F403
from lib import env_kit as K  # noqa: E402


def build(a):
    K.vd_glowflowers(a, seed=2, count=3)


if __name__ == '__main__':
    run(build, id='verdant_glowflowers', kind='env', race='verdant', ao_dist=0.3)
