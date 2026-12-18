"""Lane Wars shared palette.

Every colour used on a model comes from this file. Colours are written as sRGB
hex (what you see in a colour picker) and stored as linear RGB tuples, which is
what Blender colour attributes and glTF COLOR_0 expect.

Rules (see docs/ART_BIBLE.md):
  * Team colour is never taken from here for a model face - use the TeamColor
    material (Part.team()).  TEAM_BLUE / TEAM_RED exist for previews only.
  * No palette colour may sit close to the team hues (royal blue, signal red).
"""


def srgb_to_linear(c):
    return c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4


def linear_to_srgb(c):
    c = max(0.0, min(1.0, c))
    return c * 12.92 if c <= 0.0031308 else 1.055 * (c ** (1 / 2.4)) - 0.055


def C(hex_str):
    """'#rrggbb' (sRGB) -> linear (r, g, b)."""
    h = hex_str.lstrip('#')
    return tuple(srgb_to_linear(int(h[i:i + 2], 16) / 255.0) for i in (0, 2, 4))


def to_hex(lin):
    return '#' + ''.join('%02x' % round(linear_to_srgb(v) * 255) for v in lin[:3])


def mix(a, b, t):
    return tuple(a[i] + (b[i] - a[i]) * t for i in range(3))


def scale(a, f):
    return tuple(min(1.0, v * f) for v in a)


class _Pal:
    """Attribute access to a dict of hex strings; values are linear RGB."""

    def __init__(self, name, table):
        self._name = name
        self._hex = dict(table)
        for k, v in table.items():
            setattr(self, k, C(v))

    def items(self):
        return self._hex.items()


# ---------------------------------------------------------------- shared ----
TEAM_BLUE = C('#3f6fd8')   # royal blue  (player 0 default)
TEAM_RED = C('#d8473f')    # signal red  (player 1 default)
GROUND = C('#3d5f36')      # lane grass - the colour everything is seen against
SHADOW = C('#1a2238')      # night blue - baked occlusion is tinted towards this
WHITE = (1.0, 1.0, 1.0)

# -------------------------------------------------------------- Highmark ----
# Wood, stone, cloth, steel.  Warm naturals + cool stone/steel, gold as accent.
HM = _Pal('highmark', {
    'night':       '#1a2238',   # darkest value: eyes, door hollows, iron
    'gold':        '#e7c27a',   # trim, bosses, finials (accent, <5% of a model)
    'gold_dark':   '#b98f45',
    'stone':       '#8a8f99',   # main masonry
    'stone_light': '#b4b8c0',   # accent blocks, sills, crenel tops
    'stone_dark':  '#5f646f',   # base courses, shadow blocks
    'wood':        '#6b4a32',   # beams, doors, shafts
    'wood_light':  '#9b7349',   # planks, bows, handles
    'wood_dark':   '#463021',   # trousers, boots, shadowed timber
    'plaster':     '#e4d8bd',   # wattle-and-daub wall fill
    'cloth':       '#e9dfc8',   # cream linen: sleeves, fletching
    'skin':        '#e9b98d',
    'steel':       '#a9b2bf',   # helmets, blades
    'steel_dark':  '#737c8a',   # mail, rims
    'leather':     '#8b5d3a',   # belts, gloves, quivers
    'thatch':      '#cfae63',   # straw, hay, rope
    'grass':       '#3d5f36',
    'foliage':     '#4b7a3c',   # tidy round trees
    'foliage_light': '#6f9c47',
})

# ---------------------------------------------------------- Verdant Choir ---
# Bark, moss, leaf, thorn, petal, glowing sap.  Cool dark bark against acid
# greens, bone-pale thorns for value contrast, amber sap as the only emissive.
VD = _Pal('verdant', {
    'bark_dark':   '#33282f',   # plum-black heartwood, hollows
    'bark':        '#5a4338',   # main body of living wood
    'bark_light':  '#8a6c50',   # young vines, worn ridges
    'moss':        '#6d9b3b',   # top surfaces of anything old
    'moss_dark':   '#44702f',
    'leaf':        '#2f6c48',   # deep cool leaf
    'leaf_bright': '#a8d24c',   # new growth - the race's signature lime
    'thorn':       '#e3d9b2',   # bone-pale thorns, claws, teeth
    'petal':       '#f4ecd4',   # cream petals / seed fluff (non-team)
    'sap':         '#ffc23d',   # glowing sap (Glow material)
    'sap_deep':    '#d9822b',   # sap in shade, pod shells
    'rock':        '#6f7a76',   # lichen-grey stone
    'rock_dark':   '#4b5553',
})

GLOW_SAP = VD.sap

RACES = {'highmark': HM, 'verdant': VD}
