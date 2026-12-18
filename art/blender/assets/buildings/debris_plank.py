"""Debris chunk: A snapped timber plank (0.9 m) with a splintered end.

VFX throws a handful of these when a building collapses (event: building
destroyed).  Exported as kind 'projectile' because the contract fits: origin
at the centre of the chunk (it tumbles about its middle), no ground clamp,
tiny budget.  File: game/assets/models/projectiles/debris_plank.glb."""
import os
import sys

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..'))
from lib import *  # noqa: E402,F403
from lib import env_states as K  # noqa: E402


def build(a):
    K.debris_plank(a)


if __name__ == '__main__':
    run(build, id='debris_plank', kind='projectile', race=None)
