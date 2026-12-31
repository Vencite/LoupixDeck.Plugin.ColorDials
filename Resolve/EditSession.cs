using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using LoupixDeck.PluginSdk;

namespace LoupixDeck.Plugin.ColorDials.Resolve;

/// <summary>
/// The Edit page. The panel connection does not reach clips, so this uses Resolve's scripting, through the
/// interpreter Resolve installs next to itself. It runs as a child process, so a fault in it cannot stop LoupixDeck.
/// Turns made while Resolve is busy add up.
/// </summary>
internal sealed class EditSession(IPluginLogger? log, Func<bool> isResolveRunning, Action changed) : IDisposable
{
    private const int PollInterval = 400, FastPollInterval = 100;
    /// <summary>The tile is drawn at least this often while it is on the display, in milliseconds.</summary>
    private const int GradeWanted = 12000;
    private const int GradeInterval = 100, LongestGradePause = 1000;
    /// <summary>How long after a turn the values are still read when Resolve is not in front.</summary>
    private const int TurnSettles = 3000;
    private static readonly TimeSpan AnswerTimeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(5);

    private readonly Lock _sync = new();
    private readonly Dictionary<string, double> _turns = [];
    private readonly ConcurrentQueue<string> _requests = new();
    private readonly SemaphoreSlim _wake = new(0);
    private readonly CancellationTokenSource _stop = new();
    private volatile IReadOnlyDictionary<string, string> _values = new Dictionary<string, string>();
    private volatile bool _wanted;
    private volatile string? _problem;
    private int _started;
    private Process? _process;
    private readonly string _lut = Path.Combine(Path.GetTempPath(), $"ColorDials-{Environment.ProcessId}-grade");
    private volatile double[]? _grade;
    private long _gradeWantedAt = -GradeWanted, _nextGradeAt, _gradeReadAt;
    private string _gradeClip = "";

    public string? Problem => _problem;

    /// <summary>When a dial was turned last, in milliseconds.</summary>
    public Func<long> LastTurn { get; init; } = () => 0;

    /// <summary>What the grade of the clip does to a gray ramp: red, green and blue for each step.</summary>
    public double[]? Grade => _grade;

    /// <summary>Keeps <see cref="Grade"/> up to date for a while.</summary>
    public void WatchGrade()
    {
        _wanted = true;
        Volatile.Write(ref _gradeWantedAt, Environment.TickCount64);
        Start();
    }

    /// <summary>A property of the current clip. Asking also starts reading it.</summary>
    public double? Read(string property) =>
        double.TryParse(ReadText(property), NumberStyles.Float, CultureInfo.InvariantCulture, out double value) ? value : null;

    /// <summary>The same for a text, such as the name of the clip. Empty while it is not known.</summary>
    public string ReadText(string property)
    {
        _wanted = true;
        Start();
        return _values.GetValueOrDefault(property, "");
    }

    /// <summary>Adds to what is waiting for <paramref name="request"/>, a format with one place for the amount.</summary>
    public void Turn(string request, double amount)
    {
        if (amount == 0) return;
        lock (_sync) _turns[request] = _turns.GetValueOrDefault(request) + amount;
        Wake();
    }

    public void Send(string request)
    {
        _requests.Enqueue(request);
        Wake();
    }

    private void Wake()
    {
        Start();
        _wake.Release();
    }

    private void Start()
    {
        if (OperatingSystem.IsWindows() && Interlocked.Exchange(ref _started, 1) == 0) _ = Task.Run(RunAsync);
    }

    public void Dispose()
    {
        _stop.Cancel();
        Close();
    }

    private async Task RunAsync()
    {
        long retryAt = 0;
        try
        {
            while (true)
            {
                await _wake.WaitAsync(Environment.TickCount64 - LastUse() < TurnSettles ? FastPollInterval : PollInterval, _stop.Token).ConfigureAwait(false);
                while (_wake.Wait(0)) { }
                var work = Take();
                if (!isResolveRunning())
                {
                    Close();
                    Show([]);
                    continue;
                }
                if (Environment.TickCount64 < retryAt) continue;
                if (work.Count == 0 && _wanted && (Foreground.Is("Resolve") || Environment.TickCount64 - LastTurn() < TurnSettles)) work.Add("get");
                try
                {
                    foreach (string request in work) Accept(request, await AskAsync(request).ConfigureAwait(false));
                    if (work.Contains("get")) await ReadGradeAsync().ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or TimeoutException or InvalidOperationException or System.ComponentModel.Win32Exception)
                {
                    Close();
                    Show([]);
                    retryAt = Environment.TickCount64 + (long)RetryDelay.TotalMilliseconds;
                    Report("Resolve's script interpreter did not answer: " + ex.Message);
                }
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { log?.Error("The Edit controls stopped.", ex); }
        finally { Close(); }
    }

    /// <summary>
    /// Resolve can only write the grade to a file, so this happens while the tile is shown and something may have
    /// changed, and takes no more than a small part of Resolve's time.
    /// </summary>
    private async Task ReadGradeAsync()
    {
        long now = Environment.TickCount64;
        if (now < _nextGradeAt || now - Volatile.Read(ref _gradeWantedAt) > GradeWanted) return;
        string clip = ReadText("track") + ReadText("clip");
        if (_grade is not null && clip == _gradeClip && !MayHaveChanged(_gradeReadAt, LastUse())) return;
        var watch = Stopwatch.StartNew();
        string answer = await AskAsync("lut " + Uri.EscapeDataString(_lut)).ConfigureAwait(false);
        _gradeReadAt = now;
        _nextGradeAt = now + Math.Clamp(6 * watch.ElapsedMilliseconds, GradeInterval, LongestGradePause);
        _gradeClip = clip;
        double[]? grade = answer.StartsWith("ok", StringComparison.Ordinal) ? GrayRamp(File.ReadLines(_lut + ".cube")) : null;
        if (grade is null ? _grade is null : _grade?.SequenceEqual(grade) == true) return;
        _grade = grade;
        changed();
    }

    private long LastUse() => Math.Max(Environment.TickCount64 - Foreground.IdleTime, LastTurn());

    /// <summary>Whether the last use of a dial or the mouse is newer than the last read. Resolve needs a moment to apply it.</summary>
    internal static bool MayHaveChanged(long readAt, long usedAt) => usedAt + 1500 > readAt;

    /// <summary>The gray steps of a 3D LUT, where red changes fastest.</summary>
    internal static double[]? GrayRamp(IEnumerable<string> lines)
    {
        int size = 0, row = 0;
        var ramp = new List<double>();
        foreach (string line in lines)
        {
            if (line.StartsWith("LUT_3D_SIZE ", StringComparison.Ordinal)) int.TryParse(line[12..], out size);
            if (size < 2 || line.Length == 0 || !(char.IsAsciiDigit(line[0]) || line[0] == '-')) continue;
            if (row++ % (1 + size + size * size) != 0) continue;
            foreach (string part in line.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                if (double.TryParse(part, NumberStyles.Float, CultureInfo.InvariantCulture, out double value)) ramp.Add(value);
        }
        return size >= 2 && ramp.Count == size * 3 ? [.. ramp] : null;
    }

    private List<string> Take()
    {
        var work = new List<string>();
        lock (_sync)
        {
            foreach (var (request, amount) in _turns)
            {
                // The playhead moves by whole steps; the rest waits for the next turn.
                double now = request.EndsWith("{0:0}", StringComparison.Ordinal) ? Math.Truncate(amount) : amount;
                if (now != 0) work.Add(string.Format(CultureInfo.InvariantCulture, request, now));
                _turns[request] = amount - now;
            }
        }
        while (_requests.TryDequeue(out string? request)) work.Add(request);
        return work;
    }

    private void Accept(string request, string answer)
    {
        if (answer.StartsWith("error ", StringComparison.Ordinal))
        {
            string reason = answer[6..];
            Report(reason == "scripting is off"
                ? "Set Preferences > System > General > External scripting using to Local in Resolve."
                : reason);
            if (request == "get") Show([]);
            return;
        }
        Report(null);
        var values = request == "get" ? [] : new Dictionary<string, string>(_values);
        if (request != "get" && !answer.Contains('=')) return;
        foreach (string pair in answer[2..].Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            int split = pair.IndexOf('=');
            if (split > 0) values[pair[..split]] = Uri.UnescapeDataString(pair[(split + 1)..]);
        }
        Show(values);
    }

    private void Report(string? problem)
    {
        if (_problem == problem) return;
        _problem = problem;
        if (problem is not null) log?.Warn("Edit: " + problem);
    }

    private void Show(Dictionary<string, string> values)
    {
        var old = _values;
        if (old.Count == values.Count && old.All(pair => values.TryGetValue(pair.Key, out string? value) && value == pair.Value)) return;
        _values = values;
        changed();
    }

    private async Task<string> AskAsync(string request)
    {
        var process = _process ??= Launch();
        await process.StandardInput.WriteLineAsync(request).ConfigureAwait(false);
        await process.StandardInput.FlushAsync().ConfigureAwait(false);
        while (true)
        {
            string line = await process.StandardOutput.ReadLineAsync(_stop.Token).AsTask().WaitAsync(AnswerTimeout, _stop.Token).ConfigureAwait(false)
                          ?? throw new IOException("it closed");
            // The interpreter prints a banner first.
            int start = line.IndexOf('@');
            if (start >= 0) return line[(start + 1)..].TrimEnd();
        }
    }

    private static Process Launch()
    {
        string script = Path.Combine(Path.GetTempPath(), $"ColorDials-{Environment.ProcessId}.lua");
        using (var source = typeof(EditSession).Assembly.GetManifestResourceStream("edit.lua")!)
        using (var target = File.Create(script)) source.CopyTo(target);
        var start = new ProcessStartInfo(Interpreter())
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true
        };
        foreach (string argument in new[] { "-l", "lua", script }) start.ArgumentList.Add(argument);
        return Process.Start(start) ?? throw new InvalidOperationException("it did not start");
    }

    private static string Interpreter()
    {
        const string file = "fuscript.exe";
        foreach (var process in Process.GetProcessesByName("Resolve"))
            using (process)
                try
                {
                    if (Path.GetDirectoryName(process.MainModule?.FileName) is { } folder && File.Exists(Path.Combine(folder, file)))
                        return Path.Combine(folder, file);
                }
                catch (System.ComponentModel.Win32Exception) { } // Resolve runs as administrator; try the usual folder.
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Blackmagic Design", "DaVinci Resolve", file);
    }

    private void Close()
    {
        if (Interlocked.Exchange(ref _process, null) is not { } process) return;
        using (process)
            try
            {
                if (!process.HasExited) process.Kill();
            }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { }
        try
        {
            File.Delete(Path.Combine(Path.GetTempPath(), $"ColorDials-{Environment.ProcessId}.lua"));
            File.Delete(_lut + ".cube");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}

/// <summary>A dial for one property of the current clip. <paramref name="Request"/> takes the amount of a turn.</summary>
internal sealed record EditControl(string Id, string Name, string Property, string Request, double Step, string Reset,
    double Low, double High, string Format)
{
    public static readonly IReadOnlyList<EditControl> All =
    [
        new("Edit.Zoom", "Zoom", "ZoomX", "zoom {0:0.######}", 0.01, "set 1 ZoomX ZoomY", 0, 2, "0.00"),
        Add("PositionX", "Position X", "Pan", 2, -2000, 2000, "0", -100000, 100000),
        Add("PositionY", "Position Y", "Tilt", 2, -2000, 2000, "0", -100000, 100000),
        // Negative angles turn the picture clockwise.
        Add("Rotation", "Rotation", "RotationAngle", -0.1, -180, 180, "0.0", -360, 360),
        Add("Opacity", "Opacity", "Opacity", 1, 0, 100, "0", 0, 100, 100),
        Add("CropLeft", "Crop Left", "CropLeft", 2, 0, 2000, "0", 0, 100000),
        Add("CropRight", "Crop Right", "CropRight", 2, 0, 2000, "0", 0, 100000),
        Add("CropTop", "Crop Top", "CropTop", 2, 0, 2000, "0", 0, 100000),
        Add("CropBottom", "Crop Bottom", "CropBottom", 2, 0, 2000, "0", 0, 100000),
        Add("Pitch", "Pitch", "Pitch", 0.005, -1.5, 1.5, "0.000", -1.5, 1.5),
        Add("Yaw", "Yaw", "Yaw", 0.005, -1.5, 1.5, "0.000", -1.5, 1.5)
    ];

    private static EditControl Add(string id, string name, string property, double step, double low, double high, string format,
        double lowest, double highest, double normal = 0) =>
        new("Edit." + id, name, property, FormattableString.Invariant($"add {property} {{0:0.######}} {lowest} {highest}"), step,
            FormattableString.Invariant($"set {normal} {property}"), low, high, format);
}

internal sealed class EditDial(EditControl control, EditSession session, Motion motion, Func<double> speed) : IDial
{
    public string Id => control.Id;
    public string Name => control.Name;

    public void Turn(int ticks) =>
        session.Turn(control.Request, motion.Shape(Id, ticks) * control.Step * speed());

    public void Reset() => session.Send(control.Reset);

    public AdjustmentValue? Value => session.Read(control.Property) is { } value
        ? new(Math.Clamp((value - control.Low) / (control.High - control.Low), 0, 1),
            value.ToString(control.Format, CultureInfo.InvariantCulture))
        : null;
}

/// <summary>Moves the playhead by whole frames.</summary>
internal sealed class JogDial(EditSession session, Motion motion) : IDial
{
    public string Id => "Edit.Jog";
    public string Name => "Frame Jog";
    public void Turn(int ticks) => session.Turn("jog {0:0}", motion.Shape(Id, ticks));
    public void Reset() { }
    public AdjustmentValue? Value => null;
}

/// <summary>Moves the playhead from cut to cut, over all video tracks that are on.</summary>
internal sealed class CutDial(EditSession session) : IDial
{
    public string Id => "Edit.JumpCuts";
    public string Name => "Jump Cuts";
    public void Turn(int ticks) => session.Turn("go cut {0:0}", ticks);
    public void Reset() { }
    public AdjustmentValue? Value => null;
}

/// <summary>Moves the playhead from marker to marker. A press picks the color to stop at.</summary>
internal sealed class MarkerDial(EditSession session) : IDial
{
    public string Id => "Edit.JumpMarkers";
    public string Name => session.ReadText("filter") is { Length: > 0 } color ? color : "All";
    public void Turn(int ticks) => session.Turn("go marker {0:0}", ticks);
    public void Reset() => session.Send("filter");
    public AdjustmentValue? Value => null;
}
