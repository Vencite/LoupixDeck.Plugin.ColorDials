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

    /// <summary>The icon of a dial, by a word in its id. The first match counts.</summary>
    private static readonly (string Word, string Icon)[] Icons =
    [
        ("CaptureOne.Highlight", "\U000F0599"), ("CaptureOne.Shadow", "\U000F0594"), ("Clarity", "\U000F0EC9"), ("Structure", "\U000F050C"),
        ("Sharpen", "\U000F0538"), ("Noise", "\U000F00B5"), ("Layer", "\U000F09FE"), ("Vignette", "\U000F0556"),
        ("Balance", "\U000F0E73"), ("Lift", "\U000F1396"), ("Gamma", "\U000F1396"), ("Gain", "\U000F1396"), ("Offset", "\U000F1396"),
        ("Contrast", "\U000F0197"), ("Saturation", "\U000F0E0C"), ("Hue", "\U000F0E0C"), ("Boost", "\U000F0E0C"), ("Temp", "\U000F050F"),
        ("Kelvin", "\U000F050F"), ("Tint", "\U000F0E0A"), ("Exposure", "\U000F00DF"), ("Bright", "\U000F00DF"), ("Highlight", "\U000F0599"),
        ("Zoom", "\U000F0349"), ("PositionX", "\U000F084E"), ("PositionY", "\U000F084F"), ("Rotation", "\U000F0467"), ("Opacity", "\U000F05CC"),
        ("Crop", "\U000F019E"), ("Pitch", "\U000F0D4E"), ("Yaw", "\U000F0D53"), ("Cuts", "\U000F0190"), ("Jog", "\U000F0230"), ("Grain", "\U000F0D7C")
    ];

    private static string IconOf(string id, string normal) =>
        Icons.FirstOrDefault(entry => id.Contains(entry.Word, StringComparison.Ordinal)).Icon ?? normal;

    public DialCommand(IDial dial, string icon)
    {
        _dial = () => dial;
        Descriptor = new()
        {
            CommandName = "ColorDials." + dial.Id, DisplayName = dial.Name, Group = Groups.Name, Icon = IconOf(dial.Id, icon),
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

    public IDial Dial => _dial();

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
