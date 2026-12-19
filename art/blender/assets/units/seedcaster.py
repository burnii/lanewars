"""Seedcaster - Verdant Choir tier 1.  Ranged, small splash.

Read at game size: tall and thin (the opposite of the Thornling ball), with a
trumpet-flower head: a pod "cannon" ringed by team-colour petals, the loaded
seed glowing in its mouth.  It leans back, swells and spits at ATTACK_HIT.
"""
import os
import sys

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..'))
from lib import *  # noqa: E402,F403


def build(a):
    rig = Biped(hip_x=0.11, hip_z=0.62, knee_z=0.34, ankle_z=0.06, foot_len=0.16,
                pelvis_z=0.66, waist_z=0.82, neck_z=1.32, head_top=1.9,
                shoulder_x=0.19, shoulder_z=1.20, upper_arm=0.27, forearm=0.27, hand=0.10,
                arm_dir=(0.28, 0.0, -1.0))
    a.rig = rig
    J = rig.J

    # ---- thin root legs ---------------------------------------------------------
    for s, sg in (('L', 1), ('R', -1)):
        a.add(limb(J['hip_' + s] + V(0, 0, 0.04), J['knee_' + s], J['ankle_' + s],
                   0.105, 0.082, 0.088, 'thigh_' + s, 'shin_' + s, n=5, col=VD.bark_light))
        foot = box(0.17, 0.26, 0.08, bevel=0.025, col=VD.bark_dark, taper=(0.7, 0.6))
        a.add(foot.move(J['ankle_' + s].x, -0.05, 0), 'foot_' + s)
        for k in (-1, 1):
            a.add(thorn(0.09, 0.026, 3, bend=0).rot(-100, 0, 0)
                  .move(J['ankle_' + s].x + k * 0.04, -0.15, 0.03), 'foot_' + s)

    # ---- stalk body with a leaf kilt and a seed pouch --------------------------------
    stalk = torso([(0.58, 0.20, 0.17), (0.82, 0.145, 0.135), (1.05, 0.225, 0.20), (1.22, 0.21, 0.18),
                   (1.34, 0.115, 0.115)], n=7, col=VD.bark, split_z=0.82, power=2.2)
    a.add(stalk.flat().vary(0.07, 2))
    for i, ang in enumerate((0, 72, 144, 216, 288)):
        lf = leaf(0.44, 0.26, fold=0.25, droop=0.2, col=VD.leaf_bright if i % 2 else VD.leaf, col2=VD.moss)
        a.add(lf.rot(-58, 0, 0).rot(0, 0, ang + 36).move(0, 0, 0.72), 'hips')
    pouch = blob(0.17, 1, 0.08, seed=3, squash=(1.0, 0.8, 1.1), col=VD.thorn)
    a.add(pouch.move(0, -0.18, 1.02), 'chest')
    # team-colour ruff over the shoulders: with the trumpet it doubles the colour seen from above
    ruff = flower(0.40, petals=6, cup=-14.0, core_r=0.0, seed=8, droop=0.25, glow_core=False)
    a.add(ruff.rot(0, 0, 30).move(0, 0.02, 1.27), 'chest')
    for sg in (-1, 1):                                # shoulder thorns
        t = thorn(0.2, 0.045, 4, bend=0.2)
        orient(t, V(sg * 0.8, 0.3, 0.6))
        a.add(t.move(sg * 0.22, 0.02, 1.26), 'chest')

    # ---- vine arms ending in broad leaf hands ---------------------------------------------
    for s, sg in (('L', 1), ('R', -1)):
        a.add(limb(J['shoulder_' + s], J['elbow_' + s], J['wrist_' + s], 0.068, 0.056, 0.052,
                   'upper_arm_' + s, 'forearm_' + s, n=5, col=VD.bark_light, bulge=1.2))
        d = (J['palm_' + s] - J['wrist_' + s]).normalized()
        hand = leaf(0.36, 0.26, fold=0.3, droop=0.1, col=VD.leaf_bright, col2=VD.moss)
        orient(hand.rot(90, 0, 0), d)                 # leaf built along +Y -> along the arm
        a.add(hand.move(*J['wrist_' + s]), 'hand_' + s)

    # ---- the head: pod cannon + team trumpet petals, built along +Z then pitched forward --
    pod = lathe([(0.0, -0.06), (0.15, 0.0), (0.27, 0.16), (0.28, 0.34), (0.19, 0.50), (0.22, 0.58)],
                7, VD.bark_light, smooth=False)
    pod.paint(lambda c, n, old: VD.bark if c.z < 0.12 else None).vary(0.06, 5)
    head = join(pod,
                prism(7, 0.185, 0.02, col=shade(VD.bark_dark, 0.6)).no_ao().move(0, 0, 0.555),
                flower(0.50, petals=6, cup=40.0, core_r=0.13, seed=4, droop=0.05).move(0, 0, 0.545))
    head.scale(1.2, 1.2, 1.2)                         # bigger head: the unit is spotted by its trumpet
    for sg, r in ((1, 0.045), (-1, 0.06)):
        head.extend(sphere(r, 5, 3).glow().move(sg * 0.2, -0.17, 0.30))
    for k in range(4):
        t = thorn(0.16, 0.04, 3, bend=0.2)
        orient(t, V(math.cos(k * 1.57 + 0.6), math.sin(k * 1.57 + 0.6) * 0.6 + 0.6, 0.2))
        head.extend(t.move(math.cos(k * 1.57 + 0.6) * 0.25, 0.1 + math.sin(k * 1.57 + 0.6) * 0.15, 0.22))
    head.rot(62, 0, 0).move(0, 0.06, J['neck'].z + 0.02)
    a.add(head, 'head')

    a.point('overhead', (0, 0, 2.45))
    a.point('projectile_origin', (0, -0.72, 1.78))

    # =========================================================== animation ====
    def ready(c, f, ease='smooth', **over):
        k = dict(hips_pos=(0, 0, 0), hips=(0, 0, 0), chest=(3, 0, 0), head=(0, 0, 0),
                 head_scale=(1.0,), upper_arm_L=(-8, 0, 0), forearm_L=(-30, 0, 0), hand_L=(0, 0, 0),
                 upper_arm_R=(-8, 0, 0), forearm_R=(-30, 0, 0), hand_R=(0, 0, 0),
                 foot_L_pos=(0, 0, 0), foot_R_pos=(0, 0, 0), foot_L=(0, 0, 0), foot_R=(0, 0, 0))
        k.update(over)
        c.key(f, ease, **k)

    c = rig.clip('idle', IDLE_LEN, loop=True)
    ready(c, 0)
    ready(c, 30, hips_pos=(0.015, 0, -0.02), hips=(0, 3, 0), chest=(6, -4, 0), head=(-8, 0, 10),
          head_scale=(1.05,), upper_arm_L=(-14, 6, 0), upper_arm_R=(-4, -6, 0))
    c.key(45, head=(4, 0, -8))
    c.close_loop()

    c = rig.clip('walk', WALK_LEN, loop=True)
    rig.add_walk(c, stride=0.9, lift=0.13, bob=0.035, sway=0.03, twist=8.0, lean=8.0, roll=4.0,
                 arm_swing=24.0)
    for f in (0, 6, 12, 18, 24):
        c.key(f, head=(-6 + (5 if f in (6, 18) else -3), 0, 0), head_scale=(1.0,),
              hand_L=(0, 0, 0), hand_R=(0, 0, 0))

    # lean back and swell, whip forward and spit: release at ATTACK_HIT
    c = rig.clip('attack', ATTACK_LEN, hit=ATTACK_HIT)
    ready(c, 0)
    ready(c, 8, 'out', hips_pos=(0, 0.06, -0.05), hips=(-6, 0, 0), chest=(-16, 0, 0), head=(-30, 0, 0),
          head_scale=(1.22,), upper_arm_L=(30, -30, 0), upper_arm_R=(30, 30, 0),
          forearm_L=(-50, 0, 0), forearm_R=(-50, 0, 0))
    ready(c, ATTACK_HIT, 'in3', hips_pos=(0, -0.12, -0.06), hips=(6, 0, 0), chest=(12, 0, 0),
          head=(4, 0, 0), head_scale=(0.84,), upper_arm_L=(-50, -20, 0), upper_arm_R=(-50, 20, 0),
          forearm_L=(-10, 0, 0), forearm_R=(-10, 0, 0), foot_R_pos=(0, 0.0, 0.02), foot_R=(14, 0, 0))
    ready(c, 15, 'out', hips_pos=(0, -0.09, -0.05), hips=(5, 0, 0), chest=(9, 0, 0), head=(-6, 0, 0),
          head_scale=(1.08,), upper_arm_L=(-40, -20, 0), upper_arm_R=(-40, 20, 0))
    ready(c, 23, hips_pos=(0, -0.02, -0.01), chest=(6, 0, 0), head=(-4, 0, 0), head_scale=(0.98,))
    ready(c, ATTACK_LEN)

    # wilts: the stalk buckles and it folds backwards, the flower head lolling
    c = rig.clip('death', DEATH_LEN)
    ready(c, 0)
    ready(c, 5, 'out', hips_pos=(0, 0.05, 0.02), chest=(-18, 0, 5), head=(-25, 0, 0), head_scale=(1.1,),
          upper_arm_L=(-60, -20, 0), upper_arm_R=(-60, 20, 0))
    ready(c, 15, hips_pos=(0, 0.15, -0.26), hips=(-24, 0, 0), chest=(-10, 0, 8), head=(28, 0, 14),
          head_scale=(0.9,), upper_arm_L=(10, -30, 0), upper_arm_R=(10, 30, 0))
    fin = dict(hips_pos=(0, 0.46, -0.50), hips=(-82, 0, 0), chest=(-4, 0, 6), head=(-28, 0, 30),
               head_scale=(0.8,), upper_arm_L=(-20, -70, 0), upper_arm_R=(-30, 70, 0),
               forearm_L=(-10, 0, 0), forearm_R=(-10, 0, 0),
               foot_L_pos=(0.04, -0.06, 0.03), foot_L=(-60, 0, 12),
               foot_R_pos=(-0.04, -0.11, 0.03), foot_R=(-66, 0, -10))
    ready(c, 26, 'in', **fin)
    ready(c, 30, 'out', **dict(fin, hips_pos=(0, 0.47, -0.46), head=(-18, 0, 30)))
    ready(c, DEATH_LEN, 'in', **fin)


if __name__ == '__main__':
    run(build, id='seedcaster', kind='unit', race='verdant')
