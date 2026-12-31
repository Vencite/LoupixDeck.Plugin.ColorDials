using System.Globalization;
using LoupixDeck.PluginSdk;

namespace LoupixDeck.Plugin.ColorDials.Commands;

/// <summary>How a wheel is drawn from its values.</summary>
/// <param name="Range">The color change from the center to the outer edge of the hue ring.</param>
/// <param name="Start">Where the brightness arc starts, in degrees clockwise from the top.</param>
/// <param name="Arc">The length of the arc in degrees for a brightness, or null to draw none.</param>
internal sealed record WheelShape(double Range, double Start, Func<double, double>? Arc);

/// <summary>
/// Draws a Resolve color wheel with its dot and brightness arc. Resolve does not report the dot, so its place is worked out from the
/// red, green and blue values, which the wheel lays out like a Rec.709 vectorscope.
/// </summary>
internal sealed class WheelTileCommand(string wheel, WheelShape shape, Func<string, string?> read, Action reset)
    : IDisplayImageCommand, ILiveCommand
{
    private const string Channels = "yrgb";
    private const double Ring = 0.42;
    private readonly string _field = wheel.ToLowerInvariant();
    private readonly string _name = wheel.Replace("Log", "");
    private volatile string? _shown;

    // Only the host's drawing thread uses these.
    private uint[] _pixels = [];
    private uint[] _face = [];

    public CommandDescriptor Descriptor { get; } = new()
    {
        CommandName = "ColorDials.WheelTile." + wheel, DisplayName = wheel.Replace("Log", "Log ") + " Wheel", Group = Groups.Name, Icon = "\U000F03D8",
        Description = "Shows the color and brightness of the wheel. Press to reset its color.", HiddenFromMenu = true,
        ButtonLayout = new() { Mode = ButtonLayoutMode.None }
    };

    public ButtonTargets SupportedTargets => ButtonTargets.TouchButton;
    public TimeSpan UpdateInterval => TimeSpan.FromSeconds(5);
    public bool IsStale() => _shown is { } shown && shown != Look();

    public Task Execute(CommandContext ctx)
    {
        reset();
        return Task.CompletedTask;
    }

    private string Look() => string.Join(' ', Channels.Select(channel => read($"{_field}_{channel}") ?? "-"));

    private static double[]? Colors(string values)
    {
        var numbers = new double[3];
        string[] parts = values.Split(' ');
        for (int index = 0; index < numbers.Length; index++)
            if (!double.TryParse(parts[index + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out numbers[index])) return null;
        return numbers;
    }

    private static double Luma(double[] color) => 0.2126 * color[0] + 0.7152 * color[1] + 0.0722 * color[2];

    /// <summary>The length of the brightness arc in degrees. Resolve takes it from the colors, not from the Y value.</summary>
    internal static double? Arc(string values, WheelShape shape) =>
        Colors(values) is { } color && shape.Arc is { } arc ? Math.Clamp(arc(Luma(color)), 0, 360) : null;

    /// <summary>The dot across and up, where 1 is the outer edge of the hue ring, or null while a value is unknown.</summary>
    internal static (double X, double Y)? Dot(string values, double range)
    {
        if (Colors(values) is not { } numbers) return null;
        var (red, blue, luma) = (numbers[0], numbers[2], Luma(numbers));
        double x = (blue - luma) / 1.8556 / range, y = (red - luma) / 1.5748 / range;
        double far = Math.Max(1, Math.Sqrt(x * x + y * y) / 0.95);
        return (x / far, y / far);
    }

    public bool RenderImage(CommandContext ctx, IRenderCanvas canvas)
    {
        string values = _shown = Look();
        int width = canvas.Width, height = canvas.Height, caption = height / 5;
        // The edge of a tile can be hidden by the frame around the key.
        int margin = height / 18, size = Math.Min(width, height - caption) - 2 * margin + height / 45;
        if (_face.Length != size * size)
        {
            _face = Face(size);
            _pixels = new uint[size * size];
        }
        _face.CopyTo(_pixels, 0);
        var dot = Dot(values, shape.Range);
        if (Arc(values, shape) is { } arc) DrawArc(_pixels, size, shape.Start, arc);
        if (dot is { } place)
        {
            double middle = (size - 1) / 2.0, reach = size * Ring;
            Disc(_pixels, size, middle + place.X * reach, middle - place.Y * reach, size * 0.07, 0xFF101014);
            Disc(_pixels, size, middle + place.X * reach, middle - place.Y * reach, size * 0.048, 0xFFFFFFFF);
        }
        canvas.Clear(TileStyle.Back);
        canvas.DrawPixels(_pixels, size, size, (width - size) / 2, margin);
        canvas.DrawText(dot is null ? _name : $"{_name} {values[..values.IndexOf(' ')]}", 0, margin + size - height / 90, width, caption,
            dot is null ? TileStyle.Dim : TileStyle.Icon, height / 7.5f);
        return true;
    }

    /// <summary>The hue ring on a black disc, a faint tint inside it, and the crosshair.</summary>
    private static uint[] Face(int size)
    {
        var pixels = new uint[size * size];
        double middle = (size - 1) / 2.0, outer = size * Ring, inner = size * 0.385;
        for (int row = 0; row < size; row++)
            for (int column = 0; column < size; column++)
            {
                double x = column - middle, y = middle - row, distance = Math.Sqrt(x * x + y * y);
                double ring = Cover(outer - distance) * Cover(distance - inner), disc = Cover(outer - distance);
                double cross = Math.Min(Math.Abs(x), Math.Abs(y)) < 0.6 ? 0.22 : 0;
                double strength = ring + (1 - ring) * 0.28 * Math.Min(1, distance / inner);
                var (red, green, blue) = Hue(x, y);
                uint Channel(double hue) =>
                    (uint)Math.Clamp(255 * (ring * hue + (1 - ring) * (0.13 + strength * (hue - 0.13) + cross * 0.8)), 0, 255);
                uint face = 0xFF000000 | Channel(red) << 16 | Channel(green) << 8 | Channel(blue);
                uint back = Mix(0xFF2A2A32, 0xFF0E0E11, Cover(size * 0.5 - 0.5 - distance));
                pixels[row * size + column] = Mix(back, face, disc);
            }
        return pixels;
    }

    /// <summary>The most vivid color in a direction of the wheel.</summary>
    private static (double Red, double Green, double Blue) Hue(double x, double y)
    {
        double red = 1.5748 * y, blue = 1.8556 * x, green = -(0.2126 * red + 0.0722 * blue) / 0.7152;
        double low = Math.Min(red, Math.Min(green, blue)), span = Math.Max(red, Math.Max(green, blue)) - low;
        return span < 1e-9 ? (0.5, 0.5, 0.5) : ((red - low) / span, (green - low) / span, (blue - low) / span);
    }

    /// <summary>Puts <paramref name="top"/> over an opaque color.</summary>
    private static uint Mix(uint under, uint top, double cover)
    {
        uint mixed = 0xFF000000;
        for (int shift = 0; shift <= 16; shift += 8)
            mixed |= (uint)((under >> shift & 0xFF) * (1 - cover) + (top >> shift & 0xFF) * cover) << shift;
        return mixed;
    }

    private static double Cover(double inside) => Math.Clamp(inside + 0.5, 0, 1);

    /// <summary>The arc around the hue ring. It fades in over its first half turn, as in Resolve.</summary>
    private static void DrawArc(uint[] pixels, int size, double start, double length)
    {
        double middle = (size - 1) / 2.0, outer = size * 0.495, inner = size * 0.45;
        for (int row = 0; row < size; row++)
            for (int column = 0; column < size; column++)
            {
                double x = column - middle, y = middle - row, distance = Math.Sqrt(x * x + y * y);
                double cover = Cover(outer - distance) * Cover(distance - inner);
                if (cover <= 0) continue;
                double along = (Math.Atan2(x, y) * 180 / Math.PI - start + 720) % 360;
                if (along > length) continue;
                uint light = (uint)(24 + 200 * Math.Min(1, along / 180));
                ref uint pixel = ref pixels[row * size + column];
                pixel = Mix(pixel, 0xFF000000 | light << 16 | light << 8 | light, cover);
            }
    }

    private static void Disc(uint[] pixels, int size, double centerX, double centerY, double radius, uint color)
    {
        for (int row = Math.Max(0, (int)(centerY - radius - 1)); row <= Math.Min(size - 1, (int)(centerY + radius + 2)); row++)
            for (int column = Math.Max(0, (int)(centerX - radius - 1)); column <= Math.Min(size - 1, (int)(centerX + radius + 2)); column++)
            {
                double cover = Cover(radius - Math.Sqrt(Math.Pow(column - centerX, 2) + Math.Pow(row - centerY, 2)));
                if (cover <= 0) continue;
                ref uint pixel = ref pixels[row * size + column];
                pixel = Mix(pixel, color, cover);
            }
    }
}
