"""Skeletons and animation.

Animation is authored on *control channels* in model space and baked to one
key per frame on plain FK bones, so what you render is exactly what the glb
contains and the game needs no IK.

Axes: +Z up, the model faces -Y, its left is +X.  Rotations are Euler XYZ in
degrees about those model axes, relative to the parent bone:
    rx > 0  pitch forward (bow)      rx < 0  lean back
    ry > 0  roll to its left         rz > 0  yaw to its left

Channels (all optional, missing = rest):
    <bone>              rotation of any bone (FK)
    <bone>_pos          translation of any bone, in the parent's frame
    <bone>_scale        (s,) uniform scale of a leaf bone (hide props with 0.001)
  Biped extras:
    hand_L_pos/hand_R_pos   wrist target (absolute model coords of the rest pose
                            figure) -> that arm is solved with IK for the clip
    hand_L / hand_R         with IK: hand orientation in the same space
    elbow_L / elbow_R       pole direction for the elbow
    foot_L_pos/foot_R_pos   ankle OFFSET from rest, model space (legs are IK
                            unless the clip keys thigh_L / thigh_R)
    foot_L / foot_R         foot orientation in model space (IK legs)
    knee_L / knee_R         pole direction for the knee
  clip.space['hand_R'] = 'model' | 'chest'  (default 'chest': targets ride on
  the animated chest; 'model' pins them to the ground frame).
"""
import math

import bpy
from mathutils import Vector, Matrix, Euler, Quaternion

FPS = 30

# Conventions every unit follows (docs/ART_BIBLE.md, "Animation")
IDLE_LEN = 60      # 2.0 s loop
WALK_LEN = 24      # 0.8 s loop, two steps
ATTACK_LEN = 30    # 1.0 s
ATTACK_HIT = 12    # 0.4 s  -> damage / projectile spawn at 40 % of the clip
DEATH_LEN = 36     # 1.2 s, last frame is held
CAST_LEN = 36      # 1.2 s, effect at CAST_HIT
CAST_HIT = 18


def _rot(e):
    if e is None:
        return Matrix.Identity(3)
    return Euler((math.radians(e[0]), math.radians(e[1]), math.radians(e[2])), 'XYZ').to_matrix()


def _ease(kind, t):
    if kind == 'linear':
        return t
    if kind == 'in':
        return t * t
    if kind == 'in3':
        return t * t * t
    if kind == 'out':
        return 1 - (1 - t) * (1 - t)
    if kind == 'out3':
        return 1 - (1 - t) ** 3
    if kind == 'back':          # overshoots ~10 % then settles
        s = 1.70158
        u = t - 1
        return u * u * ((s + 1) * u + s) + 1
    if kind == 'step':
        return 0.0 if t < 1.0 else 1.0
    return t * t * (3 - 2 * t)  # 'smooth'


class Bone:
    def __init__(self, name, head, tail, parent):
        self.name = name
        self.head = Vector(head)
        self.tail = Vector(tail)
        self.parent = parent


class Clip:
    def __init__(self, name, length, loop=False, hit=None, stride=None):
        self.name = name
        self.length = int(length)
        self.loop = loop
        self.hit = hit            # frame of the hit / release, or None
        self.stride = stride      # metres travelled per cycle (walk)
        self.ch = {}              # channel -> [(frame, value tuple, ease)]
        self.space = {}
        self.action = None

    def key(self, frame, ease='smooth', **channels):
        for name, val in channels.items():
            if not isinstance(val, (tuple, list, Vector)):
                val = (val,)
            lst = self.ch.setdefault(name, [])
            lst[:] = [k for k in lst if k[0] != frame]
            lst.append((frame, tuple(float(x) for x in val), ease))
            lst.sort(key=lambda k: k[0])
        return self

    def has(self, name):
        return name in self.ch

    def value(self, name, frame, default=None):
        lst = self.ch.get(name)
        if not lst:
            return default
        if frame <= lst[0][0]:
            return lst[0][1]
        if frame >= lst[-1][0]:
            return lst[-1][1]
        for i in range(len(lst) - 1):
            f0, v0, _ = lst[i]
            f1, v1, e1 = lst[i + 1]
            if f0 <= frame <= f1:
                t = (frame - f0) / float(f1 - f0)
                k = _ease(e1, t)
                return tuple(a + (b - a) * k for a, b in zip(v0, v1))
        return lst[-1][1]

    def sample(self, frame):
        return {name: self.value(name, frame) for name in self.ch}

    def close_loop(self):
        """Copy every channel's first key to the last frame so the clip loops."""
        for name, lst in list(self.ch.items()):
            if lst[-1][0] < self.length:
                self.key(self.length, 'smooth', **{name: lst[0][1]})
        return self

    def copy_pose(self, src_frame, dst_frame, ease='smooth', only=None):
        for name in list(self.ch):
            if only and name not in only:
                continue
            self.key(dst_frame, ease, **{name: self.value(name, src_frame)})
        return self


class Rig:
    def __init__(self):
        self.bones = {}
        self.clips = []
        self.arm_obj = None
        self.ik_error = {}
        self.bone('root', (0, 0, 0), (0, 0.25, 0), None)

    # ------------------------------------------------------------ set-up ---
    def bone(self, name, head, tail=None, parent='root'):
        head = Vector(head)
        tail = Vector(tail) if tail is not None else head + Vector((0, 0, 0.15))
        if (tail - head).length < 1e-4:
            tail = head + Vector((0, 0, 0.1))
        self.bones[name] = Bone(name, head, tail, parent)
        return self.bones[name]

    def clip(self, name, length, loop=False, hit=None, stride=None):
        c = Clip(name, length, loop, hit, stride)
        self.clips.append(c)
        return c

    def get_clip(self, name):
        for c in self.clips:
            if c.name == name:
                return c
        return None

    # -------------------------------------------------------------- pose ---
    def _order(self):
        done, out = set(), []
        names = list(self.bones)
        while len(out) < len(names):
            for n in names:
                if n in done:
                    continue
                p = self.bones[n].parent
                if p is None or p in done:
                    done.add(n)
                    out.append(n)
        return out

    def _fk(self, name, c, W, L, R=None):
        b = self.bones[name]
        if R is None:
            R = _rot(c.get(name))
        t = Vector(c.get(name + '_pos') or (0, 0, 0))
        s = (c.get(name + '_scale') or (1.0,))[0]
        if b.parent is None:
            W[name] = (R, b.head + t)
        else:
            Rp, Pp = W[b.parent]
            W[name] = (Rp @ R, Pp + Rp @ (b.head + t - self.bones[b.parent].head))
        L[name] = (R, t, s)

    def solve(self, clip, frame):
        """-> ({bone: (R, t, s)} local, {bone: (Rw, Pw)} model space)."""
        c = clip.sample(frame)
        W, L = {}, {}
        for n in self._order():
            self._fk(n, c, W, L)
        return L, W

    # ------------------------------------------------------- to Blender ----
    def build_armature(self, name):
        arm = bpy.data.armatures.new(name + '_rig')
        obj = bpy.data.objects.new(name + '_rig', arm)
        bpy.context.scene.collection.objects.link(obj)
        bpy.context.view_layer.objects.active = obj
        bpy.ops.object.mode_set(mode='EDIT')
        eb = {}
        for n in self._order():
            b = self.bones[n]
            e = arm.edit_bones.new(n)
            e.head = b.head
            e.tail = b.tail
            e.roll = 0.0
            if b.parent:
                e.parent = eb[b.parent]
                e.use_connect = False
            eb[n] = e
        bpy.ops.object.mode_set(mode='OBJECT')
        for pb in obj.pose.bones:
            pb.rotation_mode = 'QUATERNION'
        self.arm_obj = obj
        return obj

    def _basis(self, name, R, t, s):
        b = self.bones[name]
        rest = self.arm_obj.data.bones[name].matrix_local
        Lm = (Matrix.Translation(b.head + t) @ R.to_4x4() @ Matrix.Scale(s, 4)
              @ Matrix.Translation(-b.head))
        return rest.inverted() @ Lm @ rest

    def bake_clips(self):
        obj = self.arm_obj
        ad = obj.animation_data_create()
        for clip in self.clips:
            act = bpy.data.actions.new(clip.name)
            ad.action = act
            frames = range(0, clip.length + 1)
            poses = [self.solve(clip, f)[0] for f in frames]
            moves = {n for n in self.bones
                     if any(p[n][1].length > 1e-6 for p in poses)}
            scales = {n for n in self.bones if any(abs(p[n][2] - 1.0) > 1e-6 for p in poses)}
            prev = {}
            for f, pose in zip(frames, poses):
                for n, (R, t, s) in pose.items():
                    pb = obj.pose.bones[n]
                    loc, quat, scl = self._basis(n, R, t, s).decompose()
                    if n in prev and quat.dot(prev[n]) < 0:
                        quat.negate()
                    prev[n] = quat.copy()
                    pb.rotation_quaternion = quat
                    pb.keyframe_insert('rotation_quaternion', frame=f)
                    if n in moves:
                        pb.location = loc
                        pb.keyframe_insert('location', frame=f)
                    if n in scales:
                        pb.scale = scl
                        pb.keyframe_insert('scale', frame=f)
            for fc in _fcurves(act):
                for kp in fc.keyframe_points:
                    kp.interpolation = 'LINEAR'
            clip.action = act
            clip.slot = getattr(ad, 'action_slot', None)
            act.use_fake_user = True
            self.reset_pose()
        ad.action = None
        for clip in self.clips:
            tr = ad.nla_tracks.new()
            tr.name = clip.name
            st = tr.strips.new(clip.name, 0, clip.action)
            st.name = clip.name
            if clip.slot is not None and hasattr(st, 'action_slot'):
                try:
                    st.action_slot = clip.slot
                except Exception:
                    pass
        self.reset_pose()

    def reset_pose(self):
        for pb in self.arm_obj.pose.bones:
            pb.location = (0, 0, 0)
            pb.rotation_quaternion = (1, 0, 0, 0)
            pb.scale = (1, 1, 1)

    def show(self, clip, frame):
        """Pose the armature at `frame` of `clip` (for previews), using the
        baked action."""
        obj = self.arm_obj
        ad = obj.animation_data
        for tr in ad.nla_tracks:
            tr.mute = True
        self.reset_pose()
        if clip is None:
            ad.action = None
            bpy.context.scene.frame_set(0)
        else:
            ad.action = clip.action
            if clip.slot is not None and hasattr(ad, 'action_slot'):
                try:
                    ad.action_slot = clip.slot
                except Exception:
                    pass
            bpy.context.scene.frame_set(int(frame))
        bpy.context.view_layer.update()

    def unshow(self):
        ad = self.arm_obj.animation_data
        ad.action = None
        for tr in ad.nla_tracks:
            tr.mute = False
        self.reset_pose()
        bpy.context.scene.frame_set(0)


def _fcurves(act):
    out = []
    try:
        for layer in act.layers:
            for strip in layer.strips:
                for bag in strip.channelbags:
                    out.extend(bag.fcurves)
        return out
    except Exception:
        return list(act.fcurves)


# ===================================================================== IK ===
def _frame(x, y):
    x = x.normalized()
    y = y - x * y.dot(x)
    if y.length < 1e-6:
        y = Vector((0, 0, 1)) - x * x.z
        if y.length < 1e-6:
            y = Vector((0, 1, 0))
    y.normalize()
    z = x.cross(y)
    return Matrix((x, y, z)).transposed()


def _two_bone(a, c, l1, l2, pole):
    dv = c - a
    d = dv.length
    lo, hi = abs(l1 - l2) + 1e-4, (l1 + l2) * 0.9995
    dc = max(lo, min(hi, d))
    u = dv.normalized() if d > 1e-6 else Vector((0, 0, -1))
    cos_a = max(-1.0, min(1.0, (l1 * l1 + dc * dc - l2 * l2) / (2 * l1 * dc)))
    sin_a = math.sqrt(max(0.0, 1 - cos_a * cos_a))
    p = pole - u * pole.dot(u)
    if p.length < 1e-6:
        p = Vector((0, 1, 0)) - u * u.y
    p.normalize()
    b = a + u * (l1 * cos_a) + p * (l1 * sin_a)
    return b, a + u * dc, p, abs(d - dc)


class Biped(Rig):
    """Two arms, two legs, hips / chest / head.  16 bones + whatever you add.

    All joint positions are parameters so the same rig drives a stocky
    soldier, a hooded archer or a squat bramble creature."""

    def __init__(self, hip_x=0.13, hip_z=0.54, knee_z=0.31, ankle_z=0.09, foot_len=0.20,
                 pelvis_z=0.58, waist_z=0.72, neck_z=1.16, head_top=1.70,
                 shoulder_x=0.30, shoulder_z=1.06, upper_arm=0.21, forearm=0.20, hand=0.10,
                 arm_dir=(0.0, 0.0, -1.0)):
        super().__init__()
        self.side = {'L': 1.0, 'R': -1.0}
        ad = Vector(arm_dir).normalized()
        self.bone('hips', (0, 0, pelvis_z), (0, 0, waist_z), 'root')
        self.bone('chest', (0, 0, waist_z), (0, 0, neck_z), 'hips')
        self.bone('head', (0, 0, neck_z), (0, 0, head_top), 'chest')
        self.J = {'pelvis': Vector((0, 0, pelvis_z)), 'waist': Vector((0, 0, waist_z)),
                  'neck': Vector((0, 0, neck_z))}
        for s, sg in self.side.items():
            adir = Vector((ad.x * sg, ad.y, ad.z))
            sh = Vector((shoulder_x * sg, 0, shoulder_z))
            el = sh + adir * upper_arm
            wr = el + adir * forearm
            hd = wr + adir * hand
            self.bone('upper_arm_' + s, sh, el, 'chest')
            self.bone('forearm_' + s, el, wr, 'upper_arm_' + s)
            self.bone('hand_' + s, wr, hd, 'forearm_' + s)
            hp = Vector((hip_x * sg, 0, hip_z))
            kn = Vector((hip_x * sg, 0, knee_z))
            an = Vector((hip_x * sg, 0, ankle_z))
            self.bone('thigh_' + s, hp, kn, 'hips')
            self.bone('shin_' + s, kn, an, 'thigh_' + s)
            self.bone('foot_' + s, an, an + Vector((0, -foot_len, -ankle_z * 0.6)), 'shin_' + s)
            self.J.update({'shoulder_' + s: sh, 'elbow_' + s: el, 'wrist_' + s: wr,
                           'palm_' + s: (wr + hd) / 2, 'hip_' + s: hp, 'knee_' + s: kn,
                           'ankle_' + s: an})
        self.leg_len = (hip_z - knee_z) + (knee_z - ankle_z)
        self._core = ['root', 'hips', 'chest', 'head']
        self._limb = set()
        for s in self.side:
            self._limb.update({'upper_arm_' + s, 'forearm_' + s, 'hand_' + s,
                               'thigh_' + s, 'shin_' + s, 'foot_' + s})

    def solve(self, clip, frame):
        c = clip.sample(frame)
        W, L = {}, {}
        B = self.bones
        for n in self._core:
            self._fk(n, c, W, L)
        err = 0.0
        for s, sg in self.side.items():
            # ------------------------------------------------------- arm ---
            ua, fa, ha = 'upper_arm_' + s, 'forearm_' + s, 'hand_' + s
            if clip.has('hand_%s_pos' % s):
                Rc, Pc = W['chest']
                tgt = Vector(c['hand_%s_pos' % s])
                Rh = _rot(c.get('hand_' + s))
                pole = Vector(c.get('elbow_' + s) or (0.5 * sg, 1.0, -0.6))
                if clip.space.get('hand_' + s, 'chest') == 'chest':
                    tgt = Pc + Rc @ (tgt - B['chest'].head)
                    Rh = Rc @ Rh
                    pole = Rc @ pole
                a = Pc + Rc @ (B[ua].head - B['chest'].head)
                l1 = (B[fa].head - B[ua].head).length
                l2 = (B[ha].head - B[fa].head).length
                b, c2, p, e = _two_bone(a, tgt, l1, l2, pole)
                rest_pole = Vector((0, 1, 0))
                Ru = _frame(b - a, p) @ _frame(B[fa].head - B[ua].head, rest_pole).transposed()
                Rf = _frame(c2 - b, p) @ _frame(B[ha].head - B[fa].head, rest_pole).transposed()
                self._set_world(ua, Ru, W, L)
                self._set_world(fa, Rf, W, L)
                self._set_world(ha, Rh, W, L)
            else:
                for n in (ua, fa, ha):
                    self._fk(n, c, W, L)
            # ------------------------------------------------------- leg ---
            th, sn, ft = 'thigh_' + s, 'shin_' + s, 'foot_' + s
            if clip.has(th):
                for n in (th, sn, ft):
                    self._fk(n, c, W, L)
            else:
                Rp, Pp = W['hips']
                a = Pp + Rp @ (B[th].head - B['hips'].head)
                tgt = B[ft].head + Vector(c.get('foot_%s_pos' % s) or (0, 0, 0))
                pole = Vector(c.get('knee_' + s) or (0.15 * sg, -1.0, 0.0))
                l1 = (B[sn].head - B[th].head).length
                l2 = (B[ft].head - B[sn].head).length
                b, c2, p, e = _two_bone(a, tgt, l1, l2, pole)
                err = max(err, e)
                rest_pole = Vector((0, -1, 0))
                Rt = _frame(b - a, p) @ _frame(B[sn].head - B[th].head, rest_pole).transposed()
                Rs = _frame(c2 - b, p) @ _frame(B[ft].head - B[sn].head, rest_pole).transposed()
                self._set_world(th, Rt, W, L)
                self._set_world(sn, Rs, W, L)
                self._set_world(ft, _rot(c.get('foot_' + s)), W, L)
        for n in self._order():
            if n not in W:
                self._fk(n, c, W, L)
        self.ik_error[clip.name] = max(self.ik_error.get(clip.name, 0.0), err)
        return L, W

    def _set_world(self, name, Rw, W, L):
        b = self.bones[name]
        Rp, Pp = W[b.parent]
        W[name] = (Rw, Pp + Rp @ (b.head - self.bones[b.parent].head))
        L[name] = (Rp.transposed() @ Rw, Vector((0, 0, 0)), 1.0)

    def hand_target(self, clip, frame, side, space='chest'):
        """Where the wrist is at `frame` of `clip`, as (hand_pos, hand_rot)
        channel values.  Use it to start an IK clip exactly on an FK pose."""
        _, W = self.solve(clip, frame)
        Rw, Pw = W['hand_' + side]
        if space == 'chest':
            Rc, Pc = W['chest']
            Pw = Rc.transposed() @ (Pw - Pc) + self.bones['chest'].head
            Rw = Rc.transposed() @ Rw
        e = Rw.to_euler('XYZ')
        return tuple(Pw), (math.degrees(e.x), math.degrees(e.y), math.degrees(e.z))

    # ------------------------------------------------------ generators -----
    def add_walk(self, clip, stride=1.0, lift=0.13, bob=0.035, sway=0.025, twist=7.0,
                 lean=6.0, arm_swing=0.0, drop=None, toe=28.0, width=0.0, roll=3.0):
        """Fill a looping walk: feet are planted by IK and travel exactly
        `stride` metres per cycle, so the client can match foot to ground speed.
        Left foot strikes at frame 0.  Keys hips, chest (twist + lean) and both
        feet; with arm_swing > 0 also swings FK arms.  Key hands/head yourself."""
        N = clip.length
        clip.stride = stride
        q = stride / 4.0
        leg = self.leg_len
        H = self.bones['thigh_L'].head.z - self.bones['foot_L'].head.z
        need = H - math.sqrt(max(1e-6, (leg * 0.985) ** 2 - q * q))
        base = max(0.0, need - bob) if drop is None else drop
        # hip sway / roll / twist move the hip joints, so verify with the real
        # solver and sink the hips until both feet reach on every frame
        for _attempt in range(10):
            for f in range(N + 1):
                ph = (f % N) / float(N)
                hz = -base - bob * math.cos(4 * math.pi * ph)
                hx = sway * math.sin(2 * math.pi * ph)
                tw = math.cos(2 * math.pi * ph)
                clip.key(f, 'linear',
                         hips_pos=(hx, 0, hz),
                         hips=(lean * 0.4, -roll * math.sin(2 * math.pi * ph), -twist * tw),
                         chest=(lean * 0.6, roll * 1.5 * math.sin(2 * math.pi * ph), 2 * twist * tw))
                for s, off in (('L', 0.0), ('R', 0.5)):
                    p = (ph + off) % 1.0
                    sg = self.side[s]
                    if p < 0.5:                      # stance: foot glued to the ground
                        u = p / 0.5
                        y = -q + 2 * q * u           # +y is backwards
                        z = 0.0
                        pitch = 0.0
                    else:                            # swing
                        u = (p - 0.5) / 0.5
                        e = 0.5 - 0.5 * math.cos(math.pi * u)
                        y = q - 2 * q * e
                        z = lift * math.sin(math.pi * u) ** 0.8
                        pitch = toe * math.sin(2 * math.pi * u) * (1.0 - 0.35 * u)
                    clip.key(f, 'linear', **{'foot_%s_pos' % s: (width * sg, y, z),
                                             'foot_' + s: (pitch, 0, 0)})
                    if arm_swing > 0:
                        a = arm_swing * math.cos(2 * math.pi * (ph + off))
                        clip.key(f, 'linear', **{'upper_arm_' + s: (a, 0, 0),
                                                 'forearm_' + s: (-abs(arm_swing) * 0.5 - a * 0.4, 0, 0)})
            self.ik_error.pop(clip.name, None)
            for f in range(N + 1):
                self.solve(clip, f)
            miss = self.ik_error.get(clip.name, 0.0)
            if miss < 0.0005 or drop is not None:
                break
            base += miss + 0.004
        return clip
