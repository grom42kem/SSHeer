using System.Net;
using System.Net.Sockets;
using System.Text;

namespace SSHeer.Core;

public enum ProxyTransport
{
    Http,
    Connect,
    Socks5,
}

public abstract record ProxyEvent;

public sealed record ProxyRoutedEvent(
    string Host,
    ushort Port,
    RouteDecision Decision,
    SourceAppInfo? App,
    ProxyTransport Transport) : ProxyEvent;

public sealed record ProxyFailedEvent(
    string Host,
    ushort Port,
    string Message,
    SourceAppInfo? App,
    ProxyTransport Transport) : ProxyEvent;

public readonly record struct TrafficTotals(ulong Inbound, ulong Outbound);

/// <summary>Bytes of tunnel-routed selected-app traffic observed by the local server.</summary>
internal sealed class TrafficCounter
{
    private long _inbound;
    private long _outbound;

    public void AddInbound(int count)
    {
        if (count > 0) Interlocked.Add(ref _inbound, count);
    }

    public void AddOutbound(int count)
    {
        if (count > 0) Interlocked.Add(ref _outbound, count);
    }

    public TrafficTotals Snapshot() =>
        new((ulong)Math.Max(0, Interlocked.Read(ref _inbound)),
            (ulong)Math.Max(0, Interlocked.Read(ref _outbound)));
}

/// <summary>A loopback-only, mixed HTTP CONNECT and SOCKS5 proxy. Each connection is
/// classified from its target host and owning application, then sent either to
/// the local SSH SOCKS5 forwarder, straight to the destination, or blocked.</summary>
public sealed class LocalProxyServer
{
    public ushort Port { get; }

    private readonly Socket _listener;
    private readonly RoutingPolicy _policy;
    private readonly ISourceAppResolver _resolver;
    private readonly Action<ProxyEvent> _eventHandler;
    private readonly TrafficCounter _traffic = new();

    private readonly object _gate = new();
    private readonly HashSet<Socket> _activeSockets = new();
    private bool _running;
    private CancellationTokenSource? _cts;
    private Task? _acceptTask;

    public LocalProxyServer(
        RoutingPolicy policy,
        ISourceAppResolver resolver,
        Action<ProxyEvent> eventHandler)
    {
        var listener = SocketTools.MakeLoopbackListener();
        _listener = listener.Socket;
        Port = listener.Port;
        _policy = policy;
        _resolver = resolver;
        _eventHandler = eventHandler;
    }

    public void Start()
    {
        lock (_gate)
        {
            if (_running) return;
            _running = true;
            _cts = new CancellationTokenSource();
            var token = _cts.Token;
            _acceptTask = Task.Run(() => AcceptLoopAsync(token));
        }
    }

    public void Stop()
    {
        CancellationTokenSource? cts;
        Task? acceptTask;
        Socket[] sockets;
        lock (_gate)
        {
            if (!_running) return;
            _running = false;
            cts = _cts;
            _cts = null;
            acceptTask = _acceptTask;
            _acceptTask = null;
            sockets = _activeSockets.ToArray();
            _activeSockets.Clear();
        }

        try
        {
            cts?.Cancel();
        }
        catch
        {
        }
        try
        {
            _listener.Dispose();
        }
        catch
        {
        }
        foreach (var socket in sockets)
        {
            try
            {
                socket.Shutdown(SocketShutdown.Both);
            }
            catch
            {
            }
            try
            {
                socket.Dispose();
            }
            catch
            {
            }
        }
        try
        {
            acceptTask?.Wait(1500);
        }
        catch
        {
        }
        // The CTS is intentionally not disposed: linked handshake tokens in
        // still-finishing connection tasks may still reference it.
    }

    /// <summary>Bytes of tunnel-routed selected-app traffic observed by this server.</summary>
    public TrafficTotals TrafficTotals() => _traffic.Snapshot();

    private async Task AcceptLoopAsync(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            Socket client;
            try
            {
                client = await _listener.AcceptAsync(token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (ObjectDisposedException)
            {
                break;
            }
            catch (SocketException)
            {
                if (token.IsCancellationRequested) break;
                continue;
            }

            try
            {
                client.NoDelay = true;
            }
            catch
            {
            }

            if (!Track(client))
            {
                try { client.Dispose(); } catch { }
                continue;
            }

            ushort clientPort = 0;
            try
            {
                if (client.RemoteEndPoint is IPEndPoint remote) clientPort = (ushort)remote.Port;
            }
            catch
            {
            }

            _ = Task.Run(() => HandleClientAsync(client, clientPort));
        }
    }

    private bool Track(Socket socket)
    {
        lock (_gate)
        {
            if (!_running) return false;
            _activeSockets.Add(socket);
            return true;
        }
    }

    private void Untrack(Socket socket)
    {
        lock (_gate)
        {
            _activeSockets.Remove(socket);
        }
    }

    private void UntrackAndDispose(Socket socket)
    {
        Untrack(socket);
        try { socket.Dispose(); } catch { }
    }

    private async Task HandleClientAsync(Socket client, ushort clientPort)
    {
        var serverToken = _cts?.Token ?? CancellationToken.None;
        using var handshakeCts = CancellationTokenSource.CreateLinkedTokenSource(serverToken);
        handshakeCts.CancelAfter(TimeSpan.FromSeconds(30));
        var token = handshakeCts.Token;
        try
        {
            var reader = new BufferedSocketReader(client);
            var firstByte = await reader.ReadExactAsync(1, token).ConfigureAwait(false);
            if (firstByte[0] == 0x05)
            {
                await HandleSocks5Async(client, reader, clientPort, token, serverToken).ConfigureAwait(false);
            }
            else
            {
                reader.Prepend(firstByte);
                await HandleHttpAsync(client, reader, clientPort, token, serverToken).ConfigureAwait(false);
            }
        }
        catch
        {
            // The peer disconnected or sent something that was not a proxy request.
            // Per-connection diagnostics are emitted by the protocol handlers.
        }
        finally
        {
            UntrackAndDispose(client);
        }
    }

    // MARK: - HTTP proxy

    private async Task HandleHttpAsync(
        Socket client,
        BufferedSocketReader reader,
        ushort clientPort,
        CancellationToken token,
        CancellationToken serverToken)
    {
        byte[]? head;
        try
        {
            head = await reader.ReadThroughAsync(new byte[] { 13, 10, 13, 10 }, 65_536, token).ConfigureAwait(false);
            if (head == null) return;
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            await TryWriteAsync(client, HttpErrorResponse("400 Bad Request", "Некорректный HTTP-запрос."), token).ConfigureAwait(false);
            return;
        }

        HTTPProxyRequest request;
        try
        {
            request = HTTPProxyParser.Parse(head);
        }
        catch (NetworkFailure error)
        {
            await TryWriteAsync(client, HttpErrorResponse("400 Bad Request", error.Message), token).ConfigureAwait(false);
            return;
        }
        catch (Exception error)
        {
            await TryWriteAsync(client, HttpErrorResponse("400 Bad Request", error.Message), token).ConfigureAwait(false);
            return;
        }

        var transport = request.Kind == HTTPProxyRequest.RequestKind.Connect ? ProxyTransport.Connect : ProxyTransport.Http;
        var app = _resolver.Resolve(clientPort);
        var appMode = app?.IsSelected == true ? app.RoutingMode : null;
        var decision = _policy.Decide(request.Host, appMode);
        Emit(new ProxyRoutedEvent(request.Host, request.Port, decision, app, transport));

        if (decision.Action == RouteAction.Blocked)
        {
            await TryWriteAsync(client, HttpErrorResponse("403 Forbidden", BlockedMessage(request.Host)), token).ConfigureAwait(false);
            return;
        }

        var extra = reader.TakeBuffered();

        Socket upstream;
        try
        {
            upstream = await OpenUpstreamAsync(request.Host, request.Port, decision, token).ConfigureAwait(false);
        }
        catch (Exception error)
        {
            var message = error is OperationCanceledException
                ? L10n.S("Таймаут открытия соединения.", "Timed out opening the connection.")
                : error.Message;
            Emit(new ProxyFailedEvent(request.Host, request.Port, message, app, transport));
            await TryWriteAsync(client, HttpErrorResponse(
                "502 Bad Gateway",
                L10n.S(
                    $"Не удалось открыть соединение с {request.Host}: {message}",
                    $"Could not open a connection to {request.Host}: {message}")), token).ConfigureAwait(false);
            return;
        }

        if (!Track(upstream))
        {
            upstream.Dispose();
            return;
        }

        try
        {
            if (request.Kind == HTTPProxyRequest.RequestKind.Connect)
            {
                await SocketTools.WriteAllAsync(
                    client,
                    Encoding.ASCII.GetBytes("HTTP/1.1 200 Connection Established\r\nProxy-Agent: SSHeer\r\n\r\n"),
                    token).ConfigureAwait(false);
                await RelayAsync(client, upstream, extra, TimeSpan.FromSeconds(600),
                    countTraffic: decision.Action == RouteAction.Tunnel, serverToken).ConfigureAwait(false);
            }
            else
            {
                var originHead = request.OriginFormHead ?? Array.Empty<byte>();
                await SocketTools.WriteAllAsync(upstream, originHead, token).ConfigureAwait(false);
                if (decision.Action == RouteAction.Tunnel) _traffic.AddOutbound(originHead.Length);
                if (extra.Length > 0)
                {
                    await SocketTools.WriteAllAsync(upstream, extra, token).ConfigureAwait(false);
                    if (decision.Action == RouteAction.Tunnel) _traffic.AddOutbound(extra.Length);
                }
                await RelayAsync(client, upstream, Array.Empty<byte>(), TimeSpan.FromSeconds(120),
                    countTraffic: decision.Action == RouteAction.Tunnel, serverToken).ConfigureAwait(false);
            }
        }
        catch
        {
            // The peer disconnected; diagnostics are emitted above.
        }
        finally
        {
            UntrackAndDispose(upstream);
        }
    }

    private static byte[] HttpErrorResponse(string status, string message)
    {
        var body = Encoding.UTF8.GetBytes(message + "\r\n");
        var head = "HTTP/1.1 " + status + "\r\n" +
                   "Content-Type: text/plain; charset=utf-8\r\n" +
                   "Content-Length: " + body.Length + "\r\n" +
                   "Connection: close\r\n" +
                   "Proxy-Agent: SSHeer\r\n\r\n";
        var headBytes = Encoding.ASCII.GetBytes(head);
        var result = new byte[headBytes.Length + body.Length];
        Array.Copy(headBytes, result, headBytes.Length);
        Array.Copy(body, 0, result, headBytes.Length, body.Length);
        return result;
    }

    private static string BlockedMessage(string host)
    {
        return L10n.S(
            $"SSHeer заблокировал доступ к {host}: тоннель недоступен, включена защита от утечек.",
            $"SSHeer blocked access to {host}: the tunnel is unavailable and leak protection is on.");
    }

    private static async Task TryWriteAsync(Socket socket, byte[] data, CancellationToken token)
    {
        try
        {
            await SocketTools.WriteAllAsync(socket, data, token).ConfigureAwait(false);
        }
        catch
        {
        }
    }

    // MARK: - SOCKS5 proxy

    private async Task HandleSocks5Async(
        Socket client,
        BufferedSocketReader reader,
        ushort clientPort,
        CancellationToken token,
        CancellationToken serverToken)
    {
        var methodCountData = await reader.ReadExactAsync(1, token).ConfigureAwait(false);
        var methodCount = methodCountData[0];
        var methods = methodCount > 0
            ? await reader.ReadExactAsync(methodCount, token).ConfigureAwait(false)
            : Array.Empty<byte>();
        if (Array.IndexOf(methods, (byte)0x00) < 0)
        {
            await TryWriteAsync(client, new byte[] { 0x05, 0xFF }, token).ConfigureAwait(false);
            return;
        }
        await SocketTools.WriteAllAsync(client, new byte[] { 0x05, 0x00 }, token).ConfigureAwait(false);

        var requestHead = await reader.ReadExactAsync(4, token).ConfigureAwait(false);
        if (requestHead[0] != 0x05)
        {
            await TryWriteAsync(client, SocksReply(0x01), token).ConfigureAwait(false);
            return;
        }
        var command = requestHead[1];
        var addressType = requestHead[3];

        string host;
        ushort targetPort;
        try
        {
            host = await ReadSocksHostAsync(reader, addressType, token).ConfigureAwait(false);
            var portData = await reader.ReadExactAsync(2, token).ConfigureAwait(false);
            targetPort = (ushort)(portData[0] << 8 | portData[1]);
            if (targetPort == 0 || host.Length == 0)
            {
                await TryWriteAsync(client, SocksReply(0x08), token).ConfigureAwait(false);
                return;
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            await TryWriteAsync(client, SocksReply(0x08), token).ConfigureAwait(false);
            return;
        }

        if (command != 0x01)
        {
            await TryWriteAsync(client, SocksReply(0x07), token).ConfigureAwait(false);
            return;
        }

        var app = _resolver.Resolve(clientPort);
        var appMode = app?.IsSelected == true ? app.RoutingMode : null;
        var decision = _policy.Decide(host, appMode);
        Emit(new ProxyRoutedEvent(host, targetPort, decision, app, ProxyTransport.Socks5));

        if (decision.Action == RouteAction.Blocked)
        {
            await TryWriteAsync(client, SocksReply(0x02), token).ConfigureAwait(false);
            return;
        }

        var extra = reader.TakeBuffered();
        Socket upstream;
        try
        {
            upstream = await OpenUpstreamAsync(host, targetPort, decision, token).ConfigureAwait(false);
        }
        catch (Exception error)
        {
            var message = error is OperationCanceledException
                ? L10n.S("Таймаут открытия соединения.", "Timed out opening the connection.")
                : error.Message;
            Emit(new ProxyFailedEvent(host, targetPort, message, app, ProxyTransport.Socks5));
            await TryWriteAsync(client, SocksReply(0x01), token).ConfigureAwait(false);
            return;
        }

        if (!Track(upstream))
        {
            upstream.Dispose();
            return;
        }

        try
        {
            await SocketTools.WriteAllAsync(client, SocksReply(0x00), token).ConfigureAwait(false);
            await RelayAsync(client, upstream, extra, TimeSpan.FromSeconds(600),
                countTraffic: decision.Action == RouteAction.Tunnel, serverToken).ConfigureAwait(false);
        }
        catch
        {
        }
        finally
        {
            UntrackAndDispose(upstream);
        }
    }

    private static byte[] SocksReply(byte code) =>
        new byte[] { 0x05, code, 0x00, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00 };

    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    private static async Task<string> ReadSocksHostAsync(
        BufferedSocketReader reader,
        byte addressType,
        CancellationToken token)
    {
        switch (addressType)
        {
            case 0x01:
            {
                var bytes = await reader.ReadExactAsync(4, token).ConfigureAwait(false);
                return $"{bytes[0]}.{bytes[1]}.{bytes[2]}.{bytes[3]}";
            }
            case 0x03:
            {
                var lengthByte = (await reader.ReadExactAsync(1, token).ConfigureAwait(false))[0];
                var bytes = await reader.ReadExactAsync(lengthByte, token).ConfigureAwait(false);
                string host;
                try
                {
                    host = StrictUtf8.GetString(bytes);
                }
                catch (DecoderFallbackException)
                {
                    throw new NetworkFailure("Некорректное доменное имя в SOCKS5-запросе.");
                }
                if (host.Length == 0)
                {
                    throw new NetworkFailure("Некорректное доменное имя в SOCKS5-запросе.");
                }
                return host;
            }
            case 0x04:
            {
                var bytes = await reader.ReadExactAsync(16, token).ConfigureAwait(false);
                var address = new IPAddress(bytes);
                return address.ToString();
            }
            default:
                throw new NetworkFailure("Неподдерживаемый тип адреса SOCKS5.");
        }
    }

    // MARK: - Upstream and relay

    private async Task<Socket> OpenUpstreamAsync(
        string host,
        ushort port,
        RouteDecision decision,
        CancellationToken token)
    {
        switch (decision.Action)
        {
            case RouteAction.Blocked:
                throw new NetworkFailure("Маршрут заблокирован политикой.");
            case RouteAction.Direct:
            {
                var socket = await SocketTools.ConnectAsync(host, port, TimeSpan.FromSeconds(12), token)
                    .ConfigureAwait(false);
                socket.NoDelay = true;
                return socket;
            }
            case RouteAction.Tunnel:
            {
                var upstreamPort = _policy.Snapshot().UpstreamPort;
                if (upstreamPort == null)
                {
                    throw new NetworkFailure("Тоннель стал недоступен до открытия соединения.");
                }
                var socket = await SocketTools.ConnectAsync("127.0.0.1", upstreamPort.Value, TimeSpan.FromSeconds(8), token)
                    .ConfigureAwait(false);
                socket.NoDelay = true;
                try
                {
                    using var handshakeCts = CancellationTokenSource.CreateLinkedTokenSource(token);
                    handshakeCts.CancelAfter(TimeSpan.FromSeconds(20));
                    await Socks5Client.ConnectAsync(socket, host, port, handshakeCts.Token).ConfigureAwait(false);
                    return socket;
                }
                catch
                {
                    socket.Dispose();
                    throw;
                }
            }
            default:
                throw new NetworkFailure("Неизвестный маршрут.");
        }
    }

    private async Task RelayAsync(
        Socket client,
        Socket upstream,
        byte[] clientInitial,
        TimeSpan idleTimeout,
        bool countTraffic,
        CancellationToken serverToken)
    {
        using var link = CancellationTokenSource.CreateLinkedTokenSource(serverToken);
        var state = new RelayState(client, upstream, link, idleTimeout);
        try
        {
            if (clientInitial.Length > 0)
            {
                await SocketTools.WriteAllAsync(upstream, clientInitial, link.Token).ConfigureAwait(false);
                if (countTraffic) _traffic.AddOutbound(clientInitial.Length);
                state.Touch();
            }

            var watchdog = WatchdogAsync(state, link.Token);
            var up = PumpAsync(client, upstream, state, countTraffic, countInbound: false, link.Token);
            var down = PumpAsync(upstream, client, state, countTraffic, countInbound: true, link.Token);
            try
            {
                await Task.WhenAll(up, down).ConfigureAwait(false);
            }
            catch
            {
            }
            try
            {
                link.Cancel();
            }
            catch
            {
            }
            try
            {
                await watchdog.ConfigureAwait(false);
            }
            catch
            {
            }
        }
        catch
        {
        }
    }

    private sealed class RelayState
    {
        private readonly Socket _client;
        private readonly Socket _upstream;
        private readonly CancellationTokenSource _cts;
        private long _lastActivity;
        private readonly long _idleMilliseconds;

        public RelayState(Socket client, Socket upstream, CancellationTokenSource cts, TimeSpan idleTimeout)
        {
            _client = client;
            _upstream = upstream;
            _cts = cts;
            _idleMilliseconds = (long)idleTimeout.TotalMilliseconds;
            _lastActivity = Environment.TickCount64;
        }

        public void Touch()
        {
            Volatile.Write(ref _lastActivity, Environment.TickCount64);
        }

        public long IdleMilliseconds => Environment.TickCount64 - Volatile.Read(ref _lastActivity);

        public bool IsIdle => IdleMilliseconds >= _idleMilliseconds;

        public void Abort()
        {
            try { _cts.Cancel(); } catch { }
            try { _client.Shutdown(SocketShutdown.Both); } catch { }
            try { _upstream.Shutdown(SocketShutdown.Both); } catch { }
        }
    }

    private static async Task WatchdogAsync(RelayState state, CancellationToken token)
    {
        try
        {
            while (!token.IsCancellationRequested)
            {
                await Task.Delay(500, token).ConfigureAwait(false);
                if (state.IsIdle)
                {
                    state.Abort();
                    break;
                }
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private async Task PumpAsync(
        Socket source,
        Socket destination,
        RelayState state,
        bool countTraffic,
        bool countInbound,
        CancellationToken token)
    {
        var buffer = new byte[65_536];
        try
        {
            while (!token.IsCancellationRequested)
            {
                var received = await source.ReceiveAsync(buffer.AsMemory(), SocketFlags.None, token)
                    .ConfigureAwait(false);
                if (received == 0)
                {
                    try { destination.Shutdown(SocketShutdown.Send); } catch { }
                    break;
                }
                state.Touch();
                await SocketTools.WriteAllAsync(destination, buffer.AsMemory(0, received), token).ConfigureAwait(false);
                if (countTraffic)
                {
                    if (countInbound) _traffic.AddInbound(received);
                    else _traffic.AddOutbound(received);
                }
                state.Touch();
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch
        {
            state.Abort();
        }
    }

    private void Emit(ProxyEvent proxyEvent)
    {
        try
        {
            _eventHandler(proxyEvent);
        }
        catch
        {
            // Never let a UI callback kill a proxy connection.
        }
    }
}

internal sealed class Socks5Client
{
    public static async Task ConnectAsync(Socket socket, string host, ushort port, CancellationToken token)
    {
        var reader = new BufferedSocketReader(socket);

        await SocketTools.WriteAllAsync(socket, new byte[] { 0x05, 0x01, 0x00 }, token).ConfigureAwait(false);
        var methodReply = await reader.ReadExactAsync(2, token).ConfigureAwait(false);
        if (methodReply[0] != 0x05 || methodReply[1] != 0x00)
        {
            throw new NetworkFailure("SSH SOCKS5 не принял метод без пароля.");
        }

        var request = new List<byte> { 0x05, 0x01, 0x00 };
        request.AddRange(EncodedAddress(host, port));
        await SocketTools.WriteAllAsync(socket, request.ToArray(), token).ConfigureAwait(false);

        var reply = await reader.ReadExactAsync(4, token).ConfigureAwait(false);
        if (reply[0] != 0x05)
        {
            throw new NetworkFailure("Некорректный ответ SSH SOCKS5.");
        }
        if (reply[1] != 0x00)
        {
            throw new NetworkFailure(L10n.S(
                $"SSH SOCKS5 не смог открыть {host}:{port} (код {reply[1]}).",
                $"SSH SOCKS5 could not open {host}:{port} (code {reply[1]})."));
        }

        switch (reply[3])
        {
            case 0x01:
                _ = await reader.ReadExactAsync(4 + 2, token).ConfigureAwait(false);
                break;
            case 0x03:
                var length = (await reader.ReadExactAsync(1, token).ConfigureAwait(false))[0];
                _ = await reader.ReadExactAsync(length + 2, token).ConfigureAwait(false);
                break;
            case 0x04:
                _ = await reader.ReadExactAsync(16 + 2, token).ConfigureAwait(false);
                break;
            default:
                throw new NetworkFailure("Неподдерживаемый тип адреса в ответе SSH SOCKS5.");
        }
    }

    public static byte[] EncodedAddress(string host, ushort port)
    {
        var normalized = DomainRule.NormalizeHost(host);
        var cleanHost = host.StartsWith('[') && host.EndsWith(']') && host.Length >= 2
            ? host[1..^1]
            : host;

        if (IPAddress.TryParse(normalized, out var address))
        {
            var bytes = address.GetAddressBytes();
            var data = new List<byte> { address.AddressFamily == AddressFamily.InterNetwork ? (byte)0x01 : (byte)0x04 };
            data.AddRange(bytes);
            AppendPort(port, data);
            return data.ToArray();
        }

        var domainBytes = Encoding.UTF8.GetBytes(cleanHost);
        if (domainBytes.Length == 0 || domainBytes.Length > 255)
        {
            throw new NetworkFailure("Слишком длинное доменное имя для SOCKS5.");
        }
        var result = new List<byte> { 0x03, (byte)domainBytes.Length };
        result.AddRange(domainBytes);
        AppendPort(port, result);
        return result.ToArray();
    }

    private static void AppendPort(ushort port, List<byte> data)
    {
        data.Add((byte)(port >> 8));
        data.Add((byte)(port & 0xFF));
    }
}
