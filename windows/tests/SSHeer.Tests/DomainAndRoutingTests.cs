using SSHeer.Core;

namespace SSHeer.Tests;

internal static class DomainAndRoutingTests
{
    [Test]
    public static void ExactDomainNormalizationAndMatching()
    {
        var rule = DomainRule.TryCreate("  Example.COM. ");
        Assert.NotNull(rule);
        Assert.Equal("example.com", rule!.Pattern);
        Assert.Equal(DomainRule.Kind.Exact, rule.RuleKind);
        Assert.True(rule.Matches("example.com"));
        Assert.True(rule.Matches("EXAMPLE.com."));
        Assert.True(rule.Matches("www.example.com"));
        Assert.True(rule.Matches("WWW.example.com."));
        Assert.False(rule.Matches("notexample.com"));
        Assert.False(rule.Matches("www2.example.com"));

        // Entering the www form explicitly is the same site.
        var wwwRule = DomainRule.TryCreate("www.example.com")!;
        Assert.Equal("www.example.com", wwwRule.Pattern);
        Assert.True(wwwRule.Matches("www.example.com"));
        Assert.True(wwwRule.Matches("example.com"));
        Assert.False(wwwRule.Matches("mail.example.com"));
    }

    [Test]
    public static void WildcardMatchesAnySubdomainDepthButNotApex()
    {
        var rule = DomainRule.TryCreate("*.Google.com")!;
        Assert.Equal("*.google.com", rule.Pattern);
        Assert.Equal(DomainRule.Kind.Wildcard, rule.RuleKind);
        Assert.True(rule.Matches("mail.google.com"));
        Assert.True(rule.Matches("a.b.c.google.com"));
        Assert.True(rule.Matches("MAIL.GOOGLE.COM."));
        Assert.False(rule.Matches("google.com"));
        Assert.False(rule.Matches("evilgoogle.com"));
        Assert.False(rule.Matches("google.com.evil.test"));
    }

    [Test]
    public static void IPAndCidrRules()
    {
        var ip = DomainRule.TryCreate("203.0.113.7")!;
        Assert.Equal(DomainRule.Kind.Ip, ip.RuleKind);
        Assert.True(ip.Matches("203.0.113.7"));
        Assert.False(ip.Matches("203.0.113.8"));

        var cidr = DomainRule.TryCreate("10.20.0.0/16")!;
        Assert.Equal(DomainRule.Kind.Cidr, cidr.RuleKind);
        Assert.True(cidr.Matches("10.20.30.40"));
        Assert.False(cidr.Matches("10.21.30.40"));
        Assert.False(cidr.Matches("example.com"));

        var ipv6 = DomainRule.TryCreate("2001:db8::/32")!;
        Assert.Equal(DomainRule.Kind.Cidr, ipv6.RuleKind);
        Assert.True(ipv6.Matches("2001:db8:1234::1"));
        Assert.False(ipv6.Matches("2001:db9::1"));
    }

    [Test]
    public static void InvalidRulesAreRejected()
    {
        var invalid = new[]
        {
            "", "   ", "https://example.com", "example.com/path", "*.", "*.*.example.com",
            "bad domain.com", "-bad.example.com", "bad-.example.com", "999.999.999.999",
            "10.0.0.0/33", "example.com:443", "user@example.com", "exa_mple.com",
        };
        foreach (var raw in invalid)
        {
            Assert.Null(DomainRule.TryCreate(raw), $"Expected rejection for '{raw}'");
        }
    }

    [Test]
    public static void FullModeRoutesEverySelectedAppRequestToTunnel()
    {
        var rules = Rules();
        var policy = new RoutingPolicy(true, rules, 1111);
        var decision = policy.Decide("completely-unrelated.test", RoutingMode.All);
        Assert.Equal(RouteAction.Tunnel, decision.Action);
        Assert.Equal(RouteReason.AllTunnel, decision.Reason);
    }

    [Test]
    public static void UnselectedAppsAlwaysGoDirect()
    {
        var rules = Rules();
        foreach (var killSwitch in new[] { true, false })
        {
            foreach (ushort? port in new ushort?[] { null, 1111 })
            {
                var policy = new RoutingPolicy(killSwitch, rules, port);
                var decision = policy.Decide("example.com", null);
                Assert.Equal(RouteAction.Direct, decision.Action);
                Assert.Equal(RouteReason.AppNotSelected, decision.Reason);
            }
        }
    }

    [Test]
    public static void SitesModeOnlyTunnelsMatchingHostsWhenAvailable()
    {
        var policy = new RoutingPolicy(true, Rules(), 1111);
        Assert.Equal(RouteAction.Tunnel, policy.Decide("mail.google.com", RoutingMode.Sites).Action);
        Assert.Equal(RouteAction.Direct, policy.Decide("google.com", RoutingMode.Sites).Action);
        Assert.Equal(RouteReason.SiteTunnel, policy.Decide("example.com", RoutingMode.Sites).Reason);
        Assert.Equal(RouteReason.NotInList, policy.Decide("unrelated.test", RoutingMode.Sites).Reason);
    }

    [Test]
    public static void EachApplicationCanUseItsOwnRoutingMode()
    {
        var policy = new RoutingPolicy(true, Rules(), 1111);
        Assert.Equal(RouteAction.Tunnel, policy.Decide("unrelated.test", RoutingMode.All).Action);
        Assert.Equal(RouteAction.Direct, policy.Decide("unrelated.test", RoutingMode.Sites).Action);
        Assert.Equal(RouteReason.AllTunnel, policy.Decide("example.com", RoutingMode.All).Reason);
        Assert.Equal(RouteReason.SiteTunnel, policy.Decide("example.com", RoutingMode.Sites).Reason);
    }

    [Test]
    public static void KillSwitchBlocksOnlyTrafficThatWouldUseTunnel()
    {
        var down = new RoutingPolicy(true, Rules(), null);
        Assert.Equal(RouteAction.Blocked, down.Decide("anything.test", RoutingMode.All).Action);
        Assert.Equal(RouteAction.Blocked, down.Decide("example.com", RoutingMode.Sites).Action);
        Assert.Equal(RouteAction.Blocked, down.Decide("mail.google.com", RoutingMode.Sites).Action);
        Assert.Equal(RouteAction.Direct, down.Decide("unrelated.test", RoutingMode.Sites).Action);
        Assert.Equal(RouteAction.Direct, down.Decide("anything.test", null).Action);
    }

    [Test]
    public static void WithoutKillSwitchTrafficFallsBackToDirectWhenTunnelIsDown()
    {
        var down = new RoutingPolicy(false, Rules(), null);
        Assert.Equal(RouteAction.Direct, down.Decide("anything.test", RoutingMode.All).Action);
        Assert.Equal(RouteReason.TunnelUnavailableFallback, down.Decide("anything.test", RoutingMode.All).Reason);
        Assert.Equal(RouteAction.Direct, down.Decide("example.com", RoutingMode.Sites).Action);
        Assert.Equal(RouteReason.NotInList, down.Decide("unrelated.test", RoutingMode.Sites).Reason);
    }

    [Test]
    public static void RuleChangesApplyImmediately()
    {
        var rules = Rules();
        var policy = new RoutingPolicy(true, Array.Empty<DomainRule>(), 1111);
        Assert.Equal(RouteAction.Direct, policy.Decide("example.com", RoutingMode.Sites).Action);

        policy.SetRules(rules);
        Assert.Equal(RouteAction.Tunnel, policy.Decide("example.com", RoutingMode.Sites).Action);
        Assert.Equal(RouteAction.Direct, policy.Decide("not-example.com", RoutingMode.Sites).Action);

        policy.SetRules(new[] { rules[1] });
        Assert.Equal(RouteAction.Direct, policy.Decide("example.com", RoutingMode.Sites).Action);
        Assert.Equal(RouteAction.Tunnel, policy.Decide("mail.google.com", RoutingMode.Sites).Action);

        Assert.Equal(RouteAction.Tunnel, policy.Decide("not-example.com", RoutingMode.All).Action);

        policy.SetKillSwitch(false);
        policy.SetUpstreamPort(null);
        Assert.Equal(RouteAction.Direct, policy.Decide("not-example.com", RoutingMode.All).Action);
    }

    [Test]
    public static void AbsoluteGetIsRewrittenToOriginFormAndConnectionIsClosed()
    {
        var head = System.Text.Encoding.UTF8.GetBytes(
            "GET http://example.com:8080/a/b?x=1 HTTP/1.1\r\nHost: example.com:8080\r\nProxy-Connection: keep-alive\r\nUser-Agent: Test\r\n\r\n");
        var request = HTTPProxyParser.Parse(head);
        Assert.Equal("GET", request.Method);
        Assert.Equal("example.com", request.Host);
        Assert.Equal((ushort)8080, request.Port);
        Assert.Equal(HTTPProxyRequest.RequestKind.Forward, request.Kind);
        var text = System.Text.Encoding.UTF8.GetString(request.OriginFormHead!);
        Assert.True(text.StartsWith("GET /a/b?x=1 HTTP/1.1\r\n", StringComparison.Ordinal));
        Assert.Contains("Host: example.com:8080\r\n", text);
        Assert.Contains("User-Agent: Test\r\n", text);
        Assert.Contains("Connection: close\r\n", text);
        Assert.False(text.ToLowerInvariant().Contains("proxy-connection"));
    }

    [Test]
    public static void ConnectWithIPv6AndPort()
    {
        var head = System.Text.Encoding.UTF8.GetBytes(
            "CONNECT [2001:db8::1]:443 HTTP/1.1\r\nHost: [2001:db8::1]:443\r\n\r\n");
        var request = HTTPProxyParser.Parse(head);
        Assert.Equal(HTTPProxyRequest.RequestKind.Connect, request.Kind);
        Assert.Equal("2001:db8::1", request.Host);
        Assert.Equal((ushort)443, request.Port);
    }

    [Test]
    public static void ConnectWithoutHostHeaderIsAccepted()
    {
        var head = System.Text.Encoding.UTF8.GetBytes("CONNECT example.com:443 HTTP/1.0\r\n\r\n");
        var request = HTTPProxyParser.Parse(head);
        Assert.Equal(HTTPProxyRequest.RequestKind.Connect, request.Kind);
        Assert.Equal("example.com", request.Host);
        Assert.Equal((ushort)443, request.Port);
    }

    [Test]
    public static void OriginFormUsesHostHeader()
    {
        var head = System.Text.Encoding.UTF8.GetBytes(
            "POST /submit HTTP/1.0\r\nHost: api.example.com\r\nContent-Length: 3\r\n\r\n");
        var request = HTTPProxyParser.Parse(head);
        Assert.Equal("POST", request.Method);
        Assert.Equal("api.example.com", request.Host);
        Assert.Equal((ushort)80, request.Port);
        Assert.Equal(HTTPProxyRequest.RequestKind.Forward, request.Kind);
        var text = System.Text.Encoding.UTF8.GetString(request.OriginFormHead!);
        Assert.Contains("Content-Length: 3\r\n", text);
        Assert.Contains("Host: api.example.com\r\n", text);
    }

    [Test]
    public static void MalformedRequestsAreRejected()
    {
        Assert.Throws<NetworkFailure>(() => HTTPProxyParser.Parse(
            System.Text.Encoding.UTF8.GetBytes("hello\r\n\r\n")));
        Assert.Throws<NetworkFailure>(() => HTTPProxyParser.Parse(
            System.Text.Encoding.UTF8.GetBytes("GET https://example.com/ HTTP/1.1\r\nHost: example.com\r\n\r\n")));
        Assert.Throws<NetworkFailure>(() => HTTPProxyParser.Parse(
            System.Text.Encoding.UTF8.GetBytes("CONNECT badhost:99999 HTTP/1.1\r\n\r\n")));
    }

    private static List<DomainRule> Rules() => new()
    {
        DomainRule.TryCreate("example.com")!,
        DomainRule.TryCreate("*.google.com")!,
    };
}
