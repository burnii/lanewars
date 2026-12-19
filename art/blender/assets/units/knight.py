"""Knight - Highmark tier 2.  Fast heavy cavalry; the first hit is a charge.

Silhouette idea: the only long, low Highmark shape - a horse under a big
team-colour caparison, a steel great helm with a team crest on top, and a
long lance (upright on the march, couched level in the `charge` clip).
Team colour: caparison (the largest area, seen from the top and both sides),
surcoat, crest and painted helm crown, shield, lance pennant.

Budget exception agreed with the art lead: 2,200 triangles, 28 bones (horse
and rider are one armature: Quadruped 15 + rider 9 + crest 1).
Clips: idle, walk (gallop, stride in meta.json), charge (couched lance at full
gallop, loops; the game plays it before the first hit), attack (rear + lance
thrust, hit at frame 12), death (the horse goes down and rolls on its side,
the rider is thrown clear).
"""
import os
import sys

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..'))
from lib import *  # noqa: E402,F403
from lib.hm_units_rider import MountedRig, horse, fit_body_height  # noqa: E402

LANCE = 2.55
GRIP = 0.70           # hand position along the lance, from the butt
WALK_STRIDE = 2.6     # metres per gallop cycle (0.8 s)
CHARGE_STRIDE = 2.9


def build(a):
    rig = MountedRig(seat=(0.0, 0.06, 1.27), length=1.05, height=0.95, width=0.15, knee=0.5,
                     neck=(0.0, -0.40, 0.56), head_len=0.46, tail_len=0.55, hip_drop=0.10)
    a.rig = rig
    J, RJ = rig.J, rig.RJ

    info = horse(a, rig)

    # ---- saddle ------------------------------------------------------------------
    st = info['saddle_top']
    a.add(box(0.44, 0.50, 0.06, bevel=0.02, col=HM.leather).move(0, 0.06, st - 0.03), 'body')
    a.add(box(0.36, 0.08, 0.16, bevel=0.025, col=HM.wood_dark).move(0, 0.30, st - 0.01), 'body')
    a.add(box(0.22, 0.07, 0.10, bevel=0.02, col=HM.wood_dark).move(0, -0.18, st - 0.01), 'body')

    # ---- rider legs: straddle the horse, steel greaves, sabatons in stirrups ----------
    P = RJ['pelvis']
    for sg in (1, -1):
        hip = P + V(0.12 * sg, 0.0, 0.04)
        knee = V(0.30 * sg, -0.12, P.z - 0.20)
        ank = V(0.32 * sg, -0.03, P.z - 0.52)
        leg = limb(hip, knee, ank, 0.10, 0.088, 0.075, 'r_hips', 'r_hips', n=6, col=HM.steel_dark)
        a.add(leg)
        a.add(box(0.13, 0.26, 0.10, bevel=0.025, col=HM.steel_dark, taper=(0.8, 0.7))
              .move(ank.x, ank.y - 0.05, ank.z - 0.09), 'r_hips')
        a.add(box(0.15, 0.03, 0.03, col=HM.night).move(ank.x, ank.y - 0.02, ank.z - 0.12), 'r_hips')
        a.add(lathe([(0.10, 0.0), (0.105, 0.05), (0.0, 0.09)], 6, HM.steel, smooth=True)
              .rot(90, 0, 0).move(knee.x, knee.y - 0.05, knee.z), 'r_hips')

    # ---- body: team surcoat over plate ------------------------------------------------
    z = P.z
    sur = torso([(z - 0.06, 0.25, 0.22), (z + 0.06, 0.215, 0.165), (z + 0.18, 0.215, 0.158),
                 (z + 0.38, 0.27, 0.185), (z + 0.52, 0.275, 0.178)],
                n=8, split_z=z + 0.12, bone_lo='r_hips', bone_hi='r_chest').team()
    a.add(sur)
    a.add(torso([(z - 0.075, 0.258, 0.228), (z - 0.03, 0.252, 0.222)], n=8).team(0.72), 'r_hips')
    a.add(torso([(z + 0.08, 0.222, 0.170), (z + 0.14, 0.219, 0.166)], n=8, col=HM.leather), 'r_hips')
    a.add(box(0.08, 0.03, 0.08, bevel=0.014, col=HM.gold, center=True).move(0, -0.168, z + 0.11),
          'r_hips')
    gorget = torso([(z + 0.47, 0.30, 0.20), (z + 0.53, 0.29, 0.195), (z + 0.59, 0.21, 0.16),
                    (z + 0.64, 0.13, 0.11)], n=8, col=HM.steel)
    a.add(gorget, 'r_chest')

    # ---- arms: plate, pauldrons, gauntlets ----------------------------------------------
    for s in ('L', 'R'):
        a.add(limb(RJ['shoulder_' + s], RJ['elbow_' + s], RJ['wrist_' + s] + V(0, 0, -0.02),
                   0.10, 0.088, 0.082, 'upper_arm_' + s, 'forearm_' + s, col=HM.steel))
        pd = lathe([(0.132, -0.12), (0.14, -0.02), (0.095, 0.07), (0.0, 0.095)], 6, HM.steel,
                   smooth=True, sharp=60, cap_bottom=False)
        pd.paint(lambda c, n, old: HM.steel_dark if c.z < -0.08 else None)
        a.add(pd.move(*RJ['shoulder_' + s]), 'upper_arm_' + s)
        a.add(mitten(0.092, HM.steel_dark).move(*RJ['palm_' + s]), 'hand_' + s)

    # ---- great helm with painted crown and a team crest ------------------------------------
    hc = RJ['neck'] + V(0, 0, 0.25)
    helm = lathe([(0.245, -0.19), (0.262, -0.06), (0.258, 0.10), (0.215, 0.185), (0.10, 0.225),
                  (0.0, 0.232)], 8, HM.steel, smooth=True, sharp=40, start=math.pi / 8)
    for fa_, c in zip(helm.fa, helm.face_centers()):
        if c.z > 0.15:
            fa_[0] = (1.0, 1.0, 1.0)
            fa_[1] = TEAM
    helm.paint(lambda c, n, old: HM.steel_dark if n.z < -0.5 else None)
    a.add(helm.move(*hc), 'r_head')
    a.add(box(0.36, 0.06, 0.04, col=HM.night).move(hc.x, hc.y - 0.24, hc.z + 0.005).no_ao(), 'r_head')
    a.add(box(0.045, 0.05, 0.20, col=HM.gold).move(hc.x, hc.y - 0.252, hc.z - 0.18), 'r_head')
    top = hc + V(0, 0.02, 0.21)
    rig.bone('crest', top, top + V(0, 0.2, 0.1), 'r_head')
    # tall team plume, leaning back: the read from the top of the knight
    # (was one lathed blob.)  Three feathers sweeping up and back out of a gold socket, each a
    # flattened blade with its own curve and value, so it reads as a plume from side and top.
    for (side, rise, back, ln, val) in ((0.0, 0.40, 0.50, 1.0, 0.95), (0.07, 0.30, 0.44, 0.85, 0.80),
                                        (-0.07, 0.24, 0.36, 0.72, 0.86)):
        pts = [V(side * 0.2, 0.0, 0.03), V(side * 0.6, back * 0.22, rise * 0.75),
               V(side, back * 0.62, rise), V(side * 1.3, back, rise * 0.70)]
        f = tube(pts, [0.03, 0.085 * ln, 0.075 * ln, 0.012], n=4 if side == 0 else 3, col=None, smooth=False,
                 start=math.pi / 4)
        f.deform(lambda v, sx=side: V(sx * (0.6 if v.z > 0.1 else 0.2) + (v.x - sx * 0.6) * 0.42, v.y, v.z))
        a.add(f.team(val).move(*top), 'crest')

    # ---- shield on the left forearm ----------------------------------------------------
    sh = heater_shield(0.50, 0.64)
    sh.rot(0, 0, 90).rot(90, 0, 0)
    sh.move(RJ['elbow_L'].x + 0.12, 0.0, (RJ['elbow_L'].z + RJ['wrist_L'].z) / 2 - 0.02)
    a.add(sh, 'forearm_L')

    # ---- lance in the right fist (built along +Z from the butt) ------------------------------
    lance = lathe([(0.032, 0.0), (0.046, GRIP - 0.12), (0.040, GRIP + 0.15), (0.024, LANCE - 0.25)],
                  6, HM.wood_light, smooth=True, cap_bottom=True)
    tip = lathe([(0.03, 0.0), (0.045, 0.06), (0.0, 0.30)], 4, HM.steel)
    lance.extend(tip.move(0, 0, LANCE - 0.30))
    vam = lathe([(0.05, 0.0), (0.13, 0.06), (0.05, 0.26)], 8, HM.steel, smooth=False)
    lance.extend(vam.move(0, 0, GRIP + 0.08))
    lance.extend(prism(6, 0.05, 0.08, col=HM.gold).move(0, 0, LANCE - 0.42))
    pen = pennant(0.46, 0.24, 0.02).double_sided().rot(0, 0, 90)
    lance.extend(pen.move(0, 0.03, LANCE - 0.62))
    palm = RJ['palm_R']
    a.add(lance.move(palm.x, palm.y, palm.z - GRIP), 'hand_R')

    a.point('overhead', (0, 0, 2.75))
    a.point('hit', (0, -2.1, 1.2))

    # ============================================================ animation ====
    HR = (-0.40, -0.18, 1.50)           # lance hand beside the hip, lance tilted forward
    HR_ROT = (32.0, 0, 0)
    HL = (0.16, -0.34, 1.46)            # reins + shield over the withers
    EL = (0.6, 0.6, -0.8)
    ER = (-0.8, 0.6, -0.3)
    HORSE0 = dict(body_pos=(0, 0, -0.03), body=(0, 0, 0), chest=(0, 0, 0), hips=(0, 0, 0),
                  neck=(0, 0, 0), head=(0, 0, 0), tail=(0, 0, 0),
                  foot_FL_pos=(0, 0, 0), foot_FR_pos=(0, 0, 0), foot_HL_pos=(0, 0, 0),
                  foot_HR_pos=(0, 0, 0))
    RIDER0 = dict(r_hips=(0, 0, 0), r_hips_pos=(0, 0, 0), r_chest=(0, 0, 0), r_head=(0, 0, 0),
                  crest=(0, 0, 0), hand_R_pos=HR, hand_R=HR_ROT, elbow_R=ER,
                  hand_L_pos=HL, hand_L=(0, 0, 0), elbow_L=EL)

    def ready(c, f, ease='smooth', horse=True, **over):
        k = dict(RIDER0)
        if horse:
            k.update(HORSE0)
        k.update(over)
        c.key(f, ease, **k)

    # ---- idle: the horse shifts and swishes, the knight looks about -------------------
    c = rig.clip('idle', IDLE_LEN, loop=True)
    ready(c, 0)
    c.key(18, neck=(6, 0, -3), head=(6, 0, 4), tail=(0, 0, 18))
    c.key(30, body_pos=(0, 0, -0.04), r_chest=(2.5, 0, 0), r_head=(-3, 0, 12), crest=(-4, 0, -4),
          tail=(0, 0, -12), foot_HR_pos=(0, 0.04, 0.035))
    c.key(42, neck=(-4, 0, 4), head=(-6, 0, -6), r_head=(0, 0, -8), crest=(3, 0, 4), tail=(0, 0, 6))
    c.key(50, foot_HR_pos=(0, 0, 0))
    c.close_loop()

    # ---- walk: a gallop - lance held high, rider leaning in, tail streaming ------------------
    def gallop(c, stride, lean, rider):
        rig.add_gait(c, stride=stride, gait='gallop', lift=0.20, bob=0.03, pitch=3.5,
                     head_nod=9.0, lean=lean, duty=0.25, drop=0.0)
        fit_body_height(rig, c, reach=0.975)
        N = c.length
        for f in range(0, N + 1, 2):
            w = 2 * math.pi * f / N
            k = dict(rider)
            k.update(r_hips=(-6.0 * math.sin(w + 0.6), 0, 0),
                     r_hips_pos=(0, 0, 0.025 * math.cos(w)),
                     crest=(-14 + 10 * math.sin(w + 1.4), 0, 0),
                     tail=(-38 + 8 * math.sin(w + 2.0), 0, 4 * math.sin(w)),
                     head=(-6 + 6 * math.sin(w + 2.2), 0, 0))
            c.key(f, 'linear', **k)

    c = rig.clip('walk', WALK_LEN, loop=True)
    gallop(c, WALK_STRIDE, 0.0, dict(r_chest=(12, 0, 0), r_head=(-10, 0, 0),
                                     hand_R_pos=(-0.38, -0.24, 1.52), hand_R=(38, 0, 0),
                                     elbow_R=ER, hand_L_pos=(0.14, -0.38, 1.48), hand_L=(0, 0, 0),
                                     elbow_L=EL))

    # ---- charge: couched lance, shield up, head down, longer stride ----------------------------
    c = rig.clip('charge', WALK_LEN, loop=True)
    gallop(c, CHARGE_STRIDE, 3.0, dict(r_chest=(20, 0, -6), r_head=(-16, 0, 6),
                                       hand_R_pos=(-0.26, -0.20, 1.52), hand_R=(92, 0, 7),
                                       elbow_R=(-1.0, 0.6, 0.2), hand_L_pos=(0.20, -0.40, 1.62),
                                       hand_L=(0, 0, 0), elbow_L=EL))
    for f in range(0, WALK_LEN + 1, 2):
        w = 2 * math.pi * f / WALK_LEN
        c.key(f, 'linear', neck=(14 + 7 * math.sin(w + 1.2), 0, 0), head=(-14, 0, 0))

    # ---- attack: rear up with the lance drawn back, come down with a thrust at frame 12 ---------
    c = rig.clip('attack', ATTACK_LEN, hit=ATTACK_HIT)
    ready(c, 0)
    ready(c, 8, 'out', body_pos=(0, 0.06, 0.07), body=(-16, 0, 0), neck=(-14, 0, 0),
          head=(10, 0, 0), tail=(-20, 0, 0), foot_FL_pos=(0, -0.10, 0.42),
          foot_FR_pos=(0, -0.04, 0.30), r_chest=(-12, 0, -22), r_head=(8, 0, 18),
          hand_R_pos=(-0.38, 0.22, 1.70), hand_R=(68, 0, 0), elbow_R=(-0.8, 0.6, 0.4),
          hand_L_pos=(0.20, -0.30, 1.56), crest=(10, 0, 0))
    ready(c, ATTACK_HIT, 'in', body_pos=(0, -0.04, -0.07), body=(6, 0, 0), neck=(10, 0, 0),
          head=(-6, 0, 0), tail=(-28, 0, 0), foot_FL_pos=(0, -0.12, 0.0),
          foot_FR_pos=(0, -0.08, 0.0), foot_HL_pos=(0, 0, 0), foot_HR_pos=(0, 0, 0),
          r_chest=(22, 0, 12), r_head=(-14, 0, -10), hand_R_pos=(-0.24, -0.62, 1.52),
          hand_R=(84, 0, 6), elbow_R=(-1.0, 0.4, 0.2), hand_L_pos=(0.24, -0.20, 1.50),
          crest=(-22, 0, 0))
    c.copy_pose(ATTACK_HIT, 15, 'linear')
    c.key(15, body_pos=(0, -0.04, -0.085), hand_R_pos=(-0.24, -0.58, 1.52), crest=(-10, 0, 0))
    ready(c, 23, 'smooth', body_pos=(0, -0.04, -0.04), body=(2, 0, 0), neck=(4, 0, 0),
          r_chest=(6, 0, 4), hand_R_pos=(-0.38, -0.30, 1.54), hand_R=(52, 0, 0), crest=(6, 0, 0),
          foot_FL_pos=(0, -0.08, 0.0), foot_FR_pos=(0, -0.08, 0.0))
    ready(c, ATTACK_LEN)

    # ---- death: the horse rears, its forelegs buckle, it rolls onto its right side;
    #      the knight is thrown clear to the left and lands on his back ----------------------
    c = rig.clip('death', DEATH_LEN)
    c.space['hand_R'] = 'model'          # the hands follow the thrown rider, not the horse
    c.space['hand_L'] = 'model'
    ready(c, 0, hand_R_pos=(HR[0], HR[1], HR[2] - 0.03), hand_L_pos=(HL[0], HL[1], HL[2] - 0.03))
    ready(c, 5, 'out', body_pos=(0, 0.06, 0.06), body=(-14, 0, 0), neck=(-18, 0, 6),
          head=(14, 0, 0), tail=(-24, 0, 0), foot_FL_pos=(0, -0.04, 0.30),
          foot_FR_pos=(0, 0.02, 0.24), r_chest=(-24, 0, 8), r_head=(-14, 0, 0),
          hand_R_pos=(-0.52, -0.10, 1.80), hand_L_pos=(0.48, -0.16, 1.74), crest=(24, 0, 0))
    ready(c, 14, 'in', body_pos=(0, -0.05, -0.26), body=(11, 0, -6), neck=(22, 0, -10),
          head=(10, 0, 0), tail=(-10, 0, 0), foot_FL_pos=(0.02, 0.26, 0.14),
          foot_FR_pos=(-0.02, 0.22, 0.14), foot_HL_pos=(0.03, -0.06, 0),
          foot_HR_pos=(-0.03, -0.06, 0), r_chest=(30, 0, 0), r_head=(20, 0, 0),
          hand_R_pos=(-0.46, -0.40, 1.60), hand_L_pos=(0.40, -0.44, 1.56), crest=(-20, 0, 0))
    down = dict(body_pos=(-0.05, 0.0, -0.64), body=(4, -84, 0), neck=(12, 0, -14),
                head=(24, 0, 8), tail=(0, 0, 20),
                foot_FL_pos=(0.62, -0.12, 0.47), foot_FR_pos=(0.92, -0.02, 0.20),
                foot_HL_pos=(0.62, 0.12, 0.47), foot_HR_pos=(0.92, 0.04, 0.20))
    c.key(20, 'smooth', body_pos=(-0.04, -0.03, -0.42), body=(8, -40, -3))
    ready(c, 25, 'in', horse=True, **down)
    c.copy_pose(25, 29, 'out')
    c.key(29, body_pos=(-0.05, 0.0, -0.60), body=(4, -80, 0))
    c.copy_pose(25, DEATH_LEN, 'in')
    c.key(DEATH_LEN, neck=(16, 0, -18), head=(30, 0, 10))

    # rider: thrown up and to the left, lands on his back beside the horse (model space)
    land = V(-1.05, -0.30, 0.20)
    path = {14: (V(-0.15, -0.30, 1.62), (20, 20, 0)),
            20: (V(-0.72, -0.40, 0.95), (-40, 0, 60)),
            25: (land, (-86, 0, 85)),
            29: (land + V(-0.02, 0, 0.04), (-80, 0, 85)),
            DEATH_LEN: (land, (-86, 0, 85))}
    for f, (pos, rot) in sorted(path.items()):
        r, t = rig.to_local(c, f, 'r_hips', pos, rot)
        c.key(f, 'in' if f in (20, 25) else 'smooth', r_hips=r, r_hips_pos=t)
    hands = {5: ((-0.52, -0.10, 1.83), (0.48, -0.16, 1.77), (40, 0, 0)),
             14: ((-0.55, -0.50, 2.00), (0.30, -0.55, 2.00), (60, 0, 0)),
             20: ((-1.20, -0.90, 1.30), (-1.10, 0.10, 1.40), (80, 0, 0)),
             25: ((-1.60, -0.78, 0.16), (-1.55, 0.22, 0.30), (90, 0, 0)),
             29: ((-1.60, -0.78, 0.18), (-1.55, 0.22, 0.32), (88, 0, 0)),
             DEATH_LEN: ((-1.60, -0.78, 0.16), (-1.55, 0.22, 0.30), (90, 0, 0))}
    for f, (hr, hl, rot) in sorted(hands.items()):
        c.key(f, 'in' if f == 25 else 'smooth', hand_R_pos=hr, hand_L_pos=hl, hand_R=rot,
              elbow_R=(-1.0, 0.2, 0.0), elbow_L=(1.0, 0.2, 0.0))
    for f, k in ((14, dict(r_chest=(-20, 0, 0), r_head=(-16, 0, 0), crest=(20, 0, 0))),
                 (20, dict(r_chest=(-20, 0, 0), r_head=(-20, 0, 0), crest=(30, 0, 0))),
                 (25, dict(r_chest=(-6, 0, 0), r_head=(16, 0, -12), crest=(30, 0, 0))),
                 (DEATH_LEN, dict(r_chest=(-4, 0, 0), r_head=(22, 0, -16), crest=(34, 0, 0)))):
        c.key(f, 'in' if f == 25 else 'smooth', **k)


if __name__ == '__main__':
    run(build, id='knight', kind='unit', race='highmark', budget=(2200, 28))
