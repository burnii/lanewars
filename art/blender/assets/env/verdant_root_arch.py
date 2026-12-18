"""Verdant root arch - three roots heaving out of the ground, one hanging sap pod.

Recipe: lib/env_kit.py `vd_root_arch`.  Scatter advice: docs in the env kit report /
meta.json notes."""
import os
import sys

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..'))
from lib import *  # noqa: E402,F403
from lib import env_kit as K  # noqa: E402


def build(a):
    K.vd_root_arch(a, seed=2)


if __name__ == '__main__':
    run(build, id='verdant_root_arch', kind='env', race='verdant', ao_dist=0.8)
