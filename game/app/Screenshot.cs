using System.Threading.Tasks;
using Godot;

namespace LaneWars.App;

/// <summary>Helpers for the automated modes: wait for frames, save what the window shows.</summary>
public static class Screenshot
{
    /// <summary>
    /// Default folder for captures and measurements: "out/&lt;sub&gt;" next to the game folder
    /// (gitignored), so nothing large lands in the user profile.
    /// </summary>
    public static string DefaultOutput(string sub)
        => System.IO.Path.GetFullPath(System.IO.Path.Combine(ProjectSettings.GlobalizePath("res://"), "..", "out", sub)).Replace('\\', '/');

    /// <summary>Waits until <paramref name="frames"/> frames have been drawn.</summary>
    public static async Task Frames(Node context, int frames = 1)
    {
        for (var i = 0; i < frames; i++)
            await context.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
    }

    public static async Task Seconds(Node context, double seconds)
    {
        await context.ToSignal(context.GetTree().CreateTimer(seconds, processAlways: true), SceneTreeTimer.SignalName.Timeout);
    }

    /// <summary>Grabs the root viewport after the current frame has been drawn.</summary>
    public static async Task<Image> Grab(Node context)
    {
        await context.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        return context.GetViewport().GetTexture().GetImage();
    }

    /// <summary>Saves the next drawn frame as PNG. Creates the folder if needed. Returns the absolute path.</summary>
    public static async Task<string> Save(Node context, string path)
    {
        var image = await Grab(context);
        return SaveImage(image, path);
    }

    public static string SaveImage(Image image, string path)
    {
        var abs = path.StartsWith("res://") || path.StartsWith("user://") ? ProjectSettings.GlobalizePath(path) : path;
        abs = abs.Replace('\\', '/');
        var dir = abs.Contains('/') ? abs.Substring(0, abs.LastIndexOf('/')) : ".";
        DirAccess.MakeDirRecursiveAbsolute(dir);
        var err = image.SavePng(abs);
        if (err != Error.Ok) GD.PushError($"[screenshot] could not save {abs}: {err}");
        else GD.Print($"[screenshot] {abs}");
        return abs;
    }
}
