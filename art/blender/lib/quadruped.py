"""Four-legged rig (horse, Mossback Treant, anything on four feet).

    rig = Quadruped(length=1.5, height=1.25, width=0.30)      # a horse-ish default
    rig.J['hoof_FL'] ...                                      # joint positions for placing parts
    clip = rig.clip('walk', WALK_LEN, loop=True)
    rig.add_gait(clip, stride=2.4, gait='trot')

Bones (15, or 19 with feet=...): root > body > chest > neck > head,  body > hips > tail,
            chest > front_upper_L/R > front_lower_L/R,
            hips  > hind_upper_L/R  > hind_lower_L/R.
Add rider or prop bones with rig.bone(name, head, tail, parent='body').

Channels: <bone> / <bone>_pos / <bone>_scale as on any Rig, plus per leg
  foot_FL_pos, foot_FR_pos, foot_HL_pos, foot_HR_pos   hoof OFFSET from rest, model space
  knee_FL ...                                           pole direction (optional)
Legs are always solved with two-bone IK, so hooves stay planted.
Front knees bend forward, hind hocks bend backward (set hind_pole/front_pole
to change, e.g. an elephant-legged treant uses front for both).
"""
import math

from mathutils import Vector

from .rig import Rig, _rot, _two_bone, _frame

LEGS = ('FL', 'FR', 'HL', 'HR')
GAITS = {            # phase of each foot strike, stance fraction, body bobs per cycle
    'walk':   ({'FL': 0.0, 'HR': 0.25, 'FR': 0.5, 'HL': 0.75}, 0.62, 2),
    'trot':   ({'FL': 0.0, 'HR': 0.0, 'FR': 0.5, 'HL': 0.5}, 0.50, 2),
    'gallop': ({'HL': 0.0, 'HR': 0.12, 'FL': 0.42, 'FR': 0.54}, 0.34, 1),
}


class Quadruped(Rig):
    def __init__(self, length=1.5, height=1.25, width=0.30, knee=0.52, neck=(0.0, -0.45, 0.55),
                 head_len=0.5, tail_len=0.5, hind_width=None, front_pole=(0, -1, 0),
                 hind_pole=(0, 1, 0), hip_drop=0.10, feet=0.0):
        """length: shoulder-to-hip distance along Y.  height: of the spine.
        width: half distance between left and right feet.  knee: knee height
        as a fraction of the leg.  neck: vector from the chest to the head joint.
        feet > 0 adds foot_FL.. bones (ankle at that height) that stay flat on
        the ground - use it for thick legs and paws; hooves do not need it."""
        super().__init__()
        hw = width if hind_width is None else hind_width
        fy, hy = -length / 2, length / 2
        leg_top = height - hip_drop
        self.bone('body', (0, 0, height), (0, hy * 0.5, height), 'root')
        self.bone('chest', (0, fy * 0.3, height), (0, fy, height), 'body')
        self.bone('hips', (0, hy * 0.3, height), (0, hy, height), 'body')
        nk = Vector((0, fy, height)) + Vector(neck)
        self.bone('neck', (0, fy, height), nk, 'chest')
        self.bone('head', nk, nk + Vector((0, -head_len, -head_len * 0.35)), 'neck')
        self.bone('tail', (0, hy, height), (0, hy + tail_len * 0.5, height - tail_len), 'hips')
        self.J = {'chest': Vector((0, fy, height)), 'hips': Vector((0, hy, height)),
                  'body': Vector((0, 0, height)), 'neck': nk.copy(),
                  'tail': Vector((0, hy, height))}
        self.legs = {}
        for leg in LEGS:
            front = leg[0] == 'F'
            sg = 1.0 if leg[1] == 'L' else -1.0
            x = (width if front else hw) * sg
            y = fy if front else hy
            top = Vector((x, y, leg_top))
            kn = Vector((x, y, leg_top * knee))
            hoof = Vector((x, y, feet))
            up = ('front_upper_' if front else 'hind_upper_') + leg[1]
            lo = ('front_lower_' if front else 'hind_lower_') + leg[1]
            self.bone(up, top, kn, 'chest' if front else 'hips')
            self.bone(lo, kn, hoof, up)
            if feet > 0:
                self.bone('foot_' + leg, hoof, hoof + Vector((0, -0.6 * feet, -feet)), lo)
            pole = Vector(front_pole if front else hind_pole)
            self.legs[leg] = (up, lo, 'chest' if front else 'hips', pole, sg)
            self.J.update({'top_' + leg: top, 'knee_' + leg: kn, 'hoof_' + leg: hoof})
        self.leg_len = leg_top - feet
        self.feet = feet
        self._spine = ['root', 'body', 'chest', 'hips', 'neck', 'head', 'tail']

    def solve(self, clip, frame):
        c = clip.sample(frame)
        W, L = {}, {}
        B = self.bones
        for n in self._spine:
            self._fk(n, c, W, L)
        err = 0.0
        for leg, (up, lo, par, rest_pole, sg) in self.legs.items():
            Rp, Pp = W[par]
            a = Pp + Rp @ (B[up].head - B[par].head)
            tgt = B[lo].tail + Vector(c.get('foot_%s_pos' % leg) or (0, 0, 0))
            pole = Vector(c.get('knee_' + leg) or rest_pole) + Vector((0.08 * sg, 0, 0))
            l1 = (B[lo].head - B[up].head).length
            l2 = (B[lo].tail - B[lo].head).length
            b, c2, p, e = _two_bone(a, tgt, l1, l2, pole)
            err = max(err, e)
            Ru = _frame(b - a, p) @ _frame(B[lo].head - B[up].head, rest_pole).transposed()
            Rl = _frame(c2 - b, p) @ _frame(B[lo].tail - B[lo].head, rest_pole).transposed()
            for name, Rw in ((up, Ru), (lo, Rl)):
                bb = B[name]
                Rq, Pq = W[bb.parent]
                W[name] = (Rw, Pq + Rq @ (bb.head - B[bb.parent].head))
                L[name] = (Rq.transposed() @ Rw, Vector((0, 0, 0)), 1.0)
            if self.feet > 0:                    # foot keeps its model-space orientation
                fb = B['foot_' + leg]
                Rq, Pq = W[lo]
                Rw = _rot(c.get('foot_' + leg))
                W[fb.name] = (Rw, Pq + Rq @ (fb.head - B[lo].head))
                L[fb.name] = (Rq.transposed() @ Rw, Vector((0, 0, 0)), 1.0)
        for n in self._order():
            if n not in W:
                self._fk(n, c, W, L)
        self.ik_error[clip.name] = max(self.ik_error.get(clip.name, 0.0), err)
        return L, W

    def add_gait(self, clip, stride=2.0, gait='trot', lift=0.18, bob=0.04, pitch=2.5, sway=0.0,
                 lean=0.0, head_nod=5.0, drop=None, phases=None, duty=None):
        """Fill a looping gait.  Hooves are planted for `duty` of the cycle and
        the body travels exactly `stride` metres per cycle.  Keys body, chest,
        hips, neck and the four feet; key head, tail and riders yourself."""
        ph_map, dty, bobs = GAITS[gait]
        ph_map = phases or ph_map
        dty = duty or dty
        N = clip.length
        clip.stride = stride
        q = stride * dty / 2.0
        base = 0.02 if drop is None else drop
        for _attempt in range(12):
            for f in range(N + 1):
                ph = (f % N) / float(N)
                w = 2 * math.pi * ph
                clip.key(f, 'linear',
                         body_pos=(sway * math.sin(w), 0, -base - bob * math.cos(bobs * w)),
                         body=(lean + pitch * math.sin(bobs * w + 0.6), 0, 0),
                         chest=(0, 0, 3.0 * math.sin(w) if gait != 'gallop' else 0),
                         hips=(0, 0, -3.0 * math.sin(w) if gait != 'gallop' else 0),
                         neck=(head_nod * math.sin(bobs * w + 1.2), 0, 0))
                for leg in LEGS:
                    p = (ph - ph_map[leg]) % 1.0
                    if p < dty:
                        u = p / dty
                        y, z = -q + 2 * q * u, 0.0
                    else:
                        u = (p - dty) / (1.0 - dty)
                        e = 0.5 - 0.5 * math.cos(math.pi * u)
                        y, z = q - 2 * q * e, lift * math.sin(math.pi * u) ** 0.8
                    clip.key(f, 'linear', **{'foot_%s_pos' % leg: (0, y, z)})
            self.ik_error.pop(clip.name, None)
            for f in range(N + 1):
                self.solve(clip, f)
            miss = self.ik_error.get(clip.name, 0.0)
            if miss < 0.0005 or drop is not None:
                break
            base += miss + 0.01
        return clip
