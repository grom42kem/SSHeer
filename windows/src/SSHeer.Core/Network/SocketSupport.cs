using System.Net;
using System.Net.Sockets;

namespace SSHeer.Core;

public sealed class NetworkFailure : Exception
{
    public NetworkFailure(string message) : base(L10n.T(message))
    {
    }

    public NetworkFailure(string message, bool alreadyLocalized) : base(alreadyLocalized ? message : L10n.T(message))
    {
    }
}

public static class SocketTools
{
    private static readonly byte[] NoBytes = Array.Empty<byte>();

    public static (Socket Socket, ushort Port) MakeLoopbackListener(ushort port = 0)
    {
        Socket? socket = null;
        try
        {
            socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
            if (OperatingSystem.IsWindows())
            {
                socket.ExclusiveAddressUse = true;
            }
            socket.Bind(new IPEndPoint(IPAddress.Loopback, port));
            socket.Listen(256);
            socket.NoDelay = true;
            var assigned = (ushort)((IPEndPoint)socket.LocalEndPoint!).Port;
            return (socket, assigned);
        }
        catch (Exception error)
        {
            socket?.Dispose();
            throw new NetworkFailure(
                L10n.S(
                    $"Не удалось открыть локальный порт: {error.Message}",
                    $"Could not open a local port: {error.Message}"),
                alreadyLocalized: true);
        }
    }

    public static void SetTimeouts(Socket socket, int receiveMilliseconds, int sendMilliseconds)
    {
        try
        {
            socket.ReceiveTimeout = receiveMilliseconds;
            socket.SendTimeout = sendMilliseconds;
        }
        catch (ObjectDisposedException)
        {
        }
    }

    public static async Task<Socket> ConnectAsync(
        string host,
        ushort port,
        TimeSpan timeout,
        CancellationToken cancellationToken = default)
    {
        IPAddress[] addresses;
        var normalized = host;
        if (normalized.StartsWith('[') && normalized.EndsWith(']') && normalized.Length >= 2)
        {
            normalized = normalized[1..^1];
        }

        if (IPAddress.TryParse(normalized, out var literal))
        {
            addresses = new[] { literal };
        }
        else
        {
            try
            {
                addresses = await Dns.GetHostAddressesAsync(normalized, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception error)
            {
                throw new NetworkFailure(
                    L10n.S(
                        $"Не удалось разрешить адрес «{host}»: {error.Message}",
                        $"Could not resolve the address “{host}”: {error.Message}"),
                    alreadyLocalized: true);
            }
            if (addresses.Length == 0)
            {
                throw new NetworkFailure(
                    L10n.S(
                        $"Не удалось разрешить адрес «{host}»: нет доступных адресов",
                        $"Could not resolve the address “{host}”: no addresses available"),
                    alreadyLocalized: true);
            }
        }

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(timeout);
        var token = timeoutCts.Token;

        var pending = new List<PendingConnection>();
        foreach (var address in addresses.Take(16))
        {
            var socket = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp)
            {
                NoDelay = true,
            };
            var task = socket.ConnectAsync(new IPEndPoint(address, port), token).AsTask();
            pending.Add(new PendingConnection(socket, task));
        }

        var delay = Task.Delay(Timeout.InfiniteTimeSpan, token);
        var lastError = L10n.T("нет доступных адресов");
        try
        {
            while (pending.Count > 0)
            {
                var candidates = new List<Task>(pending.Count + 1);
                foreach (var item in pending) candidates.Add(item.Task);
                candidates.Add(delay);
                var completed = await Task.WhenAny(candidates).ConfigureAwait(false);

                if (completed == delay)
                {
                    lastError = L10n.T("таймаут");
                    break;
                }

                var index = pending.FindIndex(item => ReferenceEquals(item.Task, completed));
                if (index < 0) continue;
                var entry = pending[index];
                pending.RemoveAt(index);

                if (completed.IsCompletedSuccessfully)
                {
                    foreach (var other in pending)
                    {
                        other.Socket.Dispose();
                        Observe(other.Task);
                    }
                    return entry.Socket;
                }

                lastError = Describe(completed);
                entry.Socket.Dispose();
            }
        }
        finally
        {
            foreach (var item in pending)
            {
                item.Socket.Dispose();
                Observe(item.Task);
            }
        }

        throw new NetworkFailure(
            L10n.S(
                $"Не удалось подключиться к {host}:{port} — {lastError}",
                $"Could not connect to {host}:{port} — {lastError}"),
            alreadyLocalized: true);
    }

    private static string Describe(Task task)
    {
        if (task.IsCanceled) return L10n.T("таймаут");
        var exception = task.Exception?.GetBaseException();
        return exception?.Message ?? L10n.T("нет доступных адресов");
    }

    private static void Observe(Task task)
    {
        if (task.IsFaulted)
        {
            _ = task.Exception;
            return;
        }
        if (task.IsCompleted) return;
        _ = task.ContinueWith(
            completed => _ = completed.Exception,
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
    }

    private readonly record struct PendingConnection(Socket Socket, Task Task);

    public static async Task<bool> ProbeLoopbackAsync(ushort port, TimeSpan timeout)
    {
        try
        {
            using var socket = await ConnectAsync("127.0.0.1", port, timeout).ConfigureAwait(false);
            return true;
        }
        catch
        {
            return false;
        }
    }

    public static async Task WriteAllAsync(Socket socket, ReadOnlyMemory<byte> data, CancellationToken cancellationToken)
    {
        var sent = 0;
        while (sent < data.Length)
        {
            var count = await socket.SendAsync(data[sent..], SocketFlags.None, cancellationToken).ConfigureAwait(false);
            if (count == 0)
            {
                throw new NetworkFailure("Соединение закрыто при отправке данных.");
            }
            sent += count;
        }
    }
}

/// <summary>Minimal buffered reader for the proxy handshake phase.</summary>
public sealed class BufferedSocketReader
{
    private readonly Socket _socket;
    private readonly List<byte> _buffer = new();

    public BufferedSocketReader(Socket socket)
    {
        _socket = socket;
    }

    public int BufferedCount => _buffer.Count;

    public void Prepend(ReadOnlySpan<byte> data)
    {
        if (data.Length == 0) return;
        var prefix = data.ToArray();
        _buffer.InsertRange(0, prefix);
    }

    public byte[] TakeBuffered()
    {
        if (_buffer.Count == 0) return Array.Empty<byte>();
        var result = _buffer.ToArray();
        _buffer.Clear();
        return result;
    }

    public async ValueTask<byte[]> ReadExactAsync(int count, CancellationToken cancellationToken)
    {
        if (count < 0) throw new NetworkFailure("Некорректный размер данных.");
        while (_buffer.Count < count)
        {
            var chunk = await ReceiveChunkAsync(cancellationToken).ConfigureAwait(false);
            if (chunk == null)
            {
                throw new NetworkFailure("Соединение закрыто до получения полного ответа.");
            }
            _buffer.AddRange(chunk);
        }
        var result = _buffer.GetRange(0, count).ToArray();
        _buffer.RemoveRange(0, count);
        return result;
    }

    public async ValueTask<byte[]?> ReadThroughAsync(
        byte[] delimiter,
        int maxBytes,
        CancellationToken cancellationToken)
    {
        while (true)
        {
            var found = IndexOf(delimiter);
            if (found >= 0)
            {
                var length = found + delimiter.Length;
                var head = _buffer.GetRange(0, length).ToArray();
                _buffer.RemoveRange(0, length);
                return head;
            }
            if (_buffer.Count > maxBytes)
            {
                throw new NetworkFailure("Слишком большой заголовок запроса.");
            }
            var chunk = await ReceiveChunkAsync(cancellationToken).ConfigureAwait(false);
            if (chunk == null)
            {
                if (_buffer.Count == 0) return null;
                throw new NetworkFailure("Соединение закрыто до завершения заголовка.");
            }
            _buffer.AddRange(chunk);
        }
    }

    private int IndexOf(byte[] delimiter)
    {
        if (delimiter.Length == 0) return 0;
        for (var i = 0; i <= _buffer.Count - delimiter.Length; i++)
        {
            var match = true;
            for (var j = 0; j < delimiter.Length; j++)
            {
                if (_buffer[i + j] != delimiter[j])
                {
                    match = false;
                    break;
                }
            }
            if (match) return i;
        }
        return -1;
    }

    private async ValueTask<byte[]?> ReceiveChunkAsync(CancellationToken cancellationToken)
    {
        var buffer = new byte[16_384];
        int received;
        try
        {
            received = await _socket.ReceiveAsync(buffer.AsMemory(), SocketFlags.None, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (SocketException error)
        {
            throw new NetworkFailure(
                L10n.S(
                    $"Ошибка чтения данных: {error.Message}.",
                    $"Error reading data: {error.Message}."),
                alreadyLocalized: true);
        }
        if (received == 0) return null;
        if (received == buffer.Length) return buffer;
        var result = new byte[received];
        Array.Copy(buffer, result, received);
        return result;
    }
}
