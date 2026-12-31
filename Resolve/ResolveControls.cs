using System.Globalization;
using LoupixDeck.Plugin.ColorDials.Tangent;
using LoupixDeck.PluginSdk;

namespace LoupixDeck.Plugin.ColorDials.Resolve;

/// <summary>
/// A knob bank inside Resolve: the title it shows, and the menu key that opens it. A bank without a fixed key is
/// found by its name in the menus.
/// </summary>
internal sealed record Bank(string Id, string Name, string Title, int Menu, int? Key)
{
    /// <summary>The icon in the menu.</summary>
    public string Icon { get; init; } = "\U000F1064";
    /// <summary>The picture on a tile, or null for <see cref="Icon"/>.</summary>
    public string? Picture { get; init; }
    /// <summary>The name of the button that opens it on Resolve's Color page, or null when there is none.</summary>
    public string? ScreenButton { get; init; }
    /// <summary>The title on the knobs, where it is not the same as on the keys.</summary>
    public string? KnobTitle { get; init; }

    public bool IsShown(string keys, string knobs) => Key is null
        ? IsNamed(keys) && IsNamed(knobs)
        : keys == Title && knobs == (KnobTitle ?? Title);

    /// <summary>Soft clip is shown as "H Clip", "High Clip" or "Primary High Clip", depending on where it was opened.</summary>
    public bool IsNamed(string text)
    {
        foreach (string prefix in new[] { "Primary ", "Curves " })
            if (text.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) text = text[prefix.Length..];
        return text.Equals(Title, StringComparison.OrdinalIgnoreCase) || text.Equals(Name, StringComparison.OrdinalIgnoreCase);
    }

    public const int MenuA = 12;
    public const int MenuB = 13;

    public static readonly Bank Primary = new("Primary", "Primary", "Primary", MenuA, 1) { ScreenButton = "btnColorWheels" };
    public static readonly Bank PrimaryAdjust = new("PrimaryAdjust", "Primary Adjust", "Primary Adj", MenuA, 7) { ScreenButton = "btnColorWheels" };
    /// <summary>Banks whose knobs are reached through the numbered native dials.</summary>
    public static readonly IReadOnlyList<Bank> Tools =
    [
        new("Log", "Log", "Log", MenuA, 2) { ScreenButton = "btnColorWheels", Icon = "\U000F0EC3", Picture = "log" },
        new("Curves", "Curves", "Curves", MenuA, 3) { ScreenButton = "btnCurves", Icon = "\U000F0FA7", Picture = "curves" },
        new("Qualifier", "Qualifier", "HSL Qualifier", MenuB, 0) { ScreenButton = "btnQualifier", Icon = "\U000F020A" },
        new("QualifierFine", "Qualifier Fine", "HSL Qualifier 2", MenuB, 1) { ScreenButton = "btnQualifier", Icon = "\U000F020A" },
        new("Windows", "Power Windows", "PowerWindow", MenuB, 2) { ScreenButton = "btnWindow", Icon = "\U000F0556", Picture = "window" },
        new("Blur", "Blur", "Blur", MenuB, 3) { ScreenButton = "btnBlur", Icon = "\U000F0E0A" },
        new("Key", "Key", "Key", MenuB, 4) { ScreenButton = "btnKey", Icon = "\U000F0DD6" },
        new("Sizing", "Sizing", "Input Sizing", MenuA, 0) { ScreenButton = "btnSizing", Icon = "\U000F0A68" },
        new("HighClip", "High Clip", "H Clip", MenuA, null) { ScreenButton = "btnCurves", Icon = "\U000F0795", Picture = "high-clip" },
        new("LowClip", "Low Clip", "L Clip", MenuA, null) { ScreenButton = "btnCurves", Icon = "\U000F0792", Picture = "low-clip" },
        new("Nodes", "Nodes", "Node", MenuA, 6) { KnobTitle = "", Icon = "\U000F0718", Picture = "node" },
        new("Gallery", "Gallery", "Gallery/Wipe Position", MenuB, 7) { Icon = "\U000F02EF" },
        new("Version", "Version", "Version/Grade Memory", MenuB, 6) { Icon = "\U000F02DA" }
    ];
}

/// <summary>What one step of a control is worth, so that rings and trackballs can be tuned separately.</summary>
internal enum ControlKind { Knob, Wheel, Balance }

/// <summary>
/// One grading control. <paramref name="Fields"/> are the values Resolve shows for it, and
/// <paramref name="Low"/> to <paramref name="High"/> is the part of its range the dial indicator covers.
/// </summary>
internal sealed record ResolveControl(string Id, string Name, ControlKind Kind, Panel Panel, int Encoder, int ResetButton,
    Bank? Bank, string Field, double Low, double High, string Prefix = "")
{
    public static readonly IReadOnlyList<ResolveControl> All =
    [
        Wheel("Lift", 0, "lift", -0.5, 0.5), Wheel("Gamma", 1, "gamma", -0.5, 0.5), Wheel("Gain", 2, "gain", 0, 2),
        Primary("Offset", "Offset", 8, "offset_g", 0, 50),
        Primary("Contrast", "Contrast", 3, "contrast", 0, 2), Primary("Pivot", "Pivot", 4, "pivot", 0, 1),
        Primary("Saturation", "Saturation", 6, "saturation", 0, 100), Primary("Hue", "Hue", 7, "hue", 0, 100),
        Primary("LumMix", "Lum Mix", 5, "luma_mix", 0, 100),
        Adjust("Temperature", "Temp", 2, "temperature", -4000, 4000), Adjust("Tint", "Tint", 5, "tint", -100, 100),
        Adjust("Highlights", "Highlights", 0, "highlights", -100, 100), Adjust("Shadows", "Shadows", 3, "shadows", -100, 100),
        Adjust("ColorBoost", "Color Boost", 1, "color_boost", -100, 100),
        Adjust("MidtoneDetail", "Mid Detail", 4, "mid_detail", -100, 100),
        ..Balance("Lift", 0, "lift", -0.5, 0.5), ..Balance("Gamma", 1, "gamma", -0.5, 0.5), ..Balance("Gain", 2, "gain", 0, 2),
        Primary("LiftLuma", "Lift Y", 0, "lift_y", -0.5, 0.5), Primary("GammaLuma", "Gamma Y", 1, "gamma_y", -0.5, 0.5),
        Primary("GainLuma", "Gain Y", 2, "gain_y", 0, 2),
        Primary("OffsetRed", "Offset R", 9, "offset_r", 0, 50), Primary("OffsetGreen", "Offset G", 10, "offset_g", 0, 50),
        Primary("OffsetBlue", "Offset B", 11, "offset_b", 0, 50),
        ..Log("Shadow", 0), ..Log("Midtone", 1), ..Log("Highlight", 2)
    ];

    public static ResolveControl Get(string id) => All.First(control => control.Id == id);

    private static ResolveControl Primary(string id, string name, int knob, string field, double low, double high) =>
        new(id, name, ControlKind.Knob, Panel.Knobs, knob, knob, Resolve.Bank.Primary, field, low, high);

    private static ResolveControl Adjust(string id, string name, int knob, string field, double low, double high) =>
        new(id, name, ControlKind.Knob, Panel.Knobs, knob, knob, Resolve.Bank.PrimaryAdjust, field, low, high);

    /// <summary>The wheels of the Log palette sit where Lift, Gamma and Gain are.</summary>
    private static IEnumerable<ResolveControl> Log(string name, int wheel) =>
        new[] { Wheel(name, wheel, "log" + name.ToLowerInvariant(), -1, 1) }.Concat(Balance(name, wheel, "log" + name.ToLowerInvariant(), -1, 1)).Select(control =>
            control with { Id = "Log" + control.Id, Name = "Log " + control.Name.Replace("Bal ", ""), Bank = Resolve.Bank.Tools.First(bank => bank.Id == "Log") });

    // Every wheel has two ball axes and a ring, then a color reset and a level reset. No bank: any Primary bank will do.
    private static ResolveControl Wheel(string name, int wheel, string field, double low, double high) =>
        new(name, name, ControlKind.Wheel, Panel.Wheels, wheel * 3 + 2, wheel * 2 + 2, null, field + "_y", low, high);

    private static ResolveControl[] Balance(string name, int wheel, string field, double low, double high) =>
    [
        new(name + "BalanceX", name + " Bal X", ControlKind.Balance, Panel.Wheels, wheel * 3, wheel * 2 + 1, null,
            field + "_b", low, high, "B "),
        new(name + "BalanceY", name + " Bal Y", ControlKind.Balance, Panel.Wheels, wheel * 3 + 1, wheel * 2 + 1, null,
            field + "_r", low, high, "R ")
    ];
}

internal sealed class ResolveDial(ResolveControl control, ResolveApp app, Motion motion, Func<string, string?> read) : IDial
{
    /// <summary>Degrees, worked out from the RGB values Resolve showed and the Rec.709 layout of its wheel.</summary>
    private const double AcrossAngle = 25, UpAngle = 13;

    public string Id => control.Id;
    public string Name => control.Name;

    public void Turn(int ticks)
    {
        double amount = motion.Shape(Id, ticks) * app.StepFor(control.Kind);
        if (control.Kind != ControlKind.Balance)
        {
            app.Turn(control.Panel, control.Encoder, control.Bank, BankRule, amount);
            return;
        }
        // The ball's X axis runs from green to blue and Y toward red, which is slanted on Resolve's wheel.
        // The two are not at a right angle there, so each needs its own correction to go straight across or up.
        int x = control.Encoder / 3 * 3;
        bool across = control.Encoder == x;
        var (sin, cos) = Math.SinCos((across ? AcrossAngle : UpAngle) * Math.PI / 180);
        app.Turn(control.Panel, x, control.Bank, BankRule, amount * (across ? cos : sin));
        app.Turn(control.Panel, x + 1, control.Bank, BankRule, amount * (across ? -sin : cos));
    }

    public void Reset() => app.Press(control.Panel, control.ResetButton, control.Bank, BankRule);

    private BankRule BankRule => control.Bank is null ? BankRule.AnyPrimary : BankRule.Exact;

    public AdjustmentValue? Value => ValueOf(control, app, read);

    public static AdjustmentValue? ValueOf(ResolveControl control, ResolveApp app, Func<string, string?> read) =>
        app.IsConnected && control.Field.Length > 0 && read(control.Field) is { } text
        && double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double value)
            ? new(Math.Clamp((value - control.Low) / (control.High - control.Low), 0, 1), control.Prefix + text)
            : null;
}

/// <summary>One of the twelve knobs of whichever bank Resolve has open, named by Resolve itself.</summary>
internal sealed class NativeDial(int dial, ResolveApp app, Motion motion, Func<string, string?> read) : IDial
{
    private int Knob => app.KnobFor(dial);
    public string Id => $"Native{dial + 1}";
    public string Name => app.KnobLabel(Knob) is { Length: > 0 } label ? label : "-";
    public void Turn(int ticks) =>
        app.Turn(Panel.Knobs, Knob, null, BankRule.Current, motion.Shape(Id, ticks) * app.StepFor(ControlKind.Knob));
    public void Reset() => app.Press(Panel.Knobs, Knob, null, BankRule.Current);

    /// <summary>Only the Primary and Log banks have numbers that can be read.</summary>
    public AdjustmentValue? Value => ControlOf(app.BankTitle, Knob, Name) is { } control ? ResolveDial.ValueOf(control, app, read) : null;

    /// <summary>The Log knobs are found by name, because some of them are in no other bank.</summary>
    internal static ResolveControl? ControlOf(string title, int knob, string name) => title == "Log"
        ? name.ToUpperInvariant() switch
        {
            "R OFFSET" => ResolveControl.Get("OffsetRed"),
            "G OFFSET" => ResolveControl.Get("OffsetGreen"),
            "B OFFSET" => ResolveControl.Get("OffsetBlue"),
            "MASTER OFFSET" => ResolveControl.Get("Offset"),
            "LOW RANGE" => ResolveControl.Get("Pivot") with { Field = "low_range" },
            "HIGH RANGE" => ResolveControl.Get("Pivot") with { Field = "high_range" },
            "CONTRAST" => ResolveControl.Get("Contrast"),
            "PIVOT" => ResolveControl.Get("Pivot"),
            "SATURATION" => ResolveControl.Get("Saturation"),
            "HUE" => ResolveControl.Get("Hue"),
            _ => null
        }
        : ResolveControl.All.FirstOrDefault(control => control.Panel == Panel.Knobs && control.Encoder == knob && control.Bank?.Title == title);
}
