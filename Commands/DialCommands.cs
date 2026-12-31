using LoupixDeck.PluginSdk;

namespace LoupixDeck.Plugin.ColorDials.Commands;

/// <summary>A command whose dial must be redrawn when its value changes.</summary>
internal interface ILiveCommand : IPluginCommand
{
    /// <summary>True when what the host last drew is out of date.</summary>
    bool IsStale();
}

/// <summary>Turns one dial, or the dial that sits in a slot of the current bank. Press to reset.</summary>
internal sealed class DialCommand : IAdjustmentCommand, ILiveCommand
{
    private readonly Func<IDial> _dial;
    private readonly bool _showsName;
    private volatile Shown? _shown;

    private sealed record Shown(AdjustmentValue? Value, string? Text);

    public DialCommand(IDial dial, string icon)
    {
        _dial = () => dial;
        Descriptor = new()
        {
            CommandName = "ColorDials." + dial.Id, DisplayName = dial.Name, Group = Groups.Name, Icon = icon,
            Description = "Turn to adjust, press to reset.", HiddenFromMenu = true
        };
    }

    /// <summary><paramref name="showsName"/> is for dials whose name changes, so the fixed label cannot carry it.</summary>
    public DialCommand(string name, string displayName, string icon, string description, Func<IDial> dial)
    {
        _dial = dial;
        _showsName = true;
        Descriptor = new()
        {
            CommandName = name, DisplayName = displayName, Group = Groups.Name, Icon = icon, Description = description,
            HiddenFromMenu = true
        };
    }

    public CommandDescriptor Descriptor { get; }
    public ButtonTargets SupportedTargets => ButtonTargets.RotaryEncoder;

    public Task Execute(CommandContext ctx) => ApplyReset(ctx);

    public Task ApplyAdjustment(CommandContext ctx, int ticks)
    {
        if (ticks != 0) _dial().Turn(ticks);
        return Task.CompletedTask;
    }

    public Task ApplyReset(CommandContext ctx)
    {
        _dial().Reset();
        return Task.CompletedTask;
    }

    public AdjustmentValue? GetValue(CommandContext ctx) => (_shown = Look()).Value;

    public string? GetValueText(CommandContext ctx) => (_shown = Look()).Text;

    public bool IsStale() => _shown is { } shown && shown != Look();

    private Shown Look()
    {
        var dial = _dial();
        var value = dial.Value;
        if (!_showsName) return new(value, value?.Text);
        // Without a value only the name is reported, so the host draws no empty bar or arc.
        return value is { } known ? new(known with { Text = $"{dial.Name} {known.Text}" }, null) : new(null, dial.Name);
    }
}
