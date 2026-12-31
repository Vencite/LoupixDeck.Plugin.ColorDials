using System.Collections.Concurrent;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using LoupixDeck.PluginSdk;

namespace LoupixDeck.Plugin.ColorDials.Resolve;

/// <summary>The palette on the screen. There is a new one each time it changes.</summary>
internal sealed class ShownPalette(bool HasWheels, bool HasLog)
{
    public bool Has(Bank bank) => bank.Id == "Log" ? HasLog : HasWheels;
}

/// <summary>
/// Reads the numbers in Resolve's Primaries palette the way a screen reader does, because the panel connection
/// does not carry them. Needs Color Wheels, Color Bars or Log Wheels open. While another program is in front the last
/// numbers stay, and are still updated if Windows can reach the palette.
/// Has its own thread, so a slow answer never holds up a dial.
/// </summary>
internal sealed class PrimariesReader(IPluginLogger? log, Action changed) : IDisposable
{
    private const int ReadInterval = 30;
    private const int SearchInterval = 400;
    private const int BackgroundInterval = 500;
    private const int LookupInterval = 2000;

    /// <summary>How often the open palette is looked for again. A palette that was left still answers as if it were open.</summary>
    private const int PaletteInterval = 1000;

    /// <summary>How long after a turn the numbers are read at full speed while another program is in front.</summary>
    private const int TurnSettles = 2000;

    private static readonly string[] Channels = ["y", "r", "g", "b"];
    private static readonly Dictionary<string, string> Shared = new()
    {
        ["contrastSlider"] = "contrast", ["pivotSlider"] = "pivot", ["satSlider"] = "saturation", ["hueSlider"] = "hue",
        ["lumSlider"] = "luma_mix", ["highSlider"] = "highlights", ["shadowSlider"] = "shadows",
        ["colBoostSlider"] = "color_boost", ["kelvinSlider"] = "temperature", ["midSlider"] = "mid_detail", ["tintSlider"] = "tint"
    };
    private static readonly Dictionary<string, string> WheelFields = new(Shared);
    private static readonly Dictionary<string, string> BarFields = new(Shared);
    private static readonly Dictionary<string, string> LogFields = new(Shared) { ["lowRangeSlider"] = "low_range", ["highRangeSlider"] = "high_range" };

    /// <summary>The palettes by the name Resolve's interface has for them inside.</summary>
    private static readonly Dictionary<string, Dictionary<string, string>> Palettes = new()
    {
        ["threeWayColorWidget"] = WheelFields, ["primaryWidget"] = BarFields, ["LogGradeColorWidget"] = LogFields
    };

    static PrimariesReader()
    {
        LogFields.Remove("lumSlider");
        foreach (string channel in Channels[1..])
        {
            foreach (string wheel in new[] { "shadow", "midtone", "highlight" })
                LogFields[$"{wheel}{channel.ToUpperInvariant()}LabelSlider"] = $"log{wheel}_{channel}";
            LogFields[$"offset{channel.ToUpperInvariant()}LabelSlider"] = "offset_" + channel;
        }
        string[] barChannels = ["Luminance", "Red", "Green", "Blue"];
        foreach (var (field, bar) in new[] { ("lift", "Black"), ("gamma", "Gamma"), ("gain", "Gain"), ("offset", "Offset") })
            for (int channel = 0; channel < Channels.Length; channel++)
            {
                WheelFields[$"{field}{Channels[channel].ToUpperInvariant()}LabelSlider"] = $"{field}_{Channels[channel]}";
                BarFields[$"label{bar}{barChannels[channel]}Slider"] = $"{field}_{Channels[channel]}";
            }
    }

    private readonly ConcurrentDictionary<string, string> _values = new();
    private readonly ConcurrentDictionary<string, bool> _wanted = new();
    private readonly ManualResetEventSlim _stop = new();
    private volatile bool _enabled = true;
    private volatile bool _forget;
    private int _started;

    // Only the reading thread uses these.
    private string? _palette = "";
    private volatile ShownPalette? _shown;
    private Bank? _open;
    private string? _problem;

    /// <summary>When a dial was turned last, in milliseconds.</summary>
    public Func<long> LastTurn { get; init; } = () => long.MinValue / 2;

    /// <summary>What Resolve shows now, or null while that is not known.</summary>
    public ShownPalette? Shown => _enabled ? _shown : null;

    public bool Enabled
    {
        get => _enabled;
        set
        {
            _enabled = value;
            if (!value) Clear();
        }
    }

    /// <summary>The number as Resolve shows it, or null. Asking for a field also starts reading it.</summary>
    public string? Read(string field)
    {
        if (!_enabled || !OperatingSystem.IsWindows()) return null;
        _wanted[field] = true;
        Start();
        return IsLogLevel(field) ? LogLevel(field, Read) : _values.GetValueOrDefault(field);
    }

    [SupportedOSPlatform("windows")]
    private void Start()
    {
        if (Interlocked.Exchange(ref _started, 1) == 0)
            new Thread(Run) { IsBackground = true, Name = "ColorDials values" }.Start();
    }

    /// <summary>Opens a palette in Resolve's window with the button Resolve has for it.</summary>
    public void Open(Bank bank)
    {
        if (bank.ScreenButton is null || !OperatingSystem.IsWindows()) return;
        _open = bank;
        Start();
    }

    /// <summary>Whether an automation id is the button. In dual screen mode Resolve has other ones, named "...InDSM".</summary>
    internal static bool IsButton(string id, string button) => id[(id.LastIndexOf('.') + 1)..] is var name && (name == button || name == button + "InDSM");

    private void OpenNow(IUIAutomation automation, Bank bank)
    {
        try
        {
            var ids = automation.CreateCacheRequest();
            foreach (int property in new[] { Uia.AutomationIdProperty, Uia.IsOffscreenProperty, Uia.ToggleStateProperty }) ids.AddProperty(property);
            var isCheckBox = automation.CreatePropertyCondition(Uia.ControlTypeProperty, Uia.CheckBoxType);
            var button = Foreground.WindowsOf(Foreground.ProcessOf("Resolve")).SelectMany(window => Elements(automation, window, isCheckBox, ids))
                .FirstOrDefault(element => IsButton(Id(element), bank.ScreenButton!) && !IsHidden(element));
            if (button is null) log?.Info($"Resolve has no button for {bank.Name} on the screen now.");
            // Pressing the button of an open palette could close it.
            else if (button.GetCachedPropertyValue(Uia.ToggleStateProperty) is not 1)
            {
                (button.GetCurrentPattern(Uia.InvokePattern) as IUIAutomationInvokePattern)?.Invoke();
                log?.Info($"Opened {bank.Name} on the screen.");
            }
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException or ArgumentException or UnauthorizedAccessException)
        {
            log?.Warn($"{bank.Name} could not be opened on the screen: {ex.Message}");
        }
    }

    private static bool IsLogLevel(string field) => field.StartsWith("log", StringComparison.Ordinal) && field.EndsWith("_y", StringComparison.Ordinal);

    /// <summary>The Log wheels show no brightness, so their level is the average of the three colors.</summary>
    internal static string? LogLevel(string field, Func<string, string?> read)
    {
        double sum = 0;
        foreach (string channel in Channels[1..])
        {
            if (read(field[..^1] + channel) is not { } text) return null;
            sum += double.Parse(text, CultureInfo.InvariantCulture);
        }
        double level = Math.Round(sum / 3, 2);
        return (level == 0 ? 0 : level).ToString("0.00", CultureInfo.InvariantCulture);
    }

    /// <summary>Drops the numbers, because Resolve closed.</summary>
    public void Forget()
    {
        _forget = true;
        Clear();
    }

    public void Dispose() => _stop.Set();

    [SupportedOSPlatform("windows")]
    private void Run()
    {
        try
        {
            var automation = Uia.Create();
            Dictionary<string, IUIAutomationElement>? texts = null;
            uint process = 0;
            long nextSearch = 0, nextBackground = 0, nextLookup = 0;
            while (!_stop.Wait(ReadInterval))
            {
                if (Interlocked.Exchange(ref _open, null) is { } bank)
                {
                    OpenNow(automation, bank);
                    nextSearch = nextBackground = 0;
                }
                if (_forget || !_enabled)
                {
                    _forget = false;
                    _palette = "";
                    _shown = null;
                    process = 0;
                    texts = null;
                    Clear();
                    if (!_enabled) continue;
                }
                if (process == 0)
                {
                    if (Environment.TickCount64 < nextLookup) continue;
                    nextLookup = Environment.TickCount64 + LookupInterval;
                    if ((process = Foreground.ProcessOf("Resolve")) == 0) continue;
                }
                bool inFront = Foreground.Is("Resolve");
                if (!inFront && Environment.TickCount64 - LastTurn() > TurnSettles)
                {
                    if (Environment.TickCount64 < nextBackground) continue;
                    nextBackground = Environment.TickCount64 + BackgroundInterval;
                }
                try
                {
                    if (Environment.TickCount64 >= nextSearch)
                    {
                        (string? name, texts) = Find(automation, Foreground.WindowsOf(process));
                        nextSearch = Environment.TickCount64 + (texts is null ? SearchInterval : PaletteInterval);
                        Report(name, texts);
                        // Another palette shows other numbers. Those it does not have are not known any more.
                        if (texts is not null && _values.Keys.Where(field => !texts.ContainsKey(field)).ToArray() is { Length: > 0 } gone)
                        {
                            foreach (string field in gone) _values.TryRemove(field, out _);
                            changed();
                        }
                    }
                    if (texts is null || !Update(texts))
                    {
                        if (texts is not null) nextSearch = Math.Min(nextSearch, Environment.TickCount64 + SearchInterval);
                        texts = null;
                        if (inFront) Clear();
                    }
                }
                // The palette closed or was rebuilt while it was being read.
                catch (Exception ex) when (ex is COMException or InvalidCastException or ArgumentException or UnauthorizedAccessException)
                {
                    if (texts is not null) nextSearch = Environment.TickCount64;
                    else nextSearch = Environment.TickCount64 + SearchInterval;
                    if (ex.Message != _problem) log?.Warn("Values could not be read from Resolve: " + (_problem = ex.Message));
                    texts = null;
                    if (inFront) Clear();
                    else process = 0;
                }
            }
        }
        catch (Exception ex) { log?.Error("Live values stopped.", ex); }
        finally { Clear(); }
    }

    /// <summary>Logs which palette the numbers come from, each time that changes.</summary>
    private void Report(string? palette, Dictionary<string, IUIAutomationElement>? texts)
    {
        if (palette is not null) _problem = null;
        if (palette == _palette) return;
        _palette = palette;
        _shown = new(HasWheels: palette is not null and not "LogGradeColorWidget", HasLog: palette == "LogGradeColorWidget");
        if (palette is null || texts is null)
        {
            log?.Info("No palette with values is open in Resolve. Open Color Wheels, Color Bars or Log Wheels.");
            return;
        }
        string[] missing = [.. Palettes[palette].Values.Where(field => field != "offset_y" && !texts.ContainsKey(field)).Distinct()];
        string title = palette switch { "primaryWidget" => "Color Bars", "LogGradeColorWidget" => "Log Wheels", _ => "Color Wheels" };
        log?.Info($"Values come from {title}: {texts.Count} found.");
        if (missing.Length > 0) log?.Warn($"{title} has no value for: {string.Join(", ", missing)}.");
    }

    private void Clear()
    {
        if (_values.IsEmpty) return;
        _values.Clear();
        changed();
    }

    /// <summary>False once a number is gone, so the palette is searched again.</summary>
    private bool Update(Dictionary<string, IUIAutomationElement> texts)
    {
        bool any = false;
        foreach (string field in _wanted.Keys)
        {
            if (!texts.TryGetValue(field, out var text)) continue;
            if (text.GetCurrentPropertyValue(Uia.IsOffscreenProperty) is true
                || Number(text.GetCurrentPropertyValue(Uia.NameProperty)) is not { } number)
                return false;
            if (_values.TryGetValue(field, out string? old) && old == number) continue;
            _values[field] = number;
            any = true;
        }
        if (any) changed();
        return true;
    }

    private static (string? Palette, Dictionary<string, IUIAutomationElement>? Texts) Find(IUIAutomation automation, List<nint> windows)
    {
        var ids = automation.CreateCacheRequest();
        ids.AddProperty(Uia.AutomationIdProperty);
        ids.AddProperty(Uia.IsOffscreenProperty);
        var names = automation.CreateCacheRequest();
        names.AddProperty(Uia.NameProperty);
        var isGroup = automation.CreatePropertyCondition(Uia.ControlTypeProperty, Uia.GroupType);
        var isCustom = automation.CreatePropertyCondition(Uia.ControlTypeProperty, Uia.CustomType);
        var isText = automation.CreatePropertyCondition(Uia.ControlTypeProperty, Uia.TextType);

        // By name only, so it does not matter where the palette is or how large the screen is.
        foreach (var group in windows.SelectMany(window => Elements(automation, window, isGroup, ids)))
        {
            string id = Id(group);
            string name = id[(id.LastIndexOf('.') + 1)..];
            if (!id.EndsWith(".colorWheelsStackedWidget." + name, StringComparison.Ordinal) || !Palettes.TryGetValue(name, out var fields) || IsHidden(group)) continue;

            var found = new Dictionary<string, IUIAutomationElement>();
            foreach (var control in Items(group.FindAllBuildCache(Uia.Descendants, isCustom, ids)))
            {
                string path = Id(control);
                if (IsHidden(control) || !fields.TryGetValue(path[(path.LastIndexOf('.') + 1)..], out string? field)) continue;
                var text = Items(control.FindAllBuildCache(Uia.Children, isText, names))
                    .FirstOrDefault(child => Number(child.GetCachedPropertyValue(Uia.NameProperty)) is not null);
                if (text is not null) found.TryAdd(field, text);
            }
            if (found.Count > 0) return (name, found);
        }
        return (null, null);
    }

    private static IUIAutomationElement[] Elements(IUIAutomation automation, nint window, IUIAutomationCondition condition, IUIAutomationCacheRequest ids)
    {
        try { return [.. Items(automation.ElementFromHandle(window).FindAllBuildCache(Uia.Descendants, condition, ids))]; }
        catch (COMException) { return []; } // This window just closed. The others still count.
    }

    private static string Id(IUIAutomationElement element) => element.GetCachedPropertyValue(Uia.AutomationIdProperty) as string ?? "";
    private static bool IsHidden(IUIAutomationElement element) => element.GetCachedPropertyValue(Uia.IsOffscreenProperty) is true;

    private static IEnumerable<IUIAutomationElement> Items(IUIAutomationElementArray? array)
    {
        int count = array?.GetLength() ?? 0;
        for (int index = 0; index < count; index++) yield return array!.GetElement(index);
    }

    private static string? Number(object? value) =>
        value is string text && double.TryParse(text = text.Trim(), NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture, out _) ? text : null;
}
