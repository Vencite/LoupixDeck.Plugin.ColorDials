using LoupixDeck.Plugin.ColorDials.Resolve;
using LoupixDeck.PluginSdk;

namespace LoupixDeck.Plugin.ColorDials.Commands;

/// <summary>
/// Draws what the whole grade of the clip does to a gray ramp, one line for each channel, as Resolve itself reports it.
/// A straight diagonal is no change, and a line above it is brighter.
/// </summary>
internal sealed class CurveTileCommand(EditSession session, Action open) : IDisplayImageCommand, ILiveCommand
{
    private volatile object? _shown;
    private uint[] _pixels = []; // Only the host's drawing thread uses it.

    public CommandDescriptor Descriptor { get; } = new()
    {
        CommandName = "ColorDials.ToneCurve", DisplayName = "Tone Curve", Group = Groups.Name, Icon = "\U000F0C50",
        Description = "Shows what the whole grade does from black to white: curves, wheels, contrast and LUTs. Press to open Curves.", HiddenFromMenu = true,
        ButtonLayout = new() { Mode = ButtonLayoutMode.None }
    };

    public ButtonTargets SupportedTargets => ButtonTargets.TouchButton;
    public TimeSpan UpdateInterval => TimeSpan.FromSeconds(5);
    public bool IsStale() => _shown is { } shown && shown != Look();

    public Task Execute(CommandContext ctx)
    {
        open();
        return Task.CompletedTask;
    }

    private object Look() => session.Grade ?? (object)"";

    /// <summary>The output from 0 to 1 for an input from 0 to 1.</summary>
    internal static double Output(double[] ramp, int channel, double input)
    {
        int last = ramp.Length / 3 - 1, step = Math.Min((int)(input * last), last - 1);
        double part = input * last - step, low = ramp[step * 3 + channel], high = ramp[(step + 1) * 3 + channel];
        return Math.Clamp(low + (high - low) * part, 0, 1);
    }

    /// <summary>Whether every step stays where it was, apart from rounding.</summary>
    internal static bool IsStraight(double[] ramp) =>
        Enumerable.Range(0, ramp.Length).All(index => Math.Abs(ramp[index] - index / 3 / (ramp.Length / 3 - 1.0)) < 0.004);

    public bool RenderImage(CommandContext ctx, IRenderCanvas canvas)
    {
        session.WatchGrade();
        var values = (_shown = Look()) as double[];
        int width = canvas.Width, height = canvas.Height;
        // The edge of a tile can be hidden by the frame around the key.
        int margin = height / 15, size = height * 2 / 3;
        if (_pixels.Length != size * size) _pixels = new uint[size * size];
        Span<double> level = stackalloc double[3], slope = stackalloc double[3];
        for (int column = 0; column < size; column++)
        {
            double input = column / (size - 1.0), step = 0.5 / (size - 1.0);
            for (int channel = 0; values is not null && channel < 3; channel++)
            {
                level[channel] = Output(values, channel, input) * (size - 1);
                double rise = Output(values, channel, Math.Min(1, input + step)) - Output(values, channel, Math.Max(0, input - step));
                slope[channel] = rise / (Math.Min(1, input + step) - Math.Max(0, input - step));
            }
            for (int row = 0; row < size; row++)
            {
                int up = size - 1 - row;
                bool grid = column % (size / 4) == 0 || up % (size / 4) == 0 || column == size - 1 || row == 0;
                uint back = up == column ? 95u : grid ? 48u : 22u, pixel = 0xFF;
                for (int channel = 0; channel < 3; channel++)
                {
                    double line = values is null ? 0
                        : Math.Clamp(1.6 - Math.Abs(up - level[channel]) / Math.Sqrt(1 + slope[channel] * slope[channel]), 0, 1);
                    pixel = pixel << 8 | (uint)(back + (245 - back) * line);
                }
                _pixels[row * size + column] = pixel;
            }
        }
        canvas.Clear(TileStyle.Back);
        canvas.DrawPixels(_pixels, size, size, (width - size) / 2, margin);
        canvas.DrawText(values is null ? "No clip" : IsStraight(values) ? "No change" : "Tone Curve", 0, margin + size, width, height / 5,
            values is null ? TileStyle.Dim : TileStyle.Icon, height / 7.5f);
        return true;
    }
}
