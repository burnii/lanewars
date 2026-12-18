"""Highmark pine - four star-skirted cones on a short dark trunk; the only pointed tree.

Recipe: lib/env_kit.py `hm_pine`.  Scatter advice: docs in the env kit report /
meta.json notes."""
import os
import sys

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..'))
from lib import *  # noqa: E402,F403
from lib import env_kit as K  # noqa: E402


def build(a):
    K.hm_pine(a, height=5.6, seed=2)


if __name__ == '__main__':
    run(build, id='highmark_pine', kind='env', race='highmark', ao_dist=0.9)
