namespace LoupixDeck.Plugin.ColorDials;

/// <summary>Six dials that change together, for the Bank Dial commands.</summary>
internal sealed record DialBank(string Id, string Name, IReadOnlyList<IDial> Dials);

internal sealed class DialBanks(IReadOnlyList<DialBank> banks, Action changed)
{
    public const int Size = 6;
    private int _current;

    public IReadOnlyList<DialBank> All => banks;
    public DialBank Current => banks[Volatile.Read(ref _current)];

    public void Select(string id)
    {
        for (int index = 0; index < banks.Count; index++)
            if (banks[index].Id == id) Set(index);
    }

    public void Move(int by) => Set((Volatile.Read(ref _current) + by + banks.Count) % banks.Count);

    private void Set(int index)
    {
        Volatile.Write(ref _current, index);
        changed();
    }
}
