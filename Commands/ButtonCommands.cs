using LoupixDeck.PluginSdk;

namespace LoupixDeck.Plugin.ColorDials.Commands;

/// <summary>A button that runs one action.</summary>
internal sealed class ActionCommand(string name, string displayName, string group, string icon, Action run, string? description = null)
    : IPluginCommand
{
    public CommandDescriptor Descriptor { get; } = new()
    {
        CommandName = "ColorDials." + name, DisplayName = displayName, Group = group, Icon = icon, Description = description
    };

    public ButtonTargets SupportedTargets => ButtonTargets.All;

    public Task Execute(CommandContext ctx)
    {
        run();
        return Task.CompletedTask;
    }
}

/// <summary>Shows the current dial bank and moves to the next one.</summary>
internal sealed class NextBankCommand(DialBanks banks) : IDisplayCommand, ILiveCommand
{
    private volatile string? _shown;

    public CommandDescriptor Descriptor { get; } = new()
    {
        CommandName = "ColorDials.NextBank", DisplayName = "Next Bank", Group = Groups.Banks, Icon = "\U000F0142",
        Description = "Shows the current dial bank. Press for the next one."
    };

    public ButtonTargets SupportedTargets => ButtonTargets.All;
    public TimeSpan UpdateInterval => TimeSpan.FromSeconds(5);
    public string GetText(CommandContext ctx) => _shown = banks.Current.Name;
    public bool IsStale() => _shown is { } shown && shown != banks.Current.Name;

    public Task Execute(CommandContext ctx)
    {
        banks.Move(1);
        return Task.CompletedTask;
    }
}

/// <summary>Switches every dial to small steps and back.</summary>
internal sealed class FineCommand(Motion motion) : IDisplayCommand
{
    public CommandDescriptor Descriptor { get; } = new()
    {
        CommandName = "ColorDials.Fine", DisplayName = "Fine Adjust", Group = Groups.Banks, Icon = "\U000F0349",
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

/// <summary>A dial that sends a key for each step, and another when pressed.</summary>
internal sealed class KeyDialCommand(string name, string displayName, string icon, string left, string right, string press,
    Action<string> send) : IAdjustmentCommand
{
    private const int MaxKeysPerTurn = 10;

    public CommandDescriptor Descriptor { get; } = new()
    {
        CommandName = "ColorDials." + name, DisplayName = displayName, Group = Groups.Edit, Icon = icon,
        Description = $"Turn for {left} / {right}, press for {press}."
    };

    public ButtonTargets SupportedTargets => ButtonTargets.RotaryEncoder;
    public Task Execute(CommandContext ctx) => ApplyReset(ctx);

    public Task ApplyReset(CommandContext ctx)
    {
        send(press);
        return Task.CompletedTask;
    }

    public Task ApplyAdjustment(CommandContext ctx, int ticks)
    {
        for (int step = Math.Min(Math.Abs(ticks), MaxKeysPerTurn); step > 0; step--) send(ticks < 0 ? left : right);
        return Task.CompletedTask;
    }
}

internal static class Groups
{
    public const string Color = "ColorDials - Color";
    public const string Tools = "ColorDials - Resolve Tools";
    public const string Edit = "ColorDials - Edit";
    public const string Banks = "ColorDials - Banks";
    public const string CaptureOne = "ColorDials - Capture One";
}
