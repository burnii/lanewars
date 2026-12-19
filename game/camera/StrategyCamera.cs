using System;
using Godot;
using LaneWars.App;
using LaneWars.World;

namespace LaneWars.Cameras;

/// <summary>A camera pose for scripted moves and screenshots. Pitch NaN = the rig's zoom-dependent pitch.</summary>
public readonly record struct CameraShot(Vector3 Focus, float Distance, float YawDegrees = 0f, float PitchDegrees = float.NaN,
    float Fov = float.NaN);

/// <summary>
/// Top-down strategy camera. It looks at a focus point on the ground from a distance (the zoom);
/// the lane runs left to right on screen, player 0 on the left.
///
/// Input: pan with the cam_* actions, the screen edges (optional) or middle-mouse drag; zoom with
/// the wheel (towards the cursor); jump keys for own base / enemy base / centre.
/// Scripted: <see cref="Snap"/> and <see cref="MoveTo"/> take a <see cref="CameraShot"/>.
/// </summary>
public sealed partial class StrategyCamera : Node3D
{
    // --- Tuning (metres, degrees, seconds).
    public float Fov = 34f;
    public float MinDistance = 16f;
    public float MaxDistanceLimit = 260f;    // the farthest zoom is where the whole field fits; this only guards against absurd data
    public float DefaultDistance = 62f;
    public float PitchNear = 44f;       // looking more across the field when close
    public float PitchFar = 58f;        // steeper when far, so the lane stays readable
    public float PanSpeedPerDistance = 0.95f; // m/s per metre of camera distance
    public float ZoomStep = 0.88f;      // distance factor per wheel notch
    public float Smoothing = 12f;       // higher = snappier
    public int EdgeScrollMargin = 14;   // pixels
    public float BoundsMargin = 6f;

    public Camera3D Camera { get; private set; } = null!;
    public bool EdgeScroll = true;
    /// <summary>False while a script (screenshots, viewer, stress) owns the camera.</summary>
    public bool InputEnabled = true;
    /// <summary>If above 0, replaces the computed shadow range (close-up shots at flat angles).</summary>
    public float ShadowRangeOverride;
    /// <summary>Player whose base the "own base" key jumps to.</summary>
    public int LocalPlayer = 0;

    private BattlefieldLayout _layout = BattlefieldLayout.Provisional();
    private Look? _look;

    private Vector3 _focus, _focusGoal;
    private float _dist, _distGoal;
    private float _yaw, _yawGoal;            // degrees; 0 = looking towards -Z
    private float _pitchOverride = float.NaN;  // degrees; NaN = automatic
    private float _pitchOverrideGoal = float.NaN;
    private float _fovGoal;
    private bool _freeBounds;                  // scripted shots may leave the gameplay bounds

    private bool _dragging;
    private Vector3 _dragAnchor;

    private Tween? _tween;
    private AudioListener3D _listener = null!;

    /// <summary>Height of the audio listener above the focus point, as a fraction of the zoom distance.</summary>
    public float ListenerHeightPerDistance = 0.3f;

    public Vector3 Focus => _focus;
    public float Distance => _dist;
    public float MaxDistance { get; private set; } = 120f;

    public override void _Ready()
    {
        Name = "StrategyCamera";
        Camera = new Camera3D { Name = "Camera", Fov = Fov, Near = 1f, Far = 600f, Current = true };
        AddChild(Camera);
        // Positional audio is heard from a point above what the player looks at, not from the
        // far-away camera: what is in the middle of the screen is loudest, and zooming out
        // makes the battle quieter without ever silencing it.
        _listener = new AudioListener3D { Name = "Listener" };
        AddChild(_listener);
        _listener.MakeCurrent();
        _fovGoal = Fov;
        GetViewport().SizeChanged += RecomputeLimits;
    }

    public void Setup(BattlefieldLayout layout, Look look)
    {
        _layout = layout;
        _look = look;
        RecomputeLimits();
        Snap(new CameraShot(layout.CentreWorld, DefaultDistance));
        _freeBounds = false;
    }

    private float AspectRatio
    {
        get
        {
            var s = GetViewport().GetVisibleRect().Size;
            return s.Y > 0 ? s.X / s.Y : 16f / 9f;
        }
    }

    private void RecomputeLimits()
    {
        // Farthest zoom: the whole playable strip fits the screen width with a little air.
        var halfWidth = _layout.Playable.Size.X / 2f + BoundsMargin;
        var tanH = Mathf.Tan(Mathf.DegToRad(Fov) / 2f) * AspectRatio;
        MaxDistance = Mathf.Clamp(halfWidth / tanH, MinDistance * 2f, MaxDistanceLimit);
        _distGoal = Mathf.Clamp(_distGoal, MinDistance, MaxDistance);
    }

    private float AutoPitch(float dist)
    {
        var t = Mathf.InverseLerp(MinDistance, MaxDistance, dist);
        return Mathf.Lerp(PitchNear, PitchFar, Mathf.SmoothStep(0f, 1f, t));
    }

    // ------------------------------------------------------------------ scripted control

    public CameraShot ShotCentre => new(_layout.CentreWorld, DefaultDistance);
    public CameraShot ShotOverview => new(_layout.CentreWorld, MaxDistance);
    public CameraShot ShotBase(int player) => new(_layout.BaseCentreWorld(player), BaseDistance);

    /// <summary>Zoom distance at which one whole build zone fits the screen with a little air.</summary>
    public float BaseDistance
    {
        get
        {
            var zone = _layout.BuildZones[0].Size;
            var tanV = Mathf.Tan(Mathf.DegToRad(Fov) / 2f);
            var d = Mathf.Clamp((zone.X / 2f + 3f) / (tanV * AspectRatio), MinDistance, MaxDistance);
            // The bottom of the screen is the tight side: step out until the near edge of the zone is on it.
            for (; d < MaxDistance; d += 1f)
            {
                var pitch = Mathf.DegToRad(AutoPitch(d));
                var nearReach = d * (Mathf.Cos(pitch) - Mathf.Sin(pitch) / Mathf.Tan(pitch + Mathf.DegToRad(Fov) / 2f));
                if (nearReach >= zone.Y / 2f + 2f) break;
            }
            return Mathf.Min(d, MaxDistance);
        }
    }

    public void Snap(CameraShot shot)
    {
        _tween?.Kill();
        _freeBounds = true;
        _focus = _focusGoal = shot.Focus;
        _dist = _distGoal = shot.Distance;
        _yaw = _yawGoal = shot.YawDegrees;
        _pitchOverride = _pitchOverrideGoal = shot.PitchDegrees;
        if (!float.IsNaN(shot.Fov)) { _fovGoal = shot.Fov; Camera.Fov = shot.Fov; }
        else { _fovGoal = Fov; Camera.Fov = Fov; }
        ApplyTransform();
    }

    /// <summary>Glides to a shot. Player input is ignored until it arrives. Returns the tween (await its Finished signal).</summary>
    public Tween MoveTo(CameraShot shot, float seconds, Tween.TransitionType transition = Tween.TransitionType.Cubic)
    {
        _tween?.Kill();
        _freeBounds = true;
        var from = new CameraShot(_focus, _dist, _yaw, float.IsNaN(_pitchOverride) ? AutoPitch(_dist) : _pitchOverride, Camera.Fov);
        var toPitch = float.IsNaN(shot.PitchDegrees) ? AutoPitch(shot.Distance) : shot.PitchDegrees;
        var toFov = float.IsNaN(shot.Fov) ? Fov : shot.Fov;
        _tween = CreateTween();
        _tween.SetTrans(transition).SetEase(Tween.EaseType.InOut);
        _tween.TweenMethod(Callable.From<float>(t =>
        {
            _focus = _focusGoal = from.Focus.Lerp(shot.Focus, t);
            _dist = _distGoal = Mathf.Lerp(from.Distance, shot.Distance, t);
            _yaw = _yawGoal = Mathf.Lerp(from.YawDegrees, shot.YawDegrees, t);
            _pitchOverride = _pitchOverrideGoal = Mathf.Lerp(from.PitchDegrees, toPitch, t);
            Camera.Fov = _fovGoal = Mathf.Lerp(from.Fov, toFov, t);
        }), 0f, 1f, seconds);
        _tween.Finished += () =>
        {
            if (float.IsNaN(shot.PitchDegrees)) _pitchOverride = _pitchOverrideGoal = float.NaN;
        };
        return _tween;
    }

    /// <summary>Smoothly travels to a ground position, keeping the current zoom (used by the jump keys and later the minimap).</summary>
    public void JumpTo(Vector3 focus)
    {
        _tween?.Kill();
        _freeBounds = false;
        _pitchOverride = _pitchOverrideGoal = float.NaN;
        _yawGoal = 0f;
        _focusGoal = ClampFocus(focus);
    }

    // ------------------------------------------------------------------ input

    public override void _UnhandledInput(InputEvent e)
    {
        if (!InputEnabled) return;

        if (e is InputEventMouseButton mb)
        {
            if (mb.ButtonIndex == MouseButton.WheelUp && mb.Pressed) ZoomBy(ZoomStep, mb.Position);
            else if (mb.ButtonIndex == MouseButton.WheelDown && mb.Pressed) ZoomBy(1f / ZoomStep, mb.Position);
            else if (mb.ButtonIndex == MouseButton.Middle)
            {
                _dragging = mb.Pressed && GroundUnder(mb.Position, out _dragAnchor);
            }
        }
        else if (e is InputEventMouseMotion mm && _dragging)
        {
            // Keep the grabbed ground point under the cursor.
            if (GroundUnder(mm.Position, out var now))
            {
                var delta = _dragAnchor - now;
                _focus = _focusGoal = ClampFocus(_focus + delta);
                ApplyTransform();
            }
        }
        else if (e.IsActionPressed(InputSetup.CamOwnBase)) JumpTo(_layout.BaseCentreWorld(LocalPlayer));
        else if (e.IsActionPressed(InputSetup.CamEnemyBase)) JumpTo(_layout.BaseCentreWorld(1 - LocalPlayer));
        else if (e.IsActionPressed(InputSetup.CamCentre)) JumpTo(_layout.CentreWorld);
    }

    private void ZoomBy(float factor, Vector2 cursor)
    {
        _freeBounds = false;
        var old = _distGoal;
        _distGoal = Mathf.Clamp(_distGoal * factor, MinDistance, MaxDistance);
        // Zoom towards the cursor: the ground point under it stays roughly where it is.
        if (GroundUnder(cursor, out var ground) && old > 0.01f)
        {
            var k = 1f - _distGoal / old;
            _focusGoal = ClampFocus(_focusGoal + (ground - _focusGoal) * k);
        }
    }

    /// <summary>Ground (y = 0) point under a viewport position.</summary>
    public bool GroundUnder(Vector2 screen, out Vector3 point)
    {
        var origin = Camera.ProjectRayOrigin(screen);
        var dir = Camera.ProjectRayNormal(screen);
        point = default;
        if (dir.Y > -1e-4f) return false;
        point = origin + dir * (-origin.Y / dir.Y);
        return true;
    }

    public override void _Process(double delta)
    {
        var dt = (float)delta;
        if (InputEnabled && (_tween == null || !_tween.IsRunning()))
        {
            var pan = Input.GetVector(InputSetup.CamLeft, InputSetup.CamRight, InputSetup.CamUp, InputSetup.CamDown);
            if (EdgeScroll && !_dragging) pan += EdgePan();
            if (pan.LengthSquared() > 1e-6f)
            {
                _freeBounds = false;
                pan = pan.LimitLength(1f);
                var speed = PanSpeedPerDistance * _distGoal;
                var yaw = Mathf.DegToRad(_yaw);
                var right = new Vector3(Mathf.Cos(yaw), 0, -Mathf.Sin(yaw));
                var forward = new Vector3(-Mathf.Sin(yaw), 0, -Mathf.Cos(yaw));
                _focusGoal = ClampFocus(_focusGoal + (right * pan.X - forward * pan.Y) * speed * dt);
            }
            if (Input.IsActionPressed(InputSetup.CamZoomIn)) _distGoal = Mathf.Clamp(_distGoal * Mathf.Pow(0.35f, dt), MinDistance, MaxDistance);
            if (Input.IsActionPressed(InputSetup.CamZoomOut)) _distGoal = Mathf.Clamp(_distGoal * Mathf.Pow(1f / 0.35f, dt), MinDistance, MaxDistance);
        }

        // Frame-rate independent smoothing towards the goals.
        var k = 1f - Mathf.Exp(-Smoothing * dt);
        _focus = _focus.Lerp(_focusGoal, k);
        _dist = Mathf.Lerp(_dist, _distGoal, k);
        _yaw = Mathf.Lerp(_yaw, _yawGoal, k);
        if (!float.IsNaN(_pitchOverrideGoal) && !float.IsNaN(_pitchOverride)) _pitchOverride = Mathf.Lerp(_pitchOverride, _pitchOverrideGoal, k);
        ApplyTransform();
    }

    private Vector2 EdgePan()
    {
        if (!DisplayServer.WindowIsFocused()) return Vector2.Zero;
        var vp = GetViewport();
        var size = vp.GetVisibleRect().Size;
        var m = vp.GetMousePosition();
        if (m.X < 0 || m.Y < 0 || m.X > size.X || m.Y > size.Y) return Vector2.Zero;
        var pan = Vector2.Zero;
        if (m.X <= EdgeScrollMargin) pan.X -= 1f;
        else if (m.X >= size.X - EdgeScrollMargin) pan.X += 1f;
        if (m.Y <= EdgeScrollMargin) pan.Y -= 1f;
        else if (m.Y >= size.Y - EdgeScrollMargin) pan.Y += 1f;
        return pan;
    }

    /// <summary>
    /// Keeps the focus on the battlefield. The allowed range shrinks as the camera zooms out,
    /// so the view never shows more empty surroundings than field.
    /// </summary>
    private Vector3 ClampFocus(Vector3 focus)
    {
        if (_freeBounds) return focus;
        var b = _layout.Playable.Grow(BoundsMargin);
        var halfViewX = Mathf.Tan(Mathf.DegToRad(Fov) / 2f) * AspectRatio * _distGoal;
        var inset = Mathf.Min(halfViewX * 0.75f, b.Size.X / 2f);
        var minX = b.Position.X + inset;
        var maxX = b.End.X - inset;
        focus.X = minX <= maxX ? Mathf.Clamp(focus.X, minX, maxX) : b.GetCenter().X;
        focus.Z = Mathf.Clamp(focus.Z, b.Position.Y, b.End.Y);
        focus.Y = 0f;
        return focus;
    }

    /// <summary>Screen shake on or off (pause menu; config/client.json "screen_shake").</summary>
    public static bool ShakeEnabled = true;
    private float _shake, _shakeLeft, _shakeLength;

    /// <summary>Shakes the picture: <paramref name="metres"/> at the default zoom, fading out over the time given.</summary>
    public void Shake(float metres, float seconds)
    {
        if (!ShakeEnabled || seconds <= 0f) return;
        _shake = metres;
        _shakeLeft = _shakeLength = seconds;
    }

    private void ApplyTransform()
    {
        var pitchDeg = float.IsNaN(_pitchOverride) ? AutoPitch(_dist) : _pitchOverride;
        var pitch = Mathf.DegToRad(pitchDeg);
        var yaw = Mathf.DegToRad(_yaw);
        var offset = new Vector3(Mathf.Sin(yaw) * Mathf.Cos(pitch), Mathf.Sin(pitch), Mathf.Cos(yaw) * Mathf.Cos(pitch)) * _dist;
        var pos = _focus + offset;
        var aim = _focus;
        if (_shakeLeft > 0f)
        {
            _shakeLeft -= (float)GetProcessDeltaTime();
            var strength = _shake * Mathf.Max(_shakeLeft, 0f) / _shakeLength * _dist / DefaultDistance;
            var t = Time.GetTicksMsec() * 0.001f;
            var jolt = new Vector3(Mathf.Sin(t * 71f), Mathf.Sin(t * 53f + 1.3f) * 0.6f, Mathf.Sin(t * 61f + 2.1f) * 0.5f) * strength;
            pos += jolt;
            aim += jolt;
        }
        Camera.GlobalTransform = new Transform3D(Basis.Identity, pos).LookingAt(aim, Vector3.Up);
        _listener.GlobalTransform = new Transform3D(new Basis(Vector3.Up, yaw), _focus + Vector3.Up * (_dist * ListenerHeightPerDistance));

        // Tight near/far planes: better depth precision and a tighter shadow fit.
        var halfFov = Mathf.DegToRad(Camera.Fov) / 2f;
        var height = Mathf.Max(pos.Y, 1f);
        var lowAngle = Mathf.Max(pitch - halfFov, Mathf.DegToRad(8f));  // ray through the top of the screen
        var highAngle = Mathf.Min(pitch + halfFov, Mathf.DegToRad(89f)); // ray through the bottom of the screen
        var farGround = height / Mathf.Sin(lowAngle) / Mathf.Cos(Mathf.Atan(Mathf.Tan(halfFov) * AspectRatio));
        var nearGround = height / Mathf.Sin(highAngle);
        Camera.Near = Mathf.Clamp(nearGround - 22f, 0.5f, 400f);
        Camera.Far = Mathf.Clamp(farGround * 1.6f + 60f, 150f, 2500f);
        _look?.FitToCamera(_dist, ShadowRangeOverride > 0f ? ShadowRangeOverride : Mathf.Min(farGround, 380f));
    }
}
