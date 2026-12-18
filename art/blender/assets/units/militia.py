"""Militia - Highmark tier 1.  Cheap spear-and-shield frontline.

Read at game size: a steel hat disc, a team-colour tabard and shield, and one
tall vertical spear line.  Shape language: upright, symmetrical, tidy.
"""
import os
import sys

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..'))
from lib import *  # noqa: E402,F403

SPEAR_LEN = 2.0
GRIP = 0.80          # hand position along the shaft, from the butt


def build(a):
    rig = Biped()
    a.rig = rig
    J = rig.J

    # ---- legs ---------------------------------------------------------------
    for s, sg in (('L', 1), ('R', -1)):
        a.add(limb(J['hip_' + s] + V(0, 0, 0.03), J['knee_' + s], J['ankle_' + s] + V(0, 0, 0.01),
                   0.108, 0.098, 0.092, 'thigh_' + s, 'shin_' + s, col=HM.wood_dark))
        a.add(boot(0.29, 0.165, 0.13, HM.leather).move(J['ankle_' + s].x, 0, 0), 'foot_' + s)

    # ---- body: team tabard from skirt to shoulders ---------------------------
    tab = torso([(0.44, 0.285, 0.225), (0.61, 0.235, 0.172), (0.74, 0.225, 0.162),
                 (0.95, 0.280, 0.188), (1.09, 0.285, 0.182)],
                n=8, split_z=0.70).team()
    a.add(tab)
    hem = torso([(0.425, 0.293, 0.233), (0.47, 0.285, 0.224)], n=8).team(0.72)
    a.add(hem, 'hips')
    belt = torso([(0.615, 0.238, 0.178), (0.685, 0.234, 0.174)], n=8, col=HM.leather)
    a.add(belt, 'hips')
    a.add(box(0.09, 0.03, 0.09, bevel=0.015, col=HM.gold, center=True).move(0, -0.178, 0.65), 'hips')
    collar = torso([(1.015, 0.305, 0.205), (1.075, 0.300, 0.200), (1.135, 0.230, 0.165),
                    (1.185, 0.135, 0.115)],
                   n=8, col=HM.cloth)
    a.add(collar, 'chest')

    # ---- arms: cream gambeson sleeves, leather gloves -------------------------
    for s, sg in (('L', 1), ('R', -1)):
        arm = limb(J['shoulder_' + s], J['elbow_' + s], J['wrist_' + s] + V(0, 0, -0.02),
                   0.105, 0.090, 0.084, 'upper_arm_' + s, 'forearm_' + s, col=HM.cloth)
        a.add(arm)
        cap = lathe([(0.118, -0.115), (0.125, -0.02), (0.085, 0.06), (0.0, 0.085)], 6, None,
                    smooth=True, sharp=60, cap_bottom=False).team()
        a.add(cap.move(*J['shoulder_' + s]), 'upper_arm_' + s)
        a.add(mitten(0.092, HM.leather).move(*J['palm_' + s]), 'hand_' + s)

    # ---- head + kettle helmet --------------------------------------------------
    hc = V(0, 0, 1.40)
    a.add(head_ball(0.25).move(*hc), 'head')
    a.add(eyes(0.25, spread=0.38, height=-0.01, size=0.065).move(*hc), 'head')
    a.add(kettle_helm(0.262, brim=0.115).move(0, 0, hc.z + 0.075), 'head')

    # ---- shield on the left forearm (top towards -Y in the rest pose) ---------
    sh = heater_shield(0.58, 0.74)
    sh.rot(0, 0, 90)            # face out to the left (+X)
    sh.rot(90, 0, 0)            # top of the shield towards the front
    sh.move(J['elbow_L'].x + 0.125, 0.0, (J['elbow_L'].z + J['wrist_L'].z) / 2 - 0.02)
    a.add(sh, 'forearm_L')

    # ---- spear in the right fist -------------------------------------------------
    palm = J['palm_R']
    a.add(spear(SPEAR_LEN).move(palm.x, palm.y, palm.z - GRIP), 'hand_R')

    a.point('overhead', (0, 0, 1.95))
    a.point('hit', (0, -1.5, 1.0))

    # =========================================================== animation ====
    # Ready pose shared by frame 0 of every clip.
    HAND_R = (-0.39, -0.10, 0.86)            # spear planted, vertical
    HAND_L = (0.10, -0.30, 0.875)             # shield across the front-left
    ELBOW_L = (0.4, 0.25, -1.0)
    ELBOW_R = (-0.8, 0.6, -0.3)

    def ready(c, f, ease='smooth', **over):
        k = dict(hips_pos=(0, 0, 0), hips=(0, 0, 0), chest=(0, 0, 0), head=(0, 0, 0),
                 hand_R_pos=HAND_R, hand_R=(0, 0, 0), elbow_R=ELBOW_R,
                 hand_L_pos=HAND_L, hand_L=(0, 0, 0), elbow_L=ELBOW_L,
                 foot_L_pos=(0, 0, 0), foot_R_pos=(0, 0, 0), foot_L=(0, 0, 0), foot_R=(0, 0, 0))
        k.update(over)
        c.key(f, ease, **k)

    # ---- idle: breathing, a glance, spear stays planted ---------------------------
    c = rig.clip('idle', IDLE_LEN, loop=True)
    c.space['hand_R'] = 'model'
    ready(c, 0)
    c.key(30, hips_pos=(0, 0, -0.014), chest=(2.0, 0, 0), head=(-2.0, 0, 6.0))
    c.key(45, head=(0, 0, -5.0))
    c.close_loop()

    # ---- walk: spear shouldered upright, shield forward ------------------------------
    c = rig.clip('walk', WALK_LEN, loop=True)
    rig.add_walk(c, stride=1.0, lift=0.13, bob=0.035, twist=6.0, lean=7.0)
    for f in (0, 6, 12, 18, 24):
        up = 0.012 if f in (6, 18) else -0.012
        c.key(f, hand_R_pos=(-0.38, -0.16, 1.03 + up), hand_R=(-9.0, 0, 3.0), elbow_R=ELBOW_R,
              hand_L_pos=(0.10, -0.30, 0.885 - up), hand_L=(0, 0, 0), elbow_L=ELBOW_L,
              head=(-4.0, 0, 0))

    # ---- attack: coil, lunge with a step, hit at ATTACK_HIT --------------------------
    c = rig.clip('attack', ATTACK_LEN, hit=ATTACK_HIT)
    c.space['hand_R'] = 'model'
    ready(c, 0)
    # anticipation: weight back, spear levelled and drawn back
    ready(c, 7, 'out', hips_pos=(0, 0.07, -0.05), hips=(-4, 0, -10), chest=(-6, 0, -24),
          head=(4, 0, 22), hand_R_pos=(-0.40, 0.20, 1.04), hand_R=(88, 0, 0),
          hand_L_pos=(0.06, -0.33, 0.96))
    c.key(9, 'linear', foot_L_pos=(0, -0.10, 0.07), foot_L=(-12, 0, 0))
    # strike
    ready(c, ATTACK_HIT, 'in', hips_pos=(0, -0.24, -0.11), hips=(10, 0, 8), chest=(10, 0, 16),
          head=(-14, 0, -18), hand_R_pos=(-0.20, -0.86, 1.00), hand_R=(92, 0, 0),
          hand_L_pos=(0.20, -0.16, 0.90), foot_L_pos=(0, -0.36, 0), foot_L=(0, 0, 0),
          foot_R_pos=(0, 0.04, 0.035), foot_R=(24, 0, 0))
    c.copy_pose(ATTACK_HIT, 15, 'linear')
    c.key(15, hand_R_pos=(-0.20, -0.82, 1.00), hips_pos=(0, -0.22, -0.10))
    # recover
    ready(c, 23, 'smooth', hips_pos=(0, -0.06, -0.03), hips=(2, 0, 0), chest=(2, 0, -6),
          hand_R_pos=(-0.40, -0.16, 1.00), hand_R=(40, 0, 0),
          foot_L_pos=(0, -0.14, 0.06), foot_L=(8, 0, 0))
    ready(c, ATTACK_LEN)

    # ---- death: knocked back, knees fold, flat on the back ----------------------------
    c = rig.clip('death', DEATH_LEN)
    ready(c, 0)
    ready(c, 5, 'out', hips_pos=(0, 0.07, 0.02), chest=(-20, 0, 6), head=(-22, 0, 0),
          hand_R_pos=(-0.52, -0.12, 1.08), hand_L_pos=(0.48, -0.20, 1.05))
    ready(c, 14, 'smooth', hips_pos=(0, 0.16, -0.20), hips=(-22, 0, 0), chest=(-14, 0, 4),
          head=(14, 0, -6), hand_R_pos=(-0.56, -0.04, 1.02), hand_R=(-8, 14, 0),
          hand_L_pos=(0.50, -0.16, 0.98), foot_L_pos=(0.02, 0.04, 0.0), foot_R_pos=(-0.02, 0.0, 0.0))
    ready(c, 25, 'in', hips_pos=(0, 0.42, -0.41), hips=(-84, 0, 0), chest=(-4, 0, 3),
          head=(36, 0, -10), hand_R_pos=(-0.58, -0.10, 1.02), hand_R=(2, 20, 0),
          hand_L_pos=(0.44, -0.26, 0.98),
          # the heels are dragged along as he goes down, so the knees stay bent, not stretched
          foot_L_pos=(0.05, 0.12, 0.03), foot_L=(-40, 0, 10),
          foot_R_pos=(-0.04, 0.02, 0.03), foot_R=(-52, 0, -8))
    c.copy_pose(25, 29, 'out')
    c.key(29, hips_pos=(0, 0.44, -0.36), hips=(-80, 0, 0), head=(26, 0, -10))
    c.copy_pose(25, DEATH_LEN, 'in')
    c.key(DEATH_LEN, head=(34, 0, -14))


if __name__ == '__main__':
    run(build, id='militia', kind='unit', race='highmark')
