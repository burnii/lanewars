"""Verdant hanging vines - crooked bough from a stump, curtained with vines.

Recipe: lib/env_kit.py `vd_hanging_vines`.  Scatter advice: docs in the env kit report /
meta.json notes."""
import os
import sys

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..'))
from lib import *  # noqa: E402,F403
from lib import env_kit as K  # noqa: E402


def build(a):
    K.vd_hanging_vines(a, seed=1)


if __name__ == '__main__':
    run(build, id='verdant_hanging_vines', kind='env', race='verdant', ao_dist=0.7)
