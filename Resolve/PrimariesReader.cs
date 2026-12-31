using System.Collections.Concurrent;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using LoupixDeck.PluginSdk;

namespace LoupixDeck.Plugin.ColorDials.Resolve;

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

    static PrimariesReader()
    {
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

    /// <summary>When a dial was turned last, in milliseconds.</summary>
    public Func<long> LastTurn { get; init; } = () => long.MinValue / 2;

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
        if (Interlocked.Exchange(ref _started, 1) == 0)
            new Thread(Run) { IsBackground = true, Name = "ColorDials values" }.Start();
        return IsLogLevel(field) ? LogLevel(field, Read) : _values.GetValueOrDefault(field);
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
            nint window = 0;
            long nextSearch = 0, nextBackground = 0, nextLookup = 0;
            while (!_stop.Wait(ReadInterval))
            {
                if (_forget || !_enabled)
                {
                    _forget = false;
                    window = 0;
                    texts = null;
                    Clear();
                    if (!_enabled) continue;
                }
                nint front = Foreground.Window;
                bool inFront = front != 0 && (front == window || Foreground.Belongs(front, "Resolve"));
                if (inFront && front != window)
                {
                    window = front;
                    texts = null;
                    nextSearch = 0;
                }
                // Resolve may be open behind another program since before the plugin started.
                if (window == 0 && Environment.TickCount64 >= nextLookup)
                {
                    nextLookup = Environment.TickCount64 + LookupInterval;
                    window = Foreground.MainWindowOf("Resolve");
                }
                if (window == 0) continue;
                if (!inFront && Environment.TickCount64 - LastTurn() > TurnSettles)
                {
                    if (Environment.TickCount64 < nextBackground) continue;
                    nextBackground = Environment.TickCount64 + BackgroundInterval;
                }
                try
                {
                    if (texts is null)
                    {
                        if (Environment.TickCount64 < nextSearch) continue;
                        nextSearch = Environment.TickCount64 + SearchInterval;
                        texts = Find(automation, automation.ElementFromHandle(window));
                        // Another palette shows other numbers. Those it does not have are not known any more.
                        if (texts is not null && _values.Keys.Where(field => !texts.ContainsKey(field)).ToArray() is { Length: > 0 } gone)
                        {
                            foreach (string field in gone) _values.TryRemove(field, out _);
                            changed();
                        }
                    }
                    if (texts is null || !Update(texts))
                    {
                        texts = null;
                        if (inFront) Clear();
                    }
                }
                // The palette closed or was rebuilt while it was being read.
                catch (Exception ex) when (ex is COMException or InvalidCastException or ArgumentException or UnauthorizedAccessException)
                {
                    texts = null;
                    if (inFront) Clear();
                    else window = 0;
                }
            }
        }
        catch (Exception ex) { log?.Error("Live values stopped.", ex); }
        finally { Clear(); }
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

    private static Dictionary<string, IUIAutomationElement>? Find(IUIAutomation automation, IUIAutomationElement window)
    {
        var ids = automation.CreateCacheRequest();
        ids.AddProperty(Uia.AutomationIdProperty);
        ids.AddProperty(Uia.IsOffscreenProperty);
        var names = automation.CreateCacheRequest();
        names.AddProperty(Uia.NameProperty);
        var isGroup = automation.CreatePropertyCondition(Uia.ControlTypeProperty, Uia.GroupType);
        var isCustom = automation.CreatePropertyCondition(Uia.ControlTypeProperty, Uia.CustomType);
        var isText = automation.CreatePropertyCondition(Uia.ControlTypeProperty, Uia.TextType);

        foreach (var group in Items(window.FindAllBuildCache(Uia.Descendants, isGroup, ids)))
        {
            string id = Id(group);
            var fields = id.EndsWith(".colorWheelsStackedWidget.threeWayColorWidget", StringComparison.Ordinal) ? WheelFields
                : id.EndsWith(".colorWheelsStackedWidget.primaryWidget", StringComparison.Ordinal) ? BarFields
                : id.EndsWith(".colorWheelsStackedWidget.LogGradeColorWidget", StringComparison.Ordinal) ? LogFields : null;
            if (fields is null || IsHidden(group)) continue;

            var found = new Dictionary<string, IUIAutomationElement>();
            foreach (var control in Items(group.FindAllBuildCache(Uia.Descendants, isCustom, ids)))
            {
                string path = Id(control);
                if (IsHidden(control) || !fields.TryGetValue(path[(path.LastIndexOf('.') + 1)..], out string? field)) continue;
                var text = Items(control.FindAllBuildCache(Uia.Children, isText, names))
                    .FirstOrDefault(child => Number(child.GetCachedPropertyValue(Uia.NameProperty)) is not null);
                if (text is not null) found.TryAdd(field, text);
            }
            if (found.Count > 0) return found;
        }
        return null;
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
