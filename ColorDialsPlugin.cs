using LoupixDeck.Plugin.ColorDials.CaptureOne;
using LoupixDeck.Plugin.ColorDials.Commands;
using LoupixDeck.Plugin.ColorDials.Resolve;
using LoupixDeck.Plugin.ColorDials.Tangent;
using LoupixDeck.PluginSdk;

namespace LoupixDeck.Plugin.ColorDials;

public sealed class ColorDialsPlugin : LoupixPlugin, IPluginSettingsPage, IMenuContributor
{
    private const string DialIcon = "\U000F0A1D";
    private const int RefreshInterval = 30;
    private const int CaptureOneInterval = 1000;

    /// <summary>Measured on screenshots of Resolve. Zero brightness is at the bottom of each wheel.</summary>
    internal static readonly WheelShape
        Lift = new(0.33, 0, luma => 180 + 365 * luma),
        Gamma = new(0.25, 0, luma => 180 + 530 * luma),
        Gain = new(1.12, 180, luma => luma < 1 ? 180 * luma : 180 + 12 * (luma - 1)),
        // Measured on one picture of Resolve, which is enough for the dot but not for the arc.
        LogOuter = new(0.78, 0, null),
        LogMiddle = new(0.18, 0, null);

    /// <summary>The marker colors of Resolve and how they look there.</summary>
    private static readonly (string Name, string Hex)[] MarkerColors =
    [
        ("Blue", "#1F8FF0"), ("Cyan", "#00CED0"), ("Green", "#13B513"), ("Yellow", "#F0A000"), ("Red", "#E8361A"), ("Pink", "#FF44C8"),
        ("Purple", "#9B3DFE"), ("Fuchsia", "#C8367A"), ("Rose", "#FFA1B9"), ("Lavender", "#A193C8"), ("Sky", "#92E2FD"), ("Mint", "#72DB00"),
        ("Lemon", "#DCE95A"), ("Sand", "#C4915E"), ("Cocoa", "#8A6655"), ("Cream", "#F5EBE1")
    ];

    private readonly Motion _motion = new(() => Environment.TickCount64);
    private readonly CancellationTokenSource _stop = new();
    private readonly SemaphoreSlim _changed = new(0, 1);
    private readonly List<IPluginCommand> _commands = [];
    private readonly List<(string App, string Name, IReadOnlyList<IPluginCommand> Commands)> _folders = [];
    private IPluginHost? _host;
    private TangentHub? _hub;
    private ResolveApp? _resolve;
    private CaptureOneApp? _captureOne;
    private PrimariesReader? _reader;
    private EditSession? _edit;
    private DialStrips? _strips;
    private double _editSpeed = 1;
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
        _resolve = new(host.Logger, Changed) { Shown = () => _reader?.Shown, ShowOnScreen = bank => _reader?.Open(bank) };
        _captureOne = new(Changed, () => Foreground.Is("CaptureOne"));
        _reader = new(host.Logger, Changed) { LastTurn = () => _motion.LastTurn };
        _edit = new(host.Logger, () => _resolve.IsConnected, Changed) { LastTurn = () => _motion.LastTurn };
        BuildCommands(_resolve, _captureOne, _reader, _edit);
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
        _edit?.Dispose();
        base.Shutdown();
    }

    public override IEnumerable<IPluginCommand> GetCommands() => _commands;

    public override IEnumerable<ISideStripProvider> GetSideStripProviders() => _strips is null ? [] : [_strips];

    public override IReadOnlyList<CommandGroupDescriptor> GetCommandGroups() =>
        [new() { Group = Groups.Name, Icon = DialIcon, Description = "Color grading in DaVinci Resolve and Capture One" }];

    public Task<IReadOnlyList<MenuNode>> GetMenuNodes(ButtonTargets target)
    {
        var apps = _folders.GroupBy(folder => folder.App).Select(app => Folder(app.Key, app.Select(folder =>
            Folder(folder.Name, folder.Commands.Where(command => (command.SupportedTargets & target) != 0).Select(command =>
                Leaf(command))))));
        return Task.FromResult<IReadOnlyList<MenuNode>>([Folder(Groups.Name, apps)]);

        // On a dial one assignment covers both directions and the press. A plain command would only fill the press.
        MenuNode Leaf(IPluginCommand command)
        {
            var (name, id) = (command.Descriptor.DisplayName, command.Descriptor.CommandName);
            if (target != ButtonTargets.RotaryEncoder || command is not DialCommand) return new() { Name = name, CommandName = id };
            var turn = new MenuCommandRef { CommandName = id };
            return new()
            {
                Name = name,
                RotaryGroup = new Dictionary<RotaryAction, MenuCommandRef>
                {
                    [RotaryAction.CounterClockwise] = turn, [RotaryAction.Clockwise] = turn, [RotaryAction.Press] = turn
                }
            };
        }

        static MenuNode Folder(string name, IEnumerable<MenuNode> children) =>
            new() { Name = name, Children = [.. children.Where(child => child.CommandName is not null || child.RotaryGroup is not null || child.Children.Count > 0)] };
    }

    internal void BuildCommands(ResolveApp resolve, CaptureOneApp captureOne, PrimariesReader reader, EditSession edit)
    {
        var controls = ResolveControl.All.ToDictionary(control => control.Id,
            control => (IDial)new ResolveDial(control, resolve, _motion, reader.Read));
        NativeDial[] native = [.. Enumerable.Range(0, 12).Select(knob => new NativeDial(knob, resolve, _motion, reader.Read))];
        _captureOneDials = [.. CaptureOneParameter.All.Select(parameter => new CaptureOneDial(parameter, captureOne, _motion))];

        // Not in a folder, because it works on every dial.
        _commands.Add(new FineCommand(_motion));
        string[] wheels = ["Lift", "Gamma", "Gain", "Offset"];
        ILookup<bool, ResolveControl> primaries = ResolveControl.All.Where(control => !control.Id.StartsWith("Log", StringComparison.Ordinal)).ToLookup(control =>
            wheels.Any(wheel => control.Id.StartsWith(wheel, StringComparison.Ordinal)));
        Add(Groups.Resolve, "Color Wheels",
        [
            .. primaries[true].Select(ControlCommand), Tile("Lift", Lift), Tile("Gamma", Gamma), Tile("Gain", Gain),
            new CurveTileCommand(edit, () => resolve.Open(Bank.Tools.First(bank => bank.Id == "Curves")))
        ]);
        Add(Groups.Resolve, "Primaries", primaries[false].Select(ControlCommand));
        Add(Groups.Resolve, "Log Wheels", 
        [
            .. ResolveControl.All.Where(control => control.Id.StartsWith("Log", StringComparison.Ordinal)).Select(ControlCommand),
            Tile("LogShadow", LogOuter), Tile("LogMidtone", LogMiddle), Tile("LogHighlight", LogOuter)
        ]);
        Add(Groups.Resolve, "Open Palette",
        [
            new ActionCommand("Open.Primary", "Primary", "\U000F0EC3", () => resolve.Open(Bank.Primary), picture: "wheel"),
            .. Bank.Tools.Select(bank => new ActionCommand("Open." + bank.Id, bank.Name, bank.Icon, () => resolve.Open(bank),
                "Opens this palette in Resolve. The palette dials and buttons then control it.", bank.Picture, bank.Id == "Windows" ? "Windows" : null)),
            new ActionCommand("LastTool", "Last Palette", "\U000F02DA", resolve.OpenLast,
                "Goes back to the palette used last. Press again for Primary.")
        ]);
        Add(Groups.Resolve, "Palette Buttons (change with palette)",
            Enumerable.Range(0, ResolveApp.ToolKeys).Select(key => new ToolKeyCommand(key, resolve.PaletteLabel, resolve.PressToolKey)));
        Add(Groups.Resolve, "Palette Dials (change with palette)",
            native.Select((dial, index) => new DialCommand($"ColorDials.{dial.Id}", $"Palette Dial {index + 1}", DialIcon,
                "Changes with the palette that is open in Resolve. In Power Windows it is size, position or rotation, for example.", () => dial)));
        Add(Groups.Resolve, "Nodes and Stills", PanelAction.All.Select(action =>
            new ActionCommand(action.Id, action.Name, action.Icon, () => resolve.Run(action), picture: action.Picture, caption: action.Caption)));
        var markers = new MarkerDial(edit);
        Add(Groups.Resolve, "Edit Page",
        [
            .. EditControl.All.Select(control => new DialCommand(new EditDial(control, edit, _motion, () => _editSpeed), DialIcon)),
            new DialCommand(new JogDial(edit, _motion), DialIcon),
            new DialCommand(new CutDial(edit), DialIcon),
            new DialCommand("ColorDials." + markers.Id, "Jump Markers", DialIcon,
                "Turn to go from marker to marker. Press to pick the marker color to stop at.", () => markers),
            new ClipTileCommand(edit)
        ]);
        Add(Groups.Resolve, "Timeline Markers", MarkerColors.Select(color => new ActionCommand("Marker." + color.Name, color.Name + " Marker", "\U000F0C52",
            () => edit.Send("marker " + color.Name), "Adds a marker to the timeline at the playhead.", "marker", color.Name, color.Hex)));
        Add(Groups.Resolve, "Clip Markers", MarkerColors.Select(color => new ActionCommand("ClipMarker." + color.Name, color.Name + " Clip Marker", "\U000F0C52",
            () => edit.Send("clipmarker " + color.Name), "Adds a marker to the clip at the playhead. It moves with the clip.", "clip-marker",
            color.Name + " Clip", color.Hex)));
        var adjustments = CaptureOneParameter.All.Zip(_captureOneDials, (parameter, dial) => (parameter.Folder, Dial: dial))
            .ToLookup(pair => pair.Folder, pair => new DialCommand(pair.Dial, DialIcon));
        foreach (var folder in adjustments) Add(Groups.CaptureOne, folder.Key, folder);
        Add(Groups.CaptureOne, "Actions",
        [
            .. CaptureOneAction.All.Select(action => new ActionCommand("CaptureOne.Action." + action.Id, action.Name, action.Icon,
                () => captureOne.Run(action), picture: action.Picture, caption: action.Caption,
                color: action.Changes ? CaptureOneLook.AccentHex : CaptureOneLook.LightHex, back: CaptureOneLook.Back))
        ]);

        _strips = new(_commands.OfType<DialCommand>().ToDictionary(command => command.Descriptor.CommandName), resolve.ToggleDials);

        void Add(string app, string folder, IEnumerable<IPluginCommand> commands)
        {
            IPluginCommand[] list = [.. commands];
            _commands.AddRange(list);
            _folders.Add((app, folder, list));
        }
        IPluginCommand Tile(string wheel, WheelShape shape) => new WheelTileCommand(wheel, shape, reader.Read, controls[wheel + "BalanceX"].Reset);
        IPluginCommand ControlCommand(ResolveControl control) => new DialCommand(controls[control.Id], DialIcon);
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
                _strips?.Refresh();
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
        Percent("edit", "Edit page (%)", 100, "Zoom, position, crop and the other clip controls."),
        Percent("captureOne", "Capture One (%)", 100, ""),
        Percent("fine", "Fine adjust (%)", 50, "Size of a step while Fine Adjust is on."),
        Percent("acceleration", "Acceleration (%)", 100, "How much faster a quick turn moves. 0 turns it off. Leave LoupixDeck's own acceleration off for these dials, or both apply."),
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
        $"Capture One: {(_captureOne?.IsConnected == true ? "connected" : "not connected")}." +
        (_edit?.Problem is { } problem ? $" Edit page: {problem}" : "");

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
        _editSpeed = Read("edit", 100);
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
