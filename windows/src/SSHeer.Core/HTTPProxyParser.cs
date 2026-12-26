using System.Text;

namespace SSHeer.Core;

public sealed class HTTPProxyRequest
{
    public enum RequestKind
    {
        Connect,
        Forward,
    }

    public RequestKind Kind { get; }
    public string Method { get; }
    public string Host { get; }
    public ushort Port { get; }
    public byte[]? OriginFormHead { get; }

    private HTTPProxyRequest(RequestKind kind, string method, string host, ushort port, byte[]? originFormHead = null)
    {
        Kind = kind;
        Method = method;
        Host = host;
        Port = port;
        OriginFormHead = originFormHead;
    }

    public static HTTPProxyRequest Connect(string host, ushort port) =>
        new(RequestKind.Connect, "CONNECT", host, port);

    public static HTTPProxyRequest Forward(string method, string host, ushort port, byte[] originFormHead) =>
        new(RequestKind.Forward, method, host, port, originFormHead);
}

public static class HTTPProxyParser
{
    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <summary>Parses a complete HTTP request head (including the terminating blank line).
    /// CONNECT requests are tunnel requests; every other method is handled as a
    /// one-request-per-connection plain HTTP forward proxy request.</summary>
    public static HTTPProxyRequest Parse(byte[] head)
    {
        string text;
        try
        {
            text = StrictUtf8.GetString(head);
        }
        catch (DecoderFallbackException)
        {
            throw new NetworkFailure("HTTP-заголовок не является корректным UTF-8.");
        }

        var lines = text.Split(new[] { "\r\n" }, StringSplitOptions.None);
        var requestLine = lines.Length > 0 ? lines[0] : "";
        if (requestLine.Length == 0)
        {
            throw new NetworkFailure("Пустая строка HTTP-запроса.");
        }

        var parts = requestLine.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != 3 || !parts[2].StartsWith("HTTP/1.", StringComparison.Ordinal))
        {
            throw new NetworkFailure("Некорректная строка HTTP-запроса.");
        }

        var method = parts[0];
        var target = parts[1];
        var version = parts[2];

        var headers = new List<(string Name, string Value)>();
        for (var i = 1; i < lines.Length; i++)
        {
            var line = lines[i];
            if (line.Length == 0) break;
            var colon = line.IndexOf(':');
            if (colon < 0)
            {
                throw new NetworkFailure("Некорректный HTTP-заголовок.");
            }
            var name = line[..colon].Trim();
            var value = line[(colon + 1)..].Trim();
            if (name.Length > 0) headers.Add((name, value));
        }

        string? HeaderValue(string name)
        {
            foreach (var header in headers)
            {
                if (string.Equals(header.Name, name, StringComparison.OrdinalIgnoreCase)) return header.Value;
            }
            return null;
        }

        if (string.Equals(method, "CONNECT", StringComparison.OrdinalIgnoreCase))
        {
            var parsed = ParseHostPort(target, 443);
            if (parsed == null || parsed.Value.Host.Length == 0)
            {
                throw new NetworkFailure("Некорректный адрес в CONNECT-запросе.");
            }
            return HTTPProxyRequest.Connect(parsed.Value.Host, parsed.Value.Port);
        }

        string? host = null;
        ushort port = 80;
        var originTarget = target;

        if (target.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
        {
            var rest = target[7..];
            var authorityEnd = rest.IndexOfAny(new[] { '/', '?', '#' });
            var parsed = ParseHostPort(authorityEnd < 0 ? rest : rest[..authorityEnd], 80);
            if (parsed == null || parsed.Value.Host.Length == 0)
            {
                throw new NetworkFailure("Некорректный абсолютный HTTP-адрес.");
            }
            host = parsed.Value.Host;
            port = parsed.Value.Port;
            var tail = authorityEnd < 0 ? "" : rest[authorityEnd..];
            if (tail.StartsWith('#')) tail = "";
            if (tail.Length == 0)
            {
                originTarget = "/";
            }
            else if (tail.StartsWith('?'))
            {
                originTarget = "/" + tail;
            }
            else
            {
                originTarget = tail;
            }
        }
        else if (target.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            throw new NetworkFailure("HTTPS-запросы должны использовать метод CONNECT.");
        }
        else if (target.StartsWith('/') || target == "*")
        {
            var hostHeader = HeaderValue("host");
            var parsed = hostHeader == null ? null : ParseHostPort(hostHeader, 80);
            if (parsed == null)
            {
                throw new NetworkFailure("В HTTP-запросе отсутствует заголовок Host.");
            }
            host = parsed.Value.Host;
            port = parsed.Value.Port;
        }
        else
        {
            throw new NetworkFailure("Неподдерживаемая форма HTTP-запроса.");
        }

        if (string.IsNullOrEmpty(host))
        {
            throw new NetworkFailure("Не удалось определить сайт HTTP-запроса.");
        }
        if (ContainsUnsafeHostCharacters(host))
        {
            throw new NetworkFailure("Некорректный адрес сайта в HTTP-запросе.");
        }

        var rebuilt = new List<string> { $"{method} {originTarget} {version}" };
        var hasHostHeader = false;
        foreach (var header in headers)
        {
            var lower = header.Name.ToLowerInvariant();
            if (lower is "proxy-connection" or "proxy-authorization" or "connection" or "keep-alive")
            {
                continue;
            }
            if (lower == "host")
            {
                hasHostHeader = true;
                rebuilt.Add($"Host: {header.Value}");
            }
            else
            {
                rebuilt.Add($"{header.Name}: {header.Value}");
            }
        }
        if (!hasHostHeader)
        {
            rebuilt.Add($"Host: {HostHeaderValue(host, port)}");
        }
        rebuilt.Add("Connection: close");

        byte[] rebuiltData;
        try
        {
            rebuiltData = StrictUtf8.GetBytes(string.Join("\r\n", rebuilt) + "\r\n\r\n");
        }
        catch (EncoderFallbackException)
        {
            throw new NetworkFailure("Не удалось подготовить HTTP-запрос.");
        }

        return HTTPProxyRequest.Forward(method, host, port, rebuiltData);
    }

    public static (string Host, ushort Port)? ParseHostPort(string authority, ushort defaultPort)
    {
        var value = authority.Trim();
        if (value.Length == 0 || value.Contains('/') || value.Contains('@')) return null;

        if (value.StartsWith('['))
        {
            var closing = value.IndexOf(']');
            if (closing < 0) return null;
            var host = value[1..closing];
            var remainder = value[(closing + 1)..];
            if (remainder.Length == 0) return (host, defaultPort);
            if (remainder[0] != ':') return null;
            var port = PortNumber(remainder[1..]);
            return port == null ? null : (host, port.Value);
        }

        var colonCount = value.Count(c => c == ':');
        if (colonCount == 1)
        {
            var colon = value.LastIndexOf(':');
            var host = value[..colon];
            var port = PortNumber(value[(colon + 1)..]);
            if (host.Length == 0 || port == null) return null;
            return (host, port.Value);
        }
        if (colonCount > 1)
        {
            // A bare IPv6 literal.
            return (value, defaultPort);
        }
        return (value, defaultPort);
    }

    private static ushort? PortNumber(string text)
    {
        if (text.Length == 0) return null;
        foreach (var c in text)
        {
            if (c < '0' || c > '9') return null;
        }
        if (!ushort.TryParse(text, out var value) || value == 0) return null;
        return value;
    }

    private static string HostHeaderValue(string host, ushort port)
    {
        var renderedHost = host.Contains(':') ? $"[{host}]" : host;
        return port == 80 ? renderedHost : $"{renderedHost}:{port}";
    }

    private static bool ContainsUnsafeHostCharacters(string host)
    {
        foreach (var c in host)
        {
            if (char.IsWhiteSpace(c) || char.IsControl(c)) return true;
        }
        return host.Contains('/') || host.Contains('@') || host.Contains('\\');
    }
}
