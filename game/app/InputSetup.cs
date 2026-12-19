using Godot;

namespace LaneWars.App;

/// <summary>
/// The input map, built in code so it can be read and changed in one place.
/// Action names are constants; use them instead of string literals.
/// </summary>
public static class InputSetup
{
    public const string CamLeft = "cam_left";
    public const string CamRight = "cam_right";
    public const string CamUp = "cam_up";
    public const string CamDown = "cam_down";
    public const string CamZoomIn = "cam_zoom_in";
    public const string CamZoomOut = "cam_zoom_out";
    public const string CamOwnBase = "cam_own_base";
    public const string CamEnemyBase = "cam_enemy_base";
    public const string CamCentre = "cam_centre";
    public const string ToggleFullscreen = "toggle_fullscreen";
    public const string ToggleQuality = "toggle_quality";
    public const string ToggleEdgeScroll = "toggle_edge_scroll";
    public const string GamePause = "game_pause";
    public const string GameSlower = "game_slower";
    public const string GameFaster = "game_faster";
    public const string ToggleNumbers = "toggle_numbers";
    public const string ToggleLabels = "toggle_labels";
    public const string ToggleHud = "toggle_hud";
    public const string TakeScreenshot = "take_screenshot";

    /// <summary>Human-readable list for docs and a future key-binding screen.</summary>
    public static readonly (string Action, string Keys, string What)[] Help =
    {
        (CamLeft, "A / Left", "pan camera left"),
        (CamRight, "D / Right", "pan camera right"),
        (CamUp, "W / Up", "pan camera up (away)"),
        (CamDown, "S / Down", "pan camera down (towards)"),
        (CamZoomIn, "Mouse wheel up / PageUp / =", "zoom in"),
        (CamZoomOut, "Mouse wheel down / PageDown / -", "zoom out"),
        (CamOwnBase, "Home", "jump to own base"),
        (CamEnemyBase, "End", "jump to enemy base"),
        (CamCentre, "Space", "jump to lane centre"),
        (GamePause, "P / Pause", "pause and resume the match"),
        (GameSlower, ",", "slower game speed"),
        (GameFaster, ".", "faster game speed"),
        (ToggleNumbers, "N", "damage numbers on/off"),
        (ToggleFullscreen, "F11 / Alt+Enter", "fullscreen on/off"),
        (ToggleQuality, "F6", "switch quality preset high/low"),
        (ToggleEdgeScroll, "F8", "edge scrolling on/off"),
        (ToggleLabels, "F3", "placeholder labels on/off"),
        (ToggleHud, "F9", "HUD on/off"),
        (TakeScreenshot, "F12", "save a screenshot to user://screenshots"),
    };

    public static void Apply()
    {
        Keys(CamLeft, Key.A, Key.Left);
        Keys(CamRight, Key.D, Key.Right);
        Keys(CamUp, Key.W, Key.Up);
        Keys(CamDown, Key.S, Key.Down);
        Keys(CamZoomIn, Key.Pageup, Key.Equal, Key.KpAdd);
        Keys(CamZoomOut, Key.Pagedown, Key.Minus, Key.KpSubtract);
        // The number keys belong to the build menu (config/client.json "build_hotkeys").
        Keys(CamOwnBase, Key.Home);
        Keys(CamEnemyBase, Key.End);
        Keys(CamCentre, Key.Space);
        Keys(GamePause, Key.P, Key.Pause);
        Keys(GameSlower, Key.Comma);
        Keys(GameFaster, Key.Period);
        Keys(ToggleNumbers, Key.N);
        Keys(ToggleFullscreen, Key.F11);
        AddKey(ToggleFullscreen, Key.Enter, alt: true);
        Keys(ToggleQuality, Key.F6);
        Keys(ToggleEdgeScroll, Key.F8);
        Keys(ToggleLabels, Key.F3);
        Keys(ToggleHud, Key.F9);
        Keys(TakeScreenshot, Key.F12);
    }

    private static void Keys(string action, params Key[] keys)
    {
        foreach (var key in keys) AddKey(action, key);
    }

    private static void AddKey(string action, Key key, bool alt = false)
    {
        if (!InputMap.HasAction(action)) InputMap.AddAction(action, 0.2f);
        // Physical keys: WASD stays WASD on every keyboard layout.
        InputMap.ActionAddEvent(action, new InputEventKey { PhysicalKeycode = key, AltPressed = alt });
    }
}
