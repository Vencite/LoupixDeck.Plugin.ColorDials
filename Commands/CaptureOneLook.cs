using LoupixDeck.PluginSdk;

namespace LoupixDeck.Plugin.ColorDials.Commands;

/// <summary>
/// The look of the Capture One controls, after its interface: neutral dark gray, light gray icons and one orange
/// accent. Only the controls that are about a color have a color of their own.
/// </summary>
internal static class CaptureOneLook
{
    public const string Back = "#2D2D2D", LightHex = "#D2D2D2", AccentHex = "#FD8A2D";
    private static readonly PluginColor Light = new(210, 210, 210), Accent = new(253, 138, 45), Warm = new(255, 200, 80), Green = new(120, 210, 120),
        Pink = new(255, 125, 170), Blue = new(110, 165, 255);

    private static readonly Dictionary<string, (string Icon, PluginColor Color)> Looks = new()
    {
        ["Exposure"] = ("histogram", Light), ["Contrast"] = ("contrast-circle", Light), ["Brightness"] = ("brightness-6", Light),
        ["Saturation"] = ("color-circles", Pink), ["Kelvin"] = ("thermometer", Warm), ["Tint"] = ("water-outline", Green),
        ["Highlight"] = ("tone-highlight", Light), ["Shadow"] = ("tone-shadow", Light), ["White"] = ("tone-white", Light), ["Black"] = ("tone-black", Light),
        ["Clarity"] = ("image-filter-hdr", Light), ["Structure"] = ("texture", Light), ["Vignette"] = ("vignette", Light),
        ["SharpenAmount"] = ("triangle-outline", Light), ["SharpenRadius"] = ("radius-outline", Light), ["SharpenThreshold"] = ("stairs", Light),
        ["SharpenHalo"] = ("circle-double", Light), ["NoiseLuminance"] = ("blur", Light), ["NoiseDetail"] = ("blur-linear", Light),
        ["NoiseColor"] = ("color-circles", Light), ["NoiseSinglePixel"] = ("single-pixel", Light), ["GrainImpact"] = ("grain", Light),
        ["GrainSize"] = ("dots-hexagon", Light), ["LayerOpacity"] = ("layers-outline", Light), ["Zoom"] = ("magnify-plus-outline", Light)
    };

    /// <summary>The icon of an adjustment, by its id. The ring with the value is always orange.</summary>
    public static DialLook Of(string id)
    {
        if (Looks.TryGetValue(id, out var look)) return new(look.Icon, look.Color, Accent);
        var color = id.StartsWith("Shadow", StringComparison.Ordinal) ? Blue : id.StartsWith("Midtone", StringComparison.Ordinal) ? Green
            : id.StartsWith("Highlight", StringComparison.Ordinal) ? Warm : Light;
        return new(id.EndsWith('X') ? "arrow-left-right" : id.EndsWith('Y') ? "arrow-up-down" : id.EndsWith("Lightness", StringComparison.Ordinal) ? "brightness-6" : "knob",
            color, Accent);
    }
}
