using LoupixDeck.PluginSdk;

namespace LoupixDeck.Plugin.ColorDials.Commands;

/// <summary>
/// Draws the side strip for ColorDials dials: an icon that follows what the dial controls now, a name that fits, and
/// a ring with the value. A tap switches the palette dials between knobs 1 to 6 and 7 to 12.
/// </summary>
internal sealed class DialStrips(IReadOnlyDictionary<string, DialCommand> dials, Action toggleDials) : ISideStripProvider
{
    private readonly Lock _sync = new();
    private readonly List<Session> _sessions = [];

    public string Id => "colordials.dials";
    public string Title => "ColorDials";

    public ISideStripSession CreateSession(SideStripContext context)
    {
        var session = new Session(this, context);
        lock (_sync) _sessions.Add(session);
        return session;
    }

    /// <summary>Redraws the strips on which something changed.</summary>
    public void Refresh()
    {
        Session[] sessions;
        lock (_sync) sessions = [.. _sessions];
        foreach (var session in sessions) session.Refresh();
    }

    /// <summary>What one dial shows. <paramref name="Level"/> is from 0 to 1.</summary>
    internal sealed record Segment(string Name, string Value, double? Level, DialLook Look);

    internal Segment SegmentOf(SideStripRotary rotary, int place)
    {
        string name = rotary.RightCommand.Split('(')[0].Trim();
        if (!dials.TryGetValue(name, out var command))
            return new(rotary.Label, rotary.GetValue()?.Text ?? "", rotary.GetValue()?.Normalized, new("knob", TileStyle.Dim));
        var dial = command.Dial;
        bool changes = dial.Id.StartsWith("Native", StringComparison.Ordinal);
        // A palette dial without a function stays empty.
        if (changes && dial.Name == "-") return new("", "", null, new("", TileStyle.Dim));
        var value = dial.Value;
        // The host fills in the full name as the label. Only another label is a choice of the user.
        string own = rotary.Label.Trim();
        return new(changes ? dial.Name : own.Length > 0 && own != command.Descriptor.DisplayName ? own : Short(dial.Name), value?.Text ?? "", value?.Normalized,
            DialLook.Of(changes ? dial.Name : dial.Id, place));
    }

    /// <summary>A name that fits beside a dial.</summary>
    internal static string Short(string name) => name.Replace(" Bal ", " ").Replace("Log ", "").Replace("Position ", "Pos ")
        .Replace("Color Boost", "Boost").Replace("Jump ", "").Replace("Frame Jog", "Jog").Replace("Crop Left", "Crop L")
        .Replace("Crop Right", "Crop R").Replace("Crop Top", "Crop T").Replace("Crop Bottom", "Crop B")
        .Replace("Sharpen ", "").Replace("Noise Luminance", "NR Lum").Replace("Noise Detail", "NR Detail").Replace("Noise Color", "NR Color")
        .Replace("Single Pixel", "1 Pixel").Replace("Lightness", "L").Replace("Highlight ", "High ")
        .Replace("Layer Opacity", "Opacity");

    internal static void Draw(IRenderCanvas canvas, Segment segment, int top, int width, int height)
    {
        if (segment.Look.Icon.Length == 0) return;
        int middle = width / 2, center = top + height * 31 / 90, icon = height * 24 / 90, ring = height * 46 / 90;
        if (TileStyle.Picture(segment.Look.Icon) is { } picture)
            canvas.DrawImage(picture, middle - icon / 2, center - icon / 2, icon, icon, 255, segment.Look.Color);
        if (segment.Level is { } level)
        {
            canvas.DrawArc(middle - ring / 2, center - ring / 2, ring, ring, 135, 270, height * 4 / 90, new(50, 50, 56));
            canvas.DrawArc(middle - ring / 2, center - ring / 2, ring, ring, 135, (float)(270 * Math.Clamp(level, 0, 1)), height * 4 / 90, segment.Look.Ring ?? segment.Look.Color);
        }
        // The frame of the device covers a few pixels at the edge, so names stay well inside.
        int inside = width * 45 / 60;
        float normal = height * 11.5f / 90;
        string[] words = segment.Name.Split(' ', 2);
        if (segment.Value.Length == 0 && words.Length == 2 && canvas.MeasureText(segment.Name, normal) > inside)
        {
            Text(words[0], 55, TileStyle.Text);
            Text(words[1], 68, TileStyle.Text);
            return;
        }
        Text(segment.Name, 57, TileStyle.Text);
        Text(segment.Value, 71, TileStyle.Icon);

        void Text(string text, int y, PluginColor color)
        {
            if (text.Length == 0) return;
            float size = Math.Min(normal, normal * inside / Math.Max(1, canvas.MeasureText(text, normal)));
            canvas.DrawText(text, 0, top + height * y / 90, width, height * 16 / 90, color, size);
        }
    }

    private sealed class Session(DialStrips owner, SideStripContext context) : ISideStripSession
    {
        private Segment[] _shown = [];

        public event EventHandler? StripChanged;

        private Segment[] Segments() =>
            [.. context.Rotaries.Select(rotary => owner.SegmentOf(rotary, rotary.Index + (context.Side == StripSide.Right ? context.Rotaries.Count : 0)))];

        public void Refresh()
        {
            if (!Segments().SequenceEqual(Volatile.Read(ref _shown))) StripChanged?.Invoke(this, EventArgs.Empty);
        }

        public bool RenderStrip(IRenderCanvas canvas)
        {
            var segments = Segments();
            Volatile.Write(ref _shown, segments);
            for (int index = 0; index < segments.Length; index++)
                Draw(canvas, segments[index], index * canvas.Height / segments.Length, canvas.Width, canvas.Height / segments.Length);
            return true;
        }

        public void OnStripTapped(int x, int y)
        {
            if (context.Rotaries.Any(rotary => rotary.RightCommand.StartsWith("ColorDials.Native", StringComparison.Ordinal))) owner.ToggleDials();
        }

        public void OnStripSwiped(StripSwipeDirection direction)
        {
            if (direction == StripSwipeDirection.Up) context.RequestNextPage();
            else context.RequestPreviousPage();
        }

        public void Dispose()
        {
            lock (owner._sync) owner._sessions.Remove(this);
        }
    }

    private void ToggleDials() => toggleDials();
}
