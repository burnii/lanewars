"""Highmark crates - three stacked crates and a grain sack.

Recipe: lib/env_kit.py `hm_crates`.  Scatter advice: docs in the env kit report /
meta.json notes."""
import os
import sys

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..'))
from lib import *  # noqa: E402,F403
from lib import env_kit as K  # noqa: E402


def build(a):
    K.hm_crates(a, seed=1)


if __name__ == '__main__':
    run(build, id='highmark_crates', kind='env', race='highmark', ao_dist=0.4)
