using LoupixDeck.PluginSdk;

namespace LoupixDeck.Plugin.ColorDials;

/// <summary>Something a dial can turn, whichever application it belongs to.</summary>
internal interface IDial
{
    string Id { get; }
    string Name { get; }
    void Turn(int ticks);
    void Reset();
    /// <summary>The live value, or null while it is unknown.</summary>
    AdjustmentValue? Value { get; }
}

/// <summary>How far one step moves a control. Percentages come from the settings page.</summary>
internal sealed class Motion(Func<long> milliseconds)
{
    private readonly Dictionary<string, long> _lastTurn = [];
    private volatile bool _fine;

    private long _latest;

    /// <summary>When any dial was turned last.</summary>
    public long LastTurn => Volatile.Read(ref _latest);

    public double FineFactor { get; set; } = 0.5;
    public double Acceleration { get; set; } = 1;
    public bool Fine { get => _fine; set => _fine = value; }

    /// <summary>
    /// The steps to apply for a turn. A slow turn is exact; a fast one grows up to three times at 100 percent
    /// acceleration. Fine mode never accelerates.
    /// </summary>
    public double Shape(string dial, int ticks)
    {
        long now = milliseconds();
        Volatile.Write(ref _latest, now);
        double elapsed;
        lock (_lastTurn)
        {
            elapsed = _lastTurn.TryGetValue(dial, out long last) ? now - last : double.MaxValue;
            _lastTurn[dial] = now;
        }
        if (_fine) return ticks * FineFactor;
        double perSecond = Math.Abs(ticks) * 1000 / Math.Max(elapsed, 5);
        double speed = Math.Clamp((perSecond - 12) / 40, 0, 1);
        return ticks * (1 + 2 * Acceleration * speed * speed);
    }
}
