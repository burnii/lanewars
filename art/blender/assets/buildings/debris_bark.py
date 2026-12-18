"""Debris chunk: A curled shard of plum bark with a pale thorn (0.6 m) - Verdant buildings splinter into these.

VFX throws a handful of these when a building collapses (event: building
destroyed).  Exported as kind 'projectile' because the contract fits: origin
at the centre of the chunk (it tumbles about its middle), no ground clamp,
tiny budget.  File: game/assets/models/projectiles/debris_bark.glb."""
import os
import sys

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..'))
from lib import *  # noqa: E402,F403
from lib import env_states as K  # noqa: E402


def build(a):
    K.debris_bark(a)


if __name__ == '__main__':
    run(build, id='debris_bark', kind='projectile', race=None)
