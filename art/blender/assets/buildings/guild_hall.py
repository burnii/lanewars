"""Guild Hall - Highmark economy tier 2, the upgrade of a Market (+15 gold).

Silhouette idea: the Market grown rich - same footprint, same two striped
stalls and the same coin sign, but the merchant house has grown a pale stone
ground storey with arches, a jettied upper storey, a taller roof crowned by a
lit lantern turret (team spire, gold vane), gold finials and a gold ridge; the yard is paved and guarded by
gold-capped bollards; a gold-banded strongbox replaces the sacks.
Team colour: roof, turret spire and awnings (top), banner (front).
Work loop (`work`, 2 s): the gilded coin sign swings.
"""
import os
import sys

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..'))
from lib import *  # noqa: E402,F403
from lib.hm_buildings_kit import data_footprint  # noqa: E402
from lib.hm_buildings_market import build_market  # noqa: E402

FOOT = data_footprint('guild_hall')             # 2x2 cells of 2.5 m = 5 x 5 m


def build(a, foot=FOOT):
    build_market(a, foot, rich=True)


if __name__ == '__main__':
    run(build, id='guild_hall', kind='building', race='highmark', footprint=FOOT)
