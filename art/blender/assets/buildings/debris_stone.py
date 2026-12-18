"""Debris chunk: A broken masonry chunk (0.45 m), Highmark stone with one light face.

VFX throws a handful of these when a building collapses (event: building
destroyed).  Exported as kind 'projectile' because the contract fits: origin
at the centre of the chunk (it tumbles about its middle), no ground clamp,
tiny budget.  File: game/assets/models/projectiles/debris_stone.glb."""
import os
import sys

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..'))
from lib import *  # noqa: E402,F403
from lib import env_states as K  # noqa: E402


def build(a):
    K.debris_stone(a)


if __name__ == '__main__':
    run(build, id='debris_stone', kind='projectile', race=None)
