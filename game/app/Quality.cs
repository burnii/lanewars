using Godot;

namespace LaneWars.App;

/// <summary>One quality preset. Add a field here, set it in both presets, apply it in <see cref="Quality.Apply"/>.</summary>
public sealed record QualityPreset(
    string Name,
    Viewport.Msaa Msaa,
    Viewport.ScreenSpaceAAEnum ScreenSpaceAa,
    int ShadowMapSize,
    RenderingServer.ShadowQuality ShadowFilter,
    bool SoftShadows,
    bool Ssao,
    RenderingServer.EnvironmentSsaoQuality SsaoQuality,
    bool Glow,
    bool Outline,
    float DressingDensity,
    float RenderScale);

/// <summary>
/// Quality presets ("high" is the default, "low" for weak GPUs) and the code that applies
/// them to the renderer. Parts of the scene that care (Look, Battlefield) listen to
/// <see cref="Changed"/>.
/// </summary>
public sealed class Quality
{
    public static readonly QualityPreset High = new(
        Name: "high",
        Msaa: Viewport.Msaa.Msaa4X,
        ScreenSpaceAa: Viewport.ScreenSpaceAAEnum.Disabled,
        ShadowMapSize: 4096,
        ShadowFilter: RenderingServer.ShadowQuality.SoftHigh,
        SoftShadows: true,
        Ssao: true,
        SsaoQuality: RenderingServer.EnvironmentSsaoQuality.Medium,
        Glow: true,
        Outline: false,
        DressingDensity: 1.0f,
        RenderScale: 1.0f);

    public static readonly QualityPreset Low = new(
        Name: "low",
        Msaa: Viewport.Msaa.Disabled,
        ScreenSpaceAa: Viewport.ScreenSpaceAAEnum.Fxaa,
        ShadowMapSize: 2048,
        ShadowFilter: RenderingServer.ShadowQuality.SoftLow,
        SoftShadows: false,
        Ssao: false,
        SsaoQuality: RenderingServer.EnvironmentSsaoQuality.Low,
        Glow: false,
        Outline: false,
        DressingDensity: 0.45f,
        RenderScale: 1.0f);

    public QualityPreset Current { get; private set; } = High;

    public event System.Action<QualityPreset>? Changed;

    public static QualityPreset ByName(string name) => name.ToLowerInvariant() == "low" ? Low : High;

    public void Toggle(Viewport viewport) => Apply(Current == High ? Low : High, viewport);

    public void Apply(QualityPreset preset, Viewport viewport)
    {
        Current = preset;
        viewport.Msaa3D = preset.Msaa;
        viewport.ScreenSpaceAA = preset.ScreenSpaceAa;
        viewport.Scaling3DScale = preset.RenderScale;
        viewport.UseDebanding = true;
        RenderingServer.DirectionalShadowAtlasSetSize(preset.ShadowMapSize, true);
        RenderingServer.DirectionalSoftShadowFilterSetQuality(preset.ShadowFilter);
        RenderingServer.EnvironmentSetSsaoQuality(preset.SsaoQuality, true, 0.5f, 2, 50f, 300f);
        Changed?.Invoke(preset);
        GD.Print($"[quality] {preset.Name}");
    }
}
