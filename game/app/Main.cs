using Godot;
using LaneWars.Cameras;
using LaneWars.Modes;
using LaneWars.Render;
using LaneWars.World;

namespace LaneWars.App;

/// <summary>
/// Boot node (the only node in Main.tscn). Builds everything else in code:
///
///   Main
///   ├─ World (Node3D)
///   │   ├─ Look            sun, environment, post-processing
///   │   ├─ Battlefield     ground, dressing, castles
///   │   ├─ StrategyCamera  the camera rig
///   │   └─ (mode content)  units, viewer subject, ...
///   ├─ Services            effect spawner, audio pool (added by the mode setup)
///   ├─ Ui (CanvasLayer)    theme + HUD
///   └─ Mode                Game (default) | Sandbox | Shots | Viewer | Stress | AudioCheck
///
/// The command line (after "--") picks the mode; see <see cref="CommandLine.Known"/>.
/// </summary>
public sealed partial class Main : Node
{
    public static Main Instance { get; private set; } = null!;

    public CommandLine Args { get; private set; } = null!;
    public Quality Quality { get; } = new();
    public Node3D World { get; private set; } = null!;
    public Look Look { get; private set; } = null!;
    public Battlefield Battlefield { get; private set; } = null!;
    public StrategyCamera Rig { get; private set; } = null!;
    public Fx.EffectSpawner Effects { get; private set; } = null!;
    public Fx.AudioPool Audio { get; private set; } = null!;
    /// <summary>Ambience beds and music.</summary>
    public Fx.AudioDirector AudioDirector { get; private set; } = null!;
    public Fx.EventTable EventTable { get; private set; } = null!;
    public Fx.EventPresenter Presenter { get; private set; } = null!;
    public Ui.UiRoot Ui { get; private set; } = null!;
    /// <summary>Demo armies and buildings (sandbox and screenshot tour); null with --empty or in other modes.</summary>
    public DemoContent? Demo { get; private set; }

    /// <summary>True when a script drives the run (screenshots, viewer, stress test, bot, bench): no player input, no edge scroll, no sound.</summary>
    public bool Automated { get; private set; }
    /// <summary>The stage-1 demo scene instead of a match.</summary>
    public bool Sandbox { get; private set; }

    private bool _quitting;

    public override void _Ready()
    {
        Instance = this;
        Name = "Main";
        Args = CommandLine.FromEngine();
        if (Args.Has("help"))
        {
            CommandLine.PrintHelp();
            GetTree().Quit();
            return;
        }

        GetTree().AutoAcceptQuit = false;
        InputSetup.Apply();
        SetupWindow();

        Automated = Args.Has("shots") || Args.Has("viewer") || Args.Has("stress") || Args.Has("audio-check")
                    || Args.Has("playtest-bot") || Args.Has("bench");
        Sandbox = Args.Has("sandbox");

        World = new Node3D { Name = "World" };
        AddChild(World);

        Look = new Look();
        World.AddChild(Look);
        if (Args.Has("tonemap")) Look.SetTonemapper(Args.GetString("tonemap"));

        // --races=a,b sets the race of player 0 and 1 (either side can be either race).
        var races = Args.GetString("races", string.Join(",", ClientConfig.DefaultRaces)).Split(',');
        if (Args.Has("data")) Game.MatchRunner.DataDir = Args.GetString("data").Replace('\\', '/');
        Game.SimPowers.Preview = Args.Has("preview-powers");
        var shake = ClientConfig.Section("screen_shake");
        if (shake.ValueKind == System.Text.Json.JsonValueKind.False) Cameras.StrategyCamera.ShakeEnabled = false;
        var layout = BattlefieldLayout.FromData(Game.MatchRunner.DataDir, races[0].Trim(), races.Length > 1 ? races[1].Trim() : races[0].Trim());
        Battlefield = new Battlefield();
        World.AddChild(Battlefield);
        Battlefield.Build(layout);

        Rig = new StrategyCamera { InputEnabled = !Automated, EdgeScroll = !Automated };
        World.AddChild(Rig);
        Rig.Setup(layout, Look);

        var services = new Node { Name = "Services" };
        AddChild(services);
        EventTable = Fx.EventTable.Load("res://fx/event_table.json");
        Effects = new Fx.EffectSpawner();
        World.AddChild(Effects);
        Audio = new Fx.AudioPool();
        services.AddChild(Audio);
        // Without a sound device (--headless) playing only leaves streams open at exit.
        Audio.Off = DisplayServer.GetName() == "headless" && !Args.Has("audio-check");

        AudioDirector = new Fx.AudioDirector();
        services.AddChild(AudioDirector);
        AudioDirector.Setup(Audio, Rig, layout, Args.GetBool("music", true));

        Presenter = new Fx.EventPresenter(EventTable, Effects, Audio);

        Ui = new Ui.UiRoot();
        AddChild(Ui);

        if (Automated || Args.Has("mute")) AudioServer.SetBusMute(0, true);
        if (Sandbox && !Args.Has("viewer") && !Args.Has("stress") && !Args.Has("empty") && !Args.Has("audio-check"))
        {
            Demo = new DemoContent();
            World.AddChild(Demo);
            Demo.Build(layout, Args.GetString("renderer", "instanced"));
            if (Demo.Units is InstancedUnitRenderer instanced) instanced.RimStrength = Args.GetFloat("rim", 0f);
        }

        Quality.Changed += OnQualityChanged;
        Quality.Apply(Quality.ByName(Args.GetString("quality", "high")), GetViewport());

        if (Args.GetBool("grid", false)) Battlefield.SetGridVisible(0, true, instant: true);
        SetPlaceholderLabels(Args.GetBool("labels", true));

        Node mode;
        if (Args.Has("viewer")) mode = Args.GetString("viewer") == "all" ? new AcceptanceMode() : new ViewerMode();
        else if (Args.Has("stress")) mode = new StressMode();
        else if (Args.Has("audio-check")) mode = new AudioCheckMode();
        else if (Sandbox) mode = Args.Has("shots") ? new ShotsMode() : new SandboxMode();
        else mode = new GameMode();
        mode.Name = "Mode";
        AddChild(mode);
    }

    /// <summary>
    /// Rebuilds the battlefield for another pair of races (ground colours, dressing, castles,
    /// ambience, music). Does nothing when the races are the ones already shown.
    /// </summary>
    public void SetRaces(string race0, string race1, int musicPlayer = 0)
    {
        var now = Battlefield.Layout.Races;
        if (now[0] == race0 && now[1] == race1)
        {
            AudioDirector.SetMusicRace(now[musicPlayer]);
            return;
        }
        var layout = BattlefieldLayout.FromData(Game.MatchRunner.DataDir, race0, race1);
        var index = Battlefield.GetIndex();
        World.RemoveChild(Battlefield);
        Battlefield.QueueFree();
        Battlefield = new Battlefield();
        World.AddChild(Battlefield);
        World.MoveChild(Battlefield, index);
        Battlefield.Build(layout);
        Rig.Setup(layout, Look);
        AudioDirector.SetLayout(layout, musicPlayer);
        Battlefield.Dressing.SetDensity(Quality.Current.DressingDensity);
        SetPlaceholderLabels(_labelsVisible);
    }

    private static readonly Vector2I OffscreenPosition = new(-16000, -16000);

    private void SetupWindow()
    {
        var window = GetWindow();
        window.MinSize = new Vector2I(1024, 576);
        if (Args.TryGetSize("size", out var size))
        {
            // Borderless so the client area is exactly the requested size (measuring, captures).
            window.Borderless = true;
            window.Size = size;
        }
        if (Args.Has("offscreen"))
        {
            // Checks must not be seen or touched: Godot moves a window that starts outside every
            // screen back onto one, so it is moved away again here, and the real mouse is let through.
            window.Position = OffscreenPosition;
            window.SetFlag(Window.Flags.MousePassthrough, true);
            // Once more after the window has been shown and sized.
            foreach (var seconds in new[] { 0.1, 0.5, 2.0 })
                GetTree().CreateTimer(seconds).Timeout += () => { if (window.Position != OffscreenPosition) window.Position = OffscreenPosition; };
        }
        else if (Args.GetBool("fullscreen", false)) window.Mode = Window.ModeEnum.Fullscreen;
        if (Args.Has("vsync"))
        {
            DisplayServer.WindowSetVsyncMode(Args.GetBool("vsync", true) ? DisplayServer.VSyncMode.Enabled : DisplayServer.VSyncMode.Disabled);
        }
    }

    private void OnQualityChanged(QualityPreset preset)
    {
        Look.ApplyQuality(preset);
        Battlefield.Dressing.SetDensity(preset.DressingDensity);
        // --outline=1 switches it on; a larger number is the line thickness in pixels.
        var thickness = Args.GetFloat("outline", preset.Outline ? 1f : 0f);
        Look.SetOutline(thickness > 0f, Mathf.Max(thickness, 1.25f));
    }

    public void SetPlaceholderLabels(bool visible)
    {
        _labelsVisible = visible;
        foreach (var node in GetTree().GetNodesInGroup(Placeholders.LabelGroup))
        {
            if (node is Node3D n) n.Visible = visible;
        }
    }
    private bool _labelsVisible = true;
    public bool PlaceholderLabelsVisible => _labelsVisible;

    public override void _UnhandledKeyInput(InputEvent e)
    {
        if (Automated) return;
        if (e.IsActionPressed(InputSetup.ToggleFullscreen))
        {
            var window = GetWindow();
            window.Mode = window.Mode == Window.ModeEnum.Fullscreen ? Window.ModeEnum.Windowed : Window.ModeEnum.Fullscreen;
        }
        else if (e.IsActionPressed(InputSetup.ToggleQuality)) Quality.Toggle(GetViewport());
        else if (e.IsActionPressed(InputSetup.ToggleEdgeScroll))
        {
            Rig.EdgeScroll = !Rig.EdgeScroll;
            GD.Print($"[camera] edge scroll {(Rig.EdgeScroll ? "on" : "off")}");
        }
        else if (e.IsActionPressed(InputSetup.ToggleLabels)) SetPlaceholderLabels(!_labelsVisible);
        else if (e.IsActionPressed(InputSetup.ToggleHud)) Ui.HudVisible = !Ui.HudVisible;
        else if (e.IsActionPressed(InputSetup.TakeScreenshot))
        {
            var stamp = Time.GetDatetimeStringFromSystem().Replace(':', '-');
            _ = Screenshot.Save(this, $"user://screenshots/lanewars_{stamp}.png");
        }
    }

    public override void _Notification(int what)
    {
        if (what == NotificationWMCloseRequest) Quit();
    }

    /// <summary>Clean shutdown: stop sounds, drop cached resources, then leave the main loop.</summary>
    public void Quit(int exitCode = 0)
    {
        if (_quitting) return;
        _quitting = true;
        Quality.Changed -= OnQualityChanged;
        if (IsInstanceValid(Audio)) Audio.StopAll();
        if (IsInstanceValid(Effects)) Effects.Clear();
        UnitArchetypes.Clear();
        TeamColors.Clear();
        ModelLibrary.Clear();
        Placeholders.Clear();
        RaceTheme.Clear();
        LaneWars.Ui.UiTheme.Clear();
        LaneWars.Ui.Loc.Clear();
        GetTree().Quit(exitCode);
    }
}
