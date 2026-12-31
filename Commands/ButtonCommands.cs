using LoupixDeck.PluginSdk;

namespace LoupixDeck.Plugin.ColorDials.Commands;

/// <summary>A button that runs one action. <paramref name="picture"/> is one of our own icons, for the tile.</summary>
internal sealed class ActionCommand(string name, string displayName, string icon, Action run, string? description = null,
    string? picture = null, string? caption = null, string? color = null, string? back = null)
    : IPluginCommand
{
    public CommandDescriptor Descriptor { get; } = new()
    {
        CommandName = "ColorDials." + name, DisplayName = displayName, Group = Groups.Name, Icon = icon,
        Description = description, HiddenFromMenu = true, ButtonLayout = TileStyle.Layout(caption ?? displayName, icon, picture, color, back)
    };

    public ButtonTargets SupportedTargets => ButtonTargets.All;

    public Task Execute(CommandContext ctx)
    {
        run();
        return Task.CompletedTask;
    }
}

/// <summary>One of the twelve keys of the palette that is open in Resolve, named by Resolve itself.</summary>
internal sealed class ToolKeyCommand(int key, Func<int, string> label, Action<int> press) : IDisplayImageCommand, ILiveCommand
{
    private volatile string? _shown;

    public CommandDescriptor Descriptor { get; } = new()
    {
        CommandName = $"ColorDials.Key{key + 1}", DisplayName = $"Palette Button {key + 1}", Group = Groups.Name, Icon = "\U000F030C",
        Description = "Changes with the palette that is open in Resolve. In Power Windows it adds or tracks a window, for example.", HiddenFromMenu = true,
        ButtonLayout = new() { Mode = ButtonLayoutMode.None }
    };

    public ButtonTargets SupportedTargets => ButtonTargets.TouchButton | ButtonTargets.SimpleButton;
    public TimeSpan UpdateInterval => TimeSpan.FromSeconds(5);
    public bool IsStale() => _shown is { } shown && shown != Look();

    /// <summary>The name of the key, or a hint when no palette is open.</summary>
    private string Look() => Enumerable.Range(0, Resolve.ResolveApp.ToolKeys).Any(other => label(other).Length > 0) ? label(key) : KeyLook.NoPalette;

    public bool RenderImage(CommandContext ctx, IRenderCanvas canvas)
    {
        KeyLook.Draw(canvas, _shown = Look());
        return true;
    }

    public Task Execute(CommandContext ctx)
    {
        press(key);
        return Task.CompletedTask;
    }
}

/// <summary>Switches every dial to small steps and back.</summary>
internal sealed class FineCommand(Motion motion) : IDisplayCommand
{
    public CommandDescriptor Descriptor { get; } = new()
    {
        CommandName = "ColorDials.Fine", DisplayName = "Fine Adjust", Group = Groups.Name, Icon = "\U000F0349",
        Description = "Turns small steps on or off for all ColorDials dials.", ButtonLayout = TileStyle.Layout("Fine Adjust", "\U000F0349")
    };

    public ButtonTargets SupportedTargets => ButtonTargets.All;
    public TimeSpan UpdateInterval => TimeSpan.FromSeconds(5);
    public string GetText(CommandContext ctx) => motion.Fine ? "Fine On" : "Fine Off";

    public Task Execute(CommandContext ctx)
    {
        motion.Fine = !motion.Fine;
        ctx.Host.RequestButtonRefresh(Descriptor.CommandName);
        return Task.CompletedTask;
    }
}

/// <summary>The one group all commands are in, and its folder for each application.</summary>
internal static class Groups
{
    public const string Name = "ColorDials";
    public const string Resolve = "DaVinci Resolve";
    public const string CaptureOne = "Capture One";
}
