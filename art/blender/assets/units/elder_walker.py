"""Elder Walker - Verdant Choir tier 3 siege giant.  Uproots buildings.

The race's showpiece: a walking ancient tree, about three militia tall (5.5 m).  Read
at game size: a whole tree crown that moves - one big team rosette on top and
one on each shoulder - above a dark hunched trunk with knuckle-dragging root
fists and a glowing sap heart in a hollow of its chest.

Budget exception (art bible): up to 3,000 triangles and 32 bones.
Slower clips than the standard unit: attack 42 frames with the hit at f18
(0.6 s), walk 40 frames for a 1.63 m stride, death 54 frames.  The real values
are in the meta.json.

Size: the model is authored at 8 m (all numbers below) and shipped at S = 0.68
of that - 8 m tall and 5.6 m wide was a wall across a 12 m lane.  S scales the
skeleton, every part, the attach points, the stride and every position key.
"""
import os
import sys

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..'))
from lib import *  # noqa: E402,F403

S = 0.68                 # shipped size / authored size
ATK_LEN, ATK_HIT = 42, 18
WALK = 40
DIE = 54


def build(a):
    dims = dict(hip_x=0.62, hip_z=2.0, knee_z=1.12, ankle_z=0.32, foot_len=0.7,
                pelvis_z=2.15, waist_z=2.95, neck_z=4.85, head_top=5.9,
                shoulder_x=1.5, shoulder_z=4.45, upper_arm=1.55, forearm=1.4, hand=0.7)
    rig = Biped(arm_dir=(0.2, -0.06, -1.0), **{k: v * S for k, v in dims.items()})
    a.rig = rig
    J = {k: v / S for k, v in rig.J.items()}       # joints in authoring (8 m) space

    def add(part, bone=None):                      # every part is authored big, shipped at S
        return a.add(part.scale(S, S, S), bone)

    def xbone(name, head, tail, parent):
        rig.bone(name, V(*head) * S, V(*tail) * S, parent)
    xbone('crown', (0, 0.0, 5.9), (0, 0.0, 6.9), 'head')
    xbone('jaw', (0, -0.55, 5.05), (0, -0.85, 4.75), 'head')
    xbone('bough_L', (1.2, 0.25, 4.9), (1.75, 0.3, 5.7), 'chest')
    xbone('bough_R', (-1.2, 0.25, 4.9), (-1.75, 0.3, 5.7), 'chest')
    xbone('lantern_L', (2.3, 0.1, 5.25), (2.3, 0.1, 4.5), 'bough_L')
    xbone('lantern_R', (-2.2, 0.3, 5.1), (-2.2, 0.3, 4.4), 'bough_R')
    xbone('heart', (0, -0.8, 3.85), (0, -0.8, 4.1), 'chest')

    # ---- trunk legs and root feet ------------------------------------------------------
    for s, sg in (('L', 1), ('R', -1)):
        hp, kn, an = J['hip_' + s], J['knee_' + s], J['ankle_' + s]
        add(limb(hp + V(0, 0, 0.2), kn, an, 0.52, 0.37, 0.49, 'thigh_' + s, 'shin_' + s, n=7,
                 col=VD.bark, bulge=1.2).vary(0.08, 5))
        # bark plates lapping down the thigh, a knotted knee cap with thorns, roots winding
        # down the shin into the foot, a ruff of thorns at the ankle
        for (dx, dy, z, r, yaw, tilt) in ((0.02, -0.50, 1.86, 0.36, 0, 12), (0.36, -0.30, 1.62, 0.32, 55, 10),
                                          (-0.05, -0.44, 1.44, 0.28, -8, 8)):
            pl = prism(5, r, 0.10, r_top=r * 0.8, col=VD.bark_light if z > 1.5 else VD.bark_dark)
            add(pl.scale(1, 1.25, 1).rot(90 - tilt, 0, 0).rot(0, 0, sg * yaw).move(kn.x + sg * dx, dy, z),
                'thigh_' + s)
        cap = blob(0.31, 1, 0.12, seed=7 + sg, squash=(1.15, 0.75, 1.0), col=VD.bark_light)
        add(cap.move(kn.x, -0.36, kn.z + 0.03), 'shin_' + s)
        for k in (-1, 1):
            t = thorn(0.46, 0.10, 4, bend=0.3)
            orient(t, V(k * 0.45, -0.8, 0.55))
            add(t.move(kn.x + k * 0.16, -0.52, kn.z + 0.12), 'shin_' + s)
        add(vine([(kn.x + sg * 0.34, -0.16, 1.02), (kn.x + sg * 0.50, -0.34, 0.70), (kn.x + sg * 0.26, -0.56, 0.40)],
                 0.10, 0.06, n=3, col=VD.bark_light, samples=4), 'shin_' + s)
        add(vine([(kn.x - sg * 0.30, 0.20, 1.0), (kn.x - sg * 0.44, 0.34, 0.66), (kn.x - sg * 0.20, 0.50, 0.42)],
                 0.09, 0.05, n=3, col=VD.bark_dark, samples=4), 'shin_' + s)
        for ang in (40, 90, 140):
            an_ = math.radians(ang if sg > 0 else 180 - ang)
            t = thorn(0.34, 0.09, 4, bend=0.2)
            orient(t, V(math.cos(an_) * 0.8, math.sin(an_) * 0.8, 0.6))
            add(t.move(an.x + math.cos(an_) * 0.50, -0.08 + math.sin(an_) * 0.50, 0.42), 'foot_' + s)
        pad = lathe([(0.60, 0.0), (0.63, 0.14), (0.50, 0.40), (0.0, 0.46)], 7, VD.bark_dark)
        pad.vary(0.08, 3)
        add(pad.move(J['ankle_' + s].x, -0.08, 0), 'foot_' + s)
        for k in (-1, 0, 1):
            toe = thorn(0.62, 0.20, 4, bend=0.25).color(VD.bark)
            add(toe.rot(-104, 0, k * 36).move(J['ankle_' + s].x + k * 0.30, -0.42 + abs(k) * 0.16, 0.24),
                  'foot_' + s)
        add(thorn(0.5, 0.11, 4, bend=0.3).rot(-40, 0, sg * -90)
              .move(J['knee_' + s].x + sg * 0.34, -0.1, 1.2), 'shin_' + s)

    # ---- hunched trunk ------------------------------------------------------------------
    trunk = torso([(1.85, 0.98, 0.78), (2.5, 0.86, 0.70), (3.3, 1.12, 0.88), (4.15, 1.55, 1.02),
                   (4.7, 1.38, 0.92), (5.0, 0.80, 0.66)], n=9, col=VD.bark, split_z=2.95, power=2.3)
    trunk.paint(lambda c, n, old: VD.bark_light if (n.z > 0.25 and c.z > 3.4) else
                (VD.bark_dark if c.z < 2.5 else None)).flat().vary(0.09, 4)
    add(trunk)
    # moss mantle over the shoulders and back (small area; dark)
    for sg in (-1, 1):
        sh = blob(0.72, 1, 0.1, seed=4 + sg, squash=(1.0, 0.95, 0.62), col=VD.bark_light)
        sh.paint(lambda c, n, old: VD.moss_dark if n.z > 0.55 else None)
        add(sh.move(sg * 1.42, 0.05, 4.62), 'chest')
    # sap heart in a knot hole of the chest
    ring = lathe([(0.52, -0.06), (0.56, 0.10), (0.38, 0.16)], 8, VD.bark_dark, cap_bottom=False,
                 cap_top=False)
    add(ring.rot(82, 0, 0).move(0, -0.88, 3.85), 'chest')
    add(sphere(0.36, 8, 5, None).glow().scale(1, 0.55, 1).move(0, -0.86, 3.85), 'heart')
    # spine thorns
    for i, (z, ln) in enumerate(((4.5, 0.9), (3.85, 0.8), (3.2, 0.62))):
        t = thorn(ln, 0.17, 4, bend=0.25)
        orient(t, V(0.15 * (1 if i % 2 else -1), 1.0, 0.45))
        add(t.move(0, 0.82 - (4.5 - z) * 0.12, z), 'chest' if z > 2.95 else 'hips')
    # root skirt hiding the hip joint
    for i, ang in enumerate((20, 75, 130, 185, 235, 290, 340)):
        rt = thorn(0.75, 0.2, 4, bend=0.3).color(VD.bark_dark if i % 2 else VD.bark)
        add(rt.rot(152, 0, 0).rot(0, 0, ang).move(math.cos(math.radians(ang + 90)) * 0.7,
                                                    math.sin(math.radians(ang + 90)) * 0.55, 2.15), 'hips')

    # ---- head: a stump with a hollow face ---------------------------------------------------
    hc = V(0, -0.30, 5.28)
    head = blob(0.80, 2, 0.07, seed=8, squash=(1.0, 0.95, 0.92), col=VD.bark_light)
    head.paint(lambda c, n, old: VD.bark if n.z < -0.2 else None).vary(0.07, 2)
    add(head.move(*hc), 'head')
    add(box(1.15, 0.30, 0.20, bevel=0.05, col=VD.bark_dark, center=True).rot(-8, 0, 0)
          .move(hc.x, hc.y - 0.66, hc.z + 0.24), 'head')                       # brow
    add(sap_eyes(0.30, 0.11, 0.15).move(hc.x, hc.y - 0.74, hc.z + 0.04), 'head')
    add(box(0.5, 0.16, 0.22, col=shade(VD.bark_dark, 0.5), center=True).no_ao()
          .move(hc.x, hc.y - 0.72, hc.z - 0.30), 'head')                       # mouth hollow
    jaw = box(0.72, 0.42, 0.20, bevel=0.05, col=VD.bark, center=True)
    add(jaw.move(hc.x, hc.y - 0.60, hc.z - 0.52), 'jaw')
    for k, ln in ((-1, 0.6), (0, 0.85), (1, 0.55)):                             # root beard
        b = thorn(ln, 0.11, 4, bend=0.2)
        add(b.rot(172, 0, 0).rot(0, 0, k * 14).move(hc.x + k * 0.24, hc.y - 0.66, hc.z - 0.58), 'jaw')
    for sg in (-1, 1):                                                         # tusk-horns
        hn = thorn(0.8, 0.13, 4, bend=0.5)
        orient(hn, V(sg * 0.9, -0.5, 0.5))
        add(hn.move(hc.x + sg * 0.62, hc.y - 0.25, hc.z + 0.2), 'head')

    # ---- the crown: canopy, team rosettes, lanterns ------------------------------------------
    add(vine([(0, -0.1, 5.7), (0.1, 0.1, 6.1), (0, 0.15, 6.4)], 0.34, 0.24, n=6, col=VD.bark,
               samples=3), 'crown')
    add(canopy(1.28, seed=2, squash=(1.0, 1.0, 0.66), sub=2, tone=0.3).move(0, 0.12, 6.62), 'crown')
    add(canopy(0.8, seed=5, sub=1, tone=0.3).move(0.8, 0.7, 6.3), 'crown')
    add(canopy(0.7, seed=7, sub=1, tone=0.3).move(-0.9, 0.5, 6.2), 'crown')
    add(bloom(1.0, 7, seed=1, cup=16.0).rot(26, 0, 0).move(0, -0.25, 7.48), "crown")
    for s, sg, sd in (('L', 1, 3), ('R', -1, 6)):
        p0, p1 = V(sg * 1.25, 0.2, 4.85), V(sg * (1.95 if sg > 0 else 1.85), 0.28 + (0 if sg > 0 else 0.2), 5.6)
        add(vine([p0, (p0 + p1) / 2 + V(sg * 0.2, 0, 0.1), p1], 0.26, 0.16, n=5, col=VD.bark,
                   samples=3), 'bough_' + s)
        add(canopy(0.9 if sg > 0 else 0.8, seed=sd, sub=1, tone=0.3).move(p1.x, p1.y, p1.z + 0.3), 'bough_' + s)
        add(bloom(0.66, 6, seed=sd, cup=18.0).rot(20, sg * -22, 0)
              .move(p1.x + sg * 0.1, p1.y - 0.25, p1.z + 1.0), 'bough_' + s)
        hp = V(2.3, 0.1, 5.25) if sg > 0 else V(-2.2, 0.3, 5.1)
        add(lantern(0.26, 0.75, th=0.05).move(*hp), 'lantern_' + s)

    # ---- huge root arms and fists ------------------------------------------------------------
    for s, sg in (('L', 1), ('R', -1)):
        add(limb(J['shoulder_' + s], J['elbow_' + s], J['wrist_' + s], 0.44, 0.34, 0.50,
                   'upper_arm_' + s, 'forearm_' + s, n=7, col=VD.bark, bulge=1.2))
        d = (J['palm_' + s] - J['wrist_' + s]).normalized()
        fc = J['wrist_' + s] + d * 0.42
        fist = blob(0.66, 1, 0.12, seed=3 + sg, squash=(1.0, 1.0, 1.05), col=VD.bark_dark)
        add(fist.move(*fc), 'hand_' + s)
        for k in (-1, 0, 1):                         # knuckle thorns point forward and down
            kn = thorn(0.62, 0.17, 4, bend=0.3)
            orient(kn, V(k * 0.45, -0.9, -0.3))
            add(kn.move(fc.x + k * 0.36, fc.y - 0.42, fc.z - 0.25), 'hand_' + s)
        el = J['elbow_' + s]
        t = thorn(0.6, 0.14, 4, bend=0.2)
        orient(t, V(sg * 0.5, 0.9, 0.3))
        add(t.move(el.x, el.y + 0.3, el.z), 'forearm_' + s)
        # a vine wound round the forearm
        w0, w1 = J['elbow_' + s], J['wrist_' + s]
        pts = []
        for i in range(7):
            tt = i / 6
            c0 = w0.lerp(w1, 0.12 + tt * 0.7)
            ang = tt * 2 * math.pi * 1.25 + (0 if sg > 0 else 1.5)
            rr = 0.40 + tt * 0.10
            pts.append(c0 + V(math.cos(ang) * rr, math.sin(ang) * rr, 0))
        add(tube(pts, 0.07, n=3, col=VD.leaf).flat(), 'forearm_' + s)

    a.point('overhead', (0, 0, 8.4 * S))
    a.point('hit', (0, -2.9 * S, 0.4 * S))

    # =========================================================== animation ====
    def ready(c, f, ease='smooth', **over):
        k = dict(hips_pos=(0, 0, 0), hips=(0, 0, 0), chest=(9, 0, 0), head=(4, 0, 0),
                 crown=(0, 0, 0), jaw=(0, 0, 0), bough_L=(0, 0, 0), bough_R=(0, 0, 0),
                 lantern_L=(0, 0, 0), lantern_R=(0, 0, 0), heart_scale=(1.0,),
                 upper_arm_L=(-14, 0, 0), forearm_L=(-24, 0, 0), hand_L=(0, 0, 0),
                 upper_arm_R=(-14, 0, 0), forearm_R=(-24, 0, 0), hand_R=(0, 0, 0),
                 foot_L_pos=(0, 0, 0), foot_R_pos=(0, 0, 0), foot_L=(0, 0, 0), foot_R=(0, 0, 0))
        k.update(over)
        k = {n: (tuple(x * S for x in v) if n.endswith('_pos') else v) for n, v in k.items()}
        c.key(f, ease, **k)

    # idle: slow breathing, the crown sways, the heart glows
    c = rig.clip('idle', IDLE_LEN, loop=True)
    ready(c, 0)
    ready(c, 30, hips_pos=(0.04, 0, -0.07), hips=(0, 1.5, 0), chest=(13, -2, 0), head=(0, 0, 9),
          crown=(-3, 4, 0), jaw=(8, 0, 0), bough_L=(0, 4, 0), bough_R=(0, 3, 0),
          lantern_L=(0, -9, 0), lantern_R=(5, -7, 0), heart_scale=(1.25,),
          upper_arm_L=(-18, 4, 0), upper_arm_R=(-10, -4, 0))
    c.key(46, head=(6, 0, -7), crown=(2, -3, 0), lantern_L=(0, 6, 0), lantern_R=(-4, 6, 0))
    c.close_loop()

    # walk: heavy, slow, everything on top lags behind the steps
    c = rig.clip('walk', WALK, loop=True)
    rig.add_walk(c, stride=2.4 * S, lift=0.42 * S, bob=0.12 * S, sway=0.14 * S, twist=9.0, lean=7.0, roll=4.0,
                 arm_swing=20.0)
    for i in range(5):
        f = round(WALK * i / 4)
        s1 = math.sin(2 * math.pi * i / 4)
        dn = 1.0 if i % 2 == 0 else -1.0             # contact frames 0/20/40 vs passing frames
        c.key(f, head=(4 - 3 * dn, 0, -4 * s1), crown=(4 * dn, 5 * s1, 0), jaw=(3 + 3 * dn, 0, 0),
              bough_L=(3 * dn, 4 * s1, 0), bough_R=(3 * dn, 4 * s1, 0),
              lantern_L=(10 * dn, -12 * s1, 0), lantern_R=(10 * dn, -12 * s1, 0), heart_scale=(1.0,),
              hand_L=(0, 0, 0), hand_R=(0, 0, 0))

    # attack: rears up with both fists overhead and brings them down (hit f18 = 0.6 s)
    c = rig.clip('attack', ATK_LEN, hit=ATK_HIT)
    ready(c, 0)
    up = dict(hips_pos=(0, 0.10, 0.0), hips=(-7, 0, 0), chest=(-16, 0, 0), head=(-16, 0, 0),
              crown=(8, 0, 0), jaw=(22, 0, 0), bough_L=(8, 0, 0), bough_R=(8, 0, 0),
              lantern_L=(-20, 0, 0), lantern_R=(-20, 0, 0), heart_scale=(1.5,),
              upper_arm_L=(-158, -12, 0), upper_arm_R=(-158, 12, 0),
              forearm_L=(-34, 0, 0), forearm_R=(-34, 0, 0))
    ready(c, 10, 'out', **up)
    ready(c, 13, 'smooth', **dict(up, chest=(-19, 0, 0), upper_arm_L=(-166, -12, 0),
                                  upper_arm_R=(-166, 12, 0)))
    down = dict(hips_pos=(0, -0.42, -0.50), hips=(14, 0, 0), chest=(36, 0, 0), head=(-14, 0, 0),
                crown=(-12, 0, 0), jaw=(4, 0, 0), bough_L=(-10, 0, 0), bough_R=(-10, 0, 0),
                lantern_L=(30, 0, 0), lantern_R=(30, 0, 0), heart_scale=(0.9,),
                upper_arm_L=(-66, 6, 0), upper_arm_R=(-66, -6, 0),
                forearm_L=(-10, 0, 0), forearm_R=(-10, 0, 0), hand_L=(-20, 0, 0), hand_R=(-20, 0, 0))
    ready(c, ATK_HIT, 'in3', **down)
    ready(c, 21, 'out', **dict(down, hips_pos=(0, -0.42, -0.44), crown=(10, 0, 0), bough_L=(8, 0, 0),
                               bough_R=(8, 0, 0), lantern_L=(-14, 0, 0), lantern_R=(-14, 0, 0),
                               upper_arm_L=(-63, 6, 0), upper_arm_R=(-63, -6, 0)))
    ready(c, 26, 'smooth', **dict(down, crown=(-3, 0, 0), bough_L=(0, 0, 0), bough_R=(0, 0, 0),
                                  lantern_L=(8, 0, 0), lantern_R=(8, 0, 0)))
    ready(c, 35, 'smooth', hips_pos=(0, -0.10, -0.12), hips=(4, 0, 0), chest=(16, 0, 0),
          upper_arm_L=(-30, 0, 0), upper_arm_R=(-30, 0, 0), lantern_L=(-6, 0, 0), lantern_R=(-6, 0, 0))
    ready(c, ATK_LEN)

    # death: staggers back, drops to its knees, topples forward; the heart goes out
    c = rig.clip('death', DIE)
    ready(c, 0)
    ready(c, 8, 'out', hips_pos=(0, 0.22, 0.05), hips=(-6, 0, 0), chest=(-12, 0, 6), head=(-22, 0, 0),
          crown=(8, 0, 0), jaw=(26, 0, 0), heart_scale=(1.6,), upper_arm_L=(-60, -40, 0),
          upper_arm_R=(-50, 40, 0), lantern_L=(-20, 0, 0), lantern_R=(-20, 0, 0))
    ready(c, 22, 'in', hips_pos=(0, -0.15, -1.02), hips=(8, 0, 3), chest=(24, 0, 4), head=(20, 0, 0),
          crown=(-8, 0, 0), jaw=(10, 0, 0), heart_scale=(0.7,), bough_L=(-8, 0, 0), bough_R=(-8, 0, 0),
          upper_arm_L=(-40, -12, 0), upper_arm_R=(-40, 12, 0), forearm_L=(-80, 0, 0),
          forearm_R=(-80, 0, 0), lantern_L=(25, 0, 0), lantern_R=(25, 0, 0),
          foot_L=(20, 0, 0), foot_R=(20, 0, 0))
    ready(c, 27, 'out', hips_pos=(0, -0.2, -0.94), hips=(10, 0, 3), chest=(20, 0, 4), head=(10, 0, 0),
          heart_scale=(0.6,), upper_arm_L=(-44, -12, 0), upper_arm_R=(-44, 12, 0),
          forearm_L=(-80, 0, 0), forearm_R=(-80, 0, 0), foot_L=(20, 0, 0), foot_R=(20, 0, 0))
    fin = dict(hips_pos=(0, -1.15, -1.28), hips=(66, 0, 4), chest=(16, 0, 3), head=(-30, 0, 12),
               crown=(-24, 6, 0), jaw=(30, 0, 0), heart_scale=(0.02,), bough_L=(-20, 10, 0),
               bough_R=(-26, -8, 0), lantern_L=(-70, 0, 0), lantern_R=(-70, 0, 0),
               upper_arm_L=(-166, -30, 0), upper_arm_R=(-152, 36, 0), forearm_L=(-18, 0, 0),
               forearm_R=(-32, 0, 0), hand_L=(-10, 0, 0), hand_R=(-10, 0, 0),
               foot_L_pos=(0, 0.1, 0.12), foot_R_pos=(0, 0.2, 0.14), foot_L=(66, 0, 8), foot_R=(70, 0, -8))
    ready(c, 40, 'in3', **fin)
    ready(c, 45, 'out', **dict(fin, hips_pos=(0, -1.15, -1.16), hips=(62, 0, 4), crown=(-14, 6, 0),
                               bough_L=(-10, 10, 0), bough_R=(-14, -8, 0)))
    ready(c, DIE, 'in', **fin)


if __name__ == '__main__':
    run(build, id='elder_walker', kind='unit', race='verdant', budget=(3000, 32))
