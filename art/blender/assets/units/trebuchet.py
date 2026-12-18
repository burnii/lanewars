"""Trebuchet - Highmark tier 3.  Siege engine; huge range against buildings.

Silhouette idea: a tall timber A-frame on four solid wheels with a long
throwing arm cocked back over the tail and a big team-painted counterweight
box hanging high at the front - the only Highmark unit taller than it is
wide, and the only one with wheels.  One small engineer walks behind,
pushing, and pulls the trigger.
Team colour: the counterweight box (top and sides: the read from the game
camera), two banners hanging from the A-frame, the engineer's hood.

Budget exception agreed with the art lead: 2,000 triangles, 24 bones.
Clips:
  idle   still; the counterweight sways a little, the engineer breathes
  walk   rolls: the wheels turn exactly once per cycle = stride 2*pi*R
         (meta stride_m), the engineer pushes with four short steps
  attack 60 frames (2.0 s): trigger, arm swings, the stone leaves the sling at
         frame 24 (40 %, meta hit_seconds) at `projectile_origin`; follow
         through, rock, the engineer winches the arm back down; frame 60 = 0
  death  a wheel breaks, the A-frame falls apart, arm and counterweight crash
         down, the wheels topple flat, the engineer is thrown back
"""
import os
import sys

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..'))
from lib import *  # noqa: E402,F403

R = 0.30                       # wheel radius
STRIDE = 2 * math.pi * R       # one wheel turn per walk cycle
WX, WY = 0.70, 0.78            # wheel centres: +-x, +-y
BEAM_Z = 0.50                  # chassis beam centre height
AXLE = V(0, -0.05, 2.15)       # throwing-arm pivot
LONG, SHORT = 2.0, 0.60       # arm lengths either side of the pivot
REST = 51.0                    # long arm below horizontal when cocked (degrees)
SLING = 0.66
ATK_LEN, ATK_HIT = 60, 24


def wheel():
    """Solid plank wheel in the YZ plane, axis along X, centred on the origin."""
    d = prism(8, R, 0.10, col=HM.wood, start=math.pi / 8).rot(0, 90, 0).move(-0.05, 0, 0)
    tyre = prism(8, R + 0.018, 0.075, col=HM.night, start=math.pi / 8, caps=False)
    tyre.rot(0, 90, 0).move(-0.0375, 0, 0)
    brace = box(0.125, 0.07, R * 1.9, col=HM.wood_light, center=True)
    brace2 = box(0.125, R * 1.2, 0.06, col=HM.wood_dark, center=True)
    hub = lathe([(0.075, 0.0), (0.055, 0.07), (0.0, 0.085)], 6, HM.gold_dark).rot(0, 90, 0)
    hub2 = hub.copy().rot(0, 0, 180)
    return join(d, tyre, brace, brace2, hub.move(0.06, 0, 0), hub2.move(-0.06, 0, 0))


def build(a):
    rig = Rig()
    a.rig = rig
    rig.bone('chassis', (0, 0, BEAM_Z), (0, 0.3, BEAM_Z), 'root')
    wheels = {}
    for nm, sx, sy in (('wheel_FL', 1, -1), ('wheel_FR', -1, -1), ('wheel_HL', 1, 1),
                       ('wheel_HR', -1, 1)):
        c = V(sx * WX, sy * WY, R)
        rig.bone(nm, c, c + V(sx * 0.2, 0, 0), 'root')
        wheels[nm] = (c, sx)

    # ---- chassis ---------------------------------------------------------------------
    fr = Part()
    for sx in (1, -1):
        fr.extend(box(0.16, 2.3, 0.18, col=HM.wood).move(sx * 0.58, 0, BEAM_Z - 0.09))
        fr.extend(box(0.10, 0.10, 0.09, col=HM.night).move(sx * 0.58, -1.14, BEAM_Z - 0.045))
    for y in (-1.02, 0.0, 1.02):
        fr.extend(box(1.1, 0.16, 0.14, col=HM.wood_dark).move(0, y, BEAM_Z - 0.065))
    for sx in (1, -1):                      # axle blocks under the beams
        for sy in (1, -1):
            fr.extend(box(0.12, 0.18, 0.16, col=HM.wood_dark).move(sx * 0.60, sy * WY, R - 0.02))
    # push bar at the back
    for sx in (1, -1):
        fr.extend(beam((sx * 0.40, 1.04, BEAM_Z), (sx * 0.40, 1.22, 0.96), 0.07, HM.wood))
    fr.extend(beam((-0.66, 1.22, 0.96), (0.66, 1.22, 0.96), 0.07, HM.wood_light))
    # trough the sling rests in
    fr.extend(box(0.32, 1.0, 0.05, col=HM.wood_light).move(0, 0.40, BEAM_Z + 0.07))
    a.add(fr, 'chassis')

    # ---- A-frame uprights (own bones so they can fall apart) -------------------------------
    for s, sx in (('L', 1), ('R', -1)):
        base = V(sx * 0.50, 0, BEAM_Z + 0.08)
        rig.bone('upright_' + s, base, base + V(0, 0, 0.6), 'chassis')
        up = Part()
        top = V(sx * 0.45, AXLE.y, AXLE.z + 0.06)
        for yy in (-0.74, 0.74):
            up.extend(beam((sx * 0.51, yy, BEAM_Z + 0.06), top, 0.13, HM.wood))
        up.extend(beam((sx * 0.50, -0.50, BEAM_Z + 0.62), (sx * 0.50, 0.50, BEAM_Z + 0.62), 0.09,
                       HM.wood_dark))
        up.extend(box(0.16, 0.20, 0.16, col=HM.wood_dark, center=True).move(*top))
        up.extend(box(0.17, 0.08, 0.20, col=HM.night, center=True).move(top.x, top.y, top.z - 0.02))
        ban = banner(0.50, 0.92, fork=0.18, thick=0.025).double_sided()
        ban.rot(0, 0, 90).move(sx * 0.57, 0.0, BEAM_Z + 1.32)
        up.extend(ban)
        up.extend(beam((sx * 0.57, -0.29, BEAM_Z + 1.33), (sx * 0.57, 0.29, BEAM_Z + 1.33), 0.04,
                       HM.wood_light))
        a.add(up, 'upright_' + s)
    

    # ---- throwing arm: rest pose cocked, long end resting on the trough ----------------------
    ca, sa = math.cos(math.radians(REST)), math.sin(math.radians(REST))
    long_dir = V(0, ca, -sa)
    tip = AXLE + long_dir * LONG
    short = AXLE - long_dir * SHORT
    rig.bone('arm', AXLE, tip, 'chassis')
    arm = Part()
    arm.extend(tube([short - long_dir * 0.08, AXLE, tip], [0.10, 0.085, 0.05], n=4, col=HM.wood_light,
                    smooth=False, start=math.pi / 4))
    for t in (0.35, 0.75):
        arm.extend(lathe([(0.085, -0.03), (0.085, 0.03)], 4, HM.night, start=math.pi / 4)
                   .rot(-90 + REST, 0, 0).move(*(AXLE + long_dir * (LONG * t))))
    arm.extend(beam((-0.52, AXLE.y, AXLE.z), (0.52, AXLE.y, AXLE.z), 0.08, HM.steel_dark))
    a.add(arm, 'arm')

    # counterweight box hangs from the short end, team painted with iron bands
    rig.bone('cw', short, short + V(0, 0, -0.5), 'arm')
    cw = Part()
    bw, bd, bh = 0.70, 0.62, 0.62
    body = box(bw, bd, bh, bevel=0.03, col=None).team()
    body.paint(lambda c, n, old: (0.78, 0.78, 0.78) if abs(n.x) > 0.7 else None)
    cw.extend(body.move(0, 0, -0.16 - bh))
    for zz in (-0.26, -0.56):
        cw.extend(box(bw + 0.03, bd + 0.03, 0.05, col=HM.night).move(0, 0, zz))
    cw.extend(box(bw - 0.10, bd - 0.10, 0.04, col=None).team(0.86).move(0, 0, -0.18))   # painted lid
    for sx in (1, -1):
        cw.extend(beam((sx * 0.20, 0, -0.18), (sx * 0.05, 0, 0.02), 0.045, HM.night))
    cw.extend(beam((-0.10, 0, 0.0), (0.10, 0, 0.0), 0.06, HM.steel_dark))
    a.add(cw.move(*short), 'cw')

    # sling: two ropes from the arm tip to a leather pouch holding the stone
    rig.bone('sling', tip, tip + V(0, -SLING, 0), 'arm')
    pouch_c = tip + V(0, -SLING, 0.05)
    sl = Part()
    for sx in (1, -1):
        sl.extend(tube([tip, pouch_c + V(sx * 0.07, 0.04, 0.03)], 0.012, n=3, col=HM.thatch,
                       smooth=False, caps=False))
    sl.extend(lathe([(0.0, -0.05), (0.11, -0.01), (0.12, 0.03)], 6, HM.leather, smooth=True,
                    cap_top=False).double_sided().move(*pouch_c))
    a.add(sl, 'sling')
    stone_c = pouch_c + V(0, 0, 0.06)
    rig.bone('stone', stone_c, stone_c + V(0, -0.1, 0), 'sling')
    a.add(rock(0.11, seed=5, squash=(1, 1, 0.95), col=HM.stone, points=10).move(0, 0, -0.08)
          .move(*stone_c), 'stone')

    # ---- wheels ------------------------------------------------------------------------------
    for nm, (c, sx) in wheels.items():
        w = wheel()
        if sx < 0:
            w.rot(0, 0, 180)
        a.add(w.move(*(c + V(sx * 0.06, 0, 0))), nm)

    # ---- the engineer (5 + 2 bones): pushes from behind, left of the arm's swing plane -------
    CX, CY = 0.66, 1.84
    hip_z = 0.55
    rig.bone('crew', (CX, CY, hip_z), (CX, CY, hip_z + 0.5), 'root')
    for s, sg in (('L', 1), ('R', -1)):
        hp = V(CX + sg * 0.10, CY, hip_z)
        rig.bone('crew_leg_' + s, hp, hp + V(0, 0, -0.46), 'crew')
        rig.bone('crew_foot_' + s, hp + V(0, 0, -0.46), hp + V(0, -0.15, -0.5), 'crew_leg_' + s)
        sh = V(CX + sg * 0.25, CY, hip_z + 0.46)
        rig.bone('crew_arm_' + s, sh, sh + V(0, 0, -0.42), 'crew')
        a.add(tube([hp + V(0, 0, 0.04), hp + V(0, 0, -0.42)], [0.085, 0.075], n=5, col=HM.wood_dark,
                   smooth=True, sharp=60), 'crew_leg_' + s)
        a.add(boot(0.25, 0.14, 0.11, HM.leather).move(hp.x, CY, 0), 'crew_foot_' + s)
        a.add(tube([sh, sh + V(0, 0, -0.33)], [0.085, 0.075], n=5, col=HM.cloth, smooth=True,
                   sharp=60), 'crew_arm_' + s)
        a.add(mitten(0.08, HM.leather).move(sh.x, CY, sh.z - 0.39), 'crew_arm_' + s)
    body = torso([(0.40, 0.25, 0.20), (0.58, 0.22, 0.17), (0.80, 0.25, 0.17), (1.04, 0.26, 0.16)],
                 n=8, col=HM.leather).move(CX, CY, 0)
    a.add(body, 'crew')
    a.add(torso([(0.62, 0.226, 0.174), (0.68, 0.224, 0.172)], n=8, col=HM.wood_dark)
          .move(CX, CY, 0), 'crew')
    a.add(torso([(0.98, 0.29, 0.19), (1.06, 0.27, 0.18), (1.14, 0.15, 0.12)], n=8, col=HM.cloth)
          .move(CX, CY, 0), 'crew')
    hc = V(CX, CY, 1.33)
    a.add(head_ball(0.23).move(*hc), 'crew')
    a.add(eyes(0.23, spread=0.38, height=-0.01, size=0.06).move(*hc), 'crew')
    hood = sphere(0.275, 8, 6, None, smooth=True, sharp=60, squash=(1.0, 1.05, 0.98))
    hood.rot(0, 0, 22.5).cut(lambda c, n: c.y < -0.10 and -0.22 < c.z < 0.14).team()
    a.add(hood.move(hc.x, hc.y + 0.04, hc.z + 0.03), 'crew')
    a.add(torso([(1.00, 0.30, 0.21), (1.08, 0.29, 0.20), (1.16, 0.19, 0.15)], n=8)
          .team(0.84).move(CX, CY, 0), 'crew')

    a.point('overhead', (0, 0, 3.3))

    # ============================================================ animation ====
    LEAN = 22.0                                        # pushing lean
    ARM_PUSH = -100.0                                  # arms forward to the push bar
    STEP = STRIDE / 4.0                                # four short steps per cycle
    LEG = 0.46

    def ready(c, f, ease='smooth', **over):
        k = dict(chassis=(0, 0, 0), chassis_pos=(0, 0, 0), arm=(0, 0, 0), arm_pos=(0, 0, 0),
                 cw=(0, 0, 0), cw_pos=(0, 0, 0), sling=(0, 0, 0), stone_scale=(1.0,),
                 upright_L=(0, 0, 0), upright_R=(0, 0, 0),
                 crew=(8, 0, -10), crew_pos=(0, 0, 0), crew_leg_L=(0, 0, 0), crew_leg_R=(0, 0, 0),
                 crew_foot_L=(0, 0, 0), crew_foot_R=(0, 0, 0),
                 crew_arm_L=(-10, 0, 6), crew_arm_R=(-14, 0, -6))
        for nm in wheels:
            k[nm] = (0, 0, 0)
            k[nm + '_pos'] = (0, 0, 0)
        k.update(over)
        # legs stay vertical under a leaning engineer unless a pose says otherwise
        for s in ('L', 'R'):
            if 'crew_leg_' + s not in over:
                k['crew_leg_' + s] = (-k['crew'][0], 0, 0)
        c.key(f, ease, **k)

    # ---- idle --------------------------------------------------------------------------------
    c = rig.clip('idle', IDLE_LEN, loop=True)
    ready(c, 0)
    c.key(20, cw=(2.0, 0, 0), sling=(3, 0, 0))
    c.key(30, crew=(10, 0, -10), crew_leg_L=(-10, 0, 0), crew_leg_R=(-10, 0, 0), crew_arm_R=(-18, 0, -6))
    c.key(40, cw=(-1.5, 0, 0), sling=(-2, 0, 0))
    c.key(48, crew=(8, 0, 10))
    c.close_loop()

    # ---- walk: wheels turn once per cycle, the engineer pushes ----------------------------------
    c = rig.clip('walk', WALK_LEN, loop=True, stride=STRIDE)
    N = WALK_LEN
    ready(c, 0)
    for f in range(N + 1):
        ph = f / float(N)
        k = {nm: (360.0 * ph, 0, 0) for nm in wheels}
        k['chassis'] = (0.6 * math.sin(4 * math.pi * ph), 0, 0)
        k['cw'] = (3.0 * math.sin(2 * math.pi * ph + 1.0), 0, 0)
        k['sling'] = (4.0 * math.sin(2 * math.pi * ph + 2.0), 0, 0)
        # engineer: straight-legged steps, the planted foot glued to the ground
        u = (f % 6) / 6.0
        stance_L = (f % 12) < 6
        rel = -STEP / 2 + STEP * u                 # stance foot, + = behind the hip
        swing = STEP / 2 - STEP * (0.5 - 0.5 * math.cos(math.pi * u))
        ang_st = math.degrees(math.asin(rel / LEG))
        ang_sw = math.degrees(math.asin(swing / LEG))
        lift = 1.0 - 0.16 * math.sin(math.pi * u)
        hz = LEG * math.cos(math.radians(ang_st)) - LEG
        legs = {'L': (ang_st, 1.0) if stance_L else (ang_sw, lift),
                'R': (ang_sw, lift) if stance_L else (ang_st, 1.0)}
        # leg angles are in the leaning body's frame: subtract the lean
        for s, (ang, sc) in legs.items():
            k['crew_leg_' + s] = (ang - LEAN, 0, 0)
            k['crew_leg_' + s + '_scale'] = (sc,)
            k['crew_foot_' + s] = (-ang, 0, 0)
        k['crew'] = (LEAN, 0, 0)
        k['crew_pos'] = (0, 0, hz - 0.015)
        k['crew_arm_L'] = (ARM_PUSH - LEAN * 0.0, 0, 4)
        k['crew_arm_R'] = (ARM_PUSH, 0, -4)
        c.key(f, 'linear', **k)

    # ---- attack ------------------------------------------------------------------------------------
    c = rig.clip('attack', ATK_LEN, hit=ATK_HIT)
    ready(c, 0)
    # anticipation: the engineer grabs the trigger rope and leans back, the arm strains down
    ready(c, 10, 'out', arm=(-3, 0, 0), cw=(3, 0, 0), crew=(-14, 0, -20), crew_pos=(0, 0.05, 0.0),
          crew_arm_L=(-60, 0, 10), crew_arm_R=(-70, 0, -10), crew_leg_L=(10, 0, 0),
          crew_leg_R=(-12, 0, 0), crew_foot_L=(-4, 0, 0), crew_foot_R=(12, 0, 0))
    ready(c, 14, 'in', arm=(-4, 0, 0), cw=(4, 0, 0), crew=(-22, 0, -20), crew_pos=(0, 0.10, -0.005),
          crew_arm_L=(-20, 0, 10), crew_arm_R=(-30, 0, -10), crew_leg_L=(14, 0, 0),
          crew_leg_R=(-16, 0, 0), crew_foot_L=(8, 0, 0), crew_foot_R=(38, 0, 0))
    # the swing: counterweight drops, arm whips over, sling opens, stone released at ATK_HIT
    c.key(19, 'in', arm=(60, 0, 0), cw=(-55, 0, 0), sling=(-30, 0, 0))
    c.key(ATK_HIT, 'in', arm=(150, 0, 0), cw=(-140, 0, 0), sling=(-95, 0, 0),
          chassis=(-3, 0, 0), chassis_pos=(0, 0, 0.02), stone_scale=(1.0,))
    c.key(ATK_HIT, 'step', stone_scale=(0.001,))
    c.key(ATK_HIT - 1, 'step', stone_scale=(1.0,))
    # follow-through, the whole frame rocks
    c.key(29, 'out', arm=(178, 0, 0), cw=(-190, 0, 0), sling=(-150, 0, 0), chassis=(4, 0, 0),
          chassis_pos=(0, 0, 0.04))
    c.key(35, 'smooth', arm=(138, 0, 0), cw=(-125, 0, 0), sling=(-40, 0, 0), chassis=(-1.5, 0, 0),
          chassis_pos=(0, 0, 0))
    c.key(40, 'smooth', arm=(152, 0, 0), cw=(-158, 0, 0), sling=(-80, 0, 0), chassis=(0, 0, 0))
    ready(c, 44, 'smooth', arm=(146, 0, 0), cw=(-146, 0, 0), sling=(-60, 0, 0),
          stone_scale=(0.001,), crew=(24, 0, -10), crew_arm_L=(-110, 0, 6), crew_arm_R=(-100, 0, -6))
    # the engineer hauls the arm back down and reloads
    c.key(52, 'smooth', arm=(40, 0, 0), cw=(-40, 0, 0), sling=(-10, 0, 0), crew=(-6, 0, -10),
          crew_arm_L=(-40, 0, 6), crew_arm_R=(-46, 0, -6))
    c.key(55, 'step', stone_scale=(0.001,))
    c.key(56, 'step', stone_scale=(1.0,))
    ready(c, ATK_LEN, 'smooth')
    _, W = rig.solve(c, ATK_HIT)
    Rs, Ps = W['stone']
    a.point('projectile_origin', tuple(Ps))

    # ---- death: falls apart ---------------------------------------------------------------------------
    c = rig.clip('death', DEATH_LEN)
    ready(c, 0)
    ready(c, 4, 'out', chassis=(-4, 2, 0), chassis_pos=(0, 0.04, 0.03), cw=(10, 0, 0), sling=(20, 0, 0),
          crew=(-25, 0, 0), crew_pos=(0, 0.10, 0.02), crew_arm_L=(-140, -20, 0),
          crew_arm_R=(-140, 20, 0))
    # the front right wheel gives way, the frame lurches onto that corner
    ready(c, 11, 'in', chassis=(7, -9, 0), chassis_pos=(0, 0, -0.12),
          wheel_FR=(0, 0, 0), wheel_FR_pos=(-0.30, -0.05, -0.04),
          upright_L=(0, -6, 0), upright_R=(0, -10, 0), cw=(18, 0, 0), sling=(30, 0, 0),
          crew=(-50, 0, 0), crew_pos=(0, 0.40, -0.12), crew_leg_L=(-10, 0, 0), crew_leg_R=(10, 0, 0),
          crew_arm_L=(-160, -20, 0), crew_arm_R=(-160, 20, 0))
    c.key(11, 'in', wheel_FR=(0, -70, 0))
    # A-frame splits, arm and counterweight crash down, wheels topple outward
    fallen = dict(chassis=(2, -3, 0), chassis_pos=(0, 0, -0.29),
                  upright_L=(0, 84, 0), upright_R=(0, -84, 0),
                  arm=(46, 0, 8), arm_pos=(0, -0.10, -1.40), cw=(-136, 0, 12), cw_pos=(0.05, 0.12, 0.12),
                  sling=(-20, 0, 0),
                  wheel_FL=(0, 84, 0), wheel_FL_pos=(0.10, 0, -0.15),
                  wheel_FR=(0, -86, 0), wheel_FR_pos=(-0.45, -0.10, -0.15),
                  wheel_HL=(0, 84, 0), wheel_HL_pos=(0.10, 0, -0.15),
                  wheel_HR=(0, -84, 0), wheel_HR_pos=(-0.10, 0, -0.15),
                  crew=(-84, 0, 0), crew_pos=(0, 0.62, -0.38), crew_leg_L=(0, 0, 0),
                  crew_leg_R=(0, 0, 0), crew_foot_L=(-60, 0, 0), crew_foot_R=(-60, 0, 0),
                  crew_arm_L=(-160, -40, 0), crew_arm_R=(-160, 40, 0))
    ready(c, 18, 'in', **dict(fallen, upright_L=(0, 40, 0), upright_R=(0, -44, 0),
                              arm=(30, 0, 4), arm_pos=(0, -0.05, -0.70), chassis_pos=(0, 0, -0.26),
                              cw=(-60, 0, 10), cw_pos=(0, 0, 0),
                              wheel_FL=(0, 30, 0), wheel_HL=(0, 20, 0), wheel_HR=(0, -25, 0),
                              wheel_FL_pos=(0, 0, 0), wheel_HL_pos=(0, 0, 0),
                              wheel_HR_pos=(0, 0, 0)))
    ready(c, 26, 'in', **fallen)
    ready(c, 30, 'out', **dict(fallen, upright_L=(0, 78, 0), upright_R=(0, -79, 0),
                              arm=(44, 0, 8), arm_pos=(0, -0.10, -1.34), chassis_pos=(0, 0, -0.27)))
    ready(c, DEATH_LEN, 'in', **fallen)


if __name__ == '__main__':
    run(build, id='trebuchet', kind='unit', race='highmark', budget=(2000, 24))
