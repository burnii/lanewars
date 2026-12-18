"""Construction state, Verdant, 2x2 cells - generic: shown for ANY Verdant
building of this footprint while it is under construction.
Recipe and team-colour rules: lib/env_states.py `construction_verdant`.  Size follows
the cell size in game/data/map.json."""
import os
import sys

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..'))
from lib import *  # noqa: E402,F403
from lib import env_states as K  # noqa: E402

CELLS = 2


def build(a):
    K.construction_verdant(a, CELLS)


if __name__ == '__main__':
    run(build, id='construction_verdant_2x2', kind='building', race='verdant', footprint=K.footprint(CELLS))
