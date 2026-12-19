"""Monk - Highmark tier 2.  Healer with a weak light-bolt attack.

Silhouette idea: a cream robe cone down to the ground (no legs, no steel -
the only Highmark unit without metal), a bald tonsured head, and a tall
crook staff with a glowing lantern hanging from it.
Team colour: the hood lying folded around the shoulders (the top-view read)
and the scapular hanging down front and back; the robe stays cream.
Glow: the lantern (HM.gold emissive, the model's only glow colour).

Clips: idle, walk, attack (staff thrust, the bolt leaves the lantern at
frame 12 = projectile_origin), cast (gather, raise staff and open hand, heal
effect at frame 18 = CAST_HIT), death (sinks to the knees, topples forward).
"""
import os
import sys

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..'))
from lib import *  # noqa: E402,F403

STAFF = 1.95
GRIP = 0.86            # hand position along the staff, from the butt
HEM = 0.13             # robe hem height
SKIRT_TOP = 0.66       # where the skirt stops following the legs


def skirt_weights(rig):
    """Hips at the waist, more and more of the thigh on its own side towards
    the hem, so the hem swings with the stride instead of the legs poking out."""
    def fn(v):
        t = max(0.0, min(1.0, (SKIRT_TOP - v.z) / (SKIRT_TOP - HEM)))
        if t <= 0.0:
            return {'hips': 1.0}
        k = (0.75 if v.y < 0 else 0.35) * t      # the back hem follows less
        side = max(-1.0, min(1.0, v.x / 0.16))       # -1 right .. +1 left
        wl = k * (0.5 + 0.5 * side)
        wr = k * (0.5 - 0.5 * side)
        return {'hips': 1.0 - k, 'thigh_L': wl, 'thigh_R': wr}
    return fn


def build(a):
    rig = Biped(shoulder_x=0.29, hip_x=0.12)
    a.rig = rig
    J = rig.J

    # ---- legs (hidden in the robe) and sandals -------------------------------------
    for s, sg in (('L', 1), ('R', -1)):
        a.add(limb(J['hip_' + s] + V(0, 0, 0.03), J['knee_' + s], J['ankle_' + s] + V(0, 0, 0.01),
                   0.09, 0.08, 0.075, 'thigh_' + s, 'shin_' + s, n=5, col=HM.cloth))
        a.add(boot(0.28, 0.15, 0.09, HM.leather).move(J['ankle_' + s].x, 0, 0), 'foot_' + s)
        a.add(box(0.12, 0.10, 0.035, col=HM.skin).move(J['ankle_' + s].x, -0.15, 0.085),
              'foot_' + s)

    # ---- robe: a cone to the ground ------------------------------------------------------
    skirt = torso([(HEM, 0.355, 0.315), (0.30, 0.315, 0.27), (0.48, 0.275, 0.225),
                   (SKIRT_TOP + 0.04, 0.245, 0.19)], n=8, col=HM.cloth)
    skirt.weight_fn(skirt_weights(rig))
    a.add(skirt)
    hem = torso([(HEM - 0.02, 0.36, 0.32), (HEM + 0.035, 0.358, 0.318)], n=8, col=HM.cloth)
    hem.paint(lambda c, n, old: shade(HM.cloth, 0.86))
    hem.weight_fn(skirt_weights(rig))
    a.add(hem)
    upper = torso([(0.62, 0.25, 0.195), (0.76, 0.245, 0.19), (0.95, 0.285, 0.205),
                   (1.09, 0.285, 0.19)], n=8, col=HM.cloth, split_z=0.72)
    a.add(upper)
    rope = torso([(0.655, 0.258, 0.203), (0.705, 0.256, 0.201)], n=8, col=HM.thatch)
    a.add(rope, 'hips')
    knot = tube([(0.08, -0.20, 0.68), (0.10, -0.215, 0.52), (0.09, -0.22, 0.40)], 0.022, n=4,
                col=HM.thatch, smooth=False)
    a.add(knot, 'hips')

    # ---- team scapular front and back, team hood folded round the shoulders ----------------
    def strip(sign):
        pts, wid = [], []
        prof = [(0.30, 0.27), (0.48, 0.225), (0.66, 0.192), (0.80, 0.192), (0.95, 0.207),
                (1.05, 0.20)]
        for z, ry in prof:
            pts.append(V(0, sign * (ry + 0.012), z))
        t = tube(pts, 0.175, n=4, smooth=False, flat_y=0.09, start=math.pi / 4, caps=True)   # wider scapular
        return t.team(0.9)
    for sign in (-1, 1):
        st = strip(sign)

        def wfn(v):
            if v.z < SKIRT_TOP:
                return skirt_weights(rig)(v)
            if v.z < 0.78:
                return {'hips': 1.0}
            return {'chest': 1.0}
        st.weight_fn(wfn)
        a.add(st)
    # a real shoulder cape, not a collar: the team colour has to carry at game size
    hood = torso([(0.85, 0.405, 0.295), (0.99, 0.39, 0.285), (1.11, 0.30, 0.232), (1.21, 0.17, 0.145)],
                 n=8, power=2.3).team()
    a.add(hood, 'chest')
    cowl = sphere(0.25, 8, 5, None, smooth=True, sharp=60, squash=(1.0, 0.6, 0.95)).team(0.8)
    a.add(cowl.move(0, 0.24, 1.08), 'chest')

    # ---- arms: wide cream sleeves, bare hands ---------------------------------------------------
    for s, sg in (('L', 1), ('R', -1)):
        a.add(limb(J['shoulder_' + s], J['elbow_' + s], J['wrist_' + s] + V(0, 0, 0.02),
                   0.10, 0.098, 0.115, 'upper_arm_' + s, 'forearm_' + s, n=6, col=HM.cloth))
        cuff = lathe([(0.118, 0.0), (0.126, 0.05)], 6, shade(HM.cloth, 0.86), smooth=True,
                     cap_bottom=False, cap_top=False)
        a.add(cuff.move(J['wrist_' + s].x, 0, J['wrist_' + s].z), 'forearm_' + s)
        a.add(mitten(0.088, HM.skin).move(*J['palm_' + s]), 'hand_' + s)

    # ---- bald head with a tonsure ring ----------------------------------------------------------------
    hc = V(0, 0, 1.40)
    a.add(head_ball(0.25).move(*hc), 'head')
    a.add(eyes(0.25, spread=0.38, height=-0.01, size=0.065).move(*hc), 'head')
    ring = lathe([(0.248, -0.01), (0.262, 0.05), (0.236, 0.115), (0.20, 0.135)], 10, HM.wood,
                 smooth=True, sharp=60, cap_bottom=False, cap_top=False)
    ring.cut(lambda c, n: c.y < -0.12 and c.z < 0.14)       # forehead stays bare
    a.add(ring.move(*hc), 'head')
    ears = Part()
    for sg in (1, -1):
        ears.extend(sphere(0.055, 5, 3, HM.skin, smooth=True, squash=(0.6, 1, 1.2))
                    .move(sg * 0.245, 0.01, hc.z - 0.02))
    a.add(ears, 'head')

    # ---- crook staff with a hanging lantern ------------------------------------------------------------
    palm = J['palm_R']
    base = V(palm.x, palm.y, palm.z - GRIP)
    staff = lathe([(0.03, 0.0), (0.036, GRIP), (0.03, STAFF - 0.05)], 6, HM.wood_light, smooth=True)
    # the crook opens outwards (to his right) so the lantern hangs beside him, not over his face
    hook = tube(bezier([(0, 0, STAFF - 0.06), (0, 0, STAFF + 0.10), (-0.18, 0, STAFF + 0.12),
                        (-0.22, 0, STAFF - 0.02)], 5), 0.03, n=5, col=HM.wood_light, smooth=True)
    staff.extend(hook)
    staff.extend(prism(6, 0.04, 0.05, col=HM.gold_dark).move(0, 0, STAFF - 0.10))
    a.add(staff.move(*base), 'hand_R')
    pivot = base + V(-0.22, 0, STAFF - 0.04)
    rig.bone('lantern', pivot, pivot + V(0, 0, -0.25), 'hand_R')
    lan = Part()
    lan.extend(tube([(0, 0, 0.0), (0, 0, -0.08)], 0.008, n=3, col=HM.night, smooth=False))
    lan.extend(lathe([(0.095, -0.12), (0.06, -0.08), (0.0, -0.06)], 6, HM.gold_dark))
    core = lathe([(0.065, -0.30), (0.075, -0.24), (0.072, -0.16), (0.06, -0.12)], 6, None,
                 smooth=True, sharp=60).glow(HM.gold)
    lan.extend(core)
    for k in range(3):
        bar = box(0.018, 0.018, 0.19, col=HM.gold_dark).move(0, -0.082, -0.31)
        lan.extend(bar.rot(0, 0, 120 * k + 30))
    lan.extend(lathe([(0.0, -0.34), (0.09, -0.335), (0.085, -0.30)], 6, HM.gold_dark))
    a.add(lan.move(*pivot), 'lantern')

    a.point('overhead', (0, 0, 1.95))

    # ============================================================ animation ====
    HAND_R = (-0.38, -0.12, 0.92)        # staff planted beside him
    HAND_L = (0.10, -0.28, 0.80)         # hand resting on the rope belt
    ELBOW_L = (0.5, 0.6, -0.8)
    ELBOW_R = (-0.8, 0.6, -0.3)

    def ready(c, f, ease='smooth', **over):
        k = dict(hips_pos=(0, 0, 0), hips=(0, 0, 0), chest=(0, 0, 0), head=(0, 0, 0),
                 hand_R_pos=HAND_R, hand_R=(0, 0, 0), elbow_R=ELBOW_R,
                 hand_L_pos=HAND_L, hand_L=(0, 0, 0), elbow_L=ELBOW_L, lantern=(0, 0, 0),
                 lantern_scale=(1.0,),
                 foot_L_pos=(0, 0, 0), foot_R_pos=(0, 0, 0), foot_L=(0, 0, 0), foot_R=(0, 0, 0))
        k.update(over)
        c.key(f, ease, **k)

    # ---- idle: slow breathing, the lantern sways -------------------------------------------
    c = rig.clip('idle', IDLE_LEN, loop=True)
    c.space['hand_R'] = 'model'
    ready(c, 0)
    c.key(15, lantern=(5, 0, 2))
    c.key(30, hips_pos=(0, 0, -0.012), chest=(2.5, 0, 0), head=(4.0, 0, -6.0), lantern=(0, 0, 0))
    c.key(45, lantern=(-5, 0, -2), head=(0, 0, 5))
    c.close_loop()

    # ---- walk: unhurried, staff carried upright, lantern swinging ----------------------------
    c = rig.clip('walk', WALK_LEN, loop=True)
    rig.add_walk(c, stride=1.0, lift=0.12, bob=0.03, twist=5.0, lean=4.0)
    for f in (0, 6, 12, 18, 24):
        up = 0.012 if f in (6, 18) else -0.012
        sw = {0: 1, 6: 0, 12: -1, 18: 0, 24: 1}[f]
        c.key(f, hand_R_pos=(-0.37, -0.20, 1.03 + up), hand_R=(-6.0, 0, 0), elbow_R=ELBOW_R,
              hand_L_pos=(0.20, -0.06 - 0.12 * sw, 0.72), hand_L=(-16 * sw, 0, 0), elbow_L=ELBOW_L,
              head=(-3.0, 0, 0), lantern_scale=(1.0,))
    for f in range(0, WALK_LEN + 1, 3):
        c.key(f, 'linear', lantern=(10 * math.sin(2 * math.pi * f / WALK_LEN * 2 + 1.2) + 4, 0, 0))

    # ---- attack: staff drawn back, thrust: the bolt leaves the lantern at ATTACK_HIT --------------
    c = rig.clip('attack', ATTACK_LEN, hit=ATTACK_HIT)
    c.space['hand_R'] = 'model'
    ready(c, 0)
    ready(c, 8, 'out', hips_pos=(0, 0.05, -0.03), hips=(-3, 0, -8), chest=(-8, 0, -18),
          head=(2, 0, 14), hand_R_pos=(-0.34, 0.12, 1.20), hand_R=(-24, 0, 6),
          hand_L_pos=(0.28, -0.32, 1.02), hand_L=(0, 0, 30), lantern=(-20, 0, 0),
          foot_R_pos=(0, 0.05, 0))
    ready(c, ATTACK_HIT, 'in', hips_pos=(0, -0.10, -0.05), hips=(6, 0, 6), chest=(12, 0, 12),
          head=(-8, 0, -10), hand_R_pos=(-0.22, -0.52, 1.18), hand_R=(52, 0, -4),
          hand_L_pos=(0.30, -0.10, 0.92), lantern=(30, 0, 0), lantern_scale=(1.4,),
          foot_L_pos=(0, -0.16, 0), foot_R_pos=(0, 0.05, 0))
    c.copy_pose(ATTACK_HIT, 15, 'linear')
    c.key(15, lantern=(-8, 0, 0), lantern_scale=(1.1,))
    ready(c, 23, 'smooth', hips_pos=(0, -0.03, -0.02), chest=(3, 0, 2), hand_R_pos=(-0.36, -0.28, 1.00),
          hand_R=(18, 0, 0), lantern=(10, 0, 0), foot_L_pos=(0, -0.06, 0.03))
    ready(c, ATTACK_LEN)
    _, W = rig.solve(c, ATTACK_HIT)
    Rl, Pl = W['lantern']
    a.point('projectile_origin', tuple(Pl + Rl @ V(0, 0, -0.22)))

    # ---- cast: gather, then staff high and the free hand opened over the allies ------------------
    c = rig.clip('cast', CAST_LEN, hit=CAST_HIT)
    c.space['hand_R'] = 'model'
    ready(c, 0)
    ready(c, 10, 'out', hips_pos=(0, 0.02, -0.06), hips=(4, 0, 0), chest=(14, 0, 0), head=(22, 0, 0),
          hand_R_pos=(-0.30, -0.22, 0.94), hand_R=(4, 0, 0), hand_L_pos=(0.06, -0.30, 1.00),
          hand_L=(-70, 0, 0), elbow_L=(0.8, 0.2, -0.6), lantern=(6, 0, 0))
    ready(c, CAST_HIT, 'in3', hips_pos=(0, -0.01, -0.012), hips=(-4, 0, 0), chest=(-12, 0, 0),
          head=(-22, 0, 0), hand_R_pos=(-0.36, -0.10, 1.48), hand_R=(-4, 0, 0),
          hand_L_pos=(0.42, -0.30, 1.52), hand_L=(-40, -30, 0), elbow_L=(1.0, 0.3, -0.4),
          lantern=(-14, 0, 0), lantern_scale=(1.45,))
    c.copy_pose(CAST_HIT, 24, 'out')
    c.key(24, lantern=(8, 0, 0), lantern_scale=(1.2,), hand_R_pos=(-0.36, -0.10, 1.46))
    ready(c, 30, 'smooth', chest=(-3, 0, 0), head=(-4, 0, 0), hand_R_pos=(-0.38, -0.12, 1.05),
          hand_L_pos=(0.20, -0.30, 0.98), hand_L=(-30, 0, 0), lantern=(-6, 0, 0))
    ready(c, CAST_LEN)

    # ---- death: struck, he sways, then topples stiffly onto his back; the staff falls aside --------
    #      (legs stay in line with the body so the robe never folds through the ground)
    c = rig.clip('death', DEATH_LEN)
    c.space['hand_R'] = 'model'
    ready(c, 0)
    ready(c, 5, 'out', hips_pos=(0, 0.05, -0.01), chest=(-16, 0, 4), head=(-18, 0, 0),
          hand_R_pos=(-0.44, -0.02, 1.02), hand_L_pos=(0.30, -0.10, 1.04), lantern=(-20, 0, 0))
    ready(c, 13, 'smooth', hips_pos=(0, 0.02, -0.08), hips=(6, 0, 4), chest=(18, 0, -6),
          head=(20, 0, 0), hand_R_pos=(-0.46, -0.18, 0.86), hand_R=(-10, 0, 0),
          hand_L_pos=(0.12, -0.24, 0.98), hand_L=(-60, 0, 0), lantern=(25, 0, 0),
          foot_L_pos=(0, 0.02, 0), foot_R_pos=(0, 0.04, 0.02))
    flat = dict(hips_pos=(0, 0.44, -0.27), hips=(-86, 0, 0), chest=(-6, 0, 4), head=(30, 0, -14),
                hand_R_pos=(-0.62, 0.70, 0.13), hand_R=(-88, 0, -30), elbow_R=(-1.0, 0.0, 0.3),
                hand_L_pos=(0.55, 0.62, 0.10), hand_L=(0, 0, 0), elbow_L=(1.0, 0.0, 0.3),
                lantern=(-40, 0, 0),
                foot_L_pos=(0.04, 0.03, 0.05), foot_L=(-80, 0, 8),
                foot_R_pos=(-0.04, 0.02, 0.05), foot_R=(-80, 0, -8))
    c.key(20, 'smooth', hand_R_pos=(-0.58, 0.30, 0.64), hand_R=(-50, 0, -20))
    ready(c, 25, 'in', **flat)
    ready(c, 29, 'out', **dict(flat, hips_pos=(0, 0.45, -0.25), hips=(-82, 0, 0), head=(22, 0, -14),
                                lantern=(-75, 0, 0)))
    ready(c, DEATH_LEN, 'in', **dict(flat, lantern=(-65, 0, 0)))


if __name__ == '__main__':
    run(build, id='monk', kind='unit', race='highmark', glow=HM.gold)
