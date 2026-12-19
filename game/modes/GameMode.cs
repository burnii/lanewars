using System;
using System.Collections.Generic;
using System.Globalization;
using Godot;
using LaneWars.App;
using LaneWars.Cameras;
using LaneWars.Game;
using LaneWars.Sim;
using LaneWars.Ui;
using LaneWars.World;

namespace LaneWars.Modes;

/// <summary>
/// The game itself: start screen → match (best of three rounds with banners between them) →
/// end screen → rematch or back to the start. It owns the pieces of a match and connects them:
///
///   MatchRunner          steps the simulation
///   MatchView            shows it (created per match, under Main.World)
///   PlacementController  the player's orders (created per match)
///   MatchHud + modals    what is drawn over it
///
/// Switches: --autoplay (AI against AI), --ai, --seed, --speed, --races, --start, --verify,
/// --rounds; the scripted checks --shots (MatchTour), --playtest-bot (PlaytestBot) and --bench
/// (MatchBench) are children of this node and use its public members.
/// </summary>
public sealed partial class GameMode : Node
{
    public enum Stage { Menu, Match, Over }

    private Main _main = null!;
    private GameData _data = null!;
    private bool _autoplay;
    private bool _verify;
    private bool _seedGiven;
    private double _endTimer = -1;
    private double _quitTimer = -1;
    private int _roundsSeen;
    private bool _menuPaused;
    private string _roundReason = "";

    public MatchRunner Runner { get; private set; } = null!;
    public MatchView? View { get; private set; }
    public PlacementController? Placement { get; private set; }
    public MatchHud Hud { get; private set; } = null!;
    public StartScreen StartScreen { get; private set; } = null!;
    public PauseMenu PauseMenu { get; private set; } = null!;
    public EndScreen EndScreen { get; private set; } = null!;
    public Stage Current { get; private set; } = Stage.Menu;
    public MatchSetup Setup { get; private set; } = new();
    /// <summary>A script (tour, bot, bench) decides when the program ends.</summary>
    public bool ScriptOwnsExit { get; set; }
    /// <summary>Rounds whose state hash differed between the client and the replay without a view.</summary>
    public int VerifyFailures { get; private set; }
    public int VerifyRuns { get; private set; }

    public override void _Ready()
    {
        _main = Main.Instance;
        var args = _main.Args;
        try
        {
            _data = MatchRunner.Data;
        }
        catch (Exception e)
        {
            // Bad data must be readable on screen, not only in a log.
            GD.PushError($"[game] {e.Message}");
            _main.Ui.TopBar.Visible = false;
            _main.Ui.SetCaption(Loc.T("data.error", e.Message), 18);
            if (_main.Automated || args.Has("autoplay")) _main.Quit(1);
            SetProcess(false);
            SetProcessUnhandledInput(false);
            return;
        }

        _autoplay = args.Has("autoplay") || args.Has("shots") || args.Has("bench");
        _verify = args.GetBool("verify", _main.Automated || _autoplay);
        _seedGiven = args.Has("seed");

        Runner = new MatchRunner();
        AddChild(Runner);

        var hudRoot = _main.Ui.Hud;
        Hud = new MatchHud();
        hudRoot.AddChild(Hud);
        Hud.Setup(_main.Ui.TopBar);
        Hud.SpeedBar.PauseToggled += TogglePause;
        Hud.SpeedBar.SpeedChosen += SetSpeed;
        Hud.SpeedBar.MenuPressed += OpenPauseMenu;

        BuildStartScreen(hudRoot);
        PauseMenu = new PauseMenu();
        hudRoot.AddChild(PauseMenu);
        PauseMenu.Resume += ClosePauseMenu;
        PauseMenu.Restart += () => StartMatch(Setup with { Seed = NextSeed() });
        PauseMenu.Back += BackToStart;
        PauseMenu.Quit += () => _main.Quit();
        PauseMenu.ToggleNumbers += ToggleNumbers;
        PauseMenu.ToggleMusic += ToggleMusic;
        PauseMenu.ToggleShake += () =>
        {
            StrategyCamera.ShakeEnabled = !StrategyCamera.ShakeEnabled;
            PauseMenu.SetOptions(View?.Numbers.ShowDamage ?? true, _main.AudioDirector.MusicEnabled);
        };
        EndScreen = new EndScreen();
        hudRoot.AddChild(EndScreen);
        EndScreen.Rematch += () => StartMatch(Setup with { Seed = NextSeed() });
        EndScreen.Back += BackToStart;
        EndScreen.Quit += () => _main.Quit();

        if (args.Has("shots")) AddChild(new MatchTour());
        else if (args.Has("bench")) AddChild(new MatchBench());
        else if (args.Has("playtest-bot")) AddChild(new PlaytestBot());

        // The tour starts its own match after a picture of the start screen.
        if ((_autoplay && !args.Has("shots")) || args.Has("start")) StartMatch(SetupFromArgs());
        else ShowStart();

        GD.Print("[game] keys: 1-0 build, left click place (Shift: several), right click / Esc cancel, click a building for upgrades, " +
                 "WASD/arrows pan, wheel zoom, Space/Home/End jump, P pause, , . speed, N damage numbers, F11 fullscreen, F12 screenshot");
    }

    // ------------------------------------------------------------------ setup

    private ulong NextSeed()
    {
        // --seed fixes every match of the run; scripted runs are repeatable without it as well.
        if (_seedGiven) return (ulong)Math.Max(_main.Args.GetInt("seed", 1), 0);
        if (_main.Automated || _autoplay) return 1UL;
        return Time.GetTicksUsec() ^ ((ulong)Time.GetUnixTimeFromSystem() << 20);
    }

    private string DifficultyOrDefault(string id)
    {
        if (_data.Ai.FindDifficulty(id) != null) return id;
        var fallback = _data.Ai.FindDifficulty("medium")?.Id ?? (_data.Ai.Difficulties.Count > 0 ? _data.Ai.Difficulties[0].Id : id);
        GD.Print($"[game] AI level '{id}' is not in ai.json; using '{fallback}'");
        return fallback;
    }

    private string RaceOrDefault(string id)
    {
        foreach (var race in _data.Races)
            if (race.Id == id) return id;
        var fallback = _data.Races[0].Id;
        GD.Print($"[game] race '{id}' is not in races.json; using '{fallback}'");
        return fallback;
    }

    /// <summary>The match the command line asks for (--races, --ai, --seed, --autoplay).</summary>
    public MatchSetup SetupFromArgs()
    {
        var args = _main.Args;
        var races = args.GetString("races", string.Join(",", ClientConfig.DefaultRaces)).Split(',');
        var race0 = RaceOrDefault(races[0].Trim());
        var race1 = RaceOrDefault(races.Length > 1 ? races[1].Trim() : races[0].Trim());
        var ai = args.GetString("ai", "medium,medium").Split(',');
        var ai0 = DifficultyOrDefault(ai[0].Trim());
        var ai1 = DifficultyOrDefault(ai.Length > 1 ? ai[1].Trim() : ai[0].Trim());
        return new MatchSetup
        {
            Seed = NextSeed(),
            Races = new[] { race0, race1 },
            Ai = _autoplay ? new string?[] { ai0, ai1 } : new string?[] { null, ai1 },
            Human = _autoplay ? -1 : 0,
        };
    }

    private void BuildStartScreen(Control hudRoot)
    {
        StartScreen = new StartScreen();
        hudRoot.AddChild(StartScreen);
        var fromArgs = SetupFromArgs();
        var races = new List<(string, string)>();
        foreach (var race in _data.Races) races.Add((race.Id, race.Name));
        var levels = new List<(string, string)>();
        foreach (var level in _data.Ai.Difficulties) levels.Add((level.Id, level.Name));
        StartScreen.AddChoice("race", Loc.T("start.your.race"), races, fromArgs.Races[0]);
        StartScreen.AddChoice("enemy", Loc.T("start.enemy.race"), races, fromArgs.Races[1]);
        StartScreen.AddChoice("ai", Loc.T("start.difficulty"), levels, fromArgs.Ai[1] ?? "medium");
        StartScreen.Finish();
        StartScreen.Start += () => StartMatch(new MatchSetup
        {
            Seed = NextSeed(),
            Races = new[] { StartScreen.Chosen("race"), StartScreen.Chosen("enemy") },
            Ai = new string?[] { null, StartScreen.Chosen("ai") },
            Human = 0,
        });
        StartScreen.Quit += () => _main.Quit();
    }

    // ------------------------------------------------------------------ flow

    public void ShowStart()
    {
        Current = Stage.Menu;
        Hud.Unbind();
        EndScreen.Close();
        PauseMenu.Close();
        _main.Ui.SetCaption("");
        _main.Rig.InputEnabled = false;
        _main.Rig.Snap(_main.Rig.ShotCentre);
        foreach (var castle in _main.Battlefield.Castles) castle.Visible = true;
        StartScreen.Open();
    }

    private void DropMatch()
    {
        if (Placement != null)
        {
            Placement.Reset();
            RemoveChild(Placement);
            Placement.QueueFree();
            Placement = null;
        }
        if (View != null)
        {
            View.Clear();
            View.GetParent().RemoveChild(View);
            View.QueueFree();
            View = null;
        }
        Runner.Stop();
        _main.Effects.Clear();
        _main.Audio.StopOneShots();
        _endTimer = _quitTimer = -1;
    }

    public void BackToStart()
    {
        DropMatch();
        ShowStart();
    }

    public void StartMatch(MatchSetup setup)
    {
        DropMatch();
        Setup = setup;
        Current = Stage.Match;
        _roundsSeen = 0;
        _menuPaused = false;
        StartScreen.Close();
        EndScreen.Close();
        PauseMenu.Close();

        var me = setup.ViewPlayer;
        _main.SetRaces(setup.Races[0], setup.Races[1], me);
        // The castles of a match are buildings of the simulation; the scenery ones step aside.
        foreach (var castle in _main.Battlefield.Castles) castle.Visible = false;

        View = new MatchView { ViewPlayer = me };
        _main.World.AddChild(View);
        View.Setup(Runner, _main.Battlefield.Layout, _main.Presenter, _main.Rig, _main.Ui.Hud);
        View.RoundStarted += OnRoundStarted;
        View.RoundEnded += OnRoundEnded;
        View.MatchEnded += OnMatchEnded;

        Placement = new PlacementController();
        AddChild(Placement);
        Placement.Setup(Runner, View, _main.Battlefield, _main.Rig);
        Placement.SetPlayer(me);
        Placement.Enabled = setup.Human >= 0;
        Placement.EscapePressed += OpenPauseMenu;

        RaceDef myRace = _data.Races[0];
        foreach (var race in _data.Races)
            if (race.Id == setup.Races[me]) myRace = race;
        Hud.Bind(Runner, View, Placement, myRace);

        var rig = _main.Rig;
        rig.LocalPlayer = me;
        rig.InputEnabled = !_main.Automated || _main.Args.Has("playtest-bot");
        rig.EdgeScroll = !_main.Automated && setup.Human >= 0;
        rig.Snap(setup.Human >= 0 ? rig.ShotBase(me) : rig.ShotCentre);

        Runner.Speed = Mathf.Max(_main.Args.GetFloat("speed", 1f), 0.1f);
        // Under the gold panel, where it covers neither the build menu nor the info panel.
        _main.Ui.SetCaption(setup.Human >= 0 ? "" : Loc.T("autoplay", Side(setup, 0), Side(setup, 1)), 0, new Vector2(18f, 124f));
        GD.Print($"[game] match: seed {setup.Seed}, {Side(setup, 0)} against {Side(setup, 1)}");
        SimPowers.Reset();
        Runner.Start(setup);
    }

    private string Side(MatchSetup setup, int player)
    {
        var name = setup.Races[player];
        foreach (var race in _data.Races)
            if (race.Id == setup.Races[player]) name = race.Name;
        var ai = setup.Ai[player];
        return ai == null ? name : $"{name} ({_data.Ai.FindDifficulty(ai)?.Name ?? ai})";
    }

    private void OnRoundStarted(RoundStartedEvent e)
    {
        Placement?.Reset();
        Hud.Banner.ShowBanner(Loc.T("banner.round", e.Round), Loc.T("banner.round.sub", Runner.Match.RoundsToWin), seconds: 3.5f);
        if (Setup.Human >= 0 && e.Round > 1) _main.Rig.Snap(_main.Rig.ShotBase(Setup.ViewPlayer));
    }

    private void OnRoundEnded(RoundEndedEvent e)
    {
        _roundsSeen++;
        Placement?.Reset();
        var match = Runner.Match;
        var title = Setup.Human >= 0
            ? Loc.T(e.Winner == Setup.Human ? "banner.round.won" : "banner.round.lost")
            : Loc.T("banner.round.side", Loc.T(e.Winner == 0 ? "side.left" : "side.right"));
        var color = Setup.Human < 0 ? UiTheme.Accent : e.Winner == Setup.Human ? Palette.Good.Lightened(0.2f) : Palette.Danger.Lightened(0.15f);
        _roundReason = Loc.T(e.Reason == RoundEndReason.TimeLimit ? "banner.round.time" : "banner.round.castle");
        Hud.Banner.ShowBanner(title, _roundReason, color, seconds: 0f);
        GD.Print($"[game] round {e.Round} ends after {e.RoundTicks * MatchRunner.TickSeconds:0} s: player {e.Winner} wins ({e.Reason}), score {e.RoundsWonPlayer0}:{e.RoundsWonPlayer1}, " +
                 $"units trained {match.Players[0].Stats.UnitsSpawned}/{match.Players[1].Stats.UnitsSpawned}");
        if (_verify)
        {
            Verify($"round {e.Round}");
            if (View != null) GD.Print($"[timing] {View.TimingReport()}");
        }
        var limit = _main.Args.GetInt("rounds", 0);
        if (limit > 0 && _roundsSeen >= limit && !ScriptOwnsExit && (_main.Automated || _autoplay) && !_main.Args.Has("stay")) _quitTimer = 1.0;
    }

    /// <summary>Replays the match without a view and compares the state hashes.</summary>
    public bool Verify(string what)
    {
        var start = Time.GetTicksMsec();
        var same = Runner.VerifyAgainstHeadless(out var client, out var headless);
        VerifyRuns++;
        if (!same) VerifyFailures++;
        var line = $"[verify] {what}, tick {Runner.Match.Tick}: client {client:X16}, headless replay {headless:X16} -> {(same ? "same" : "DIFFERENT")} ({Time.GetTicksMsec() - start} ms)";
        if (same) GD.Print(line);
        else GD.PushError(line);
        return same;
    }

    private void OnMatchEnded(MatchEndedEvent e)
    {
        GD.Print($"[game] match ends: player {e.Winner} wins {e.RoundsWonPlayer0}:{e.RoundsWonPlayer1}");
        _endTimer = 2.5;
    }

    private void ShowEnd()
    {
        Current = Stage.Over;
        var match = Runner.Match;
        Hud.Banner.HideBanner();
        Placement?.Reset();
        if (Placement != null) Placement.Enabled = false;
        var human = Setup.Human;
        var title = human >= 0 ? Loc.T(match.Winner == human ? "end.victory" : "end.defeat")
            : Loc.T("end.side", Loc.T(match.Winner == 0 ? "side.left" : "side.right"));
        var color = human < 0 ? UiTheme.Accent : match.Winner == human ? Palette.Good.Lightened(0.2f) : Palette.Danger.Lightened(0.15f);
        var a = match.Players[0].Stats;
        var b = match.Players[1].Stats;
        static string N(long v) => v.ToString("N0", CultureInfo.InvariantCulture);
        var rows = new List<(string, string, string)>
        {
            (Loc.T("end.stat.spawned"), N(a.UnitsSpawned), N(b.UnitsSpawned)),
            (Loc.T("end.stat.killed"), N(a.UnitsKilled), N(b.UnitsKilled)),
            (Loc.T("end.stat.lost"), N(a.UnitsLost), N(b.UnitsLost)),
            (Loc.T("end.stat.gold"), N(a.GoldEarned + a.GoldFromBounties), N(b.GoldEarned + b.GoldFromBounties)),
            (Loc.T("end.stat.castle"), N(a.DamageToCastle), N(b.DamageToCastle)),
            (Loc.T("end.stat.buildings"), N(a.BuildingsDestroyed), N(b.BuildingsDestroyed)),
        };
        var left = human == 0 ? Loc.T("end.you") : human == 1 ? Loc.T("end.enemy") : Loc.T("end.left");
        var right = human == 1 ? Loc.T("end.you") : human == 0 ? Loc.T("end.enemy") : Loc.T("end.right");
        EndScreen.Show(title, color, Loc.T("end.score", match.Players[0].RoundsWon, match.Players[1].RoundsWon), left, right, rows);
        if ((_main.Automated || _autoplay) && !ScriptOwnsExit && !_main.Args.Has("stay")) _quitTimer = 1.5;
    }

    // ------------------------------------------------------------------ pause, speed, options

    public void TogglePause()
    {
        if (Current != Stage.Match || PauseMenu.Visible) return;
        Runner.Paused = !Runner.Paused;
        if (Runner.Paused) Hud.Message.Hold(Loc.T("banner.paused") + "  ·  " + Loc.T("banner.paused.sub"));
        else Hud.Message.Release();
    }

    public void SetSpeed(float speed)
    {
        if (Current != Stage.Match) return;
        Runner.Speed = speed;
        if (Runner.Paused && !PauseMenu.Visible) TogglePause();
    }

    private void StepSpeed(int direction)
    {
        var speeds = Hud.SpeedBar.Speeds;
        var index = 0;
        for (var i = 0; i < speeds.Length; i++)
            if (Mathf.Abs(speeds[i] - Runner.Speed) < Mathf.Abs(speeds[index] - Runner.Speed)) index = i;
        SetSpeed(speeds[Mathf.Clamp(index + direction, 0, speeds.Length - 1)]);
    }

    public void OpenPauseMenu()
    {
        if (Current != Stage.Match || PauseMenu.Visible) return;
        _menuPaused = Runner.Paused;
        Runner.Paused = true;
        Hud.Message.Release();
        Placement?.Reset();
        if (Placement != null) Placement.Enabled = false;
        PauseMenu.SetOptions(View?.Numbers.ShowDamage ?? true, _main.AudioDirector.MusicEnabled);
        PauseMenu.Open();
        PlacementController.Sfx("panel_open");
    }

    public void ClosePauseMenu()
    {
        if (!PauseMenu.Visible) return;
        PauseMenu.Close();
        PlacementController.Sfx("panel_close");
        if (Current != Stage.Match) return;
        Runner.Paused = false;
        if (Placement != null) Placement.Enabled = Setup.Human >= 0;
        if (_menuPaused) TogglePause();
    }

    private void ToggleNumbers()
    {
        if (View == null) return;
        View.Numbers.ShowDamage = !View.Numbers.ShowDamage;
        PauseMenu.SetOptions(View.Numbers.ShowDamage, _main.AudioDirector.MusicEnabled);
    }

    private void ToggleMusic()
    {
        _main.AudioDirector.SetMusicEnabled(!_main.AudioDirector.MusicEnabled);
        PauseMenu.SetOptions(View?.Numbers.ShowDamage ?? true, _main.AudioDirector.MusicEnabled);
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (Current != Stage.Match) return;
        if (e is InputEventKey { Pressed: true, Echo: false, PhysicalKeycode: Key.Escape })
        {
            // With a building in hand or selected, Escape belongs to the placement controller (it runs first).
            if (PauseMenu.Visible) ClosePauseMenu();
            else OpenPauseMenu();
            GetViewport().SetInputAsHandled();
        }
        else if (PauseMenu.Visible) return;
        else if (e.IsActionPressed(InputSetup.GamePause)) TogglePause();
        else if (e.IsActionPressed(InputSetup.GameSlower)) StepSpeed(-1);
        else if (e.IsActionPressed(InputSetup.GameFaster)) StepSpeed(1);
        else if (e.IsActionPressed(InputSetup.ToggleNumbers)) ToggleNumbers();
    }

    // ------------------------------------------------------------------ per frame

    public override void _Process(double delta)
    {
        if (_quitTimer > 0)
        {
            _quitTimer -= delta;
            if (_quitTimer <= 0)
            {
                _main.Quit(VerifyFailures > 0 ? 1 : 0);
                return;
            }
        }
        if (Current != Stage.Match || !Runner.Running) return;
        var match = Runner.Match;
        if (match.Phase == MatchPhase.Intermission)
            Hud.Banner.SetSub(_roundReason + "\n" + Loc.T("banner.next", Loc.Time(Math.Ceiling(match.IntermissionTicksLeft * MatchRunner.TickSeconds))));
        if (_endTimer > 0)
        {
            _endTimer -= delta;
            if (_endTimer <= 0) ShowEnd();
        }
    }
}
