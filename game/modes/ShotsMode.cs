using System.Threading.Tasks;
using Godot;
using LaneWars.App;
using LaneWars.Cameras;

namespace LaneWars.Modes;

/// <summary>
/// <c>--shots=&lt;dir&gt;</c>: saves a fixed tour of screenshots and quits. Everyone uses this to
/// check visuals, so the list is stable: add shots at the end, do not rename existing ones.
/// </summary>
public sealed partial class ShotsMode : Node
{
    public override void _Ready() => _ = Run();

    private async Task Run()
    {
        var main = Main.Instance;
        var dir = main.Args.GetString("shots", "user://shots").TrimEnd('/', '\\');
        var rig = main.Rig;
        var field = main.Battlefield;
        var layout = field.Layout;

        // Let shaders compile, shadows settle and demo content spawn before the first picture.
        await Screenshot.Frames(this, 12);

        async Task Shot(string name, CameraShot shot, bool hud = false, int settle = 4)
        {
            main.Ui.HudVisible = hud;
            rig.Snap(shot);
            await Screenshot.Frames(this, settle);
            await Screenshot.Save(this, $"{dir}/{name}.png");
        }

        await Shot("01_overview", rig.ShotOverview);
        await Shot("02_default_hud", rig.ShotCentre, hud: true);
        await Shot("03_base_p0", rig.ShotBase(0));
        await Shot("04_base_p1", rig.ShotBase(1));
        await Shot("05_lane_centre", new CameraShot(layout.CentreWorld, 38f));
        await Shot("06_closeup_castle", new CameraShot(layout.CastleWorld(0) + new Vector3(1f, 0f, 1f), 26f));
        await Shot("07_closeup_battle", new CameraShot(layout.CentreWorld, 17f));

        field.SetGridVisible(0, true, instant: true);
        field.SetPlacementPreview(layout.FootprintRect(0, 8, 7, 2, 2), new Color(0.5f, 0.95f, 0.55f, 0.55f));
        await Shot("08_placement_grid", new CameraShot(layout.BaseCentreWorld(0), 40f), hud: true);
        field.SetGridVisible(0, false, instant: true);
        field.SetPlacementPreview(null, Colors.Transparent);

        main.Quality.Apply(Quality.Low, GetViewport());
        await Shot("09_low_quality", rig.ShotCentre, settle: 8);
        main.Quality.Apply(Quality.High, GetViewport());

        // A slow scripted move, to check the rig's camera travel as well.
        rig.Snap(rig.ShotBase(0));
        var tween = rig.MoveTo(new CameraShot(layout.CentreWorld, 30f, 18f, 38f), 1.2f);
        await ToSignal(tween, Tween.SignalName.Finished);
        await Screenshot.Frames(this, 3);
        main.Ui.HudVisible = false;
        await Screenshot.Save(this, $"{dir}/10_cinematic.png");

        GD.Print($"[shots] done: {ProjectSettings.GlobalizePath(dir)}");
        if (!main.Args.Has("stay")) main.Quit();
    }
}
