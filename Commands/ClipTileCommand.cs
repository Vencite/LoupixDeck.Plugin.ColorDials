using LoupixDeck.Plugin.ColorDials.Resolve;
using LoupixDeck.PluginSdk;

namespace LoupixDeck.Plugin.ColorDials.Commands;

/// <summary>Shows which clip the Edit dials change, or why they cannot.</summary>
internal sealed class ClipTileCommand(EditSession session) : IDisplayImageCommand, ILiveCommand
{
    private static readonly PluginColor Good = new(102, 187, 106), Warning = new(255, 138, 101), Off = new(130, 130, 130);
    private volatile string? _shown;

    public CommandDescriptor Descriptor { get; } = new()
    {
        CommandName = "ColorDials.Edit.Clip", DisplayName = "Clip Info", Group = Groups.Name, Icon = "\U000F0FCE",
        Description = "Shows the clip that the Edit dials change, and why they cannot when its track is locked.", HiddenFromMenu = true,
        ButtonLayout = new() { Mode = ButtonLayoutMode.None }
    };

    public ButtonTargets SupportedTargets => ButtonTargets.TouchButton;
    public TimeSpan UpdateInterval => TimeSpan.FromSeconds(5);
    public bool IsStale() => _shown is { } shown && shown != Look();
    public Task Execute(CommandContext ctx) => Task.CompletedTask;

    private string Look() => $"{session.ReadText("state")}\n{session.ReadText("track")}\n{session.ReadText("clip")}";

    /// <summary>The line under the name of the clip.</summary>
    internal static string Status(string state, string track) => state switch
    {
        "ok" => track,
        "locked" => track + " locked",
        "many" => "Select one clip",
        "none" => "No clip",
        "page" => track.Length > 0 ? track + ", not on Edit" : "Not on Edit",
        _ => "Not connected"
    };

    public bool RenderImage(CommandContext ctx, IRenderCanvas canvas)
    {
        string look = _shown = Look();
        string[] parts = look.Split('\n', 3);
        var color = parts[0] switch { "ok" => Good, "locked" or "many" => Warning, _ => Off };
        int width = canvas.Width, height = canvas.Height, margin = height / 15, inside = width - 2 * margin;
        canvas.Clear(TileStyle.Back);
        int icon = height / 4;
        canvas.DrawSymbol(parts[0] == "locked" ? "lock" : "filmstrip", (width - icon) / 2, height / 9, icon, icon, color);
        float size = height / 7.5f;
        canvas.DrawText(Fit(canvas, parts[2], inside, size), margin, height * 3 / 8, inside, height / 4, TileStyle.Icon, size);
        string status = Status(parts[0], parts[1]);
        float small = height / 8f;
        small = Math.Min(small, small * inside / Math.Max(1, canvas.MeasureText(status, small)) * 0.98f);
        canvas.DrawText(status, margin, height * 5 / 8, inside, height / 4, color, small);
        return true;
    }

    /// <summary>Shortens a long name in the middle, because the end often tells takes apart.</summary>
    private static string Fit(IRenderCanvas canvas, string name, int width, float size)
    {
        if (canvas.MeasureText(name, size) <= width) return name;
        for (int keep = name.Length - 1; keep > 2; keep--)
        {
            string shorter = $"{name[..(keep - keep / 2)]}…{name[^(keep / 2)..]}";
            if (canvas.MeasureText(shorter, size) <= width) return shorter;
        }
        return "";
    }
}
