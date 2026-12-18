"""Highmark cottage - background farmhouse with a thatch roof (dressing, not a game building).

Recipe: lib/env_kit.py `hm_cottage`.  Scatter advice: docs in the env kit report /
meta.json notes."""
import os
import sys

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..'))
from lib import *  # noqa: E402,F403
from lib import env_kit as K  # noqa: E402


def build(a):
    K.hm_cottage(a)


if __name__ == '__main__':
    run(build, id='highmark_cottage', kind='env', race='highmark', ao_dist=0.9)
