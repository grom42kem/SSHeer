using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;
using SSHeer.Core;

namespace SSHeer.Tests;

internal static class ProxyIntegrationTests
{
    private sealed class TestHttpServer : IDisposable
    {
        private readonly TcpListener _listener;
        private readonly CancellationTokenSource _cts = new();
        private readonly string _name;
        private readonly ConcurrentBag<Socket> _clients = new();
        private readonly Task _loop;
        public ushort Port { get; }

        public TestHttpServer(string name)
        {
            _name = name;
            _listener = new TcpListener(IPAddress.Loopback, 0);
            _listener.Start();
            Port = (ushort)((IPEndPoint)_listener.LocalEndpoint).Port;
            _loop = Task.Run(LoopAsync);
        }

        private async Task LoopAsync()
        {
            try
            {
                while (!_cts.IsCancellationRequested)
                {
                    var client = await _listener.AcceptSocketAsync(_cts.Token).ConfigureAwait(false);
                    _clients.Add(client);
                    _ = Task.Run(() => HandleAsync(client));
                }
            }
            catch
            {
            }
        }

        private async Task HandleAsync(Socket client)
        {
            try
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                var reader = new BufferedSocketReader(client);
                var head = await reader.ReadThroughAsync(new byte[] { 13, 10, 13, 10 }, 65_536, timeout.Token)
                    .ConfigureAwait(false);
                if (head == null) return;
                var text = Encoding.UTF8.GetString(head);
                var firstLine = text.Split("\r\n")[0];
                var body = Encoding.UTF8.GetBytes($"{_name}: {firstLine}");
                var headBytes = Encoding.ASCII.GetBytes(
                    "HTTP/1.1 200 OK\r\nContent-Type: text/plain; charset=utf-8\r\n" +
                    $"Content-Length: {body.Length}\r\nConnection: close\r\n\r\n");
                await SocketTools.WriteAllAsync(client, headBytes, timeout.Token).ConfigureAwait(false);
                await SocketTools.WriteAllAsync(client, body, timeout.Token).ConfigureAwait(false);
            }
            catch
            {
            }
            finally
            {
                try { client.Dispose(); } catch { }
            }
        }

        public void Dispose()
        {
            _cts.Cancel();
            try { _listener.Stop(); } catch { }
            foreach (var client in _clients)
            {
                try { client.Dispose(); } catch { }
            }
            try { _loop.Wait(1000); } catch { }
        }
    }

    private sealed class ConcurrentEchoServer : IDisposable
    {
        private readonly TcpListener _listener;
        private readonly CancellationTokenSource _cts = new();
        private readonly ConcurrentBag<Socket> _clients = new();
        private readonly Task _loop;
        public ushort Port { get; }

        public ConcurrentEchoServer()
        {
            _listener = new TcpListener(IPAddress.Loopback, 0);
            _listener.Start();
            Port = (ushort)((IPEndPoint)_listener.LocalEndpoint).Port;
            _loop = Task.Run(LoopAsync);
        }

        private async Task LoopAsync()
        {
            try
            {
                while (!_cts.IsCancellationRequested)
                {
                    var client = await _listener.AcceptSocketAsync(_cts.Token).ConfigureAwait(false);
                    _clients.Add(client);
                    _ = Task.Run(() => EchoAsync(client));
                }
            }
            catch
            {
            }
        }

        private async Task EchoAsync(Socket client)
        {
            var buffer = new byte[16_384];
            try
            {
                while (true)
                {
                    var received = await client.ReceiveAsync(buffer, SocketFlags.None, _cts.Token).ConfigureAwait(false);
                    if (received == 0) break;
                    await SocketTools.WriteAllAsync(client, buffer.AsMemory(0, received), _cts.Token).ConfigureAwait(false);
                }
            }
            catch
            {
            }
            finally
            {
                try { client.Dispose(); } catch { }
            }
        }

        public void Dispose()
        {
            _cts.Cancel();
            try { _listener.Stop(); } catch { }
            foreach (var client in _clients)
            {
                try { client.Dispose(); } catch { }
            }
            try { _loop.Wait(1000); } catch { }
        }
    }

    private sealed class FakeSocksUpstream : IDisposable
    {
        private readonly TcpListener _listener;
        private readonly CancellationTokenSource _cts = new();
        private readonly ConcurrentBag<Socket> _clients = new();
        private readonly Task _loop;
        private readonly object _targetsGate = new();
        private readonly List<(string Host, ushort Port)> _targets = new();
        private readonly ushort _targetPort;
        public ushort Port { get; }

        public FakeSocksUpstream(ushort targetPort)
        {
            _targetPort = targetPort;
            _listener = new TcpListener(IPAddress.Loopback, 0);
            _listener.Start();
            Port = (ushort)((IPEndPoint)_listener.LocalEndpoint).Port;
            _loop = Task.Run(LoopAsync);
        }

        public List<(string Host, ushort Port)> RequestedTargets
        {
            get
            {
                lock (_targetsGate) return _targets.ToList();
            }
        }

        private async Task LoopAsync()
        {
            try
            {
                while (!_cts.IsCancellationRequested)
                {
                    var client = await _listener.AcceptSocketAsync(_cts.Token).ConfigureAwait(false);
                    _clients.Add(client);
                    _ = Task.Run(() => HandleAsync(client));
                }
            }
            catch
            {
            }
        }

        private async Task HandleAsync(Socket client)
        {
            Socket? remote = null;
            try
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                var reader = new BufferedSocketReader(client);
                _ = await reader.ReadExactAsync(1, timeout.Token).ConfigureAwait(false); // version
                var methodCount = (await reader.ReadExactAsync(1, timeout.Token).ConfigureAwait(false))[0];
                _ = await reader.ReadExactAsync(methodCount, timeout.Token).ConfigureAwait(false);
                await SocketTools.WriteAllAsync(client, new byte[] { 0x05, 0x00 }, timeout.Token).ConfigureAwait(false);

                var requestHeader = await reader.ReadExactAsync(4, timeout.Token).ConfigureAwait(false);
                var addressType = requestHeader[3];
                string host;
                switch (addressType)
                {
                    case 0x01:
                        var bytes = await reader.ReadExactAsync(4, timeout.Token).ConfigureAwait(false);
                        host = $"{bytes[0]}.{bytes[1]}.{bytes[2]}.{bytes[3]}";
                        break;
                    case 0x03:
                        var count = (await reader.ReadExactAsync(1, timeout.Token).ConfigureAwait(false))[0];
                        host = Encoding.UTF8.GetString(await reader.ReadExactAsync(count, timeout.Token).ConfigureAwait(false));
                        break;
                    case 0x04:
                        var bytes6 = await reader.ReadExactAsync(16, timeout.Token).ConfigureAwait(false);
                        host = new IPAddress(bytes6).ToString();
                        break;
                    default:
                        return;
                }
                var portBytes = await reader.ReadExactAsync(2, timeout.Token).ConfigureAwait(false);
                var port = (ushort)(portBytes[0] << 8 | portBytes[1]);
                lock (_targetsGate)
                {
                    _targets.Add((host, port));
                }

                remote = await SocketTools.ConnectAsync("127.0.0.1", _targetPort, TimeSpan.FromSeconds(5),
                    timeout.Token).ConfigureAwait(false);
                await SocketTools.WriteAllAsync(client,
                    new byte[] { 0x05, 0x00, 0x00, 0x01, 0, 0, 0, 0, 0, 0 }, timeout.Token).ConfigureAwait(false);

                await Task.WhenAll(
                    PumpAsync(client, remote, timeout.Token),
                    PumpAsync(remote, client, timeout.Token)).ConfigureAwait(false);
            }
            catch
            {
            }
            finally
            {
                try { remote?.Dispose(); } catch { }
                try { client.Dispose(); } catch { }
            }
        }

        private static async Task PumpAsync(Socket source, Socket destination, CancellationToken token)
        {
            var buffer = new byte[16_384];
            try
            {
                while (true)
                {
                    var received = await source.ReceiveAsync(buffer, SocketFlags.None, token).ConfigureAwait(false);
                    if (received == 0)
                    {
                        try { destination.Shutdown(SocketShutdown.Send); } catch { }
                        break;
                    }
                    await SocketTools.WriteAllAsync(destination, buffer.AsMemory(0, received), token).ConfigureAwait(false);
                }
            }
            catch
            {
                try { source.Shutdown(SocketShutdown.Both); } catch { }
                try { destination.Shutdown(SocketShutdown.Both); } catch { }
            }
        }

        public void Dispose()
        {
            _cts.Cancel();
            try { _listener.Stop(); } catch { }
            foreach (var client in _clients)
            {
                try { client.Dispose(); } catch { }
            }
            try { _loop.Wait(1000); } catch { }
        }
    }

    private sealed class Harness : IDisposable
    {
        public RoutingPolicy Policy { get; }
        public SourceAppResolver Resolver { get; }
        public LocalProxyServer Proxy { get; }
        public TestHttpServer DirectServer { get; }
        public TestHttpServer TunnelServer { get; }
        public FakeSocksUpstream Upstream { get; }
        public ushort ProxyPort => Proxy.Port;

        public Harness(RoutingMode mode, bool killSwitch, params string[] rules)
        {
            DirectServer = new TestHttpServer("DIRECT");
            TunnelServer = new TestHttpServer("TUNNEL");
            Upstream = new FakeSocksUpstream(TunnelServer.Port);
            Policy = new RoutingPolicy(killSwitch, rules.Select(pattern => DomainRule.TryCreate(pattern)!), Upstream.Port);
            Resolver = new SourceAppResolver(new[]
            {
                new SelectedApp(Environment.ProcessPath!, "SSHeer tests", "", mode),
            });
            Proxy = new LocalProxyServer(Policy, Resolver, _ => { });
            Proxy.Start();
        }

        public void Dispose()
        {
            Proxy.Stop();
            Upstream.Dispose();
            DirectServer.Dispose();
            TunnelServer.Dispose();
        }
    }

    private sealed record ProxyReply(int Status, string Head, string Body);

    [Test]
    public static async Task SitesModeTunnelsMatchingHostAndSendsUnmatchedHostDirect()
    {
        using var h = new Harness(RoutingMode.Sites, true, "example.test", "*.google.test");

        var tunnelled = await SendGetAsync(h.ProxyPort, "http://example.test/hello", "example.test").ConfigureAwait(false);
        Assert.Equal(200, tunnelled.Status);
        Assert.True(tunnelled.Body.StartsWith("TUNNEL: GET /hello", StringComparison.Ordinal), tunnelled.Body);

        var direct = await SendGetAsync(h.ProxyPort,
            $"http://127.0.0.1:{h.DirectServer.Port}/direct", $"127.0.0.1:{h.DirectServer.Port}").ConfigureAwait(false);
        Assert.Equal(200, direct.Status);
        Assert.True(direct.Body.StartsWith("DIRECT: GET /direct", StringComparison.Ordinal), direct.Body);

        var wildcard = await SendGetAsync(h.ProxyPort, "http://mail.google.test/", "mail.google.test").ConfigureAwait(false);
        Assert.True(wildcard.Body.StartsWith("TUNNEL:", StringComparison.Ordinal), wildcard.Body);

        var apex = await SendGetAsync(h.ProxyPort, "http://google.test/", "google.test").ConfigureAwait(false);
        Assert.NotEqual(200, apex.Status);

        var targets = h.Upstream.RequestedTargets;
        Assert.True(targets.Contains(("example.test", (ushort)80)));
        Assert.True(targets.Any(target => target.Host == "mail.google.test"));
        Assert.False(targets.Any(target => target.Host == "127.0.0.1"));
    }

    [Test]
    public static async Task KillSwitchBlocksAndResumesAsTunnelAvailabilityChanges()
    {
        using var h = new Harness(RoutingMode.All, true);
        var url = $"http://127.0.0.1:{h.DirectServer.Port}/check";
        var hostHeader = $"127.0.0.1:{h.DirectServer.Port}";

        var viaTunnel = await SendGetAsync(h.ProxyPort, url, hostHeader).ConfigureAwait(false);
        Assert.Equal(200, viaTunnel.Status);
        Assert.True(viaTunnel.Body.StartsWith("TUNNEL:", StringComparison.Ordinal), viaTunnel.Body);

        h.Policy.SetUpstreamPort(null);
        var blocked = await SendGetAsync(h.ProxyPort, url, hostHeader).ConfigureAwait(false);
        Assert.Equal(403, blocked.Status);
        Assert.Contains("заблокировал", blocked.Body);

        h.Policy.SetKillSwitch(false);
        var fallback = await SendGetAsync(h.ProxyPort, url, hostHeader).ConfigureAwait(false);
        Assert.Equal(200, fallback.Status);
        Assert.True(fallback.Body.StartsWith("DIRECT:", StringComparison.Ordinal), fallback.Body);

        h.Policy.SetKillSwitch(true);
        h.Policy.SetUpstreamPort(h.Upstream.Port);
        var back = await SendGetAsync(h.ProxyPort, url, hostHeader).ConfigureAwait(false);
        Assert.Equal(200, back.Status);
        Assert.True(back.Body.StartsWith("TUNNEL:", StringComparison.Ordinal), back.Body);
    }

    [Test]
    public static async Task DomainRulesAndSelectionUpdateLiveWithoutRestart()
    {
        using var h = new Harness(RoutingMode.Sites, true);
        var oldPort = h.ProxyPort;
        var url = $"http://127.0.0.1:{h.DirectServer.Port}/live";
        var hostHeader = $"127.0.0.1:{h.DirectServer.Port}";

        var beforeRule = await SendGetAsync(oldPort, url, hostHeader).ConfigureAwait(false);
        Assert.True(beforeRule.Body.StartsWith("DIRECT:", StringComparison.Ordinal), beforeRule.Body);

        h.Policy.SetRules(new[] { DomainRule.TryCreate("127.0.0.1")! });
        var afterRule = await SendGetAsync(oldPort, url, hostHeader).ConfigureAwait(false);
        Assert.Equal(200, afterRule.Status);
        Assert.True(afterRule.Body.StartsWith("TUNNEL:", StringComparison.Ordinal), afterRule.Body);

        h.Policy.SetRules(Array.Empty<DomainRule>());
        var afterRemoval = await SendGetAsync(oldPort, url, hostHeader).ConfigureAwait(false);
        Assert.True(afterRemoval.Body.StartsWith("DIRECT:", StringComparison.Ordinal), afterRemoval.Body);

        h.Resolver.UpdateSelection(new[]
        {
            new SelectedApp(Environment.ProcessPath!, "SSHeer tests", "", RoutingMode.All),
        });
        var switchedToAll = await SendGetAsync(oldPort, url, hostHeader).ConfigureAwait(false);
        Assert.True(switchedToAll.Body.StartsWith("TUNNEL:", StringComparison.Ordinal), switchedToAll.Body);

        h.Resolver.UpdateSelection(new[]
        {
            new SelectedApp(Environment.ProcessPath!, "SSHeer tests", "", RoutingMode.Sites),
        });
        var switchedToSites = await SendGetAsync(oldPort, url, hostHeader).ConfigureAwait(false);
        Assert.True(switchedToSites.Body.StartsWith("DIRECT:", StringComparison.Ordinal), switchedToSites.Body);

        h.Policy.SetRules(new[] { DomainRule.TryCreate("127.0.0.1")! });
        h.Resolver.UpdateSelection(Array.Empty<SelectedApp>());
        var deselected = await SendGetAsync(oldPort, url, hostHeader).ConfigureAwait(false);
        Assert.True(deselected.Body.StartsWith("DIRECT:", StringComparison.Ordinal), deselected.Body);

        h.Resolver.UpdateSelection(new[]
        {
            new SelectedApp(Environment.ProcessPath!, "SSHeer tests", "", RoutingMode.Sites),
        });
        var reselected = await SendGetAsync(oldPort, url, hostHeader).ConfigureAwait(false);
        Assert.True(reselected.Body.StartsWith("TUNNEL:", StringComparison.Ordinal), reselected.Body);
        Assert.Equal(oldPort, h.ProxyPort);
    }

    [Test]
    public static async Task ConnectAndSocks5InboundProtocolsReachUpstream()
    {
        using var h = new Harness(RoutingMode.All, true);

        var (connectSocket, connectHead) = await SendConnectAsync(h.ProxyPort, "secure.test:443").ConfigureAwait(false);
        using (connectSocket)
        {
            Assert.True(connectHead.StartsWith("HTTP/1.1 200", StringComparison.Ordinal), connectHead);
            await SocketTools.WriteAllAsync(connectSocket,
                Encoding.ASCII.GetBytes("GET /through-connect HTTP/1.1\r\nHost: secure.test\r\nConnection: close\r\n\r\n"),
                CancellationToken.None).ConfigureAwait(false);
            var body = await ReadAllAsync(connectSocket).ConfigureAwait(false);
            Assert.Contains("TUNNEL: GET /through-connect", body);
        }

        var (socksSocket, code) = await SendSocksConnectAsync(h.ProxyPort, "socks.test", 443).ConfigureAwait(false);
        using (socksSocket)
        {
            Assert.Equal((byte)0x00, code);
            await SocketTools.WriteAllAsync(socksSocket,
                Encoding.ASCII.GetBytes("GET /through-socks HTTP/1.1\r\nHost: socks.test\r\nConnection: close\r\n\r\n"),
                CancellationToken.None).ConfigureAwait(false);
            var body = await ReadAllAsync(socksSocket).ConfigureAwait(false);
            Assert.Contains("TUNNEL: GET /through-socks", body);
        }
    }

    [Test]
    public static async Task BlockedConnectAndSocksRequestsAreRejectedWithoutUsingUpstream()
    {
        using var h = new Harness(RoutingMode.Sites, true, "blocked.test");
        h.Policy.SetUpstreamPort(null);

        var (connectSocket, connectHead) = await SendConnectAsync(h.ProxyPort, "blocked.test:443").ConfigureAwait(false);
        using (connectSocket)
        {
            Assert.True(connectHead.StartsWith("HTTP/1.1 403", StringComparison.Ordinal), connectHead);
        }

        var (socksSocket, code) = await SendSocksConnectAsync(h.ProxyPort, "blocked.test", 443).ConfigureAwait(false);
        using (socksSocket)
        {
            Assert.Equal((byte)0x02, code);
        }
        Assert.Equal(0, h.Upstream.RequestedTargets.Count);
    }

    [Test]
    public static async Task TrafficCountersCountTunnelBytesInBothDirectionsAndSkipDirect()
    {
        using var h = new Harness(RoutingMode.All, false);
        var url = $"http://127.0.0.1:{h.DirectServer.Port}/traffic";
        var hostHeader = $"127.0.0.1:{h.DirectServer.Port}";

        Assert.Equal(new TrafficTotals(0, 0), h.Proxy.TrafficTotals());
        var tunneled = await SendGetAsync(h.ProxyPort, url, hostHeader).ConfigureAwait(false);
        Assert.True(tunneled.Body.StartsWith("TUNNEL:", StringComparison.Ordinal), tunneled.Body);

        var afterTunnel = h.Proxy.TrafficTotals();
        for (var attempt = 0; attempt < 20 && (afterTunnel.Inbound == 0 || afterTunnel.Outbound == 0); attempt++)
        {
            await Task.Delay(20).ConfigureAwait(false);
            afterTunnel = h.Proxy.TrafficTotals();
        }
        Assert.True(afterTunnel.Inbound > 0, "inbound bytes");
        Assert.True(afterTunnel.Outbound > 0, "outbound bytes");

        h.Resolver.UpdateSelection(new[]
        {
            new SelectedApp(Environment.ProcessPath!, "SSHeer tests", "", RoutingMode.Sites),
        });
        h.Policy.SetRules(Array.Empty<DomainRule>());
        var direct = await SendGetAsync(h.ProxyPort, url, hostHeader).ConfigureAwait(false);
        Assert.True(direct.Body.StartsWith("DIRECT:", StringComparison.Ordinal), direct.Body);
        await Task.Delay(80).ConfigureAwait(false);
        Assert.Equal(afterTunnel, h.Proxy.TrafficTotals());
    }

    [Test]
    public static async Task RelaysMoreConnectionsThanAThreadPoolLimit()
    {
        using var echo = new ConcurrentEchoServer();
        var proxy = new LocalProxyServer(
            new RoutingPolicy(false, Array.Empty<DomainRule>(), null),
            new SourceAppResolver(Array.Empty<SelectedApp>()),
            _ => { });
        proxy.Start();
        try
        {
            const int connectionCount = 80;
            var connections = new List<Socket>();
            try
            {
                for (var i = 0; i < connectionCount; i++)
                {
                    var client = await SocketTools.ConnectAsync("127.0.0.1", proxy.Port, TimeSpan.FromSeconds(5))
                        .ConfigureAwait(false);
                    connections.Add(client);
                    await SocketTools.WriteAllAsync(client,
                        Encoding.ASCII.GetBytes($"CONNECT 127.0.0.1:{echo.Port} HTTP/1.1\r\nHost: 127.0.0.1:{echo.Port}\r\n\r\n"),
                        CancellationToken.None).ConfigureAwait(false);
                    var reader = new BufferedSocketReader(client);
                    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                    var head = await reader.ReadThroughAsync(new byte[] { 13, 10, 13, 10 }, 16_384, timeout.Token)
                        .ConfigureAwait(false);
                    var text = head == null ? "" : Encoding.UTF8.GetString(head);
                    Assert.True(text.StartsWith("HTTP/1.1 200", StringComparison.Ordinal), text);
                }

                for (var i = 0; i < connections.Count; i++)
                {
                    var token = Encoding.ASCII.GetBytes($"ping-{i}\n");
                    await SocketTools.WriteAllAsync(connections[i], token, CancellationToken.None).ConfigureAwait(false);
                    var expected = new byte[token.Length];
                    var filled = 0;
                    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                    while (filled < expected.Length)
                    {
                        var received = await connections[i].ReceiveAsync(expected.AsMemory(filled), SocketFlags.None, timeout.Token)
                            .ConfigureAwait(false);
                        if (received == 0) break;
                        filled += received;
                    }
                    Assert.Equal(token.Length, filled);
                    Assert.SequenceEqual(token, expected);
                }
            }
            finally
            {
                foreach (var connection in connections)
                {
                    try { connection.Dispose(); } catch { }
                }
            }
        }
        finally
        {
            proxy.Stop();
        }
    }

    // MARK: - Client helpers

    private static async Task<ProxyReply> SendGetAsync(ushort proxyPort, string url, string hostHeader)
    {
        using var socket = await SocketTools.ConnectAsync("127.0.0.1", proxyPort, TimeSpan.FromSeconds(3))
            .ConfigureAwait(false);
        var request = $"GET {url} HTTP/1.1\r\nHost: {hostHeader}\r\nProxy-Connection: keep-alive\r\nUser-Agent: SSHeerTests\r\n\r\n";
        await SocketTools.WriteAllAsync(socket, Encoding.UTF8.GetBytes(request), CancellationToken.None).ConfigureAwait(false);
        var text = await ReadAllAsync(socket).ConfigureAwait(false);
        var components = text.Split(new[] { "\r\n\r\n" }, 2, StringSplitOptions.None);
        var head = components.Length > 0 ? components[0] : "";
        var body = components.Length > 1 ? components[1] : "";
        var statusText = head.Split("\r\n")[0].Split(' ').Skip(1).FirstOrDefault() ?? "0";
        var status = int.TryParse(statusText, out var value) ? value : 0;
        return new ProxyReply(status, head, body);
    }

    private static async Task<(Socket Socket, string Head)> SendConnectAsync(ushort proxyPort, string authority)
    {
        var socket = await SocketTools.ConnectAsync("127.0.0.1", proxyPort, TimeSpan.FromSeconds(3))
            .ConfigureAwait(false);
        await SocketTools.WriteAllAsync(socket,
            Encoding.ASCII.GetBytes($"CONNECT {authority} HTTP/1.1\r\nHost: {authority}\r\n\r\n"),
            CancellationToken.None).ConfigureAwait(false);
        var reader = new BufferedSocketReader(socket);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var head = await reader.ReadThroughAsync(new byte[] { 13, 10, 13, 10 }, 16_384, timeout.Token)
            .ConfigureAwait(false);
        return (socket, head == null ? "" : Encoding.UTF8.GetString(head));
    }

    private static async Task<(Socket Socket, byte Code)> SendSocksConnectAsync(ushort proxyPort, string host, ushort port)
    {
        var socket = await SocketTools.ConnectAsync("127.0.0.1", proxyPort, TimeSpan.FromSeconds(3))
            .ConfigureAwait(false);
        await SocketTools.WriteAllAsync(socket, new byte[] { 0x05, 0x01, 0x00 }, CancellationToken.None)
            .ConfigureAwait(false);
        var reader = new BufferedSocketReader(socket);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var greeting = await reader.ReadExactAsync(2, timeout.Token).ConfigureAwait(false);
        if (!greeting.SequenceEqual(new byte[] { 0x05, 0x00 }))
        {
            socket.Dispose();
            throw new AssertionException($"SOCKS method negotiation failed: {string.Join(",", greeting)}");
        }

        var hostBytes = Encoding.UTF8.GetBytes(host);
        var request = new List<byte> { 0x05, 0x01, 0x00, 0x03, (byte)hostBytes.Length };
        request.AddRange(hostBytes);
        request.Add((byte)(port >> 8));
        request.Add((byte)(port & 0xFF));
        await SocketTools.WriteAllAsync(socket, request.ToArray(), CancellationToken.None).ConfigureAwait(false);

        var reply = await reader.ReadExactAsync(4, timeout.Token).ConfigureAwait(false);
        switch (reply[3])
        {
            case 0x01:
                _ = await reader.ReadExactAsync(6, timeout.Token).ConfigureAwait(false);
                break;
            case 0x03:
                var length = (await reader.ReadExactAsync(1, timeout.Token).ConfigureAwait(false))[0];
                _ = await reader.ReadExactAsync(length + 2, timeout.Token).ConfigureAwait(false);
                break;
            case 0x04:
                _ = await reader.ReadExactAsync(18, timeout.Token).ConfigureAwait(false);
                break;
        }
        return (socket, reply[1]);
    }

    private static async Task<string> ReadAllAsync(Socket socket)
    {
        using var memory = new MemoryStream();
        var buffer = new byte[65_536];
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        try
        {
            while (true)
            {
                var received = await socket.ReceiveAsync(buffer, SocketFlags.None, timeout.Token).ConfigureAwait(false);
                if (received == 0) break;
                memory.Write(buffer, 0, received);
            }
        }
        catch (OperationCanceledException)
        {
        }
        return Encoding.UTF8.GetString(memory.ToArray());
    }
}
