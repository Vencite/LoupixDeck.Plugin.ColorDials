using LoupixDeck.PluginSdk;

namespace LoupixDeck.Plugin.ColorDials.Commands;

/// <summary>A button that runs one action.</summary>
internal sealed class ActionCommand(string name, string displayName, string icon, Action run, string? description = null)
    : IPluginCommand
{
    public CommandDescriptor Descriptor { get; } = new()
    {
        CommandName = "ColorDials." + name, DisplayName = displayName, Group = Groups.Name, Icon = icon,
        Description = description, HiddenFromMenu = true
    };

    public ButtonTargets SupportedTargets => ButtonTargets.All;

    public Task Execute(CommandContext ctx)
    {
        run();
        return Task.CompletedTask;
    }
}

/// <summary>Switches every dial to small steps and back.</summary>
internal sealed class FineCommand(Motion motion) : IDisplayCommand
{
    public CommandDescriptor Descriptor { get; } = new()
    {
        CommandName = "ColorDials.Fine", DisplayName = "Fine Adjust", Group = Groups.Name, Icon = "\U000F0349",
        Description = "Turns small steps on or off for all ColorDials dials."
    };

    public ButtonTargets SupportedTargets => ButtonTargets.All;
    public TimeSpan UpdateInterval => TimeSpan.FromSeconds(5);
    public string GetText(CommandContext ctx) => motion.Fine ? "Fine\nON" : "Fine\nOFF";

    public Task Execute(CommandContext ctx)
    {
        motion.Fine = !motion.Fine;
        ctx.Host.RequestButtonRefresh(Descriptor.CommandName);
        return Task.CompletedTask;
    }
}

/// <summary>The one group all commands are in, and its folders.</summary>
internal static class Groups
{
    public const string Name = "ColorDials";
    public const string Primaries = "Primaries";
    public const string Balance = "Color Balance";
    public const string Palettes = "Palettes";
    public const string Nodes = "Nodes and Stills";
    public const string CaptureOne = "Capture One";
}
