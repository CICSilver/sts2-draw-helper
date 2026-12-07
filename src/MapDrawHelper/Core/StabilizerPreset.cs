namespace MapDrawHelper.Core;

/// <summary>
/// Lazy-brush stabilizer radius presets (in NMapDrawings local pixels).
/// </summary>
public enum StabilizerPreset
{
    Off = 0,
    Light = 10,
    Medium = 20,
    Strong = 34
}

public static class StabilizerPresetExtensions
{
    public static readonly IReadOnlyList<StabilizerPreset> AllPresets =
    [
        StabilizerPreset.Off,
        StabilizerPreset.Light,
        StabilizerPreset.Medium,
        StabilizerPreset.Strong
    ];

    public static float GetRadius(this StabilizerPreset preset) => preset switch
    {
        StabilizerPreset.Off => 0f,
        StabilizerPreset.Light => 10f,
        StabilizerPreset.Medium => 20f,
        StabilizerPreset.Strong => 34f,
        _ => 20f
    };

    public static string GetLabel(this StabilizerPreset preset, bool isChinese) => (preset, isChinese) switch
    {
        (StabilizerPreset.Off, true) => "关",
        (StabilizerPreset.Light, true) => "轻",
        (StabilizerPreset.Medium, true) => "中",
        (StabilizerPreset.Strong, true) => "强",
        (StabilizerPreset.Off, false) => "Off",
        (StabilizerPreset.Light, false) => "Low",
        (StabilizerPreset.Medium, false) => "Mid",
        (StabilizerPreset.Strong, false) => "High",
        _ => isChinese ? "中" : "Mid"
    };

    /// <summary>
    /// Steps down one preset level, clamped at <see cref="StabilizerPreset.Off"/>.
    /// </summary>
    public static StabilizerPreset StepDown(this StabilizerPreset preset) => preset switch
    {
        StabilizerPreset.Strong => StabilizerPreset.Medium,
        StabilizerPreset.Medium => StabilizerPreset.Light,
        StabilizerPreset.Light => StabilizerPreset.Off,
        StabilizerPreset.Off => StabilizerPreset.Off,
        _ => StabilizerPreset.Medium
    };

    /// <summary>
    /// Steps up one preset level, clamped at <see cref="StabilizerPreset.Strong"/>.
    /// </summary>
    public static StabilizerPreset StepUp(this StabilizerPreset preset) => preset switch
    {
        StabilizerPreset.Off => StabilizerPreset.Light,
        StabilizerPreset.Light => StabilizerPreset.Medium,
        StabilizerPreset.Medium => StabilizerPreset.Strong,
        StabilizerPreset.Strong => StabilizerPreset.Strong,
        _ => StabilizerPreset.Medium
    };
}
