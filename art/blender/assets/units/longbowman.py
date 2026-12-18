"""Longbowman - Highmark tier 1.  Long range, low HP.

Read at game size: a pointed team-colour hood and mantle, a bow taller than
the man, no shield, slimmer than the Militia.  Releases at ATTACK_HIT.

Rev 2 (art lead's notes): the hood is a lofted cowl with a clean oval face
opening and a rolled lip; the bow limbs are on their own bones and flex with
the draw; the archer turns fully side-on so the drawing arm crosses in front
of the chest (visible), and the mantle's shoulders follow the upper arms.
"""
import os
import sys

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..'))
from lib import *  # noqa: E402,F403

BOW_H = 1.55
PULL = 0.42


def cowl(r=0.29, n=10):
    """Team hood around a head centred on the origin: a lofted shell running
    from a clean oval face opening (rolled lip, darker inside) to the back of
    the skull, where the tail takes over."""
    rings = []
    # (y, half width, half height, z centre, value)
    prof = [(-0.165, 0.175, 0.215, -0.02), (-0.215, 0.212, 0.252, -0.015), (-0.19, 0.262, 0.292, 0.005),
            (-0.06, 0.300, 0.318, 0.03), (0.09, 0.288, 0.300, 0.035), (0.20, 0.215, 0.235, 0.05),
            (0.27, 0.10, 0.12, 0.08)]
    for y, w, h, zc in prof:
        ring = []
        for j in range(n):
            ang = 2 * math.pi * j / n + math.pi / 2          # start at the crown
            ring.append(V(-math.cos(ang) * w, y, zc + math.sin(ang) * h))
        # chin: the opening's lower edge tucks in under the jaw
        rings.append([V(v.x, v.y, v.z) if v.z > zc - h * 0.6 else V(v.x * 0.92, v.y, v.z) for v in ring])
    shell = loft(rings, cap_start=False, cap_end=True, smooth=True, sharp=70.0)
    shell.team()
    cs = shell.face_centers()
    for fa_, c in zip(shell.fa, cs):
        if c.y < -0.17 and (c - V(0, c.y, 0)).length < 0.24:
            fa_[0] = (0.70, 0.70, 0.70)                       # inside of the opening
    return shell


def mantle_weights(v):
    """Chest, with the shoulder ends riding on the upper arms so the drawing
    arm lifts the mantle instead of disappearing under it."""
    ax = abs(v.x)
    t = max(0.0, min(1.0, (ax - 0.22) / 0.12)) * 0.55
    if v.z > 1.17:
        t *= 0.3
    if t <= 0.0:
        return {'chest': 1.0}
    return {'chest': 1.0 - t, ('upper_arm_L' if v.x > 0 else 'upper_arm_R'): t}


def build(a):
    rig = Biped(shoulder_x=0.275, hip_x=0.115)
    a.rig = rig
    J = rig.J

    # ---- legs -----------------------------------------------------------------
    for s, sg in (('L', 1), ('R', -1)):
        a.add(limb(J['hip_' + s] + V(0, 0, 0.03), J['knee_' + s], J['ankle_' + s] + V(0, 0, 0.01),
                   0.098, 0.088, 0.090, 'thigh_' + s, 'shin_' + s, col=HM.wood_dark))
        a.add(boot(0.27, 0.15, 0.125, HM.leather).move(J['ankle_' + s].x, 0, 0), 'foot_' + s)

    # ---- body: cream tunic skirt, leather jerkin --------------------------------
    a.add(torso([(0.44, 0.262, 0.205), (0.52, 0.245, 0.190), (0.63, 0.215, 0.160)], n=8,
                col=HM.cloth), 'hips')
    a.add(torso([(0.60, 0.222, 0.166), (0.74, 0.210, 0.154), (0.95, 0.250, 0.172),
                 (1.10, 0.250, 0.165)], n=8, col=HM.leather, split_z=0.70))
    a.add(torso([(0.615, 0.230, 0.174), (0.675, 0.226, 0.170)], n=8, col=HM.wood_dark), 'hips')
    a.add(box(0.08, 0.03, 0.08, bevel=0.014, col=HM.gold, center=True).move(0, -0.172, 0.645),
          'hips')

    # ---- arms -----------------------------------------------------------------------
    for s, sg in (('L', 1), ('R', -1)):
        a.add(limb(J['shoulder_' + s], J['elbow_' + s], J['wrist_' + s] + V(0, 0, -0.02),
                   0.094, 0.082, 0.078, 'upper_arm_' + s, 'forearm_' + s, col=HM.cloth))
        a.add(mitten(0.085, HM.leather if s == 'L' else HM.skin).move(*J['palm_' + s]), 'hand_' + s)
    brace = lathe([(0.086, 0.0), (0.092, 0.11)], 6, HM.leather, smooth=True, cap_bottom=False)
    a.add(brace.move(J['wrist_L'].x, 0, J['wrist_L'].z + 0.01), 'forearm_L')

    # ---- head, team hood with a long point, team mantle ----------------------------------
    hc = V(0, 0, 1.39)
    a.add(head_ball(0.24).move(*hc), 'head')
    a.add(eyes(0.24, spread=0.38, height=-0.01, size=0.062).move(*hc), 'head')
    a.add(cowl().move(*hc), 'head')
    tail = tube(bezier([(0, 0.16, 0.13), (0, 0.42, 0.20), (0, 0.56, -0.02), (0, 0.50, -0.26)], 5),
                [0.15, 0.12, 0.09, 0.062, 0.036, 0.008], n=5, smooth=True, sharp=60).team(0.84)
    a.add(tail.move(0, 0, hc.z), 'head')
    mantle = torso([(0.955, 0.335, 0.245), (1.03, 0.325, 0.235), (1.13, 0.255, 0.19),
                    (1.215, 0.14, 0.12)], n=8, power=2.3).team()
    a.add(mantle.weight_fn(mantle_weights))
    hemm = torso([(0.94, 0.343, 0.253), (0.975, 0.338, 0.248)], n=8, power=2.3).team(0.74)
    a.add(hemm.weight_fn(mantle_weights))
    a.add(box(0.075, 0.03, 0.075, bevel=0.014, col=HM.gold, center=True).rot(0, 45, 0)
          .move(0, -0.2, 1.115), 'chest')

    # ---- quiver across the back ---------------------------------------------------------
    a.add(quiver(0.50, 0.078).rot(0, -24, 0).move(-0.07, 0.235, 0.90), 'chest')

    # ---- bow in the left fist, string + nocked arrow on their own bones -----------------
    palm = J['palm_L']
    bow, tip_hi, tip_lo, nock = longbow(BOW_H, depth=0.30, r=0.036)
    rig.bone('bow_upper', palm, palm + tip_hi, 'hand_L')
    rig.bone('bow_lower', palm, palm + tip_lo, 'hand_L')

    def bow_w(v):                           # grip on the hand, limbs on their bones
        t = max(0.0, min(1.0, (abs(v.z) - 0.08) / 0.16))
        limb_b = 'bow_upper' if v.z > 0 else 'bow_lower'
        return {'hand_L': 1.0 - t, limb_b: t} if t > 0 else {'hand_L': 1.0}
    a.add(bow.weight_fn(bow_w).move(*palm))
    nock_w = palm + nock
    rig.bone('string', nock_w, nock_w + V(0, 0.08, 0), 'hand_L')
    rig.bone('arrow', nock_w, nock_w + V(0, -0.2, 0), 'string')
    for tip, limb_b in ((tip_hi, 'bow_upper'), (tip_lo, 'bow_lower')):
        t = tube([palm + tip, nock_w], 0.009, n=3, col=HM.cloth, smooth=False, caps=False)
        t.weights = [{limb_b: 1.0}] * 3 + [{'string': 1.0}] * 3
        a.add(t.no_ao())
    ar = arrow(0.80)
    a.add(ar.move(nock_w.x + 0.03, nock_w.y - 0.40, nock_w.z + 0.03), 'arrow')

    a.point('overhead', (0, 0, 1.95))

    # =========================================================== animation ====
    HIDE = (0.001,)
    L_READY = (0.37, -0.17, 0.815)      # bow stands beside him like a staff
    L_ROT = (7.0, -7.0, 0.0)
    R_READY = (-0.33, -0.05, 0.71)

    def ready(c, f, ease='smooth', **over):
        k = dict(hips_pos=(0, 0, 0), hips=(0, 0, 0), chest=(0, 0, 0), head=(0, 0, 0),
                 hand_L_pos=L_READY, hand_L=L_ROT, elbow_L=(0.7, 0.7, -0.4),
                 hand_R_pos=R_READY, hand_R=(0, 0, 0), elbow_R=(-0.6, 0.8, -0.3),
                 foot_L_pos=(0, 0, 0), foot_R_pos=(0, 0, 0), foot_L=(0, 0, 0), foot_R=(0, 0, 0),
                 string_pos=(0, 0, 0), arrow_scale=HIDE, bow_upper=(0, 0, 0), bow_lower=(0, 0, 0))
        k.update(over)
        c.key(f, ease, **k)

    # ---- idle ----------------------------------------------------------------
    c = rig.clip('idle', IDLE_LEN, loop=True)
    c.space['hand_L'] = 'model'
    ready(c, 0)
    c.key(30, hips_pos=(0, 0, -0.012), chest=(2.0, 0, 0), head=(-2.0, 0, -7.0))
    c.key(46, head=(0, 0, 5.0))
    c.close_loop()

    # ---- walk: bow carried low and forward, free arm swings -------------------------
    c = rig.clip('walk', WALK_LEN, loop=True)
    rig.add_walk(c, stride=1.0, lift=0.13, bob=0.035, twist=7.0, lean=8.0)
    c.key(0, arrow_scale=HIDE, string_pos=(0, 0, 0))
    for f in (0, 6, 12, 18, 24):
        up = 0.012 if f in (6, 18) else -0.012
        sw = {0: 1, 6: 0, 12: -1, 18: 0, 24: 1}[f]
        c.key(f, hand_L_pos=(0.36, -0.16 + 0.03 * sw, 0.86 + up), hand_L=(32.0, -6.0, 0),
              elbow_L=(0.7, 0.7, -0.4),
              hand_R_pos=(-0.33, -0.03 - 0.17 * sw, 0.72 + 0.03 * abs(sw)), hand_R=(-20 * sw, 0, 0),
              elbow_R=(-0.6, 0.8, -0.3), head=(-5.0, 0, 0))

    # ---- attack: turn side-on, nock, draw, loose at ATTACK_HIT ----------------------------
    c = rig.clip('attack', ATTACK_LEN, hit=ATTACK_HIT)
    c.space['hand_L'] = 'model'
    c.space['hand_R'] = 'model'
    BOW = (-0.15, -0.62, 1.13)                     # bow hand at full extension, in front of the chest
    grip = V(BOW[0], BOW[1], BOW[2] - 0.05)

    def r_at(pull, dz=0.0):                        # right wrist so the palm sits on the nock
        return (grip.x + 0.0, grip.y + nock.y + pull, grip.z + 0.05 + dz)

    ready(c, 0)
    ready(c, 4, 'out', hips_pos=(0, 0.02, -0.03), hips=(0, 0, -42), chest=(-2, 0, -46),
          head=(0, 0, 80), hand_L_pos=BOW, hand_L=(0, 0, 0), elbow_L=(0.6, 0.2, -1.0),
          hand_R_pos=r_at(0.02), hand_R=(0, 0, -60), elbow_R=(-0.3, 1.0, 0.4),
          foot_L_pos=(0.02, -0.10, 0), foot_R_pos=(-0.03, 0.10, 0), foot_R=(0, 0, -40),
          arrow_scale=(1.0,))
    c.key(3, 'step', arrow_scale=HIDE)
    c.key(4, 'step', arrow_scale=(1.0,))
    ready(c, 10, 'out', hips_pos=(0, 0.05, -0.04), hips=(-3, 0, -42), chest=(-6, 0, -46),
          head=(4, 0, 86), hand_L_pos=BOW, hand_L=(-3, 0, 0), elbow_L=(0.6, 0.2, -1.0),
          hand_R_pos=r_at(PULL), hand_R=(0, 0, -60), elbow_R=(-0.3, 1.0, 0.5),
          foot_L_pos=(0.02, -0.10, 0), foot_R_pos=(-0.03, 0.10, 0), foot_R=(0, 0, -40),
          string_pos=(0, PULL, 0), arrow_scale=(1.0,))
    c.key(4, 'out', bow_upper=(-1, 0, 0), bow_lower=(1, 0, 0))
    c.key(10, 'out', bow_upper=(-13, 0, 0), bow_lower=(13, 0, 0))
    c.copy_pose(10, 11, 'linear')
    # release: string and arrow snap in one frame, draw hand flicks back, bow kicks
    ready(c, ATTACK_HIT, 'linear', hips_pos=(0, 0.04, -0.04), hips=(-3, 0, -42),
          chest=(-7, 0, -46), head=(4, 0, 86), hand_L_pos=BOW, hand_L=(4, 0, 0),
          elbow_L=(0.6, 0.2, -1.0), hand_R_pos=r_at(PULL + 0.10, 0.03), hand_R=(0, 0, -60),
          elbow_R=(-0.3, 1.0, 0.5), foot_L_pos=(0.02, -0.10, 0), foot_R_pos=(-0.03, 0.10, 0),
          foot_R=(0, 0, -40), string_pos=(0, 0, 0), arrow_scale=HIDE)
    c.key(ATTACK_HIT, 'step', arrow_scale=HIDE)
    c.key(ATTACK_HIT, 'linear', bow_upper=(4, 0, 0), bow_lower=(-4, 0, 0))     # limbs snap past straight
    c.key(15, 'smooth', bow_upper=(-2, 0, 0), bow_lower=(2, 0, 0))
    c.key(18, 'smooth', bow_upper=(0, 0, 0), bow_lower=(0, 0, 0))
    ready(c, 16, 'out', hips_pos=(0, 0.03, -0.03), hips=(-2, 0, -42), chest=(-8, 0, -46),
          head=(2, 0, 84), hand_L_pos=(BOW[0], BOW[1] - 0.02, BOW[2] - 0.03), hand_L=(14, 0, 0),
          elbow_L=(0.6, 0.2, -1.0), hand_R_pos=r_at(PULL + 0.22, 0.08), hand_R=(0, 0, -60),
          elbow_R=(-0.3, 1.0, 0.5), foot_L_pos=(0.02, -0.10, 0), foot_R_pos=(-0.03, 0.10, 0),
          foot_R=(0, 0, -40))
    ready(c, 23, 'smooth', hips_pos=(0, 0.01, -0.02), hips=(0, 0, -16), chest=(0, 0, -12),
          head=(0, 0, 24), hand_L_pos=(0.26, -0.42, 0.98), hand_L=(8, -4, 0),
          hand_R_pos=(-0.30, 0.04, 0.86), foot_L_pos=(0.01, -0.05, 0),
          foot_R_pos=(-0.02, 0.05, 0.03), foot_R=(0, 0, -20))
    ready(c, ATTACK_LEN)
    # the arrow leaves just in front of the bow grip, on the side-on aiming line
    a.point('projectile_origin', (BOW[0], BOW[1] - 0.15, BOW[2] + 0.05))

    # ---- death: folds forward onto his face, bow falls ahead ------------------------------
    c = rig.clip('death', DEATH_LEN)
    ready(c, 0)
    ready(c, 5, 'out', hips_pos=(0, 0.05, 0.02), chest=(-18, 0, -6), head=(-20, 0, 0),
          hand_L_pos=(0.48, -0.20, 1.00), hand_L=(10, -10, 0), hand_R_pos=(-0.46, -0.10, 1.00))
    ready(c, 14, 'smooth', hips_pos=(0, -0.06, -0.24), hips=(22, 0, 0), chest=(24, 0, 5),
          head=(22, 0, 8), hand_L_pos=(0.44, -0.30, 0.98), hand_L=(50, -10, 0),
          hand_R_pos=(-0.42, -0.24, 0.92),
          foot_L_pos=(0, 0.02, 0.02), foot_L=(20, 0, 0), foot_R_pos=(0, 0.06, 0.03),
          foot_R=(26, 0, 0))
    ready(c, 25, 'in', hips_pos=(0, -0.42, -0.42), hips=(84, 0, 0), chest=(4, 0, 4),
          head=(-14, 0, 30), hand_L_pos=(0.40, -0.10, 1.28), hand_L=(4, -80, 0),
          elbow_L=(1.0, 0.2, 0.0), hand_R_pos=(-0.44, -0.10, 1.10), elbow_R=(-1.0, 0.2, 0.0),
          foot_L_pos=(0.04, 0.0, 0.03), foot_L=(72, 0, 12),
          foot_R_pos=(-0.05, 0.03, 0.03), foot_R=(68, 0, -10))
    c.copy_pose(25, 29, 'out')
    c.key(29, hips_pos=(0, -0.43, -0.38), hips=(80, 0, 0))
    c.copy_pose(25, DEATH_LEN, 'in')


if __name__ == '__main__':
    run(build, id='longbowman', kind='unit', race='highmark')
