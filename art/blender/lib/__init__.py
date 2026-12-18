"""Lane Wars model library.  `from lib import *` in an asset script gives you
the palette, the mesh primitives, the kit pieces, the rig and `run()`."""
import math
import random

from mathutils import Vector

from .palette import HM, VD, C, mix, scale as shade, TEAM_BLUE, TEAM_RED, GROUND, GLOW_SAP
from .geom import (Part, V, box, ering, loft, lathe, prism, sphere, ico, blob, hull, tube,
                   extrude, bezier, join, rot_matrix, PALETTE, TEAM, GLOW, FWD, BACK, LEFT,
                   RIGHT, UP)
from .shapes import *          # noqa: F401,F403
from .shapes import orient
from .rig import (Rig, Biped, Clip, FPS, IDLE_LEN, WALK_LEN, ATTACK_LEN, ATTACK_HIT, DEATH_LEN,
                  CAST_LEN, CAST_HIT)
from .asset import Asset, run
from .quadruped import Quadruped
from .verdant import *        # noqa: F401,F403
