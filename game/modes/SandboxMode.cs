using Godot;
using LaneWars.App;

namespace LaneWars.Modes;

/// <summary>
/// The default mode until the simulation is connected: the battlefield with the demo content,
/// free camera, and a HUD that counts fake gold ticks. The simulation integration replaces this
/// class with the match view; everything it touches (Main.Battlefield, Main.Rig, Main.Ui,
/// Main.Presenter, the unit renderer) stays.
/// </summary>
public sealed partial class SandboxMode : Node
{
    private const double TickSeconds = 10.0;

    private double _time;
    private int _gold = 200;
    private const int Income = 14;

    public override void _Ready()
    {
        GD.Print("[sandbox] battlefield only; the simulation is not connected yet. Keys: WASD/arrows pan, wheel zoom, " +
                 "1/2/3 or Home/End/Space jump, G grid, F3 labels, F6 quality, F8 edge scroll, F9 HUD, F11 fullscreen, F12 screenshot");
    }

    public override void _Process(double delta)
    {
        var before = (int)(_time / TickSeconds);
        _time += delta;
        var limit = Main.Instance.Args.GetFloat("run-seconds", 0f);
        if (limit > 0f && _time >= limit)
        {
            var main = Main.Instance;
            GD.Print($"[sandbox] {limit:0.#} s run: {Engine.GetFramesPerSecond():0} fps, {main.Demo?.Units.Count ?? 0} units, " +
                     $"{main.Effects.ActiveCount} effects active, sounds played {main.Audio.Played}, dropped {main.Audio.Dropped}, " +
                     $"taken over {main.Audio.Stolen}, merged {main.Audio.Merged}, out of range {main.Audio.OutOfRange}");
            main.Quit();
            return;
        }
        if ((int)(_time / TickSeconds) != before)
        {
            _gold += Income;
            Main.Instance.Presenter.Raise("gold_tick", Main.Instance.Rig.Focus);
        }
        var bar = Main.Instance.Ui.TopBar;
        bar.SetGold(_gold, Income);
        bar.SetTickProgress((float)(_time % TickSeconds / TickSeconds));
        bar.SetMatchTime(_time);
    }
}
