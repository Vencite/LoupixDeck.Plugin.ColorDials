using LoupixDeck.PluginSdk;

namespace LoupixDeck.Plugin.ColorDials.Commands;

/// <summary>The icon and color of a dial on the side strip.</summary>
/// <param name="Ring">The color of the value ring, where it is not the color of the icon.</param>
internal sealed record DialLook(string Icon, PluginColor Color, PluginColor? Ring = null)
{
    private const string CaptureOne = "CaptureOne.";

    private static readonly PluginColor Violet = new(176, 140, 255), Teal = new(60, 207, 192), Yellow = new(255, 210, 74), Gray = new(200, 200, 208),
        Orange = new(255, 156, 60), Pink = new(255, 120, 180), Red = new(255, 100, 88), Green = new(126, 217, 87), Blue = new(90, 174, 240);

    private static readonly PluginColor[] ByPlace = [Violet, Teal, Yellow, Orange, Pink, Blue];

    /// <summary>
    /// By words in the id of a dial, or in the name Resolve gives a palette dial. The first match counts. A word in
    /// spaces must be a whole word.
    /// </summary>
    private static readonly (string Words, string Icon, PluginColor Color)[] Looks =
    [
        ("BalanceX", "arrow-left-right", Gray), ("BalanceY", "arrow-up-down", Gray),
        ("OffsetRed| R |Red", "circle", Red), ("OffsetGreen| G |Green", "circle", Green), ("OffsetBlue| B |Blue", "circle", Blue),
        ("Yellow", "circle", Yellow), ("Cyan", "circle", Teal), ("Magenta", "circle", Pink),
        ("LumMix|Lum Mix", "brightness-6", Orange), ("Low Range", "circle-slice-2", Violet), ("High Range", "circle-slice-6", Yellow),
        ("Soft|Blur|Radius|Rad", "blur", Teal), ("White", "white-balance-sunny", Yellow), ("Black", "weather-night", Blue),
        ("Clip", "arrow-collapse-up", Orange),
        ("Highlight", "white-balance-sunny", Yellow), ("Shadow", "weather-night", Blue), ("Midtone|Mid Detail|Clarity|Structure", "image-filter-hdr", Teal),
        ("Lift", "circle-slice-2", Violet), ("Gamma", "circle-slice-4", Teal), ("Gain", "circle-slice-6", Yellow), ("Offset|Master", "circle-slice-8", Gray),
        ("Contrast", "contrast-circle", Orange), ("Pivot", "format-vertical-align-center", Pink), ("Boost", "creation", Violet),
        ("Sat|SAT", "palette-outline", Pink), ("Hue", "invert-colors", Pink), ("Temp|Kelvin", "thermometer", Orange), ("Tint", "water-outline", Green),
        ("Exposure|Bright|Lum|LUM", "brightness-6", Orange),
        ("Zoom", "magnify-plus-outline", Yellow), ("CropLeft", "arrow-collapse-left", Red), ("CropRight", "arrow-collapse-right", Blue),
        ("CropTop", "arrow-collapse-up", Green), ("CropBottom", "arrow-collapse-down", Violet),
        ("PositionX|Pan", "arrow-left-right", Red), ("PositionY|Tilt", "arrow-up-down", Green), ("Rotat", "rotate-right", Blue),
        ("Width|Aspect|Ratio", "arrow-expand-horizontal", Orange), ("Height", "arrow-expand-vertical", Violet), ("Size", "resize", Yellow),
        ("Pitch", "axis-x-rotate-clockwise", Red), ("Yaw", "axis-y-rotate-clockwise", Green), ("Opacity", "circle-opacity", Violet),
        ("Cuts", "content-cut", Orange), ("Markers", "bookmark-outline", Pink), ("Jog", "filmstrip", Teal),
        ("Grain|Noise", "grain", Gray), ("Sharp|Halo", "triangle-outline", Gray)
    ];

    /// <param name="words">The id of the dial, or the name Resolve gave it.</param>
    /// <param name="place">The place on the deck, for the color of a dial nobody knows.</param>
    public static DialLook Of(string words, int place)
    {
        if (words.StartsWith(CaptureOne, StringComparison.Ordinal)) return CaptureOneLook.Of(words[CaptureOne.Length..]);
        var color = ByPlace[place % ByPlace.Length];
        var (_, icon, known) = Looks.FirstOrDefault(look => look.Words.Split('|').Any(word => $" {words} ".Contains(word, StringComparison.Ordinal)));
        if (icon is null) return new("knob", color);
        // Both axes of a wheel have the color of the wheel.
        if (words.Contains("Balance")) known = words.Contains("Lift") || words.Contains("Shadow") ? Violet : words.Contains("Gamma") || words.Contains("Midtone") ? Teal : Yellow;
        return new(icon, known);
    }
}
