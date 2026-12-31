using LoupixDeck.PluginSdk;

namespace LoupixDeck.Plugin.ColorDials.Commands;

/// <summary>The look of every ColorDials tile: a large icon on a blue-gray tile. The color of the icon tells what kind of action it is.</summary>
internal static class TileStyle
{
    public static readonly PluginColor Back = new(42, 42, 50), Icon = new(240, 240, 242), Text = new(178, 178, 184), Dim = new(120, 120, 128);
    private const string BackHex = "#2A2A32", TextHex = "#B2B2B8";
    private static readonly PluginColor Node = new(140, 200, 75), Remove = new(240, 90, 70);
    /// <summary>In pixels on a key of 90.</summary>
    private const int IconSize = 34, IconMiddle = 32, CaptionMiddle = 70, CaptionHeight = 32, TextSize = 12, TextWidth = 74;

    private static readonly Dictionary<string, byte[]> Pictures = Load();

    /// <summary>The picture for a name or a glyph. The host would stretch a glyph to a square.</summary>
    public static byte[]? Picture(string icon) =>
        Pictures.GetValueOrDefault(icon) ?? (icon.Length == 2 && char.IsSurrogatePair(icon, 0)
            ? Pictures.GetValueOrDefault(char.ConvertToUtf32(icon, 0).ToString("X")) : null);

    /// <summary>Whether <paramref name="icon"/> has a picture.</summary>
    public static bool IsPicture(string icon) => Pictures.ContainsKey(icon);

    /// <summary>
    /// What the host puts on a key when the command is assigned. The parts are normal layers the user can change.
    /// </summary>
    /// <param name="icon">The glyph to show when there is no picture.</param>
    /// <param name="picture">One of our own pictures.</param>
    public static ButtonLayoutDescriptor Layout(string caption, string icon, string? picture = null, string? color = null, string? back = null) => new()
    {
        Mode = ButtonLayoutMode.Custom, BackgroundColor = back ?? BackHex,
        Layers =
        [
            new()
            {
                Kind = ButtonLayerKind.Symbol, Name = "Icon", Glyph = icon, ImageData = Picture(picture ?? icon), KeepOriginalColors = false,
                IconScale = IconSize / 90.0, OffsetY = IconMiddle - 45, Color = color ?? Hex(ColorOf(picture ?? icon))
            },
            new()
            {
                Kind = ButtonLayerKind.Text, Name = "Caption", Text = caption, TextSize = caption.Length > 12 ? 10 : caption.Length > 10 ? 11 : TextSize, OffsetY = CaptionMiddle - 45 - 3,
                BoxWidth = TextWidth + 6, BoxHeight = CaptionHeight, Color = TextHex
            }
        ]
    };

    /// <summary>Draws the same tile for a key whose content changes.</summary>
    public static void Draw(IRenderCanvas canvas, string icon, string caption)
    {
        int width = canvas.Width, height = canvas.Height, size = height * IconSize / 90, x = (width - size) / 2, y = height * IconMiddle / 90 - size / 2;
        canvas.Clear(Back);
        if (Picture(icon) is { } picture) canvas.DrawImage(picture, x, y, size, size, 255, ColorOf(icon));
        int inside = width * TextWidth / 90;
        float text = height * TextSize / 90f;
        text = Math.Min(text, text * inside / Math.Max(1, canvas.MeasureText(caption, text)) * 0.98f);
        canvas.DrawText(caption, (width - inside) / 2, height * (CaptionMiddle - CaptionHeight / 2) / 90, inside, height * CaptionHeight / 90, Text, text);
    }

    /// <summary>Green for nodes, like their connectors in Resolve, red for what deletes or resets, and white for the rest.</summary>
    /// <param name="icon">The name of a picture or icon, or the glyph.</param>
    internal static PluginColor ColorOf(string icon) => icon switch
    {
        "restore" or "\U000F099B" or "\U000F0450" or "trash-can-outline" => Remove,
        "power" or "\U000F0425" or "eye-off-outline" or "\U000F06D1" => Node,
        _ => icon.StartsWith("node", StringComparison.Ordinal) ? Node : Icon
    };

    private static string Hex(PluginColor color) => $"#{color.R:X2}{color.G:X2}{color.B:X2}";

    private static Dictionary<string, byte[]> Load()
    {
        var assembly = typeof(TileStyle).Assembly;
        var pictures = new Dictionary<string, byte[]>();
        foreach (string name in assembly.GetManifestResourceNames().Where(name => name.StartsWith("icons/", StringComparison.Ordinal)))
        {
            using var stream = assembly.GetManifestResourceStream(name)!;
            using var buffer = new MemoryStream();
            stream.CopyTo(buffer);
            pictures[name["icons/".Length..]] = buffer.ToArray();
        }
        return pictures;
    }
}
