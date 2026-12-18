"""Thornling - Verdant Choir tier 1.  Small thorny bramble creature, melee.

Read at game size: a low dark bramble ball bristling with pale thorns, one
oversized claw arm, and a team-colour blossom crown that fills the top view.
Shape language: round, lopsided, nothing straight.
"""
import os
import sys

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..'))
from lib import *  # noqa: E402,F403


def claw(n, length, spread, knot_r, seed=0):
    """Knot of bark with n pale thorn talons, built hanging down -Z."""
    rng = random.Random(seed)
    out = blob(knot_r, 1, 0.12, seed, col=VD.bark_dark)
    for i in range(n):
        t = thorn(length * rng.uniform(0.85, 1.1), knot_r * 0.55, 4, bend=0.35)
        t.rot(180, 0, 0)                       # point down, curl forward
        t.rot(spread * 0.6, 0, 0)
        t.rot(0, (i - (n - 1) / 2) * spread, 0)
        t.move((i - (n - 1) / 2) * knot_r * 0.6, 0, -knot_r * 0.4)
        out.extend(t)
    return out


def build(a):
    rig = Biped(hip_x=0.17, hip_z=0.30, knee_z=0.17, ankle_z=0.05, foot_len=0.16,
                pelvis_z=0.34, waist_z=0.44, neck_z=0.84, head_top=1.08,
                shoulder_x=0.34, shoulder_z=0.68, upper_arm=0.22, forearm=0.23, hand=0.12,
                arm_dir=(0.62, 0.0, -1.0))
    a.rig = rig
    J = rig.J
    rng = random.Random(7)

    # ---- body: a lumpy knot of bark, moss on top, dark below ---------------------
    BC = V(0, 0.01, 0.56)
    body = blob(0.365, 2, 0.085, seed=4, squash=(1.06, 0.98, 0.90), col=VD.bark)
    body.paint(lambda c, n, old: VD.bark_light if n.z > 0.88 else
               (VD.bark_light if n.z > 0.35 or (n.z > 0.05 and n.y < -0.3) else
                (VD.bark_dark if n.z < -0.45 else None)))
    body.vary(0.07, 2)
    a.add(body.move(*BC), 'chest')
    # bramble vines binding the knot (two tilted hoops)
    for tilt, roll, r, zc, th in ((18, 8, 0.385, 0.52, 0.045), (-24, -14, 0.375, 0.62, 0.038)):
        pts = [V(math.cos(2 * math.pi * i / 9) * r * 1.05, math.sin(2 * math.pi * i / 9) * r * 0.98, 0)
               for i in range(10)]
        hoop = tube(pts, th, n=4, col=VD.bark_dark, smooth=True, sharp=60, caps=False)
        hoop.rot(tilt, roll, 0).move(0, 0.01, zc)
        a.add(hoop, 'chest')
    # pale thorns over the back and shoulders
    spots = [(0.0, 0.75, 0.62, 0.26), (0.55, 0.45, 0.68, 0.22), (-0.5, 0.55, 0.62, 0.24),
             (0.85, -0.05, 0.50, 0.20), (-0.88, 0.05, 0.45, 0.22), (0.3, 0.9, 0.2, 0.22),
             (-0.35, 0.92, 0.12, 0.20), (0.72, 0.62, 0.2, 0.18), (-0.75, 0.58, 0.1, 0.2),
             (0.0, 0.98, -0.12, 0.18)]
    for (dx, dy, dz, ln) in spots:
        d = V(dx, dy, dz).normalized()
        t = thorn(ln * 1.3, 0.058, 4, bend=0.18)
        orient(t, d)
        pos = BC + V(d.x * 0.365 * 1.02, d.y * 0.36 * 0.95, d.z * 0.33 * 0.9)
        a.add(t.move(*pos), 'chest')

    # ---- face: glowing sap eyes under a mossy brow, thorn fangs ---------------------
    for sg, r in ((1, 0.062), (-1, 0.078)):       # lopsided on purpose
        e = sphere(r, 6, 4, None, smooth=True).glow()
        a.add(e.move(sg * 0.135, -0.318, 0.615 + (0.012 if sg < 0 else 0)), 'chest')
    brow = tube([(-0.25, -0.27, 0.70), (-0.08, -0.345, 0.725), (0.10, -0.345, 0.70),
                 (0.25, -0.27, 0.675)], [0.03, 0.05, 0.045, 0.03], n=4, col=VD.moss_dark,
                smooth=True, sharp=60)
    a.add(brow, 'chest')
    mouth = box(0.24, 0.05, 0.055, bevel=0.015, col=VD.bark_dark, center=True)
    a.add(mouth.rot(8, 0, 0).move(0, -0.345, 0.46), 'chest')
    for x in (-0.07, 0.03, 0.09):
        f = thorn(0.07, 0.022, 3, bend=0.0)
        a.add(f.rot(180, 0, 0).move(x, -0.365, 0.475), 'chest')

    # ---- legs: stubby roots -------------------------------------------------------------
    for s, sg in (('L', 1), ('R', -1)):
        a.add(limb(J['hip_' + s] + V(0, 0, 0.05), J['knee_' + s], J['ankle_' + s],
                   0.090, 0.078, 0.072, 'thigh_' + s, 'shin_' + s, n=5, col=VD.bark_light))
        foot = box(0.17, 0.25, 0.09, bevel=0.03, col=VD.bark_dark, taper=(0.7, 0.6))
        foot.move(J['ankle_' + s].x, -0.05, 0)
        a.add(foot, 'foot_' + s)
        for k in (-1, 1):
            toe = thorn(0.10, 0.03, 3, bend=0.0)
            toe.rot(-100, 0, 0).move(J['ankle_' + s].x + k * 0.05, -0.16, 0.035)
            a.add(toe, 'foot_' + s)

    # ---- arms: vine arms, the right one a heavy claw ---------------------------------------
    for s, sg, rr, cl in (('L', 1, 0.062, (2, 0.14, 26, 0.072)), ('R', -1, 0.082, (3, 0.21, 24, 0.10))):
        a.add(limb(J['shoulder_' + s], J['elbow_' + s], J['wrist_' + s],
                   rr * 1.15, rr, rr * 1.05, 'upper_arm_' + s, 'forearm_' + s, n=5, col=VD.bark,
                   bulge=1.25))
        c = claw(cl[0], cl[1], cl[2], cl[3], seed=3 + cl[0])
        d = (J['palm_' + s] - J['wrist_' + s]).normalized()
        orient(c, -d)                          # claw built along -Z -> along the arm
        a.add(c.move(*(J['wrist_' + s] + d * cl[3] * 0.7)), 'hand_' + s)
        if s == 'R':
            for k in range(2):                 # thorns on the big forearm
                t = thorn(0.13, 0.035, 4, bend=0.2)
                orient(t, V(-0.8, 0.5 - k, 0.3))
                p = J['elbow_R'] + (J['wrist_R'] - J['elbow_R']) * (0.25 + 0.4 * k) + V(-0.06, 0, 0)
                a.add(t.move(*p), 'forearm_R')

    # ---- crown: the team-colour blossom, leaves and a curled sprout -------------------------
    crown_c = V(0.03, 0.05, 0.875)
    fl = flower(r=0.44, petals=6, cup=26.0, core_r=0.11, seed=5, droop=0.10)
    fl.rot(-8, 5, 0)
    a.add(fl.move(*crown_c), 'head')
    # a second, wider ring of team petals lying over the shoulders like a mane: from the game
    # camera the whole top of the creature is team colour, with the pale thorns sticking through
    mane = flower(r=0.52, petals=7, cup=-4.0, core_r=0.0, seed=9, droop=0.22, glow_core=False)
    a.add(mane.rot(-6, 3, 26).move(crown_c.x, crown_c.y, crown_c.z - 0.05), 'head')
    for ang, ln, tilt in ((35, 0.30, 34), (150, 0.26, 28), (250, 0.24, 40)):
        lf = leaf(ln, 0.15, fold=0.3, droop=0.25, col=VD.leaf_bright, col2=VD.moss)
        lf.rot(tilt, 0, 0).rot(0, 0, ang)
        a.add(lf.move(crown_c.x, crown_c.y, crown_c.z - 0.045), 'head')
    sprout = vine([(0.0, 0.0, 0.0), (-0.02, 0.05, 0.16), (-0.12, 0.10, 0.24), (-0.17, 0.02, 0.16)],
                  0.022, 0.008, n=3, col=VD.leaf_bright, samples=5)
    a.add(sprout.move(crown_c.x - 0.02, crown_c.y + 0.03, crown_c.z + 0.05), 'head')

    a.point('overhead', (0, 0, 1.35))
    a.point('hit', (0, -0.8, 0.4))

    # =========================================================== animation ====
    def ready(c, f, ease='smooth', **over):
        k = dict(hips_pos=(0, 0, 0), hips=(0, 0, 0), chest=(4, 0, 0), head=(0, 0, 0),
                 upper_arm_L=(0, 0, 0), forearm_L=(-30, 0, 0), hand_L=(0, 0, 0),
                 upper_arm_R=(0, 0, 0), forearm_R=(-34, 0, 0), hand_R=(0, 0, 0))
        k.update(over)
        c.key(f, ease, **k)

    # ---- idle: heavy breathing, the crown nods, the claw flexes -------------------------
    c = rig.clip('idle', IDLE_LEN, loop=True)
    ready(c, 0, foot_L_pos=(0, 0, 0), foot_R_pos=(0, 0, 0))
    ready(c, 30, hips_pos=(0.012, 0, -0.03), hips=(0, 3, 0), chest=(9, -3, 0), head=(-10, 6, 8),
          upper_arm_R=(-6, 5, 0), forearm_R=(-26, 0, 0), hand_R=(-14, 0, 0),
          upper_arm_L=(4, -4, 0))
    c.key(44, head=(6, -5, -6))
    c.close_loop()

    # ---- walk: a rolling scuttle, long arms swinging ----------------------------------------
    c = rig.clip('walk', WALK_LEN, loop=True)
    rig.add_walk(c, stride=0.62, lift=0.09, bob=0.03, sway=0.04, twist=11.0, lean=12.0, roll=6.0,
                 toe=20.0)
    for f in range(0, WALK_LEN + 1, 3):
        ph = 2 * math.pi * f / WALK_LEN
        sw = math.cos(ph)
        c.key(f, upper_arm_L=(26 * sw, 0, 0), forearm_L=(-48 - 10 * sw, 0, 0), hand_L=(0, 0, 0),
              upper_arm_R=(-22 * sw, 0, 0), forearm_R=(-56 + 10 * sw, 0, 0), hand_R=(0, 0, 0),
              head=(-8 + 7 * math.cos(2 * ph + 0.8), 5 * math.sin(ph), 0))

    # ---- attack: rear up, overhead claw slam, hit at ATTACK_HIT --------------------------------
    c = rig.clip('attack', ATTACK_LEN, hit=ATTACK_HIT)
    R_REST, R_ROT = rig.hand_target(rig.get_clip('idle'), 0, 'R', space='model')
    c.space['hand_R'] = 'model'

    def atk(f, ease='smooth', **over):
        k = dict(hips_pos=(0, 0, 0), hips=(0, 0, 0), chest=(4, 0, 0), head=(0, 0, 0),
                 upper_arm_L=(0, 0, 0), forearm_L=(-30, 0, 0), hand_L=(0, 0, 0),
                 hand_R_pos=R_REST, hand_R=R_ROT, elbow_R=(-1.0, 0.3, 0.5),
                 foot_L_pos=(0, 0, 0), foot_R_pos=(0, 0, 0), foot_L=(0, 0, 0), foot_R=(0, 0, 0))
        k.update(over)
        c.key(f, ease, **k)

    atk(0)
    # wind-up: rears right back on its heels, the claw high behind its head
    atk(8, 'out', hips_pos=(0, 0.10, 0.05), hips=(-14, 0, -10), chest=(-26, 0, -20), head=(-20, 0, 12),
        hand_R_pos=(-0.50, 0.30, 1.20), hand_R=(-160, 0, 0), elbow_R=(-1.0, 0.3, 0.4),
        upper_arm_L=(-40, -20, 0), forearm_L=(-50, 0, 0), foot_L_pos=(0, -0.06, 0.07), foot_L=(-14, 0, 0))
    # slam: the whole body is thrown forward behind the claw, front foot stamps in
    atk(ATTACK_HIT, 'in3', hips_pos=(0, -0.24, -0.14), hips=(12, 0, 10), chest=(32, 0, 20),
        head=(20, 0, -10), hand_R_pos=(-0.14, -0.90, 0.16), hand_R=(-58, 0, 0),
        elbow_R=(-1.0, 0.2, 0.6), upper_arm_L=(58, -10, 0), forearm_L=(-10, 0, 0),
        foot_L_pos=(0, -0.24, 0), foot_R_pos=(0, 0.0, 0.03), foot_R=(22, 0, 0))
    c.copy_pose(ATTACK_HIT, 15, 'linear')
    c.key(15, chest=(27, 0, 18), hips_pos=(0, -0.23, -0.11), head=(8, 0, -8))
    c.copy_pose(ATTACK_HIT, 17, 'smooth')
    atk(24, 'smooth', hips_pos=(0, -0.08, -0.03), hips=(4, 0, 0), chest=(12, 0, 2),
        hand_R_pos=(-0.50, -0.34, 0.36), hand_R=(-30, 0, 0), foot_L_pos=(0, -0.10, 0.05))
    atk(ATTACK_LEN)

    # ---- death: a real fall - bowled over onto its back -------------------------------------
    c = rig.clip('death', DEATH_LEN)

    def die(f, ease='smooth', **over):
        k = dict(hips_pos=(0, 0, 0), hips=(0, 0, 0), chest=(4, 0, 0), head=(0, 0, 0),
                 upper_arm_L=(0, 0, 0), forearm_L=(-30, 0, 0), hand_L=(0, 0, 0),
                 upper_arm_R=(0, 0, 0), forearm_R=(-34, 0, 0), hand_R=(0, 0, 0),
                 thigh_L=(0, 0, 0), shin_L=(0, 0, 0), thigh_R=(0, 0, 0), shin_R=(0, 0, 0),
                 foot_L=(0, 0, 0), foot_R=(0, 0, 0))
        k.update(over)
        c.key(f, ease, **k)

    die(0)
    # knocked off its feet: arms fly up, it tips over backwards and lands on its thorny back
    # with a bounce, root legs kicking in the air, the blossom crushed under it
    die(4, 'out', hips_pos=(0, 0.06, 0.06), hips=(-14, 0, 0), chest=(-16, 0, 0), head=(-20, 0, 0),
        upper_arm_L=(-110, -20, 0), upper_arm_R=(-110, 20, 0), thigh_L=(14, 0, 0), thigh_R=(-22, 0, 0),
        shin_R=(30, 0, 0))
    die(11, 'in', hips_pos=(0, 0.22, 0.10), hips=(-56, 0, 4), chest=(-6, 0, 0), head=(-10, 0, 0),
        upper_arm_L=(-140, -30, 0), upper_arm_R=(-130, 30, 0), thigh_L=(-40, 0, 8), thigh_R=(-64, 0, -8),
        shin_L=(50, 0, 0), shin_R=(60, 0, 0))
    final = dict(hips_pos=(0, 0.40, 0.09), hips=(-98, 0, 7), chest=(0, 0, 0), head=(24, 0, 12),
                 upper_arm_L=(-66, -62, 0), upper_arm_R=(-40, 58, 0), forearm_L=(-34, 0, 0),
                 forearm_R=(-20, 0, 0), thigh_L=(-58, 0, 18), thigh_R=(-24, 0, -22),
                 shin_L=(64, 0, 0), shin_R=(30, 0, 0), foot_L=(-30, 0, 0), foot_R=(-10, 0, 0))
    die(17, 'in3', **final)
    die(21, 'out', **dict(final, hips_pos=(0, 0.44, 0.16), hips=(-90, 0, 7), thigh_L=(-84, 0, 18),
                          thigh_R=(-60, 0, -22), upper_arm_L=(-90, -50, 0), upper_arm_R=(-70, 46, 0)))
    die(26, 'in', **final)
    die(30, 'smooth', **dict(final, thigh_L=(-44, 0, 18), shin_L=(44, 0, 0), thigh_R=(-34, 0, -22)))
    die(DEATH_LEN, 'smooth', **final)


if __name__ == '__main__':
    run(build, id='thornling', kind='unit', race='verdant')
