using System.Collections.Concurrent;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using LoupixDeck.PluginSdk;

namespace LoupixDeck.Plugin.ColorDials.Resolve;

/// <summary>
/// Reads the numbers in Resolve's Primaries palette the way a screen reader does, because the panel connection
/// does not carry them. Works while Resolve is in front and the palette shows Color Wheels or Color Bars.
/// Has its own thread, so a slow answer never holds up a dial.
/// </summary>
internal sealed class PrimariesReader(IPluginLogger? log, Action changed) : IDisposable
{
    private const int ReadInterval = 80;
    private const int SearchInterval = 2000;

    private static readonly string[] Channels = ["y", "r", "g", "b"];
    private static readonly Dictionary<string, string> Shared = new()
    {
        ["contrastSlider"] = "contrast", ["pivotSlider"] = "pivot", ["satSlider"] = "saturation", ["hueSlider"] = "hue",
        ["lumSlider"] = "luma_mix", ["highSlider"] = "highlights", ["shadowSlider"] = "shadows",
        ["colBoostSlider"] = "color_boost", ["kelvinSlider"] = "temperature", ["midSlider"] = "mid_detail", ["tintSlider"] = "tint"
    };
    private static readonly Dictionary<string, string> WheelFields = new(Shared);
    private static readonly Dictionary<string, string> BarFields = new(Shared);

    static PrimariesReader()
    {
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
    private int _started;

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
        return _values.GetValueOrDefault(field);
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
            long nextSearch = 0;
            while (!_stop.Wait(ReadInterval))
            {
                nint front = _enabled ? Foreground.Window : 0;
                if (front == 0 || (front != window && !Foreground.Belongs(front, "Resolve")))
                {
                    window = 0;
                    texts = null;
                    Clear();
                    continue;
                }
                if (front != window) nextSearch = 0;
                window = front;
                try
                {
                    if (texts is null)
                    {
                        if (Environment.TickCount64 < nextSearch) continue;
                        nextSearch = Environment.TickCount64 + SearchInterval;
                        texts = Find(automation, automation.ElementFromHandle(window));
                    }
                    if (texts is null || !Update(texts))
                    {
                        texts = null;
                        Clear();
                    }
                }
                // The palette closed or was rebuilt while it was being read.
                catch (Exception ex) when (ex is COMException or InvalidCastException or ArgumentException or UnauthorizedAccessException)
                {
                    texts = null;
                    Clear();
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
                : id.EndsWith(".colorWheelsStackedWidget.primaryWidget", StringComparison.Ordinal) ? BarFields : null;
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
