"""Verdant Castle (the Heartwood) - Verdant Choir main building.

The landmark of the forest side, as strong as the Highmark castle but its
opposite: one colossal living tree instead of walls and towers.  Read at game
size: a huge dark crown carrying three giant team rosettes, a trunk on
buttress roots with a glowing gate hollow, two lantern stalks flanking the
gate like towers, and a palisade of pale thorns where Highmark has
crenellations.  8 x 8 m footprint, about 12 m tall.  No sapling stage.
"""
import os
import sys

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..'))
from lib import *  # noqa: E402,F403

FOOT = (8.0, 8.0)


def build(a):
    fx, fy = FOOT
    rng = random.Random(21)
    CY = 0.35                                   # trunk sits a little back; the gate needs room

    # ---- the trunk ---------------------------------------------------------------------------
    trunk = lathe([(3.0, 0.0), (2.45, 0.9), (1.95, 2.3), (1.68, 4.0), (1.62, 5.6), (1.95, 6.7),
                   (1.5, 7.1)], 12, VD.bark, smooth=False)

    def lump(v):
        an = math.atan2(v.y, v.x)
        k = 1 + 0.09 * math.sin(an * 4 + v.z * 0.9) + 0.05 * math.sin(an * 7 - v.z * 1.7)
        tw = 0.10 * v.z
        x, y = v.x * k, v.y * k
        return V(x * math.cos(tw) - y * math.sin(tw), x * math.sin(tw) + y * math.cos(tw), v.z)
    trunk.deform(lump)
    trunk.paint(lambda c, n, old: VD.bark_dark if c.z < 1.0 else (VD.bark_light if (c.z > 4.6 and n.z > -0.1) else None))
    a.add(trunk.vary(0.09, 6).move(0, CY, 0))

    # ---- buttress roots (the two front ones frame the gate) ---------------------------------------
    for i, ang in enumerate((-128, -52, 5, 52, 100, 148, 196)):
        an = math.radians(ang)
        d = V(math.cos(an), math.sin(an), 0)
        L = 3.3 if abs(d.x) > 0.6 or d.y > 0 else 3.2
        h0 = rng.uniform(2.6, 3.4)
        ctrl = [d * 1.5 + V(0, CY, h0), d * 2.3 + V(0, CY, h0 * 0.62), d * 2.9 + V(0, CY * 0.6, 0.7),
                d * L + V(0, CY * 0.3, 0.02)]
        a.add(vine(ctrl, 0.62, 0.22, n=5, col=VD.bark if i % 2 else VD.bark_dark, samples=6))

    # ---- the gate hollow ------------------------------------------------------------------------------
    gy = CY - 2.25
    mouth = sphere(1.25, 8, 5, None, smooth=False, squash=(1.0, 0.5, 1.5))
    mouth.color(shade(VD.bark_dark, 0.45)).no_ao()
    a.add(mouth.move(0, gy + 0.35, 0.75))
    a.add(sphere(0.42, 8, 5).glow().move(0, gy + 0.1, 1.55))                 # the heart light
    a.add(sphere(0.16, 6, 4).glow().move(-0.55, gy - 0.05, 0.7))
    a.add(sphere(0.12, 6, 4).glow().move(0.6, gy - 0.02, 1.0))
    for sg, lean in ((-1, 0.2), (1, -0.25)):
        a.add(vine([(sg * 1.75, gy - 0.75, 0), (sg * 1.65, gy - 0.4, 1.7), (sg * 0.8 + lean, gy - 0.25, 3.05),
                    (lean, gy + 0.1, 2.85)], 0.42, 0.24, n=6, col=VD.bark_light, samples=8))
    for x, ln in ((-0.55, 0.55), (0.0, 0.75), (0.5, 0.5)):                   # fangs over the gate
        a.add(thorn(ln, 0.14, 4, bend=0.1).rot(176, 0, 0).move(x, gy - 0.32, 2.72 - abs(x) * 0.25))

    # ---- thorn palisade -----------------------------------------------------------------------------
    for i in range(18):
        ang = i * 20 + rng.uniform(-5, 5)
        if abs(((ang + 90) + 180) % 360 - 180) < 34:
            continue
        an = math.radians(ang)
        d = V(math.cos(an), math.sin(an), 0)
        t = thorn(rng.uniform(1.0, 1.6), 0.24, 4, bend=0.22)
        orient(t, d * 0.35 + V(0, 0, 1.0))
        a.add(t.move(*(d * 3.25 + V(0, CY * 0.2, 0.0))))

    # ---- gate stalks: the "towers" --------------------------------------------------------------------
    for sg, H, sd in ((-1, 5.6, 2), (1, 4.7, 5)):
        st, pts = spiral(H, 0.38, 0.06, turns=0.9, th0=0.36, th1=0.14, n=5, samples=9,
                         col=VD.bark_light, lean=(sg * -0.1, 0.25))
        base = V(sg * 2.95, -2.85, 0)
        a.add(st.move(*base))
        tip = pts[-1] + base
        a.add(sap_pod(0.42, n=7).move(tip.x, tip.y, tip.z + 0.85))
        a.add(bloom(0.8, 6, seed=sd).rot(18, sg * -14, 0).move(tip.x, tip.y - 0.05, tip.z + 1.35))
        for k, ang in ((4, 200 if sg > 0 else -20), (7, 90)):
            a.add(leaf(0.9, 0.4, fold=0.3, droop=0.35, col=VD.leaf, col2=VD.moss_dark)
                  .rot(20, 0, ang).move(*(pts[k] + base)))

    # ---- shelf fungi: pale balconies winding up the trunk ---------------------------------------------
    for i, (ang, z, r) in enumerate(((-150, 2.6, 0.95), (-20, 3.5, 0.85), (60, 4.4, 0.9), (160, 5.1, 0.75),
                                     (-100, 5.6, 0.7))):
        an = math.radians(ang)
        sh = prism(7, r, 0.16, r_top=r * 0.8, col=VD.thorn).scale(1, 0.72, 1)
        sh.paint(lambda c, n, old: VD.petal if n.z > 0.5 else None)
        rr = 1.62 + (0.3 if z < 3.0 else 0.05)
        a.add(sh.rot(0, 0, ang - 90).move(math.cos(an) * rr, CY + math.sin(an) * rr, z))
    # knot-hole windows
    for ang, z in ((-62, 4.3), (-118, 5.0), (-90, 5.9)):
        an = math.radians(ang)
        a.add(sphere(0.24, 6, 4).glow().scale(1, 0.5, 1.3)
              .move(math.cos(an) * 1.62, CY + math.sin(an) * 1.60, z))

    # ---- boughs and the crown ----------------------------------------------------------------------------
    crown = [((0.0, 0.35, 9.6), 2.75, 2, 2), ((-2.2, 0.1, 8.2), 1.72, 1, 4), ((2.15, 0.5, 8.5), 1.75, 1, 7),
             ((0.3, 2.0, 8.0), 1.7, 1, 9), ((0.2, -1.5, 8.1), 1.3, 1, 11)]
    for (c, r, sub, sd) in crown:
        c = V(*c)
        a.add(vine([(0, CY, 6.3), (c.x * 0.5, CY + (c.y - CY) * 0.5, 6.9 + (c.z - 8) * 0.3),
                    (c.x, c.y, c.z - r * 0.35)], 0.7, 0.4, n=6, col=VD.bark, samples=4))
        a.add(canopy(r, seed=sd, squash=(1.0, 1.0, 0.68), sub=sub, tone=0.28).move(*c))
    a.add(bloom(2.0, 8, seed=1, cup=16.0).rot(18, 0, 0).move(0.0, -0.1, 11.85))
    a.add(bloom(1.25, 7, seed=2, cup=18.0).rot(22, -22, 0).move(-2.4, -0.3, 9.6))
    a.add(bloom(1.25, 7, seed=3, cup=18.0).rot(20, 22, 0).move(2.35, 0.1, 9.95))
    # lanterns under the crown
    for (x, y, z, drop) in ((-2.4, -1.35, 7.5, 1.3), (2.3, -1.2, 7.7, 1.6), (-0.9, -2.0, 7.6, 1.0),
                            (1.6, 2.2, 7.3, 1.2), (-2.2, 1.7, 7.3, 1.4)):
        a.add(lantern(0.3, drop, th=0.06).move(x, y, z))

    a.point('spawn', (0, -fy / 2 - 0.3, 0))
    a.point('gate', (0, gy - 0.6, 0))
    a.point('overhead', (0, 0, 13.2))


if __name__ == '__main__':
    run(build, id='verdant_castle', kind='building', race='verdant', footprint=FOOT)
