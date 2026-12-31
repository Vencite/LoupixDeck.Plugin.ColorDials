using System.Buffers.Binary;

namespace LoupixDeck.Plugin.ColorDials.Tangent;

/// <summary>The panels we present, with the shape each one reports when the application asks.</summary>
internal sealed record Panel(uint Kind, int Buttons, int Encoders, int Displays)
{
    public const int Rows = 5;
    public const int Columns = 32;

    public static readonly Panel Wheels = new(0x0C, 8, 9, 1);
    public static readonly Panel Transport = new(0x0D, 21, 3, 2);
    public static readonly Panel Knobs = new(0x0E, 14, 12, 1);
    public static readonly Panel Tools = new(0x0F, 14, 0, 1);
    public static readonly IReadOnlyList<Panel> All = [Wheels, Transport, Knobs, Tools];

    public uint Id => (Kind << 16) | 1;
    public static Panel? Find(uint id) => All.FirstOrDefault(panel => panel.Id == id);
}

/// <summary>Messages we send. The value is the first word of the message.</summary>
internal enum Outgoing : uint
{
    Announce = 0x01, ParameterChange = 0x02, ParameterReset = 0x03, ParameterRequest = 0x04,
    ActionOn = 0x08, ActionOff = 0x0B,
    PanelInfo = 0x30, ButtonDown = 0x31, ButtonUp = 0x32, EncoderChange = 0x33, DisplayRefresh = 0x34,
    PanelState = 0x35
}

/// <summary>Messages the application sends.</summary>
internal enum Incoming : uint
{
    Register = 0x81, ParameterValue = 0x82, MenuText = 0x83, AllChanged = 0x84, ModeChanged = 0x85, DisplayText = 0x86,
    PanelInfoRequest = 0xA0, PanelText = 0xA1, PanelStatesRequest = 0xA5
}

/// <summary>Builds one message. Every number is big-endian.</summary>
internal sealed class MessageBuilder
{
    private readonly MemoryStream _body = new();

    public MessageBuilder(Outgoing type) => Add((uint)type);

    public MessageBuilder Add(uint value)
    {
        Span<byte> word = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(word, value);
        _body.Write(word);
        return this;
    }

    public MessageBuilder Add(float value) => Add(BitConverter.SingleToUInt32Bits(value));

    /// <summary>The message with its length in front, ready for the socket.</summary>
    public byte[] ToFrame()
    {
        var frame = new byte[4 + _body.Length];
        BinaryPrimitives.WriteUInt32BigEndian(frame, (uint)_body.Length);
        _body.GetBuffer().AsSpan(0, (int)_body.Length).CopyTo(frame.AsSpan(4));
        return frame;
    }
}

/// <summary>Reads one received message. A field that runs past the end throws <see cref="InvalidDataException"/>.</summary>
internal ref struct MessageReader(ReadOnlySpan<byte> body)
{
    private ReadOnlySpan<byte> _rest = body;

    public readonly bool AtEnd => _rest.IsEmpty;
    public uint Word() => BinaryPrimitives.ReadUInt32BigEndian(Take(4));
    public float Float() => BitConverter.UInt32BitsToSingle(Word());
    public ReadOnlySpan<byte> Bytes() => Take(Word());
    public string Text() => System.Text.Encoding.UTF8.GetString(Bytes());

    private ReadOnlySpan<byte> Take(uint count)
    {
        if (count > _rest.Length) throw new InvalidDataException("Truncated panel message.");
        var taken = _rest[..(int)count];
        _rest = _rest[(int)count..];
        return taken;
    }
}
