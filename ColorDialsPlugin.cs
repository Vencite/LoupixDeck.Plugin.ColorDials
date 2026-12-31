using LoupixDeck.Plugin.ColorDials.CaptureOne;
using LoupixDeck.Plugin.ColorDials.Commands;
using LoupixDeck.Plugin.ColorDials.Resolve;
using LoupixDeck.Plugin.ColorDials.Tangent;
using LoupixDeck.PluginSdk;

namespace LoupixDeck.Plugin.ColorDials;

public sealed class ColorDialsPlugin : LoupixPlugin, IPluginSettingsPage
{
    private const string DialIcon = "\U000F0A1D";
    private const int RefreshInterval = 60;
    private const int CaptureOneInterval = 1000;

    private readonly Motion _motion = new(() => Environment.TickCount64);
    private readonly CancellationTokenSource _stop = new();
    private readonly SemaphoreSlim _changed = new(0, 1);
    private readonly List<IPluginCommand> _commands = [];
    private IPluginHost? _host;
    private TangentHub? _hub;
    private ResolveApp? _resolve;
    private CaptureOneApp? _captureOne;
    private PrimariesReader? _reader;
    private DialBanks? _banks;
    private List<CaptureOneDial> _captureOneDials = [];

    public override PluginMetadata Metadata { get; } = new()
    {
        Id = "colordials",
        Name = "ColorDials",
        Version = new Version(0, 1, 0),
        SdkVersion = SdkInfo.Version,
        Author = "Vencite",
        Description = "Color grading dials for LoupixDeck. Works with DaVinci Resolve and Capture One.",
        Icon = ReadPluginIcon()
    };

    public override void Initialize(IPluginHost host)
    {
        base.Initialize(host);
        _host = host;
        _resolve = new(host.Logger, Changed);
        _captureOne = new(Changed, () => Foreground.Is("CaptureOne"));
        _reader = new(host.Logger, Changed);
        BuildCommands(host, _resolve, _captureOne, _reader);
        ApplySettings();
        host.SetAvailable(false);
        _hub = new([_resolve, _captureOne], host.Logger, ConnectionChanged);
        _hub.Start();
        _ = Task.Run(RefreshAsync);
    }

    public override void Shutdown()
    {
        _stop.Cancel();
        _hub?.Dispose();
        _resolve?.Dispose();
        _reader?.Dispose();
        base.Shutdown();
    }

    public override IEnumerable<IPluginCommand> GetCommands() => _commands;

    public override IReadOnlyList<CommandGroupDescriptor> GetCommandGroups() =>
    [
        new() { Group = Groups.Color, Icon = "\U000F03D8", Description = "Dials for the Primaries in DaVinci Resolve" },
        new() { Group = Groups.Tools, Icon = "\U000F1064", Description = "Nodes, stills, and the knobs of other Resolve palettes" },
        new() { Group = Groups.Edit, Icon = "\U000F0190", Description = "Default DaVinci Resolve shortcuts for editing" },
        new() { Group = Groups.Banks, Icon = DialIcon, Description = "Six dials that switch between sets of controls" },
        new() { Group = Groups.CaptureOne, Icon = "\U000F0100", Description = "Dials and actions for Capture One" }
    ];

    private void BuildCommands(IPluginHost host, ResolveApp resolve, CaptureOneApp captureOne, PrimariesReader reader)
    {
        var controls = ResolveControl.All.ToDictionary(control => control.Id,
            control => (IDial)new ResolveDial(control, resolve, _motion, reader.Read));
        NativeDial[] native = [.. Enumerable.Range(0, 12).Select(knob => new NativeDial(knob, resolve, _motion, reader.Read))];
        _captureOneDials = [.. CaptureOneParameter.All.Select(parameter => new CaptureOneDial(parameter, captureOne, _motion))];

        _banks = new(
        [
            new("Basic", "Basic", Pick("Contrast", "Pivot", "Saturation", "Temperature", "Tint", "Offset")),
            new("Wheels", "Wheels", Pick("Lift", "Gamma", "Gain", "Contrast", "Saturation", "Offset")),
            new("Balance", "Balance", Pick("LiftBalanceX", "GammaBalanceX", "GainBalanceX",
                "LiftBalanceY", "GammaBalanceY", "GainBalanceY")),
            new("Detail", "Detail", Pick("Highlights", "Shadows", "MidtoneDetail", "ColorBoost", "Hue", "LumMix")),
            new("Native1", "Knobs 1-6", native[..6]),
            new("Native2", "Knobs 7-12", native[6..]),
            new("CaptureOneBasic", "C1 Basic", PickCaptureOne("Exposure", "Contrast", "Brightness", "Saturation", "Kelvin", "Tint")),
            new("CaptureOneTone", "C1 Tone", PickCaptureOne("Highlight", "Shadow", "White", "Black", "Clarity", "Structure"))
        ], Changed);
        var banks = _banks;

        _commands.AddRange(controls.Values.Select(dial => new DialCommand(dial, Groups.Color, DialIcon)));

        _commands.AddRange(native.Select((dial, index) => new DialCommand($"ColorDials.{dial.Id}", $"Knob {index + 1}", Groups.Tools,
            DialIcon, "A knob of the palette that is open in Resolve, such as Curves or Qualifier.", () => dial)));
        _commands.Add(new ActionCommand("Open.Primary", "Primary", Groups.Tools, "\U000F03D8", () => resolve.Open(Bank.Primary)));
        _commands.AddRange(Bank.Tools.Select(bank => new ActionCommand("Open." + bank.Id, bank.Name, Groups.Tools, "\U000F1064", () =>
        {
            resolve.Open(bank);
            banks.Select("Native1");
        }, "Opens this palette and shows its knobs on the bank dials.")));
        _commands.AddRange(PanelAction.All.Select(action =>
            new ActionCommand(action.Id, action.Name, Groups.Tools, action.Icon, () => resolve.Run(action))));

        _commands.AddRange(Enumerable.Range(0, DialBanks.Size).Select(slot => new DialCommand($"ColorDials.Bank{slot + 1}",
            $"Bank Dial {slot + 1}", Groups.Banks, DialIcon, "Follows the current dial bank. Press to reset.",
            () => banks.Current.Dials[slot])));
        _commands.Add(new NextBankCommand(banks));
        _commands.Add(new ActionCommand("PreviousBank", "Previous Bank", Groups.Banks, "\U000F0141", () => banks.Move(-1)));
        _commands.AddRange(banks.All.Select(bank => new ActionCommand("SelectBank." + bank.Id, "Bank: " + bank.Name, Groups.Banks,
            DialIcon, () => banks.Select(bank.Id))));
        _commands.Add(new FineCommand(_motion));

        void Send(string keys)
        {
            if (Foreground.Is("Resolve")) host.Input.SendKeyCombination(keys);
        }
        ActionCommand Key(string id, string name, string icon, string keys) =>
            new("Edit." + id, name, Groups.Edit, icon, () => Send(keys), keys);
        _commands.AddRange(
        [
            new KeyDialCommand("Edit.Frames", "Frame Jog", "\U000F0A1D", "Left", "Right", "Space", Send),
            new KeyDialCommand("Edit.Cuts", "Jump Between Edits", "\U000F0A1D", "Up", "Down", "Space", Send),
            new KeyDialCommand("Edit.Zoom", "Timeline Zoom", "\U000F0A1D", "Ctrl+Minus", "Ctrl+Equals", "Shift+Z", Send),
            Key("PlayStop", "Play / Stop", "\U000F040E", "Space"), Key("Reverse", "Play Reverse", "\U000F045F", "J"),
            Key("Stop", "Stop", "\U000F04DB", "K"), Key("Forward", "Play Forward", "\U000F0211", "L"),
            Key("Razor", "Cut at Playhead", "\U000F0190", "Ctrl+B"), Key("Marker", "Add Marker", "\U000F0C52", "M"),
            Key("RippleDelete", "Ripple Delete", "\U000F01B4", "Del"), Key("In", "Mark In", "\U000F010D", "I"),
            Key("Out", "Mark Out", "\U000F010E", "O"), Key("Select", "Selection Mode", "\U000F01C0", "A"),
            Key("Blade", "Blade Mode", "\U000F0A8D", "B"), Key("Snap", "Snapping", "\U000F0347", "N"),
            Key("Undo", "Undo", "\U000F054C", "Ctrl+Z"), Key("Redo", "Redo", "\U000F044E", "Ctrl+Shift+Z")
        ]);

        _commands.AddRange(_captureOneDials.Select(dial => new DialCommand(dial, Groups.CaptureOne, DialIcon)));
        _commands.AddRange(CaptureOneAction.All.Select(action => new ActionCommand("CaptureOne.Action." + action.Id, action.Name,
            Groups.CaptureOne, action.Icon, () => captureOne.Run(action))));

        IDial[] Pick(params string[] ids) => [.. ids.Select(id => controls[id])];
        IDial[] PickCaptureOne(params string[] ids) => [.. ids.Select(id => _captureOneDials.First(dial => dial.Parameter.Id == id))];
    }

    private void Changed()
    {
        try { _changed.Release(); }
        catch (SemaphoreFullException) { } // A refresh is already on its way.
    }

    private void ConnectionChanged()
    {
        if (_resolve?.IsConnected != true) _reader?.Forget();
        _host?.SetAvailable(_resolve?.IsConnected == true || _captureOne?.IsConnected == true);
        _host?.RequestSettingsRefresh();
        Changed();
    }

    /// <summary>Redraws the dials whose value changed, and keeps the Capture One values up to date.</summary>
    private async Task RefreshAsync()
    {
        long nextRequest = 0;
        try
        {
            while (true)
            {
                await _changed.WaitAsync(CaptureOneInterval, _stop.Token).ConfigureAwait(false);
                foreach (var command in _commands.OfType<ILiveCommand>())
                    if (command.IsStale()) _host!.RequestButtonRefresh(command.Descriptor.CommandName);
                if (Environment.TickCount64 >= nextRequest)
                {
                    nextRequest = Environment.TickCount64 + CaptureOneInterval;
                    _captureOne!.Request(CaptureOneParameter.All);
                }
                await Task.Delay(RefreshInterval, _stop.Token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { _host?.Logger.Error("Dial refresh stopped.", ex); }
    }

    public IReadOnlyList<PluginSettingDescriptor> SettingsSchema =>
    [
        new()
        {
            Key = "status", Kind = PluginSettingKind.Heading, Label = "Connection", Description = StatusText(),
            Status = _hub?.Problem is not null ? PluginSettingStatus.Error
                : _resolve?.IsConnected == true || _captureOne?.IsConnected == true ? PluginSettingStatus.Ok : PluginSettingStatus.None
        },
        new() { Key = "sensitivityHeading", Kind = PluginSettingKind.Heading, Label = "Sensitivity" },
        Percent("knobs", "Knobs (%)", 100, "Contrast, saturation and the other single controls."),
        Percent("wheelSpeed", "Lift, Gamma, Gain (%)", 100, ""),
        Percent("balanceSpeed", "Color balance (%)", 100, ""),
        Percent("captureOne", "Capture One (%)", 100, ""),
        Percent("fine", "Fine adjust (%)", 50, "Size of a step while Fine Adjust is on."),
        Percent("acceleration", "Acceleration (%)", 100, "How much faster a quick turn moves. 0 turns it off."),
        new()
        {
            Key = "liveValues", Label = "Show DaVinci Resolve values", Kind = PluginSettingKind.Toggle, DefaultValue = true,
            Description = "Reads the numbers from the Primaries palette. Color Wheels or Color Bars must be open."
        }
    ];

    public IReadOnlyList<PluginSettingAction> SettingsActions =>
        [new() { Label = "Check connection", Invoke = () => Task.FromResult(StatusText()) }];

    public void OnSettingsSaved() => ApplySettings();

    private string StatusText() => _hub?.Problem ??
        $"DaVinci Resolve: {(_resolve?.IsConnected == true ? "connected" : "not connected")}. " +
        $"Capture One: {(_captureOne?.IsConnected == true ? "connected" : "not connected")}.";

    private static PluginSettingDescriptor Percent(string key, string label, long value, string description) =>
        new() { Key = key, Label = label, Kind = PluginSettingKind.Number, DefaultValue = value, Description = description };

    private void ApplySettings()
    {
        // Encoder counts for one step. The wheels need far more of them than the knobs for a visible change.
        const double knobCounts = 4, wheelCounts = 40;
        double Read(string key, long normal) => Math.Clamp(_host!.Settings.Get(key, normal), 0, 1000) / 100.0;
        _resolve!.KnobStep = knobCounts * Read("knobs", 100);
        _resolve.WheelStep = wheelCounts * Read("wheelSpeed", 100);
        _resolve.BalanceStep = wheelCounts * Read("balanceSpeed", 100);
        _captureOne!.Sensitivity = Read("captureOne", 100);
        _motion.FineFactor = Read("fine", 50);
        _motion.Acceleration = Read("acceleration", 100);
        _reader!.Enabled = _host!.Settings.Get("liveValues", true);
    }

    private static byte[]? ReadPluginIcon()
    {
        using Stream? stream = typeof(ColorDialsPlugin).Assembly.GetManifestResourceStream(
            "LoupixDeck.Plugin.ColorDials.icon.png");
        if (stream is null) return null;
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }
}
