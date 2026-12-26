using System.Net;
using System.Net.Sockets;
using System.Text;

namespace SSHeer.Core;

public enum RoutingMode
{
    All,
    Sites,
}

public sealed class SelectedApp
{
    public string Path { get; set; } = "";
    public string Name { get; set; } = "";
    public string BundleID { get; set; } = "";
    public RoutingMode RoutingMode { get; set; } = RoutingMode.All;

    public string Id => Path;

    public SelectedApp() { }

    public SelectedApp(string path, string name, string bundleID, RoutingMode routingMode = RoutingMode.All)
    {
        Path = path;
        Name = name;
        BundleID = bundleID;
        RoutingMode = routingMode;
    }
}

public enum RouteAction
{
    Tunnel,
    Direct,
    Blocked,
}

public enum RouteReason
{
    AllTunnel,
    SiteTunnel,
    AppNotSelected,
    NotInList,
    TunnelUnavailableBlock,
    TunnelUnavailableFallback,
}

public sealed record RouteDecision(RouteAction Action, RouteReason Reason, string? MatchedRule = null);

public sealed record RoutingSnapshot(bool KillSwitch, IReadOnlyList<DomainRule> Rules, ushort? UpstreamPort)
{
    public bool TunnelAvailable => UpstreamPort != null;
}

/// <summary>A site rule. Supported syntax:
///   example.com       — exact host (also its www variant)
///   *.example.com     — any subdomain of example.com (not example.com itself)
///   203.0.113.7       — exact IPv4 / IPv6 address
///   10.0.0.0/8        — IPv4 / IPv6 network</summary>
public sealed class DomainRule
{
    public enum Kind
    {
        Exact,
        Wildcard,
        Ip,
        Cidr,
    }

    public string Pattern { get; }
    public Kind RuleKind { get; }
    public string Value { get; }
    public int? PrefixLength { get; }

    private DomainRule(string pattern, Kind kind, string value, int? prefixLength)
    {
        Pattern = pattern;
        RuleKind = kind;
        Value = value;
        PrefixLength = prefixLength;
    }

    public static DomainRule? TryCreate(string raw)
    {
        var lowered = raw.Trim().ToLowerInvariant();
        if (lowered.Length == 0 || lowered.Length > 300) return null;

        if (lowered.StartsWith("*.", StringComparison.Ordinal))
        {
            var domain = NormalizeDomain(lowered[2..]);
            if (domain == null) return null;
            return new DomainRule("*." + domain, Kind.Wildcard, domain, null);
        }

        if (lowered.Contains('/'))
        {
            var parts = lowered.Split('/');
            if (parts.Length != 2) return null;
            var baseIp = CanonicalIp(parts[0]);
            if (baseIp == null) return null;
            if (!TryParsePrefix(parts[1], out var prefix)) return null;
            var maxPrefix = baseIp.Contains(':') ? 128 : 32;
            if (prefix < 0 || prefix > maxPrefix) return null;
            return new DomainRule($"{baseIp}/{prefix}", Kind.Cidr, baseIp, prefix);
        }

        var ip = CanonicalIp(lowered);
        if (ip != null)
        {
            return new DomainRule(ip, Kind.Ip, ip, null);
        }

        var exact = NormalizeDomain(lowered);
        if (exact == null) return null;
        return new DomainRule(exact, Kind.Exact, exact, null);
    }

    private static bool TryParsePrefix(string text, out int prefix)
    {
        prefix = 0;
        if (text.Length == 0 || text.Length > 3) return false;
        foreach (var c in text)
        {
            if (c < '0' || c > '9') return false;
        }
        return int.TryParse(text, out prefix);
    }

    public bool Matches(string rawHost)
    {
        var host = NormalizeHost(rawHost);
        if (host.Length == 0) return false;

        switch (RuleKind)
        {
            case Kind.Exact:
            {
                var wwwAlias = Value.StartsWith("www.", StringComparison.Ordinal)
                    ? Value[4..]
                    : "www." + Value;
                return host == Value || host == wwwAlias;
            }
            case Kind.Wildcard:
            {
                var suffix = "." + Value;
                return host.EndsWith(suffix, StringComparison.Ordinal) && host.Length > Value.Length + 1;
            }
            case Kind.Ip:
            {
                var a = AddressBytes(host);
                var b = AddressBytes(Value);
                return a != null && b != null && a.SequenceEqual(b);
            }
            case Kind.Cidr:
            {
                if (PrefixLength == null) return false;
                var a = AddressBytes(host);
                var b = AddressBytes(Value);
                if (a == null || b == null || a.Length != b.Length) return false;
                var prefix = PrefixLength.Value;
                var fullBytes = prefix / 8;
                var remainder = prefix % 8;
                for (var i = 0; i < fullBytes; i++)
                {
                    if (a[i] != b[i]) return false;
                }
                if (remainder > 0)
                {
                    var mask = (byte)(0xFF << (8 - remainder));
                    if ((a[fullBytes] & mask) != (b[fullBytes] & mask)) return false;
                }
                return true;
            }
            default:
                return false;
        }
    }

    public static string NormalizeHost(string raw)
    {
        var host = raw.Trim().ToLowerInvariant();
        if (host.StartsWith('[') && host.EndsWith(']') && host.Length >= 2)
        {
            host = host[1..^1];
        }
        host = host.TrimEnd('.');
        var percent = host.IndexOf('%');
        if (percent >= 0) host = host[..percent];
        return host;
    }

    private static string? NormalizeDomain(string input)
    {
        var domain = input.TrimEnd('.');
        if (domain.Length == 0 || domain.Length > 253) return null;
        var labels = domain.Split('.');
        for (var index = 0; index < labels.Length; index++)
        {
            var label = labels[index];
            if (label.Length == 0 || label.Length > 63) return null;
            if (label[0] == '-' || label[^1] == '-') return null;
            foreach (var c in label)
            {
                var asciiLetter = (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '-';
                if (!asciiLetter) return null;
            }
            if (index == labels.Length - 1 && label.All(c => c >= '0' && c <= '9')) return null;
        }
        return domain;
    }

    private static string? CanonicalIp(string input)
    {
        var host = input;
        if (host.StartsWith('[') && host.EndsWith(']') && host.Length >= 2) host = host[1..^1];
        if (host.Contains('%')) return null;

        if (host.Contains(':'))
        {
            if (!IPAddress.TryParse(host, out var v6)) return null;
            if (v6.AddressFamily != AddressFamily.InterNetworkV6) return null;
            return v6.ToString();
        }

        if (!TryParseStrictIPv4(host, out var address)) return null;
        return address.ToString();
    }

    private static bool TryParseStrictIPv4(string host, out IPAddress address)
    {
        address = IPAddress.None;
        var parts = host.Split('.');
        if (parts.Length != 4) return false;
        var bytes = new byte[4];
        for (var i = 0; i < 4; i++)
        {
            var part = parts[i];
            if (part.Length == 0 || part.Length > 3) return false;
            if (part.Length > 1 && part[0] == '0') return false;
            if (!int.TryParse(part, out var value) || value < 0 || value > 255) return false;
            bytes[i] = (byte)value;
        }
        address = new IPAddress(bytes);
        return true;
    }

    private static byte[]? AddressBytes(string input)
    {
        var host = input;
        if (host.StartsWith('[') && host.EndsWith(']') && host.Length >= 2) host = host[1..^1];
        if (host.Contains('%')) return null;
        if (host.Contains(':'))
        {
            if (!IPAddress.TryParse(host, out var v6) || v6.AddressFamily != AddressFamily.InterNetworkV6) return null;
            return v6.GetAddressBytes();
        }
        if (!TryParseStrictIPv4(host, out var v4)) return null;
        return v4.GetAddressBytes();
    }
}

/// <summary>Thread-safe routing policy shared by the local proxy and the UI model.</summary>
public sealed class RoutingPolicy
{
    private readonly object _gate = new();
    private bool _killSwitch;
    private List<DomainRule> _rules;
    private ushort? _upstreamPort;

    public RoutingPolicy(bool killSwitch, IEnumerable<DomainRule> rules, ushort? upstreamPort = null)
    {
        _killSwitch = killSwitch;
        _rules = rules.ToList();
        _upstreamPort = upstreamPort;
    }

    public void SetKillSwitch(bool enabled)
    {
        lock (_gate) _killSwitch = enabled;
    }

    public void SetRules(IEnumerable<DomainRule> rules)
    {
        var copy = rules.ToList();
        lock (_gate) _rules = copy;
    }

    public void SetUpstreamPort(ushort? port)
    {
        lock (_gate) _upstreamPort = port;
    }

    public RoutingSnapshot Snapshot()
    {
        lock (_gate)
        {
            return new RoutingSnapshot(_killSwitch, _rules.ToArray(), _upstreamPort);
        }
    }

    /// <summary><paramref name="appMode"/> is the routing mode of the application that owns
    /// the connection, or null when the application is not selected.</summary>
    public RouteDecision Decide(string host, RoutingMode? appMode)
    {
        bool killSwitch;
        List<DomainRule> rules;
        bool available;
        lock (_gate)
        {
            killSwitch = _killSwitch;
            rules = _rules;
            available = _upstreamPort != null;
        }

        if (appMode == null)
        {
            return new RouteDecision(RouteAction.Direct, RouteReason.AppNotSelected);
        }

        var matched = rules.FirstOrDefault(rule => rule.Matches(host));

        if (appMode == RoutingMode.Sites && matched == null)
        {
            return new RouteDecision(RouteAction.Direct, RouteReason.NotInList);
        }

        if (available)
        {
            return new RouteDecision(
                RouteAction.Tunnel,
                appMode == RoutingMode.All ? RouteReason.AllTunnel : RouteReason.SiteTunnel,
                matched?.Pattern);
        }

        if (killSwitch)
        {
            return new RouteDecision(RouteAction.Blocked, RouteReason.TunnelUnavailableBlock, matched?.Pattern);
        }

        return new RouteDecision(RouteAction.Direct, RouteReason.TunnelUnavailableFallback, matched?.Pattern);
    }
}
