using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using LoupixDeck.PluginSdk;

namespace LoupixDeck.Plugin.ColorDials.Tangent;

internal interface IPanelLink
{
    void Send(params MessageBuilder[] messages);
}

/// <summary>One supported application. The hub gives it every message that arrives while it is connected.</summary>
internal interface IPanelApp
{
    /// <summary>The name the application registers with.</summary>
    string AppName { get; }
    bool IsConnected { get; }
    void Connected(IPanelLink link);
    void Received(ReadOnlySpan<byte> body);
    void Disconnected();
}

/// <summary>
/// Listens where the applications look for a control panel hub, and routes each one to its
/// <see cref="IPanelApp"/> by the name it registers with.
/// </summary>
internal sealed class TangentHub(IReadOnlyList<IPanelApp> apps, IPluginLogger? log, Action changed, int port = TangentHub.DefaultPort)
    : IDisposable
{
    public const int DefaultPort = 64246;
    private const uint ProtocolRevision = 14;
    private const int MaxMessage = 65536;
    private readonly CancellationTokenSource _stop = new();
    private readonly Dictionary<IPanelApp, Client> _clients = [];
    private volatile string? _problem;

    /// <summary>Why the hub cannot listen, or null while it does.</summary>
    public string? Problem => _problem;

    public void Start() => _ = Task.Run(ListenAsync);

    public void Dispose()
    {
        _stop.Cancel();
        lock (_clients)
            foreach (var client in _clients.Values) client.Dispose();
    }

    private async Task ListenAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            using var listener = new TcpListener(IPAddress.Loopback, port);
            try
            {
                if (OperatingSystem.IsWindows()) listener.ExclusiveAddressUse = true;
                listener.Start();
                SetProblem(null);
                while (true)
                {
                    var socket = await listener.AcceptTcpClientAsync(_stop.Token).ConfigureAwait(false);
                    _ = ServeAsync(new Client(socket));
                }
            }
            catch (OperationCanceledException) { return; }
            catch (SocketException ex)
            {
                SetProblem(ex.SocketErrorCode is SocketError.AddressAlreadyInUse or SocketError.AccessDenied
                    ? $"Port {port} is in use. Close Tangent Hub or Nudge."
                    : ex.Message);
            }
            try { await Task.Delay(5000, _stop.Token).ConfigureAwait(false); }
            catch (OperationCanceledException) { return; }
        }
    }

    private void SetProblem(string? problem)
    {
        if (_problem == problem) return;
        _problem = problem;
        if (problem is not null) log?.Warn(problem);
        changed();
    }

    private async Task ServeAsync(Client client)
    {
        IPanelApp? app = null;
        using (client)
        {
            try
            {
                var announce = new MessageBuilder(Outgoing.Announce).Add(ProtocolRevision).Add((uint)Panel.All.Count);
                foreach (var panel in Panel.All) announce.Add(panel.Kind).Add(panel.Id);
                client.Send(announce);

                using var registration = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
                registration.CancelAfter(5000);
                byte[]? body = await client.ReceiveAsync(registration.Token).ConfigureAwait(false);
                app = body is null ? null : Attach(client, body);
                while (app is not null && body is not null)
                {
                    app.Received(body);
                    body = await client.ReceiveAsync(_stop.Token).ConfigureAwait(false);
                }
            }
            catch (Exception ex) when (ex is IOException or SocketException or OperationCanceledException
                                           or InvalidDataException or ObjectDisposedException)
            {
                if (ex is InvalidDataException) log?.Warn($"Panel connection closed: {ex.Message}");
            }
            catch (Exception ex) { log?.Error("Panel connection failed.", ex); }
            if (app is not null) Detach(app, client);
        }
    }

    private IPanelApp? Attach(Client client, byte[] body)
    {
        var reader = new MessageReader(body);
        if (reader.Word() != (uint)Incoming.Register) return null;
        string name = reader.Text();
        var app = apps.FirstOrDefault(candidate => candidate.AppName == name);
        if (app is null)
        {
            log?.Warn($"'{name}' is not a supported application.");
            return null;
        }
        lock (_clients)
        {
            // A second instance is refused; the first one keeps its dials.
            if (!_clients.TryAdd(app, client)) return null;
            app.Connected(client);
        }
        log?.Info($"{name} connected.");
        changed();
        return app;
    }

    private void Detach(IPanelApp app, Client client)
    {
        lock (_clients)
        {
            if (!_clients.TryGetValue(app, out var current) || current != client) return;
            _clients.Remove(app);
            app.Disconnected();
        }
        log?.Info($"{app.AppName} disconnected.");
        if (!_stop.IsCancellationRequested) changed();
    }

    private sealed class Client(TcpClient socket) : IPanelLink, IDisposable
    {
        private readonly NetworkStream _stream = Prepare(socket);
        private readonly Lock _sending = new();
        private readonly byte[] _length = new byte[4];

        private static NetworkStream Prepare(TcpClient socket)
        {
            socket.NoDelay = true;
            socket.SendTimeout = 1000;
            return socket.GetStream();
        }

        public void Send(params MessageBuilder[] messages)
        {
            byte[] data = [.. messages.SelectMany(message => message.ToFrame())];
            try
            {
                lock (_sending) _stream.Write(data);
            }
            // The receive loop sees the closed socket and reports the disconnect.
            catch (Exception ex) when (ex is IOException or ObjectDisposedException) { socket.Close(); }
        }

        public async Task<byte[]?> ReceiveAsync(CancellationToken stop)
        {
            int read = await _stream.ReadAtLeastAsync(_length, 4, throwOnEndOfStream: false, stop).ConfigureAwait(false);
            if (read < 4) return null;
            uint size = BinaryPrimitives.ReadUInt32BigEndian(_length);
            if (size is < 4 or > MaxMessage) throw new InvalidDataException($"Invalid message length {size}.");
            var body = new byte[size];
            await _stream.ReadExactlyAsync(body, stop).ConfigureAwait(false);
            return body;
        }

        public void Dispose() => socket.Dispose();
    }
}
