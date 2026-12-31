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
ShownPalette? shownPalette = null;
var screen = new System.Collections.Concurrent.ConcurrentQueue<string>();
using var resolve = new ResolveApp(null, () => { }) { Shown = () => shownPalette, ShowOnScreen = bank => screen.Enqueue(bank.Id) };
var captureOne = new CaptureOneApp(() => { }, () => captureOneInFront);
using var hub = new TangentHub([resolve, captureOne], new ConsoleLog(), () => { }, port);
hub.Start();

plugin.BuildCommands(resolve, captureOne, new PrimariesReader(null, () => { }), new EditSession(null, () => false, () => { }));
var descriptors = plugin.GetCommands().Select(command => command.Descriptor).ToArray();
var menu = (await plugin.GetMenuNodes(ButtonTargets.All)).Single();
Check(descriptors.All(command => command.Group == menu.Name) && descriptors.Select(command => command.CommandName).Distinct().Count() == descriptors.Length,
    "All commands are in one group and have unique names.");
Check(menu.Children.SelectMany(Leaves).Select(node => node.CommandName).Order()
    .SequenceEqual(descriptors.Where(command => command.HiddenFromMenu).Select(command => command.CommandName).Order()),
    "Every command is in one folder, or directly in the group.");
var buttonMenu = (await plugin.GetMenuNodes(ButtonTargets.TouchButton)).Single();
Check(buttonMenu.Children.Any() && buttonMenu.Children.SelectMany(Leaves).All(node => node.CommandName is not ("ColorDials.Contrast" or "ColorDials.Native1")),
    "Buttons are not offered dials.");
var dialMenu = (await plugin.GetMenuNodes(ButtonTargets.RotaryEncoder)).Single().Children.SelectMany(Leaves).ToArray();
Check(dialMenu.Where(node => node.RotaryGroup is not null).Select(node => node.RotaryGroup!).ToArray() is { Length: > 50 } groups
    && groups.All(group => group.Count == 3 && group.Values.Select(command => command.CommandName).Distinct().Count() == 1), "One assignment sets up the whole dial.");
Check(DialStrips.Short("Lift Bal X") == "Lift X" && DialStrips.Short("Position Y") == "Pos Y" && DialStrips.Short("Log Shadow X") == "Shadow X", "Dial names are short on the strip.");
Check(menu.Children.Select(app => app.Name).SequenceEqual(["DaVinci Resolve", "Capture One"]), "Each application has its own folder.");
foreach (var app in menu.Children)
    Console.WriteLine($"    {app.Name}: " + string.Join(", ", app.Children.Select(folder => $"{folder.Name} {folder.Children.Count}")));

Check(WheelTileCommand.Dot("1.00 1.00 1.00 1.00", 1.12) is { X: 0, Y: 0 }, "A neutral wheel has its dot in the middle.");
var measured = WheelTileCommand.Dot("1.00 1.51 1.90 0.01", 1.12)!.Value;
// Dot positions measured on screenshots of Resolve, as a part of the wheel's radius.
Check(Math.Abs(measured.X + 0.796) < 0.02 && Math.Abs(measured.Y + 0.093) < 0.02, "The Gain dot is where Resolve drew it.");
measured = WheelTileCommand.Dot("0.00 -0.02 0.17 -0.14", 0.33)!.Value;
Check(Math.Abs(measured.X + 0.401) < 0.02 && Math.Abs(measured.Y + 0.249) < 0.02, "The Lift dot is where Resolve drew it.");
measured = WheelTileCommand.Dot("0.00 -0.11 -0.12 0.34", 0.25)!.Value;
Check(Math.Abs(measured.X - 0.917) < 0.02 && Math.Abs(measured.Y + 0.05) < 0.02, "The Gamma dot is where Resolve drew it.");
measured = WheelTileCommand.Dot("0.00 -0.33 -0.14 0.17", ColorDialsPlugin.LogOuter.Range)!.Value;
Check(Math.Abs(measured.X - 0.223) < 0.02 && Math.Abs(measured.Y + 0.142) < 0.02, "The Log Highlight dot is where Resolve drew it.");
measured = WheelTileCommand.Dot("0.00 0.41 0.40 0.37", ColorDialsPlugin.LogMiddle.Range)!.Value;
Check(Math.Abs(measured.X + 0.092) < 0.02 && Math.Abs(measured.Y - 0.035) < 0.02, "The Log Midtone dot is where Resolve drew it.");
var log = new Dictionary<string, string> { ["logshadow_r"] = "0.28", ["logshadow_g"] = "0.30", ["logshadow_b"] = "0.26", ["logmidtone_r"] = "-0.01",
    ["logmidtone_g"] = "0.00", ["logmidtone_b"] = "0.00" };
Check(PrimariesReader.IsButton("a.btnSizingInDSM", "btnSizing") && PrimariesReader.IsButton("a.b.btnColorWheels", "btnColorWheels")
    && !PrimariesReader.IsButton("a.btnKeyframes", "btnKey"), "The palette buttons are found in both screen modes.");
Check(ResolveControl.Get("LogShadow").Field == "logshadow_y" && PrimariesReader.LogLevel("logshadow_y", log.GetValueOrDefault) == "0.28"
    && PrimariesReader.LogLevel("logmidtone_y", log.GetValueOrDefault) == "0.00" && PrimariesReader.LogLevel("loghighlight_y", log.GetValueOrDefault) is null,
    "A Log wheel shows the average of its colors.");
Check(NativeDial.ControlOf("Log", 8, "Low Range")?.Field == "low_range" && NativeDial.ControlOf("Log", 3, "Master Offset")?.Field == "offset_g"
    && NativeDial.ControlOf("Primary", 3, "Contrast")?.Field == "contrast" && NativeDial.ControlOf("Curves", 3, "Contrast") is null, "Palette dials in Log have values.");
// Where the arc ended on the same screenshots, in degrees after its start.
foreach (var (values, shape, end) in new[]
         {
             ("1.00 0.87 0.77 1.50", ColorDialsPlugin.Gain, 152), ("1.00 1.51 1.90 0.01", ColorDialsPlugin.Gain, 187),
             ("0.01 -0.02 0.17 -0.14", ColorDialsPlugin.Lift, 220), ("0.00 -0.11 -0.12 0.34", ColorDialsPlugin.Gamma, 136),
             ("0.00 0.00 0.00 0.00", ColorDialsPlugin.Lift, 180), ("1.00 1.00 1.00 1.00", ColorDialsPlugin.Gain, 180)
         })
    Check(Math.Abs(WheelTileCommand.Arc(values, shape)!.Value - end) < 3, $"The arc for {values} ends where Resolve drew it.");
string[] cube = ["TITLE \"x\"", "LUT_3D_SIZE 2", "", "0 0 0", "1 0 0", "0 1 0", "1 1 0", "0 0 1", "1 0 1", "0 1 1", "1 0.5 0.9"];
var ramp = EditSession.GrayRamp(cube)!;
Check(ramp.SequenceEqual([0, 0, 0, 1, 0.5, 0.9]) && EditSession.GrayRamp(cube[..^1]) is null, "The gray steps of a LUT are read.");
Check(CurveTileCommand.Output(ramp, 1, 0.5) == 0.25 && CurveTileCommand.Output(ramp, 0, 1) == 1 && !CurveTileCommand.IsStraight(ramp)
    && CurveTileCommand.IsStraight([0, 0, 0, 0.5, 0.501, 0.5, 1, 1, 1]), "The tone curve follows the LUT.");
Check(EditSession.MayHaveChanged(readAt: 10000, usedAt: 9000) && !EditSession.MayHaveChanged(readAt: 10000, usedAt: 8000), "A late change of the grade is still read.");
string[] ownPictures = ["wheel", "bars", "log", "curves", "window", "node", "marker", "clip-marker"];
Check(ownPictures.All(TileStyle.IsPicture) && TileStyle.Layout("Test", "\U000F0349", "wheel").Layers.Count == 2, "The tiles have their own pictures.");
Check(KeyLook.All.Values.All(look => TileStyle.IsPicture(look.Icon)) && descriptors.All(command => command.Icon is null || TileStyle.Picture(command.Icon) is not null),
    "Every icon has a picture.");
Check(ResolveControl.All.Select(control => control.Id).Concat(EditControl.All.Select(control => control.Id)).All(id => DialLook.Of(id, 0) is { Icon: not "knob" } look
    && TileStyle.IsPicture(look.Icon)) && DialLook.Of("R Offset", 0) != DialLook.Of("G Offset", 0) && DialLook.Of("Tilt", 0) != DialLook.Of("Pan", 0), "Every dial has its own icon.");
Check(CaptureOneParameter.All.All(parameter => DialLook.Of("CaptureOne." + parameter.Id, 0) is { Icon: not "knob" } look && TileStyle.IsPicture(look.Icon))
    && CaptureOneAction.All.All(action => action.Picture is null || TileStyle.IsPicture(action.Picture)), "Every Capture One control has its own icon.");
Check(TileStyle.ColorOf("node-serial") != TileStyle.Icon && TileStyle.ColorOf("wheel") == TileStyle.Icon, "Nodes have their own color.");
Check(ClipTileCommand.Status("locked", "V2") == "V2 locked" && ClipTileCommand.Status("", "") == "Not connected", "The clip tile tells why.");
Check(WheelTileCommand.Dot("1.00 - 1.00 1.00", 1.12) is null, "No dot without a value.");
Check(EditControl.All.All(control => string.Format(System.Globalization.CultureInfo.InvariantCulture, control.Request, -0.25).Contains(" -0.25")),
    "Edit requests carry their amount.");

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

    resolve.Open(Bank.Tools.First(bank => bank.Id == "HighClip"));
    await Until(() => fake.Bank == "H Clip", "Soft clip is found by its name in the second menu.");
    resolve.OpenLast();
    await Until(() => fake.Bank == "Primary", "The last palette button returns to Primary.");
    resolve.OpenLast();
    await Until(() => fake.Bank == "H Clip" && resolve.ToolLabel(1) == "Add Circle", "It goes back to the palette, whose keys have names.");
    resolve.PressToolKey(1);
    await Until(() => fake.Pressed.Contains("H Clip key 1"), "A palette key is pressed.");
    resolve.PressToolKey(2);
    resolve.Run(PanelAction.All.First(action => action.Id == "ResetNode"));
    await Until(() => fake.Pressed.Contains("Menu B/11"), "Reset Node is pressed when Resolve names it.");
    Check(!fake.Pressed.Contains("H Clip key 2"), "A palette key without a name is not pressed.");
    fake.NodeReset = "Delete Node";
    resolve.Run(PanelAction.All.First(action => action.Id == "GradeUndo"));
    await Until(() => fake.Pressed.Contains("Menu A/2"), "Undo goes through the other menu.");
    resolve.Run(PanelAction.All.First(action => action.Id == "ResetNode"));
    await Task.Delay(300);
    Check(fake.Pressed.Count(press => press == "Menu B/11") == 1, "Another action in its place is not pressed.");

    resolve.Run(PanelAction.All.First(action => action.Id == "NextNode"));
    await Until(() => fake.Pressed.Contains("Menu B/10"), "A node action goes through its menu.");
    Check(Dial("Contrast").Value is { Text: "1.25", Normalized: 0.625 }, "A value has text and a position.");
    var context = new CommandContext { Parameters = [], Target = ButtonTargets.RotaryEncoder, Host = null! };
    string? number = "1.25";
    var knobDial = new DialCommand("t", "t", "t", "t", () => new ResolveDial(ResolveControl.Get("Contrast"), resolve, steady, _ => number));
    Check(knobDial.GetValue(context) is { Text: "Contrast 1.25", Normalized: 0.625 }, "A numbered knob has a name, a number and a position.");
    number = "1.30";
    Check(knobDial.IsStale(), "A changed number asks for a redraw.");
    number = null;
    Check(knobDial.GetValue(context) is null && knobDial.GetValueText(context) == "Contrast", "Without a number only the name is shown.");
    Check(ResolveApp.KeyOrder("PowerWindow", 7) == 11 && ResolveApp.KeyOrder("PowerWindow", 11) == 7 && ResolveApp.KeyOrder("Node", 11) == 11,
        "Track Forward is not on the last button.");
    Dial("LogMidtone").Turn(1);
    await Until(() => resolve.BankTitle == "Log" && fake.Moved("Gamma ring") != 0, "A Log wheel opens Log and turns.");
    await Until(() => resolve.KnobLabel(6) == "Contrast", "The Log labels arrive.");
    var paletteDial = new NativeDial(0, resolve, steady, _ => null);
    Check(paletteDial.Name == "R Offset" && resolve.PaletteLabel(10) == ResolveApp.MoreDials, "A palette with more than six knobs offers the rest.");
    resolve.PressToolKey(10);
    Check(paletteDial.Name == "Contrast" && resolve.PaletteLabel(10) == ResolveApp.FirstDials, "The first dials control the other knobs.");
    paletteDial.Turn(1);
    await Until(() => fake.Moved("Log/Contrast") > 0, "The knob behind the name turns.");
    resolve.Open(Bank.Primary);
    await Until(() => resolve.BankTitle == "Primary", "Primary opens.");
    await Until(() => resolve.KnobFor(0) == 0, "Another palette starts with its first knobs.");
    int presses = fake.Pressed.Count;
    for (int key = 0; key < ResolveApp.ToolKeys; key++) resolve.PressToolKey(key);
    await Task.Delay(150);
    Check(fake.Pressed.Count == presses && Enumerable.Range(0, ResolveApp.ToolKeys).All(key => resolve.PaletteLabel(key) == ""), "Primary has no palette buttons.");
    var knob = new NativeDial(3, resolve, steady, field => field == "contrast" ? "1.25" : null);
    Check(knob.Value is { Text: "1.25" }, "A native knob in a Primary bank has its value.");

    screen.Clear();
    double turned = fake.Moved("Gamma ring");
    shownPalette = new(HasWheels: false, HasLog: false);
    Dial("Gamma").Turn(1);
    await Until(() => fake.Moved("Gamma ring") > turned && screen.SequenceEqual(["Primary"]), "A wheel opens the wheels on the screen when Resolve shows another palette.");
    turned = fake.Moved("Gamma ring");
    Dial("Gamma").Turn(1);
    await Until(() => fake.Moved("Gamma ring") > turned && screen.SequenceEqual(["Primary"]), "It opens only once for each change on the screen.");
    shownPalette = new(HasWheels: true, HasLog: false);
    turned = fake.Moved("Gamma ring");
    Dial("Gamma").Turn(1);
    await Until(() => fake.Moved("Gamma ring") > turned && screen.SequenceEqual(["Primary"]), "Nothing opens while the wheels are shown.");
    shownPalette = null;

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

static IEnumerable<MenuNode> Leaves(MenuNode node) => node.CommandName is null && node.RotaryGroup is null ? node.Children.SelectMany(Leaves) : [node];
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
        ["Log"] = ["R Offset", "G Offset", "B Offset", "Master", "", "", "Contrast", "Pivot", "Low Range", "Sat", "Hue", "High Range"],
        ["H Clip"] = ["R Clip", "G Clip", "B Clip", "", "", "", "", "", "", "", "", ""]
    };
    private readonly Dictionary<string, double> _moves = [];
    private string _menu = "", _transportMenu = "Menu A";
    public volatile string Bank = "Primary";
    public volatile string NodeReset = "Base Mem";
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
                Labels(Tools, _menu == "B" ? ["", "", "", "", "", "", "", "", "", "Low Clip >", "High Clip >", ""] : new string[12]);
                break;
            case Tools when _menu == "A":
                _menu = "";
                Bank = button switch { 1 => "Primary", 7 => "Primary Adj", 2 => "Log", _ => throw new InvalidOperationException("Wrong key.") };
                Show();
                break;
            case Tools when _menu == "B":
                _menu = "";
                Bank = button == 10 ? "H Clip" : throw new InvalidOperationException("Wrong key.");
                Show();
                break;
            case Tools: Pressed.Add($"{Bank} key {button}"); break;
            case Transport when button is 12 or 18:
                _transportMenu = button == 12 ? "Menu A" : "Menu B";
                Text(Transport, 0, _transportMenu);
                Labels(Transport, ["", "", "", "", "", "", "", "", "", "", "", NodeReset]);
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
        Labels(Knobs, Banks[Bank]);
        Labels(Tools, ["", "Add Circle", "", "", "", "", "", "", "", "", "", ""]);
    }

    private void Labels(uint panel, string?[] labels)
    {
        for (int row = 0; row < 4; row++)
            Text(panel, row + 1, string.Join(' ', labels.Skip(row * 3).Take(3).Select(label => (label ?? "").PadLeft((10 + (label ?? "").Length) / 2).PadRight(10))));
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
