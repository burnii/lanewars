"""Grass tuft c - low, cool and dark (Verdant half).

Recipe: lib/env_kit.py `nt_grass`.  Scatter advice: docs in the env kit report /
meta.json notes."""
import os
import sys

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..'))
from lib import *  # noqa: E402,F403
from lib import env_kit as K  # noqa: E402


def build(a):
    K.nt_grass(a, seed=3, blades=6, h=0.36, cols=(VD.moss_dark, VD.leaf))


if __name__ == '__main__':
    run(build, id='grass_tuft_c', kind='env', race=None, ao_dist=0.15)
