using System.Text;
using System.Threading.Channels;
using LoupixDeck.Plugin.ColorDials.Tangent;
using LoupixDeck.PluginSdk;

namespace LoupixDeck.Plugin.ColorDials.Resolve;

internal enum BankRule
{
    /// <summary>The control exists in one bank only.</summary>
    Exact,
    /// <summary>The wheels work the same in both Primary banks, but not in Log.</summary>
    AnyPrimary,
    /// <summary>Whatever bank is open.</summary>
    Current
}

/// <summary>A button of the transport panel, reached through one of its two menus unless it has its own key.</summary>
internal sealed record PanelAction(string Id, string Name, string Icon, Panel Panel, int Button, int? Menu = null, string? Picture = null, string? Caption = null)
{
    /// <summary>Checked before the press, for actions that must not hit another key by mistake.</summary>
    public string[]? Labels { get; init; }

    private const int Timeline = 12;
    private const int Nodes = 18;

    public static readonly IReadOnlyList<PanelAction> All =
    [
        new("PreviousNode", "Previous Node", "\U000F0141", Panel.Transport, 9, Nodes, "node-previous", "Prev Node"),
        new("NextNode", "Next Node", "\U000F0142", Panel.Transport, 10, Nodes, "node-next"),
        new("ToggleNode", "Node On/Off", "\U000F0425", Panel.Transport, 4, Nodes),
        new("AddSerialNode", "Add Serial Node", "\U000F0415", Panel.Transport, 0, Nodes, "node-serial", "Add Serial"),
        new("AddParallelNode", "Add Parallel Node", "\U000F0417", Panel.Transport, 1, Nodes, "node-parallel", "Add Parallel"),
        new("AddLayerNode", "Add Layer Node", "\U000F0E09", Panel.Transport, 2, Nodes, "node-layer", "Add Layer"),
        new("GrabStill", "Grab Still", "\U000F0100", Panel.Transport, 6, Nodes),
        new("PlayStill", "Play Still", "\U000F02E9", Panel.Transport, 7, Nodes),
        new("GradeUndo", "Undo Grade", "\U000F054C", Panel.Transport, 2, Timeline),
        new("GradeRedo", "Redo Grade", "\U000F044E", Panel.Transport, 5, Timeline),
        new("ToggleAllNodes", "All Nodes On/Off", "\U000F06D1", Panel.Transport, 3, Nodes, null, "All On/Off")
            { Labels = ["En/Dis All", "Enable All", "Disable All"] },
        new("ResetNode", "Reset Node", "\U000F099B", Panel.Transport, 11, Nodes) { Labels = ["Base Mem", "Base Memory"] },
        new("Bypass", "Bypass Grades", "\U000F0209", Panel.Wheels, 7, Caption: "Bypass")
    ];

    public static string MenuTitle(int menu) => menu == Timeline ? "Menu A" : "Menu B";
}

/// <summary>
/// Resolve's side of the panel connection. Resolve decides what each knob does through its open bank, so work
/// runs one item at a time and opens the right bank first. Turns made meanwhile add up.
/// </summary>
internal sealed class ResolveApp : IPanelApp, IDisposable
{
    private const float MaxMove = 128;
    private static readonly TimeSpan BankTimeout = TimeSpan.FromSeconds(1.5);
    /// <summary>Resolve needs a moment between showing a menu and accepting its keys.</summary>
    private static readonly TimeSpan KeyDelay = TimeSpan.FromMilliseconds(90);

    private readonly Lock _sync = new();
    private readonly Dictionary<(Panel Panel, int Display, int Row), byte[]> _text = [];
    private readonly Dictionary<Work, double> _moves = [];
    private readonly Channel<Work> _work = Channel.CreateUnbounded<Work>(new() { SingleReader = true });
    private readonly IPluginLogger? _log;
    private readonly Action _changed;
    private volatile IPanelLink? _link;
    private volatile bool _registered;
    private volatile Bank? _last;

    public ResolveApp(IPluginLogger? log, Action changed)
    {
        _log = log;
        _changed = changed;
        _ = Task.Run(WorkAsync);
    }

    private ShownPalette? _openedFrom;

    /// <summary>What Resolve shows on the screen, or null while that is not known.</summary>
    public Func<ShownPalette?> Shown { get; init; } = () => null;

    /// <summary>Opens a palette on the screen. The panel connection only changes what the knobs do.</summary>
    public Action<Bank> ShowOnScreen { get; init; } = _ => { };

    public string AppName => "DaVinci Resolve";
    public bool IsConnected => _registered && _link is not null;

    /// <summary>Encoder counts for one step of a dial.</summary>
    public double KnobStep { get; set; } = 4;
    public double WheelStep { get; set; } = 40;
    public double BalanceStep { get; set; } = 40;

    public double StepFor(ControlKind kind) => kind switch
    {
        ControlKind.Wheel => WheelStep, ControlKind.Balance => BalanceStep, _ => KnobStep
    };

    private sealed record Work(Panel Panel, int Index, bool IsPress, Bank? Bank, BankRule Rule, int? Menu = null, string[]? Labels = null);

    public void Dispose() => _work.Writer.TryComplete();

    public void Turn(Panel panel, int encoder, Bank? bank, BankRule rule, double amount)
    {
        if (!IsConnected || amount == 0) return;
        var work = new Work(panel, encoder, false, bank, rule);
        lock (_sync)
        {
            bool waiting = _moves.TryGetValue(work, out double sum);
            _moves[work] = sum + amount;
            if (waiting) return;
        }
        _work.Writer.TryWrite(work);
    }

    public void Press(Panel panel, int button, Bank? bank, BankRule rule)
    {
        if (IsConnected) _work.Writer.TryWrite(new(panel, button, true, bank, rule));
    }

    public void Run(PanelAction action)
    {
        if (IsConnected) _work.Writer.TryWrite(new(action.Panel, action.Button, true, null, BankRule.Current, action.Menu, action.Labels));
    }

    public void Open(Bank bank)
    {
        // Button -1 only opens the bank.
        if (IsConnected) _work.Writer.TryWrite(new(Panel.Tools, -1, true, bank, BankRule.Exact));
    }

    /// <summary>Goes back to the palette that was used last, or from there to Primary.</summary>
    public void OpenLast()
    {
        if (_last is not { } last) return;
        Open(IsOpen(last) ? Bank.Primary : last);
    }

    /// <summary>Presses a key of the palette that is open, unless it has no name.</summary>
    public void PressToolKey(int key)
    {
        string label = PaletteLabel(key);
        if (label is MoreDials or FirstDials) ToggleDials();
        else if (label.Length > 0) Press(Panel.Tools, KeyOrder(Title(Panel.Tools), key), null, BankRule.Current);
    }

    private async Task WorkAsync()
    {
        await foreach (var work in _work.Reader.ReadAllAsync().ConfigureAwait(false))
        {
            try
            {
                bool ready = await PrepareAsync(work).ConfigureAwait(false);
                double amount = 0;
                if (!work.IsPress)
                    lock (_sync)
                        if (_moves.Remove(work, out amount) && !ready) amount = 0;
                if (!ready || _link is not { } link) continue;
                if (work.Labels is { } labels && !labels.Contains(Label(work.Panel, work.Index), StringComparer.OrdinalIgnoreCase))
                {
                    _log?.Warn($"Resolve shows '{Label(work.Panel, work.Index)}' instead of '{labels[0]}', so it was not pressed.");
                    continue;
                }
                if (!work.IsPress) Move(link, work.Panel, work.Index, amount);
                else if (work.Index >= 0) Pulse(link, work.Panel, work.Index);
            }
            catch (Exception ex) { _log?.Error("A Resolve control failed.", ex); }
        }
    }

    private async Task<bool> PrepareAsync(Work work)
    {
        if (!IsConnected) return false;
        if (work.Menu is { } menu)
        {
            string title = PanelAction.MenuTitle(menu);
            return await PressUntilAsync(work.Panel, menu, () => Title(work.Panel) == title, title).ConfigureAwait(false);
        }
        bool hidden = IsHidden(work);
        var bank = work.Rule switch
        {
            BankRule.Current => null,
            BankRule.AnyPrimary when hidden => Bank.Primary,
            BankRule.AnyPrimary when IsOpen(Bank.Primary) || IsOpen(Bank.PrimaryAdjust) => null,
            BankRule.AnyPrimary => Bank.Primary,
            _ => work.Bank
        };
        if (bank is null) return true;
        if (hidden || (work.IsPress && work.Index < 0)) ShowOnScreen(bank);
        if (IsOpen(bank)) return true;
        if (bank.Key is not { } key) return await FindAsync(bank).ConfigureAwait(false);
        string menuTitle = bank.Menu == Bank.MenuA ? "Master Menu A" : "Master Menu B";
        return await PressUntilAsync(Panel.Tools, bank.Menu, () => Title(Panel.Tools) == menuTitle, menuTitle).ConfigureAwait(false)
               && await PressUntilAsync(Panel.Tools, key, () => IsOpen(bank), bank.Title).ConfigureAwait(false);
    }

    /// <summary>
    /// Whether Resolve shows another palette than the one a dial belongs to, so it has to be opened on the screen too.
    /// True only once until the screen changes, because the screen is read a little later.
    /// </summary>
    private bool IsHidden(Work work)
    {
        if (work.Rule == BankRule.Current || Shown() is not { } shown) return false;
        var bank = work.Rule == BankRule.AnyPrimary ? Bank.Primary : work.Bank;
        if (bank is null || (bank != Bank.Primary && bank != Bank.PrimaryAdjust && bank.Id != "Log")) return false;
        if (shown.Has(bank) || ReferenceEquals(shown, _openedFrom)) return false;
        _openedFrom = shown;
        _log?.Info($"Opens {bank.Name}, because Resolve shows another palette.");
        return true;
    }

    private async Task<bool> FindAsync(Bank bank)
    {
        foreach (var (menu, title) in new[] { (Bank.MenuA, "Master Menu A"), (Bank.MenuB, "Master Menu B") })
        {
            if (!await PressUntilAsync(Panel.Tools, menu, () => Title(Panel.Tools) == title, title).ConfigureAwait(false)) return false;
            // The names are sent after the title.
            await Task.Delay(KeyDelay).ConfigureAwait(false);
            for (int key = 0; key < ToolKeys; key++)
                if (bank.IsNamed(ToolLabel(key)))
                    return await PressUntilAsync(Panel.Tools, key, () => IsOpen(bank), bank.Name).ConfigureAwait(false);
        }
        _log?.Warn($"Resolve does not offer '{bank.Name}' in its panel menus.");
        return false;
    }

    private async Task<bool> PressUntilAsync(Panel panel, int button, Func<bool> done, string expected)
    {
        if (done()) return true;
        if (_link is not { } link) return false;
        Pulse(link, panel, button);
        long deadline = Environment.TickCount64 + (long)BankTimeout.TotalMilliseconds;
        while (!done())
        {
            if (!IsConnected) return false;
            if (Environment.TickCount64 > deadline)
            {
                _log?.Warn($"Resolve did not open '{expected}'; it shows '{Title(Panel.Tools)}' / '{Title(Panel.Knobs)}'.");
                return false;
            }
            await Task.Delay(10).ConfigureAwait(false);
        }
        await Task.Delay(KeyDelay).ConfigureAwait(false);
        return true;
    }

    private bool IsOpen(Bank bank) => bank.IsShown(Title(Panel.Tools), Title(Panel.Knobs));

    private static void Move(IPanelLink link, Panel panel, int encoder, double amount)
    {
        int parts = Math.Max(1, (int)Math.Ceiling(Math.Abs(amount) / MaxMove));
        for (int part = 0; amount != 0 && part < parts; part++)
            link.Send(new MessageBuilder(Outgoing.EncoderChange).Add(panel.Id).Add((uint)encoder).Add((float)(amount / parts)));
    }

    private static void Pulse(IPanelLink link, Panel panel, int button) => link.Send(
        new MessageBuilder(Outgoing.ButtonDown).Add(panel.Id).Add((uint)button),
        new MessageBuilder(Outgoing.ButtonUp).Add(panel.Id).Add((uint)button));

    public void Connected(IPanelLink link)
    {
        lock (_sync) _text.Clear();
        _link = link;
        _registered = true;
        SendStates(link);
        link.Send([.. Panel.All.Select(panel => new MessageBuilder(Outgoing.DisplayRefresh).Add(panel.Id))]);
    }

    public void Disconnected()
    {
        _registered = false;
        _link = null;
        lock (_sync) _text.Clear();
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
                case Incoming.PanelInfoRequest:
                    if (Panel.Find(reader.Word()) is { } asked)
                        link.Send(new MessageBuilder(Outgoing.PanelInfo).Add(asked.Id).Add((uint)asked.Buttons)
                            .Add((uint)asked.Encoders).Add((uint)asked.Displays).Add(Panel.Rows).Add(Panel.Columns));
                    break;
                case Incoming.PanelText:
                    var panel = Panel.Find(reader.Word());
                    uint display = reader.Word(), row = reader.Word(), column = reader.Word();
                    Write(panel, display, row, column, reader.Bytes());
                    break;
                case Incoming.PanelStatesRequest:
                    SendStates(link);
                    break;
                default:
                    // The length of an unknown message is unknown, so the rest of this frame is skipped.
                    return;
            }
        }
    }

    private void Write(Panel? panel, uint display, uint row, uint column, ReadOnlySpan<byte> data)
    {
        if (panel is null || display >= panel.Displays || row >= Panel.Rows || column >= Panel.Columns) return;
        string before = BankTitle;
        lock (_sync)
        {
            var key = (panel, (int)display, (int)row);
            if (!_text.TryGetValue(key, out var line))
            {
                line = new byte[Panel.Columns];
                line.AsSpan().Fill((byte)' ');
                _text[key] = line;
            }
            data = data[..Math.Min(data.Length, Panel.Columns - (int)column)];
            // The top bit marks inverse text.
            for (int index = 0; index < data.Length; index++) line[(int)column + index] = (byte)(data[index] & 0x7F);
        }
        if (BankTitle != before) _moreDials = false;
        if (row == 0 && Bank.Tools.FirstOrDefault(IsOpen) is { } open) _last = open;
        _changed();
    }

    private string Line(Panel panel, int row)
    {
        lock (_sync) return _text.TryGetValue((panel, 0, row), out var line) ? Encoding.ASCII.GetString(line) : "";
    }

    private string Title(Panel panel) => string.Join(' ', Line(panel, 0).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    /// <summary>The bank Resolve has open, as it calls it.</summary>
    public string BankTitle => Title(Panel.Knobs);

    public string KnobLabel(int knob) => Label(Panel.Knobs, knob);

    public const int ToolKeys = 12;

    /// <summary>What a key does in the palette that is open, as Resolve calls it.</summary>
    public string ToolLabel(int key) => Label(Panel.Tools, key);

    /// <summary>
    /// The same for the palette buttons. Primary has none: its keys are mostly resets, which are easy to hit by
    /// mistake while another palette is still opening.
    /// </summary>
    public string PaletteLabel(int key) =>
        Title(Panel.Tools) is var title && (title == Bank.Primary.Title || title == Bank.PrimaryAdjust.Title) ? ""
            : ToolLabel(KeyOrder(title, key)) is { Length: > 0 } label ? label
            : HasMoreDials && Title(Panel.Tools).Length > 0 && key == LastFreeKey() ? (_moreDials ? FirstDials : MoreDials) : "";

    /// <summary>
    /// The key of the panel behind a palette button. A layout often has its way back on the last button, so in Power
    /// Windows, which uses all twelve, Previous is there and not Track Forward.
    /// </summary>
    internal static int KeyOrder(string title, int button) => title != "PowerWindow" ? button : button switch { 7 => 11, 11 => 7, _ => button };

    internal const string MoreDials = "More Dials", FirstDials = "First Dials";
    private volatile bool _moreDials;

    /// <summary>Whether the open palette uses more than the first six knobs.</summary>
    public bool HasMoreDials => Enumerable.Range(6, 6).Any(knob => KnobLabel(knob).Length > 0);

    /// <summary>Lets the first six palette dials control knobs 7 to 12, or goes back.</summary>
    public void ToggleDials()
    {
        _moreDials = !_moreDials && HasMoreDials;
        _changed();
    }

    /// <summary>The knob a palette dial controls now.</summary>
    public int KnobFor(int dial) => _moreDials && dial < 6 ? dial + 6 : dial;

    // Not the last key, because a layout often has its way back there.
    private int LastFreeKey() => Enumerable.Range(0, ToolKeys - 1).LastOrDefault(key => ToolLabel(key).Length == 0, -1);

    // An arrow marks a key that opens another menu.
    private string Label(Panel panel, int slot) => LabelAt(Line(panel, 1 + slot / 3), slot % 3).TrimEnd(' ', '>');

    /// <summary>
    /// A row holds three labels, centered over the knobs. Long ones nearly touch, so each word goes to the
    /// closest knob.
    /// </summary>
    internal static string LabelAt(string line, int slot)
    {
        var words = new List<string>();
        for (int start = 0; start < line.Length;)
        {
            if (line[start] <= ' ') { start++; continue; }
            int end = start;
            while (end < line.Length && line[end] > ' ') end++;
            double center = (start + end - 1) / 2.0;
            int closest = center < 11.5 ? 0 : center < 20.5 ? 1 : 2;
            if (closest == slot) words.Add(line[start..end]);
            start = end;
        }
        return string.Join(' ', words);
    }
}
