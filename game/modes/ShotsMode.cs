using System.Threading.Tasks;
using Godot;
using LaneWars.App;
using LaneWars.Cameras;
using LaneWars.Render;
using LaneWars.World;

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
        var dir = main.Args.GetString("shots", Screenshot.DefaultOutput("shots/tour")).TrimEnd('/', '\\');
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

        // ---- building states: every view with a marker at its health-bar anchor ("overhead" point).
        var markers = new Node3D { Name = "OverheadMarkers" };
        main.World.AddChild(markers);
        var markerMesh = new BoxMesh { Size = new Vector3(1.1f, 0.14f, 0.14f) };
        var markerMaterial = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.35f, 1f, 0.4f),
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            BillboardMode = BaseMaterial3D.BillboardModeEnum.Enabled,
        };
        if (main.Demo != null)
        {
            foreach (var child in main.Demo.GetChildren())
            {
                if (child is not BuildingView view) continue;
                var marker = new MeshInstance3D { Mesh = markerMesh, MaterialOverride = markerMaterial, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
                markers.AddChild(marker);
                marker.GlobalPosition = view.Overhead;
            }
        }
        await Shot("11_building_states_p0", new CameraShot(layout.BaseCentreWorld(0) + new Vector3(6f, 0f, 0f), 34f));
        await Shot("12_building_states_p1", new CameraShot(layout.BaseCentreWorld(1) - new Vector3(6f, 0f, 0f), 34f));
        markers.QueueFree();

        // ---- dressing: the far edge band, the near edge band, behind a castle, the midline landmark.
        var playable = layout.Playable;
        var quarter0 = Mathf.Lerp(playable.Position.X, layout.MidX, 0.55f);
        var quarter1 = Mathf.Lerp(playable.End.X, layout.MidX, 0.55f);
        await Shot("13_far_edge_p0", new CameraShot(new Vector3(quarter0, 0f, playable.Position.Y - 2f), 30f));
        await Shot("14_far_edge_p1", new CameraShot(new Vector3(quarter1, 0f, playable.Position.Y - 2f), 30f));
        await Shot("15_near_edge_p0", new CameraShot(new Vector3(quarter0, 0f, playable.End.Y + 1f), 24f));
        await Shot("16_near_edge_p1", new CameraShot(new Vector3(quarter1, 0f, playable.End.Y + 1f), 24f));
        await Shot("17_midline_landmark", new CameraShot(new Vector3(layout.MidX, 0f, playable.Position.Y - 3f), 26f));
        await Shot("18_behind_castle_p0", new CameraShot(layout.CastleWorld(0) - new Vector3(5f, 0f, 0f), 32f));
        await Shot("19_behind_castle_p1", new CameraShot(layout.CastleWorld(1) + new Vector3(5f, 0f, 0f), 32f));

        GD.Print($"[shots] done: {ProjectSettings.GlobalizePath(dir)}");
        if (!main.Args.Has("stay")) main.Quit();
    }
}
