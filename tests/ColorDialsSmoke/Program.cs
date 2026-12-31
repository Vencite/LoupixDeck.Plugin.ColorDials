using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using LoupixDeck.Plugin.ColorDials;
using LoupixDeck.Plugin.ColorDials.CaptureOne;
using LoupixDeck.Plugin.ColorDials.Commands;
using LoupixDeck.Plugin.ColorDials.Resolve;
using LoupixDeck.Plugin.ColorDials.Tangent;
using LoupixDeck.PluginSdk;

var plugin = new ColorDialsPlugin();
using var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "plugin.json")));
string Manifest(string key) => manifest.RootElement.GetProperty(key).GetString()!;
Check(plugin.Metadata.Id == Manifest("id") && plugin.Metadata.Name == Manifest("name")
      && plugin.Metadata.Version.ToString() == Manifest("version") && plugin.Metadata.SdkVersion.ToString() == Manifest("sdkVersion"),
    "Metadata matches plugin.json.");

Check(ResolveControl.All.Select(control => control.Id).Distinct().Count() == ResolveControl.All.Count, "Control IDs are unique.");
Check(ResolveControl.All.All(control => control.Encoder < control.Panel.Encoders && control.ResetButton < control.Panel.Buttons),
    "Every control exists on its panel.");

const string offsets = " R Offset   G Offset   B Offset  ";
const string crowded = " Shadows Midtone Detail   Tint  ";
Check(Labels(offsets) == "R Offset|G Offset|B Offset" && Labels(crowded) == "Shadows|Midtone Detail|Tint", "Labels go to their knobs.");
Check(Labels("Saturation    Hue  Master Offset") == "Saturation|Hue|Master Offset", "A label at the edge keeps both words.");

long clock = 0;
var motion = new Motion(() => clock);
Check(motion.Shape("a", 1) == 1, "A single step is exact.");
clock += 500;
Check(motion.Shape("a", -1) == -1, "Slow steps stay exact.");
clock += 5;
Check(motion.Shape("a", 1) == 3, "Fast steps are accelerated.");
motion.Fine = true;
clock += 5;
Check(motion.Shape("a", 2) == 1, "Fine mode ignores speed.");
motion.Fine = false;

int port = FreePort();
bool captureOneInFront = true;
using var resolve = new ResolveApp(null, () => { });
var captureOne = new CaptureOneApp(() => { }, () => captureOneInFront);
using var hub = new TangentHub([resolve, captureOne], new ConsoleLog(), () => { }, port);
hub.Start();

plugin.BuildCommands(resolve, captureOne, new PrimariesReader(null, () => { }));
var descriptors = plugin.GetCommands().Select(command => command.Descriptor).ToArray();
var menu = (await plugin.GetMenuNodes(ButtonTargets.RotaryEncoder)).Single();
Check(descriptors.All(command => command.Group == menu.Name) && descriptors.Select(command => command.CommandName).Distinct().Count() == descriptors.Length,
    "All commands are in one group and have unique names.");
Check(menu.Children.SelectMany(folder => folder.Children).Select(node => node.CommandName).Order()
    .SequenceEqual(descriptors.Where(command => command.HiddenFromMenu).Select(command => command.CommandName).Order()),
    "Every command is in one folder, or directly in the group.");
var buttonMenu = (await plugin.GetMenuNodes(ButtonTargets.TouchButton)).Single();
Check(buttonMenu.Children.Any() && buttonMenu.Children.SelectMany(folder => folder.Children).All(node => node.CommandName is not ("ColorDials.Contrast" or "ColorDials.Native1" or "ColorDials.Bank1")),
    "Buttons are not offered dials.");
Console.WriteLine("    " + string.Join(", ", menu.Children.Select(folder => $"{folder.Name} {folder.Children.Count}")));

using (var fake = await FakeResolve.ConnectAsync(port))
{
    await Until(() => resolve.IsConnected && resolve.BankTitle == "Primary", "Resolve registers and sends its labels.");
    await Until(() => resolve.KnobLabel(3) == "Contrast", "Native labels arrive.");

    var steady = new Motion(() => clock += 1000);
    ResolveDial Dial(string id) => new(ResolveControl.Get(id), resolve, steady, _ => "1.25");
    Dial("Contrast").Turn(2);
    await Until(() => fake.Moved("Primary/Contrast") == 8, "A knob in the open bank turns.");
    Dial("Gain").Turn(-1);
    await Until(() => fake.Moved("Gain ring") == -40, "A wheel turns.");
    Dial("LiftBalanceX").Turn(1);
    await Until(() => fake.Moved("ball 0") == 36.252 && fake.Moved("ball 1") == -16.905, "Balance X is straightened.");
    Dial("GammaBalanceY").Turn(1);
    await Until(() => fake.Moved("ball 3") == 8.998 && fake.Moved("ball 4") == 38.975, "Balance Y is straightened.");
    for (int turn = 0; turn < 5; turn++) Dial("Temperature").Turn(1);
    await Until(() => fake.Moved("Primary Adj/Temp") == 20, "Turns made while the bank opens add up.");
    Check(fake.Bank == "Primary Adj", "The right bank was opened.");
    Dial("Pivot").Reset();
    await Until(() => fake.Pressed.Contains("Primary/Pivot"), "Reset opens its bank first.");
    Dial("Lift").Reset();
    Dial("LiftBalanceX").Reset();
    await Until(() => fake.Pressed.Contains("Wheel 2") && fake.Pressed.Contains("Wheel 1"), "Wheel level and color reset separately.");

    resolve.Open(Bank.Tools.First(bank => bank.Id == "Log"));
    await Until(() => fake.Bank == "Log", "A palette opens.");
    Dial("Lift").Turn(1);
    await Until(() => fake.Bank == "Primary" && fake.Moved("Lift ring") == 40, "Lift leaves the Log bank first.");

    resolve.Run(PanelAction.All.First(action => action.Id == "NextNode"));
    await Until(() => fake.Pressed.Contains("Menu B/10"), "A node action goes through its menu.");
    Check(Dial("Contrast").Value is { Text: "1.25", Normalized: 0.625 }, "A value has text and a position.");
    var context = new CommandContext { Parameters = [], Target = ButtonTargets.RotaryEncoder, Host = null! };
    string? number = "1.25";
    var bankDial = new DialCommand("t", "t", "t", "t", () => new ResolveDial(ResolveControl.Get("Contrast"), resolve, steady, _ => number));
    Check(bankDial.GetValue(context) is { Text: "Contrast 1.25", Normalized: 0.625 }, "A bank dial has a name, a number and a position.");
    number = "1.30";
    Check(bankDial.IsStale(), "A changed number asks for a redraw.");
    number = null;
    Check(bankDial.GetValue(context) is null && bankDial.GetValueText(context) == "Contrast", "Without a number only the name is shown.");
    var knob = new NativeDial(3, resolve, steady, field => field == "contrast" ? "1.25" : null);
    Check(knob.Value is { Text: "1.25" }, "A native knob in a Primary bank has its value.");

    fake.Deaf = true;
    Dial("Tint").Turn(1);
    await Task.Delay(1800);
    fake.Deaf = false;
    Dial("Contrast").Turn(1);
    await Until(() => fake.Moved("Primary/Contrast") == 12, "The dials recover when Resolve did not answer.");
    Check(fake.Moved("Primary Adj/Tint") == 0, "A turn whose bank never opened is dropped, not sent elsewhere.");
}
await Until(() => !resolve.IsConnected, "Closing Resolve is noticed.");
using (await FakeResolve.ConnectAsync(port)) await Until(() => resolve.IsConnected, "Resolve can connect again.");

using (var fake = await FakeCaptureOne.ConnectAsync(port))
{
    await Until(() => captureOne.IsConnected, "Capture One connects.");
    var dial = new CaptureOneDial(CaptureOneParameter.All.First(p => p.Id == "Exposure"), captureOne, new Motion(() => clock += 1000));
    dial.Turn(2);
    await Until(() => dial.Value?.Text == "0.10", "Capture One reports the new value.");
    captureOneInFront = false;
    dial.Turn(2);
    captureOneInFront = true;
    dial.Reset();
    await Until(() => dial.Value?.Text == "0.00", "Reset is reported too.");
    Check(fake.Changes == 1, "Turns are ignored while another window is in front.");
}

using (var stranger = await FakeApp.OpenAsync(port, "Something Else")) Check(await stranger.ClosedAsync(), "Unknown applications are refused.");

using var blocked = new TangentHub([], null, () => { }, port);
blocked.Start();
await Until(() => blocked.Problem?.Contains("in use") == true, "A taken port is reported.");
Console.WriteLine("ColorDials smoke check passed.");

static string Labels(string line) => string.Join('|', Enumerable.Range(0, 3).Select(slot => ResolveApp.LabelAt(line, slot)));

static void Check(bool ok, string what)
{
    if (!ok) throw new InvalidOperationException("Failed: " + what);
    Console.WriteLine("ok  " + what);
}

static async Task Until(Func<bool> ok, string what)
{
    for (int wait = 0; wait < 300 && !ok(); wait++) await Task.Delay(10);
    Check(ok(), what);
}

static int FreePort()
{
    using var listener = new TcpListener(IPAddress.Loopback, 0);
    listener.Start();
    return ((IPEndPoint)listener.LocalEndpoint).Port;
}

internal sealed class ConsoleLog : IPluginLogger
{
    public void Info(string message) => Console.WriteLine("    " + message);
    public void Warn(string message) => Console.WriteLine("    warning: " + message);
    public void Error(string message, Exception? exception = null) => Console.WriteLine($"    error: {message} {exception}");
}

internal class FakeApp : IDisposable
{
    private TcpClient _socket = new();
    private NetworkStream _stream = null!;

    public static async Task<FakeApp> OpenAsync(int port, string name) => await new FakeApp().StartAsync(port, name);

    protected async Task<FakeApp> StartAsync(int port, string name)
    {
        uint[]? hello = null;
        // WSL needs a moment to route a new port and refuses or resets connections until then.
        for (int attempt = 0; hello is null; attempt++)
        {
            try
            {
                await _socket.ConnectAsync(IPAddress.Loopback, port);
                _stream = _socket.GetStream();
                hello = await ReadAsync() ?? throw new IOException("Closed before the announcement.");
            }
            catch (Exception ex) when (ex is SocketException or IOException && attempt < 100)
            {
                _socket.Dispose();
                _socket = new();
                await Task.Delay(20);
            }
        }
        if (hello[0] != 1 || hello[1] != 14 || hello[2] != 4 || hello.Length != 11) throw new InvalidOperationException("Bad announcement.");
        Send([0x81u, name, "", ""]);
        return this;
    }

    protected async void Listen(Action<uint[]> handle)
    {
        try { while (await ReadAsync() is { } message) handle(message); }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException) { }
    }

    public async Task<bool> ClosedAsync()
    {
        try { return await ReadAsync() is null; }
        catch (IOException) { return true; }
    }

    private async Task<uint[]?> ReadAsync()
    {
        var length = new byte[4];
        if (await _stream.ReadAtLeastAsync(length, 4, false) < 4) return null;
        var body = new byte[BinaryPrimitives.ReadUInt32BigEndian(length)];
        await _stream.ReadExactlyAsync(body);
        return [.. body.Chunk(4).Select(word => BinaryPrimitives.ReadUInt32BigEndian(word))];
    }

    protected void Send(object[] fields)
    {
        var body = new List<byte>();
        void Word(uint value) { var word = new byte[4]; BinaryPrimitives.WriteUInt32BigEndian(word, value); body.AddRange(word); }
        foreach (object field in fields)
            switch (field)
            {
                case string text: Word((uint)text.Length); body.AddRange(Encoding.ASCII.GetBytes(text)); break;
                case float number: Word(BitConverter.SingleToUInt32Bits(number)); break;
                default: Word(Convert.ToUInt32(field)); break;
            }
        uint size = (uint)body.Count;
        var header = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(header, size);
        lock (_socket) _stream.Write([.. header, .. body]);
    }

    public void Dispose() => _socket.Dispose();
}

internal sealed class FakeResolve : FakeApp
{
    private const uint Wheels = 0x0C0001, Transport = 0x0D0001, Knobs = 0x0E0001, Tools = 0x0F0001;
    private static readonly Dictionary<string, string[]> Banks = new()
    {
        ["Primary"] = ["Lift Y", "Gamma Y", "Gain Y", "Contrast", "Pivot", "Lum Mix", "Saturation", "Hue", "Offset", "R", "G", "B"],
        ["Primary Adj"] = ["Highlights", "Boost", "Temp", "Shadows", "Detail", "Tint", "", "", "", "", "", ""],
        ["Log"] = ["", "", "", "", "", "", "", "", "", "", "", ""]
    };
    private readonly Dictionary<string, double> _moves = [];
    private string _menu = "", _transportMenu = "Menu A";
    public volatile string Bank = "Primary";
    public volatile bool Deaf;
    public readonly System.Collections.Concurrent.ConcurrentBag<string> Pressed = [];

    public static async Task<FakeResolve> ConnectAsync(int port)
    {
        var fake = new FakeResolve();
        await fake.StartAsync(port, "DaVinci Resolve");
        fake.Listen(fake.Handle);
        return fake;
    }

    public double Moved(string control) { lock (_moves) return Math.Round(_moves.GetValueOrDefault(control), 3); }

    private void Handle(uint[] message)
    {
        if (message[0] == 0x34 && message[1] == Knobs) Show();
        if (message[0] == 0x33)
        {
            int encoder = (int)message[2];
            string control = message[1] == Knobs ? $"{Bank}/{Banks[Bank][encoder]}"
                : encoder % 3 == 2 ? new[] { "Lift", "Gamma", "Gain" }[encoder / 3] + " ring" : "ball " + encoder;
            lock (_moves) _moves[control] = _moves.GetValueOrDefault(control) + BitConverter.UInt32BitsToSingle(message[3]);
        }
        if (message[0] != 0x31 || Deaf) return;
        int button = (int)message[2];
        switch (message[1])
        {
            case Tools when button is 12 or 13:
                _menu = button == 12 ? "A" : "B";
                Text(Tools, 0, "Master Menu " + _menu);
                break;
            case Tools when _menu == "A":
                _menu = "";
                Bank = button switch { 1 => "Primary", 7 => "Primary Adj", 2 => "Log", _ => throw new InvalidOperationException("Wrong key.") };
                Show();
                break;
            case Transport when button is 12 or 18:
                _transportMenu = button == 12 ? "Menu A" : "Menu B";
                Text(Transport, 0, _transportMenu);
                break;
            case Transport: Pressed.Add($"{_transportMenu}/{button}"); break;
            case Knobs: Pressed.Add($"{Bank}/{Banks[Bank][button]}"); break;
            case Wheels: Pressed.Add("Wheel " + button); break;
        }
    }

    private void Show()
    {
        Text(Knobs, 0, Bank);
        Text(Tools, 0, Bank);
        for (int row = 0; row < 4; row++)
            Text(Knobs, row + 1, string.Join(' ', Banks[Bank].Skip(row * 3).Take(3).Select(label => label.PadLeft((10 + label.Length) / 2).PadRight(10))));
    }

    private void Text(uint panel, int row, string text) => Send([0xA1u, panel, 0, row, 0, text.PadRight(32)]);
}

internal sealed class FakeCaptureOne : FakeApp
{
    private readonly Dictionary<uint, float> _values = [];
    public volatile int Changes;

    public static async Task<FakeCaptureOne> ConnectAsync(int port)
    {
        var fake = new FakeCaptureOne();
        await fake.StartAsync(port, "Capture One");
        fake.Listen(fake.Handle);
        return fake;
    }

    private void Handle(uint[] message)
    {
        if (message[0] == 2)
        {
            Changes++;
            _values[message[1]] = _values.GetValueOrDefault(message[1]) + BitConverter.UInt32BitsToSingle(message[2]);
        }
        if (message[0] == 3) _values[message[1]] = 0;
        if (message[0] == 4) Send([0x82u, message[1], _values.GetValueOrDefault(message[1]), 0]);
    }
}
