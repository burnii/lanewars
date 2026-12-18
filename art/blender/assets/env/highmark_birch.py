"""Highmark birch - slim cream trunk with dark marks, tall pale crown.

Recipe: lib/env_kit.py `hm_birch`.  Scatter advice: docs in the env kit report /
meta.json notes."""
import os
import sys

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..'))
from lib import *  # noqa: E402,F403
from lib import env_kit as K  # noqa: E402


def build(a):
    K.hm_birch(a, height=5.2, seed=1)


if __name__ == '__main__':
    run(build, id='highmark_birch', kind='env', race='highmark', ao_dist=0.9)
