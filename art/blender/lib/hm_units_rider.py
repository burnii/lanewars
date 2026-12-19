"""Mounted unit kit (Highmark Knight; reusable for any rider on a Quadruped).

    rig = MountedRig(seat=(0, 0.05, 1.28), length=1.05, height=0.95, ...)
    horse(a, rig)                # brown horse, team caparison, steel chanfron
    clip.space['hand_R'] = 'chest' | 'body' | 'model'

MountedRig = lib.quadruped.Quadruped (15 bones) + a rider of 9 bones:
    body > r_hips > r_chest > r_head,  r_chest > upper_arm/forearm/hand _L/_R
The rider's legs are rigid on the horse's `body` (they straddle it and never
need to walk).  Arms are two-bone IK exactly like Biped arms:
    hand_L_pos / hand_R_pos   wrist target, rest-pose model coordinates,
                              carried by clip.space (default 'chest')
    hand_L / hand_R           hand orientation in that space
    elbow_L / elbow_R         pole
"""
import math

from mathutils import Vector, Matrix

from .geom import Part, V, box, ering, loft, lathe, prism, sphere, tube, extrude, bezier, join
from .palette import HM
from .quadruped import Quadruped
from .rig import _rot, _two_bone, _frame
from .shapes import limb

HOOF_R = 0.045           # hoof sole radius = height of the lower-leg tip above the ground


class MountedRig(Quadruped):
    def __init__(self, seat=(0.0, 0.05, 1.28), chest_len=0.50, neck_len=0.08, head_top=0.52,
                 shoulder_x=0.30, shoulder_dz=0.48, upper_arm=0.21, forearm=0.20, hand=0.10,
                 **quad):
        super().__init__(**quad)
        # rounded hoof soles are centred on the lower-leg tip, which therefore
        # rests HOOF_R above the ground: the sole touches the ground at any
        # leg angle and the rim never digs in (there is no separate hoof bone)
        for leg, (up, lo, par, pole, sg) in self.legs.items():
            self.bones[lo].tail.z = HOOF_R
            self.J['hoof_' + leg].z = HOOF_R
        P = Vector(seat)
        self.seat = P.copy()
        waist = P + Vector((0, 0, 0.12))
        neck = P + Vector((0, 0, chest_len + neck_len))
        self.bone('r_hips', P, waist, 'body')
        self.bone('r_chest', waist, neck, 'r_hips')
        self.bone('r_head', neck, neck + Vector((0, 0, head_top)), 'r_chest')
        self.RJ = {'pelvis': P.copy(), 'waist': waist.copy(), 'neck': neck.copy()}
        self.side = {'L': 1.0, 'R': -1.0}
        for s, sg in self.side.items():
            sh = P + Vector((shoulder_x * sg, 0, shoulder_dz))
            el = sh + Vector((0, 0, -upper_arm))
            wr = el + Vector((0, 0, -forearm))
            hd = wr + Vector((0, 0, -hand))
            self.bone('upper_arm_' + s, sh, el, 'r_chest')
            self.bone('forearm_' + s, el, wr, 'upper_arm_' + s)
            self.bone('hand_' + s, wr, hd, 'forearm_' + s)
            self.RJ.update({'shoulder_' + s: sh, 'elbow_' + s: el, 'wrist_' + s: wr,
                            'palm_' + s: (wr + hd) / 2})

    # ------------------------------------------------------------------ IK ---
    def solve(self, clip, frame):
        L, W = super().solve(clip, frame)
        c = clip.sample(frame)
        B = self.bones
        for s, sg in self.side.items():
            if not clip.has('hand_%s_pos' % s):
                continue
            ua, fa, ha = 'upper_arm_' + s, 'forearm_' + s, 'hand_' + s
            space = clip.space.get('hand_' + s, 'chest')
            tgt = Vector(c['hand_%s_pos' % s])
            Rh = _rot(c.get('hand_' + s))
            pole = Vector(c.get('elbow_' + s) or (0.5 * sg, 1.0, -0.6))
            if space in ('chest', 'body'):
                bn = 'r_chest' if space == 'chest' else 'body'
                Rs, Ps = W[bn]
                tgt = Ps + Rs @ (tgt - B[bn].head)
                Rh = Rs @ Rh
                pole = Rs @ pole
            Rc, Pc = W['r_chest']
            a = Pc + Rc @ (B[ua].head - B['r_chest'].head)
            l1 = (B[fa].head - B[ua].head).length
            l2 = (B[ha].head - B[fa].head).length
            b, c2, p, e = _two_bone(a, tgt, l1, l2, pole)
            rest_pole = Vector((0, 1, 0))
            Ru = _frame(b - a, p) @ _frame(B[fa].head - B[ua].head, rest_pole).transposed()
            Rf = _frame(c2 - b, p) @ _frame(B[ha].head - B[fa].head, rest_pole).transposed()
            for name, Rw in ((ua, Ru), (fa, Rf), (ha, Rh)):
                bb = B[name]
                Rq, Pq = W[bb.parent]
                W[name] = (Rw, Pq + Rq @ (bb.head - B[bb.parent].head))
                L[name] = (Rq.transposed() @ Rw, Vector((0, 0, 0)), 1.0)
        return L, W

    def to_local(self, clip, frame, bone, pos, rot):
        """Channel values (rot degrees, pos offset) that put `bone`'s head at
        model-space `pos` with model-space Euler `rot` at `frame` (the parent
        chain must already be keyed).  For riders thrown off their mount."""
        _, W = self.solve(clip, frame)
        b = self.bones[bone]
        Rp, Pp = W[b.parent]
        Rw = _rot(rot)
        Rl = Rp.transposed() @ Rw
        t = Rp.transposed() @ (Vector(pos) - Pp) - (b.head - self.bones[b.parent].head)
        e = Rl.to_euler('XYZ')
        return (math.degrees(e.x), math.degrees(e.y), math.degrees(e.z)), tuple(t)


def fit_body_height(rig, clip, reach=0.975, extra=0.0, smooth=2):
    """Re-key body_pos.z per frame so the body rides as high as the legs allow:
    every leg reaches its hoof target at `reach` of its length or less.
    Replaces the one global drop of Quadruped.add_gait (which sits the whole
    cycle at the depth of its worst frame).  `extra` is added on top (a bob),
    the curve is smoothed over +-`smooth` frames (circularly for loops)."""
    B = rig.bones
    N = clip.length

    def worst(f, dz):
        base = clip.value('body_pos', f, (0, 0, 0))
        clip.key(f, 'linear', body_pos=(base[0], base[1], dz))
        _, W = Quadruped.solve(rig, clip, f)
        s = clip.sample(f)
        m = 0.0
        for leg, (up, lo, par, pole, sg) in rig.legs.items():
            Rp, Pp = W[par]
            a = Pp + Rp @ (B[up].head - B[par].head)
            tgt = B[lo].tail + Vector(s.get('foot_%s_pos' % leg) or (0, 0, 0))
            ln = (B[lo].head - B[up].head).length + (B[lo].tail - B[lo].head).length
            m = max(m, (tgt - a).length / ln)
        return m

    zs = []
    for f in range(N + 1):
        lo, hi = -0.6, 0.0
        if worst(f, hi) <= reach:
            zs.append(hi)
            continue
        for _ in range(22):
            mid = (lo + hi) / 2
            if worst(f, mid) <= reach:
                lo = mid
            else:
                hi = mid
        zs.append(lo)
    out = []
    for f in range(N + 1):
        acc = []
        for k in range(-smooth, smooth + 1):
            g = f + k
            if clip.loop:
                g %= N
            else:
                g = max(0, min(N, g))
            acc.append(zs[g])
        out.append(min(min(acc), sum(acc) / len(acc)) * 0.5 + sum(acc) / len(acc) * 0.5)
    for f in range(N + 1):
        base = clip.value('body_pos', f, (0, 0, 0))
        clip.key(f, 'linear', body_pos=(base[0], base[1], min(out[f], 0.0) + extra))
    if clip.loop:
        clip.key(N, 'linear', body_pos=clip.value('body_pos', 0))
    rig.ik_error.pop(clip.name, None)
    return clip


# ===================================================================== horse ==
def _ring_xz(n, rx, rz, y, cz, power=2.4):
    """Ring in the XZ plane at depth y, wound so loft() faces outwards when
    the rings run from the back (+Y) to the front (-Y)."""
    pts = ering(n, rx, rz, power=power, start=math.pi / n)
    return [Vector((p.x, y, cz + p.y)) for p in pts]


def _blend_y(y0, y1, b0, b1):
    def fn(v):
        t = max(0.0, min(1.0, (v.y - y0) / (y1 - y0)))
        if t <= 0.0:
            return {b0: 1.0}
        if t >= 1.0:
            return {b1: 1.0}
        return {b0: 1.0 - t, b1: t}
    return fn


def horse(a, rig, coat=None, legs_col=None, mane=None, cloth_hem=0.50, team=True):
    """Chunky toy horse on a Quadruped rig: caparison body (team colour, two
    tones), brown neck with a dark mane, steel chanfron, four legs with dark
    hooves, a tail.  Every size follows rig.J.  Returns a dict of useful
    points (saddle top, head tip)."""
    J = rig.J
    coat = coat or HM.wood
    legs_col = legs_col or HM.wood
    mane = mane or HM.wood_dark
    fy, hy = J['chest'].y, J['hips'].y           # front / hind leg lines
    H = J['body'].z
    cz = H - 0.02                                # barrel centre
    front, back = fy - 0.22, hy + 0.21

    # ---- caparison: one closed cloth tube over the barrel, hem flared -------
    n = 12
    rows = [  # (y, half width, top above centre, hem z)
        (back + 0.03, 0.13, 0.17, cz - 0.10),
        (back - 0.06, 0.245, 0.29, cloth_hem + 0.06),
        (hy - 0.02, 0.28, 0.32, cloth_hem),
        (0.0, 0.275, 0.31, cloth_hem - 0.03),
        (fy + 0.06, 0.28, 0.33, cloth_hem),
        (front + 0.08, 0.245, 0.29, cloth_hem + 0.10),
        (front, 0.14, 0.18, cz - 0.10),
    ]

    def cloth_ring(y, w, top, hem):
        # +X hem -> straight side -> arch over the back -> -X side -> hem line
        fl = 0.04
        pts = [Vector((w + fl, y, hem))]
        k = 6
        for i in range(k + 1):
            ang = math.pi * i / k
            pts.append(Vector((math.cos(ang) * w, y, cz + math.sin(ang) * top)))
        pts.append(Vector((-(w + fl), y, hem)))
        for i in (1, 2):
            x = -(w + fl) + 2 * (w + fl) * i / 3.0
            pts.append(Vector((x, y, hem + 0.03)))
        return pts

    rings = [cloth_ring(*r) for r in rows]
    cap = loft(rings, True, True, None, smooth=True, sharp=55.0)
    cap.team()
    # two-tone: a darker band along the hem, gold-free (team stays the block)
    hem_z = {}
    cs = cap.face_centers()
    for fa_, c in zip(cap.fa, cs):
        if c.z < cloth_hem + 0.10:
            fa_[0] = (0.72, 0.72, 0.72)
    cap.weight_fn(lambda v: _w3(v.y, fy, hy))
    a.add(cap)

    # ---- chest and rump peeking out (coat), belly shadow ---------------------
    chest = sphere(0.20, 8, 5, coat, smooth=True, sharp=60, squash=(1.05, 0.9, 1.15))
    a.add(chest.move(0, front + 0.10, cz + 0.02), 'chest')

    # ---- neck, mane, head ----------------------------------------------------
    nb = J['chest'] + V(0, -0.10, 0.10)            # neck base
    nk = J['neck']
    head_dir = V(0, -1.0, -0.85).normalized()      # long face, angled down
    neck = tube([nb, nb.lerp(nk, 0.5) + V(0, -0.02, 0), nk + V(0, 0.02, 0.02)],
                [0.19, 0.16, 0.135], n=8, col=coat, smooth=True, sharp=60)
    neck.weight_fn(lambda v: _wz(v, nb.z + 0.05, nk.z - 0.05, 'chest', 'neck'))
    a.add(neck)
    mane_pts = [nb + V(0, 0.13, 0.13), nb.lerp(nk, 0.5) + V(0, 0.11, 0.10), nk + V(0, 0.10, 0.12)]
    mn = tube(mane_pts, [0.05, 0.06, 0.05], n=4, col=mane, smooth=False, flat_y=0.5)
    mn.weight_fn(lambda v: _wz(v, nb.z + 0.08, nk.z - 0.02, 'chest', 'neck'))
    a.add(mn)
    # head: tapered box along the head bone
    hl = (rig.bones['head'].tail - rig.bones['head'].head).length * 1.05
    up = V(0, 0, 1)
    side = head_dir.cross(up).normalized()
    hup = side.cross(head_dir).normalized()

    def hring(t, w, h, drop=0.0):
        c = nk + head_dir * (hl * t) - hup * drop
        out = []
        for j in range(8):
            ang = math.pi / 8 + 2 * math.pi * j / 8
            out.append(c + side * (math.cos(ang) * w) + hup * (math.sin(ang) * h))
        return out
    # (was a four-ring tapered box.)  A horse's head has a deep jowl under the eye, a narrow
    # bridge and a nose that flares and rounds off: six rings, the jowl ring dropped.
    head = loft([hring(-0.18, 0.085, 0.11), hring(0.02, 0.125, 0.165, 0.02), hring(0.26, 0.128, 0.170, 0.035),
                 hring(0.66, 0.088, 0.104, 0.010), hring(1.02, 0.094, 0.104),
                 hring(1.10, 0.058, 0.066, 0.008)], True, True, coat, smooth=True, sharp=50)
    head.paint(lambda c, nr, old: HM.wood_dark if (c - nk).dot(head_dir) > hl * 0.92 else None)
    a.add(head, 'head')
    # steel chanfron on the face, ears, eyes
    chan = loft([hring(0.0, 0.135, 0.16), hring(0.74, 0.108, 0.13)], False, False, HM.steel,
                smooth=False)
    chan.cut(lambda c, nr: nr.dot(hup) < 0.15)
    a.add(chan, 'head')
    spike = lathe([(0.035, 0), (0.0, 0.10)], 4, HM.steel_dark)
    q = V(0, 0, 1).rotation_difference(hup)
    spike.verts = [q @ v for v in spike.verts]
    a.add(spike.move(*(nk + head_dir * (hl * 0.30) + hup * 0.115)), 'head')
    for sg in (1, -1):
        ear = lathe([(0.04, 0.0), (0.0, 0.12)], 4, coat).rot(-12, sg * 14, 0)
        a.add(ear.move(*(nk + side * (0.06 * sg) + hup * 0.10 + head_dir * -0.04)), 'head')
        eye = box(0.02, 0.05, 0.045, col=HM.night, center=True).no_ao()
        a.add(eye.move(*(nk + head_dir * (hl * 0.32) + side * (0.118 * sg) + hup * 0.02)), 'head')

    # ---- legs + hooves ---------------------------------------------------------
    for leg in ('FL', 'FR', 'HL', 'HR'):
        up_b, lo_b = rig.legs[leg][0], rig.legs[leg][1]
        top, kn, hoof = J['top_' + leg], J['knee_' + leg], J['hoof_' + leg]
        hind = leg[0] == 'H'
        r0 = 0.125 if hind else 0.108
        a.add(limb(top, kn, hoof + V(0, 0, 0.025), r0, 0.080, 0.066, up_b, lo_b, n=6,
                   col=legs_col, bulge=1.08))
        # rounded sole: the hoof rides on the lower-leg bone (no hoof bone), so
        # it rocks through the stance without digging its rim into the ground
        hf = lathe([(0.0, -HOOF_R), (0.056, -HOOF_R + 0.014), (0.081, 0.0), (0.086, 0.025),
                    (0.072, 0.075)], 6, HM.night, smooth=False)
        a.add(hf.move(hoof.x, hoof.y, hoof.z), lo_b)
        fet = lathe([(0.076, 0.0), (0.08, 0.05)], 6, HM.cloth, smooth=True, cap_bottom=False,
                    cap_top=False)
        a.add(fet.move(hoof.x, hoof.y, hoof.z + 0.025), lo_b)

    # ---- tail --------------------------------------------------------------------
    tb = V(0, back - 0.02, cz + 0.16)
    tail = tube(bezier([tb, tb + V(0, 0.16, 0.02), tb + V(0, 0.24, -0.25), tb + V(0, 0.20, -0.52)], 4),
                [0.06, 0.075, 0.07, 0.05, 0.02], n=5, col=mane, smooth=True, sharp=60)
    a.add(tail, 'tail')
    return {'saddle_top': cz + 0.31, 'front': front, 'back': back}


def _w3(y, fy, hy):
    """Caparison weights: chest at the front, hips at the back, body between."""
    if y <= fy:
        return {'chest': 1.0}
    if y >= hy:
        return {'hips': 1.0}
    m = 0.0
    if y < m:
        t = (y - fy) / (m - fy)
        return {'chest': 1.0 - t, 'body': t}
    t = (y - m) / (hy - m)
    return {'body': 1.0 - t, 'hips': t}


def _wz(v, z0, z1, b0, b1):
    t = max(0.0, min(1.0, (v.z - z0) / max(1e-6, z1 - z0)))
    if t <= 0:
        return {b0: 1.0}
    if t >= 1:
        return {b1: 1.0}
    return {b0: 1.0 - t, b1: t}
