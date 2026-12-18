"""Market - Highmark economy tier 1 (+8 gold per tick).

Silhouette idea: a modest timber merchant house at the back and two market
stalls with big STRIPED team awnings in front - the only Highmark building
whose team colour is striped.  From above: one roof band + two striped
squares on a paved yard.
Team colour: house roof and stall awnings (top), banner (front).
Work loop (`work`, 2 s): the coin sign swings on its post.
The Guild Hall (its upgrade) is built from the same layout - see
lib/hm_buildings_market.py.
"""
import os
import sys

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..'))
from lib import *  # noqa: E402,F403
from lib.hm_buildings_kit import data_footprint  # noqa: E402
from lib.hm_buildings_market import build_market  # noqa: E402

FOOT = data_footprint('market')             # 2x2 cells of 2.5 m = 5 x 5 m


def build(a, foot=FOOT):
    build_market(a, foot, rich=False)


if __name__ == '__main__':
    run(build, id='market', kind='building', race='highmark', footprint=FOOT)
