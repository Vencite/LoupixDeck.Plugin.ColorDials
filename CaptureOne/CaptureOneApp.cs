using System.Globalization;
using LoupixDeck.Plugin.ColorDials.Tangent;
using LoupixDeck.PluginSdk;

namespace LoupixDeck.Plugin.ColorDials.CaptureOne;

/// <summary>
/// A Capture One adjustment. IDs and ranges come from TangentSettings/controls.xml in the Capture One folder.
/// <paramref name="Step"/> is what one dial step changes, in the adjustment's own unit.
/// </summary>
internal sealed record CaptureOneParameter(string Id, string Name, uint Number, double Low, double High, double Step, string Format)
{
    /// <summary>The menu folder it is in.</summary>
    public string Folder => Id switch
    {
        "LayerOpacity" or "Zoom" => "Layer and Zoom",
        _ when Id.StartsWith("Sharpen", StringComparison.Ordinal) || Id.StartsWith("Noise", StringComparison.Ordinal)
            || Id.StartsWith("Grain", StringComparison.Ordinal) => "Sharpening, Noise and Grain",
        _ when Id.EndsWith('X') || Id.EndsWith('Y') || Id.EndsWith("Lightness", StringComparison.Ordinal) => "Color Balance",
        _ => "Exposure and Color"
    };

    public static readonly IReadOnlyList<CaptureOneParameter> All =
    [
        new("Exposure", "Exposure", 0x26, -4, 4, 0.05, "0.00"), Percent("Contrast", 0x28, 50), Percent("Brightness", 0x2A, 50),
        Percent("Saturation", 0x2C, 100), new("Kelvin", "Kelvin", 0x01, 800, 14000, 50, "0"),
        new("Tint", "Tint", 0x03, -50, 50, 0.5, "0.0"),
        Percent("Highlight", 0x2E, 100), Percent("Shadow", 0x30, 100), Percent("White", 0x250, 100), Percent("Black", 0x251, 100),
        Percent("Clarity", 0x32, 100), Percent("Structure", 0x33, 100),
        new("Vignette", "Vignette", 0x37, -4, 4, 0.05, "0.00"),
        Balance("MasterX", "Master X", 0x0E), Balance("MasterY", "Master Y", 0x0F),
        Balance("ShadowX", "Shadow X", 0x05), Balance("ShadowY", "Shadow Y", 0x06), Balance("ShadowLightness", "Shadow Lightness", 0x07),
        Balance("MidtoneX", "Midtone X", 0x08), Balance("MidtoneY", "Midtone Y", 0x09), Balance("MidtoneLightness", "Midtone Lightness", 0x0A),
        Balance("HighlightX", "Highlight X", 0x0B), Balance("HighlightY", "Highlight Y", 0x0C),
        Balance("HighlightLightness", "Highlight Lightness", 0x0D),
        new("SharpenAmount", "Sharpen", 0x3F, 0, 1000, 5, "0"), new("SharpenRadius", "Sharpen Radius", 0x40, 0.2, 2.5, 0.05, "0.00"),
        new("SharpenThreshold", "Sharpen Threshold", 0x41, 0, 12, 0.1, "0.0"), Amount("SharpenHalo", "Sharpen Halo", 0x22A),
        Amount("NoiseLuminance", "Noise Luminance", 0x42), Amount("NoiseDetail", "Noise Detail", 0x43),
        Amount("NoiseColor", "Noise Color", 0x44), Amount("NoiseSinglePixel", "Single Pixel", 0x45),
        Amount("GrainImpact", "Grain", 0x46), Amount("GrainSize", "Grain Size", 0x47),
        Amount("LayerOpacity", "Layer Opacity", 0x230), new("Zoom", "Zoom", 0x224, 0, 4, 0.05, "0.00")
    ];

    private static CaptureOneParameter Percent(string id, uint number, double range) => new(id, id, number, -range, range, 1, "0.#");
    private static CaptureOneParameter Balance(string id, string name, uint number) => new(id, name, number, -50, 50, 0.5, "0.0");
    private static CaptureOneParameter Amount(string id, string name, uint number) => new(id, name, number, 0, 100, 1, "0.#");
}

/// <param name="Changes">Whether it changes the photo. Those have the orange of Capture One.</param>
internal sealed record CaptureOneAction(string Id, string Name, string Icon, uint Number, string? Caption = null, bool Changes = false, string? Picture = null)
{
    public static readonly IReadOnlyList<CaptureOneAction> All =
    [
        new("SelectPrevious", "Previous Photo", "\U000F0141", 0x8D, "Previous"), new("SelectNext", "Next Photo", "\U000F0142", 0x8E, "Next"),
        new("BeforeAfter", "Before/After", "\U000F08C9", 0x252, Picture: "before-after"), new("ZoomToFit", "Zoom to Fit", "\U000F0EF6", 0xC4, "Zoom Fit"),
        new("Crop", "Crop", "\U000F019E", 0x155), new("AutoAdjust", "Auto Adjust", "\U000F0068", 0x111, Changes: true),
        new("CopyAdjustments", "Copy Adjustments", "\U000F09C6", 0xFC, "Copy"), new("ApplyAdjustments", "Apply Adjustments", "\U000F09B8", 0xFD, "Apply", true),
        new("ResetAdjustments", "Reset Adjustments", "\U000F0450", 0x112, "Reset", true, "reset-all"), new("Redo", "Redo", "\U000F044E", 0x78)
    ];
}

/// <summary>Capture One takes named adjustments and reports their values, so nothing depends on an open bank.</summary>
internal sealed class CaptureOneApp(Action changed, Func<bool> isInFront) : IPanelApp
{
    private readonly Lock _sync = new();
    private readonly Dictionary<uint, float> _values = [];
    private volatile IPanelLink? _link;

    public string AppName => "Capture One";
    public bool IsConnected => _link is not null;
    public double Sensitivity { get; set; } = 1;

    public void Turn(CaptureOneParameter parameter, double steps)
    {
        if (steps == 0 || _link is not { } link || !isInFront()) return;
        link.Send(new MessageBuilder(Outgoing.ParameterChange).Add(parameter.Number).Add((float)(steps * parameter.Step * Sensitivity)),
            new MessageBuilder(Outgoing.ParameterRequest).Add(parameter.Number));
    }

    public void Reset(CaptureOneParameter parameter)
    {
        if (_link is not { } link || !isInFront()) return;
        link.Send(new MessageBuilder(Outgoing.ParameterReset).Add(parameter.Number),
            new MessageBuilder(Outgoing.ParameterRequest).Add(parameter.Number));
    }

    public void Run(CaptureOneAction action)
    {
        if (_link is not { } link || !isInFront()) return;
        link.Send(new MessageBuilder(Outgoing.ActionOn).Add(action.Number), new MessageBuilder(Outgoing.ActionOff).Add(action.Number));
    }

    /// <summary>Asks for values again; Capture One does not announce changes made with the mouse.</summary>
    public void Request(IEnumerable<CaptureOneParameter> parameters)
    {
        if (_link is not { } link || !isInFront()) return;
        MessageBuilder[] requests = [.. parameters.Select(parameter => new MessageBuilder(Outgoing.ParameterRequest).Add(parameter.Number))];
        if (requests.Length > 0) link.Send(requests);
    }

    public float? Read(CaptureOneParameter parameter)
    {
        lock (_sync) return _values.TryGetValue(parameter.Number, out float value) ? value : null;
    }

    public void Connected(IPanelLink link)
    {
        Forget();
        _link = link;
        SendStates(link);
    }

    public void Disconnected()
    {
        _link = null;
        Forget();
    }

    private void Forget()
    {
        lock (_sync) _values.Clear();
        changed();
    }

    private static void SendStates(IPanelLink link) =>
        link.Send([.. Panel.All.Select(panel => new MessageBuilder(Outgoing.PanelState).Add(panel.Id).Add(1u))]);

    public void Received(ReadOnlySpan<byte> body)
    {
        if (_link is not { } link) return;
        var reader = new MessageReader(body);
        while (!reader.AtEnd)
        {
            switch ((Incoming)reader.Word())
            {
                case Incoming.Register:
                    for (int field = 0; field < 3; field++) reader.Bytes();
                    Connected(link);
                    break;
                case Incoming.ParameterValue:
                    uint number = reader.Word();
                    float value = reader.Float();
                    reader.Word(); // Whether this is the default value.
                    lock (_sync)
                    {
                        if (float.IsFinite(value)) _values[number] = value;
                        else _values.Remove(number);
                    }
                    changed();
                    break;
                case Incoming.MenuText:
                    reader.Word();
                    reader.Bytes();
                    reader.Word();
                    break;
                case Incoming.AllChanged:
                    Forget();
                    break;
                case Incoming.ModeChanged:
                    reader.Word();
                    Forget();
                    break;
                case Incoming.DisplayText:
                    for (uint line = reader.Word(); line > 0; line--)
                    {
                        reader.Word();
                        reader.Bytes();
                    }
                    break;
                case Incoming.PanelStatesRequest:
                    SendStates(link);
                    break;
                default:
                    return;
            }
        }
    }
}

internal sealed class CaptureOneDial(CaptureOneParameter parameter, CaptureOneApp app, Motion motion) : IDial
{
    public CaptureOneParameter Parameter => parameter;
    public string Id => "CaptureOne." + parameter.Id;
    public string Name => parameter.Name;
    public void Turn(int ticks) => app.Turn(parameter, motion.Shape(Id, ticks));
    public void Reset() => app.Reset(parameter);
    public AdjustmentValue? Value => app.Read(parameter) is { } value
        ? new(Math.Clamp((value - parameter.Low) / (parameter.High - parameter.Low), 0, 1),
            value.ToString(parameter.Format, CultureInfo.InvariantCulture))
        : null;
}
