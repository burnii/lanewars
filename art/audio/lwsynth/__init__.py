"""Lane Wars audio synthesis library (numpy only). See docs/AUDIO.md."""
from .core import *  # noqa: F401,F403
from .core import rng_for, n_of, t_of  # noqa: F401
from . import filters as F  # noqa: F401
from .fx import (convolve, make_ir, reverb, saturate, limiter, resample, varispeed, chorus, echo,  # noqa: F401
                 pan, to_stereo, to_mono, widen, Mix, frac_delay_read)
from .parts import *  # noqa: F401,F403
from .voice import voice, VOWELS  # noqa: F401
from .registry import sound, SOUNDS, CATEGORIES  # noqa: F401
