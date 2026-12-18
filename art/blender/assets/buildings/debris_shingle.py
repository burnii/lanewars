"""Debris chunk: A roof shingle slab in TEAM COLOUR (0.5 m) - Highmark roofs fly apart in the owner's colour.

VFX throws a handful of these when a building collapses (event: building
destroyed).  Exported as kind 'projectile' because the contract fits: origin
at the centre of the chunk (it tumbles about its middle), no ground clamp,
tiny budget.  File: game/assets/models/projectiles/debris_shingle.glb."""
import os
import sys

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..'))
from lib import *  # noqa: E402,F403
from lib import env_states as K  # noqa: E402


def build(a):
    K.debris_shingle(a)


if __name__ == '__main__':
    run(build, id='debris_shingle', kind='projectile', race=None)
