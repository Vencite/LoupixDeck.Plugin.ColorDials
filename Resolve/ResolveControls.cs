using System.Globalization;
using LoupixDeck.Plugin.ColorDials.Tangent;
using LoupixDeck.PluginSdk;

namespace LoupixDeck.Plugin.ColorDials.Resolve;

/// <summary>A knob bank inside Resolve: the title it shows, and the menu key that opens it.</summary>
internal sealed record Bank(string Id, string Name, string Title, int Menu, int Key)
{
    public const int MenuA = 12;
    public const int MenuB = 13;

    public static readonly Bank Primary = new("Primary", "Primary", "Primary", MenuA, 1);
    public static readonly Bank PrimaryAdjust = new("PrimaryAdjust", "Primary Adjust", "Primary Adj", MenuA, 7);
    /// <summary>Banks whose knobs are reached through the numbered native dials.</summary>
    public static readonly IReadOnlyList<Bank> Tools =
    [
        new("Log", "Log", "Log", MenuA, 2),
        new("Curves", "Curves", "Curves", MenuA, 3),
        new("Qualifier", "Qualifier", "HSL Qualifier", MenuB, 0),
        new("QualifierFine", "Qualifier Fine", "HSL Qualifier 2", MenuB, 1),
        new("Windows", "Power Windows", "PowerWindow", MenuB, 2),
        new("Blur", "Blur", "Blur", MenuB, 3),
        new("Key", "Key", "Key", MenuB, 4),
        new("Sizing", "Sizing", "Input Sizing", MenuA, 0)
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
        Primary("OffsetBlue", "Offset B", 11, "offset_b", 0, 50)
    ];

    public static ResolveControl Get(string id) => All.First(control => control.Id == id);

    private static ResolveControl Primary(string id, string name, int knob, string field, double low, double high) =>
        new(id, name, ControlKind.Knob, Panel.Knobs, knob, knob, Resolve.Bank.Primary, field, low, high);

    private static ResolveControl Adjust(string id, string name, int knob, string field, double low, double high) =>
        new(id, name, ControlKind.Knob, Panel.Knobs, knob, knob, Resolve.Bank.PrimaryAdjust, field, low, high);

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
        app.IsConnected && read(control.Field) is { } text
        && double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double value)
            ? new(Math.Clamp((value - control.Low) / (control.High - control.Low), 0, 1), control.Prefix + text)
            : null;
}

/// <summary>One of the twelve knobs of whichever bank Resolve has open, named by Resolve itself.</summary>
internal sealed class NativeDial(int knob, ResolveApp app, Motion motion, Func<string, string?> read) : IDial
{
    public string Id => $"Native{knob + 1}";
    public string Name => app.KnobLabel(knob) is { Length: > 0 } label ? label : "-";
    public void Turn(int ticks) =>
        app.Turn(Panel.Knobs, knob, null, BankRule.Current, motion.Shape(Id, ticks) * app.StepFor(ControlKind.Knob));
    public void Reset() => app.Press(Panel.Knobs, knob, null, BankRule.Current);

    /// <summary>Only the Primary banks have numbers that can be read.</summary>
    public AdjustmentValue? Value => app.BankTitle is var title && ResolveControl.All.FirstOrDefault(control =>
        control.Panel == Panel.Knobs && control.Encoder == knob && control.Bank?.Title == title) is { } control
        ? ResolveDial.ValueOf(control, app, read) : null;
}
