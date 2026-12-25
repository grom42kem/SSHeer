import XCTest
@testable import TunnelCore

final class DomainRuleTests: XCTestCase {
    func testExactDomainNormalizationAndMatching() throws {
        let rule = try XCTUnwrap(DomainRule(pattern: "  Example.COM. "))
        XCTAssertEqual(rule.pattern, "example.com")
        XCTAssertEqual(rule.kind, .exact)
        XCTAssertTrue(rule.matches(host: "example.com"))
        XCTAssertTrue(rule.matches(host: "EXAMPLE.com."))
        XCTAssertTrue(rule.matches(host: "www.example.com"))
        XCTAssertTrue(rule.matches(host: "WWW.example.com."))
        XCTAssertFalse(rule.matches(host: "notexample.com"))
        XCTAssertFalse(rule.matches(host: "www2.example.com"))

        // Entering the www form explicitly is the same site.
        let wwwRule = try XCTUnwrap(DomainRule(pattern: "www.example.com"))
        XCTAssertEqual(wwwRule.pattern, "www.example.com")
        XCTAssertTrue(wwwRule.matches(host: "www.example.com"))
        XCTAssertTrue(wwwRule.matches(host: "example.com"))
        XCTAssertFalse(wwwRule.matches(host: "mail.example.com"))
    }

    func testWildcardMatchesAnySubdomainDepthButNotApex() throws {
        let rule = try XCTUnwrap(DomainRule(pattern: "*.Google.com"))
        XCTAssertEqual(rule.pattern, "*.google.com")
        XCTAssertEqual(rule.kind, .wildcard)
        XCTAssertTrue(rule.matches(host: "mail.google.com"))
        XCTAssertTrue(rule.matches(host: "a.b.c.google.com"))
        XCTAssertTrue(rule.matches(host: "MAIL.GOOGLE.COM."))
        XCTAssertFalse(rule.matches(host: "google.com"))
        XCTAssertFalse(rule.matches(host: "evilgoogle.com"))
        XCTAssertFalse(rule.matches(host: "google.com.evil.test"))
    }

    func testIPAndCIDRRules() throws {
        let ip = try XCTUnwrap(DomainRule(pattern: "203.0.113.7"))
        XCTAssertEqual(ip.kind, .ip)
        XCTAssertTrue(ip.matches(host: "203.0.113.7"))
        XCTAssertFalse(ip.matches(host: "203.0.113.8"))

        let cidr = try XCTUnwrap(DomainRule(pattern: "10.20.0.0/16"))
        XCTAssertEqual(cidr.kind, .cidr)
        XCTAssertTrue(cidr.matches(host: "10.20.30.40"))
        XCTAssertFalse(cidr.matches(host: "10.21.30.40"))
        XCTAssertFalse(cidr.matches(host: "example.com"))

        let ipv6 = try XCTUnwrap(DomainRule(pattern: "2001:db8::/32"))
        XCTAssertEqual(ipv6.kind, .cidr)
        XCTAssertTrue(ipv6.matches(host: "2001:db8:1234::1"))
        XCTAssertFalse(ipv6.matches(host: "2001:db9::1"))
    }

    func testInvalidRulesAreRejected() {
        let invalid = [
            "", "   ", "https://example.com", "example.com/path", "*.", "*.*.example.com",
            "bad domain.com", "-bad.example.com", "bad-.example.com", "999.999.999.999",
            "10.0.0.0/33", "example.com:443", "user@example.com", "exa_mple.com"
        ]
        for raw in invalid {
            XCTAssertNil(DomainRule(pattern: raw), "Expected rejection for \(raw)")
        }
    }
}

final class RoutingPolicyTests: XCTestCase {
    private let rules = [
        DomainRule(pattern: "example.com")!,
        DomainRule(pattern: "*.google.com")!
    ]

    func testFullModeRoutesEverySelectedAppRequestToTunnel() {
        let policy = RoutingPolicy(killSwitch: true, rules: rules, upstreamPort: 1111)
        let decision = policy.decide(host: "completely-unrelated.test", appMode: .all)
        XCTAssertEqual(decision.action, .tunnel)
        XCTAssertEqual(decision.reason, .allTunnel)
    }

    func testUnselectedAppsAlwaysGoDirect() {
        for killSwitch in [true, false] {
            for port in [UInt16?.none, UInt16?.some(1111)] {
                let policy = RoutingPolicy(killSwitch: killSwitch, rules: rules, upstreamPort: port)
                let decision = policy.decide(host: "example.com", appMode: nil)
                XCTAssertEqual(decision.action, .direct)
                XCTAssertEqual(decision.reason, .appNotSelected)
            }
        }
    }

    func testSitesModeOnlyTunnelsMatchingHostsWhenAvailable() {
        let policy = RoutingPolicy(killSwitch: true, rules: rules, upstreamPort: 1111)
        XCTAssertEqual(policy.decide(host: "mail.google.com", appMode: .sites).action, .tunnel)
        XCTAssertEqual(policy.decide(host: "google.com", appMode: .sites).action, .direct)
        XCTAssertEqual(policy.decide(host: "example.com", appMode: .sites).reason, .siteTunnel)
        XCTAssertEqual(policy.decide(host: "unrelated.test", appMode: .sites).reason, .notInList)
    }

    func testEachApplicationCanUseItsOwnRoutingMode() {
        let policy = RoutingPolicy(killSwitch: true, rules: rules, upstreamPort: 1111)
        // Same policy and same host: only the owning app's mode differs.
        XCTAssertEqual(policy.decide(host: "unrelated.test", appMode: .all).action, .tunnel)
        XCTAssertEqual(policy.decide(host: "unrelated.test", appMode: .sites).action, .direct)
        XCTAssertEqual(policy.decide(host: "example.com", appMode: .all).reason, .allTunnel)
        XCTAssertEqual(policy.decide(host: "example.com", appMode: .sites).reason, .siteTunnel)
    }

    func testKillSwitchBlocksOnlyTrafficThatWouldUseTunnel() {
        let down = RoutingPolicy(killSwitch: true, rules: rules, upstreamPort: nil)
        XCTAssertEqual(down.decide(host: "anything.test", appMode: .all).action, .blocked)
        XCTAssertEqual(down.decide(host: "example.com", appMode: .sites).action, .blocked)
        XCTAssertEqual(down.decide(host: "mail.google.com", appMode: .sites).action, .blocked)
        XCTAssertEqual(down.decide(host: "unrelated.test", appMode: .sites).action, .direct)
        XCTAssertEqual(down.decide(host: "anything.test", appMode: nil).action, .direct)
    }

    func testWithoutKillSwitchTrafficFallsBackToDirectWhenTunnelIsDown() {
        let down = RoutingPolicy(killSwitch: false, rules: rules, upstreamPort: nil)
        XCTAssertEqual(down.decide(host: "anything.test", appMode: .all).action, .direct)
        XCTAssertEqual(down.decide(host: "anything.test", appMode: .all).reason, .tunnelUnavailableFallback)
        XCTAssertEqual(down.decide(host: "example.com", appMode: .sites).action, .direct)
        XCTAssertEqual(down.decide(host: "unrelated.test", appMode: .sites).reason, .notInList)
    }

    func testRuleChangesApplyImmediately() {
        let policy = RoutingPolicy(killSwitch: true, rules: [], upstreamPort: 1111)
        XCTAssertEqual(policy.decide(host: "example.com", appMode: .sites).action, .direct)

        policy.setRules(rules)
        XCTAssertEqual(policy.decide(host: "example.com", appMode: .sites).action, .tunnel)
        XCTAssertEqual(policy.decide(host: "not-example.com", appMode: .sites).action, .direct)

        policy.setRules([rules[1]])
        XCTAssertEqual(policy.decide(host: "example.com", appMode: .sites).action, .direct)
        XCTAssertEqual(policy.decide(host: "mail.google.com", appMode: .sites).action, .tunnel)

        // An app in "all traffic" mode ignores the site list.
        XCTAssertEqual(policy.decide(host: "not-example.com", appMode: .all).action, .tunnel)

        policy.setKillSwitch(false)
        policy.setUpstreamPort(nil)
        XCTAssertEqual(policy.decide(host: "not-example.com", appMode: .all).action, .direct)
    }
}

final class HTTPProxyParserTests: XCTestCase {
    func testAbsoluteGetIsRewrittenToOriginFormAndConnectionIsClosed() throws {
        let head = Data("GET http://example.com:8080/a/b?x=1 HTTP/1.1\r\nHost: example.com:8080\r\nProxy-Connection: keep-alive\r\nUser-Agent: Test\r\n\r\n".utf8)
        let request = try HTTPProxyParser.parse(head: head)
        XCTAssertEqual(request.method, "GET")
        XCTAssertEqual(request.host, "example.com")
        XCTAssertEqual(request.port, 8080)
        guard case .forward(let rewritten) = request.kind else { return XCTFail("Expected forward request") }
        let text = String(decoding: rewritten, as: UTF8.self)
        XCTAssertTrue(text.hasPrefix("GET /a/b?x=1 HTTP/1.1\r\n"))
        XCTAssertTrue(text.contains("Host: example.com:8080\r\n"))
        XCTAssertTrue(text.contains("User-Agent: Test\r\n"))
        XCTAssertTrue(text.contains("Connection: close\r\n"))
        XCTAssertFalse(text.lowercased().contains("proxy-connection"))
    }

    func testConnectWithIPv6AndPort() throws {
        let request = try HTTPProxyParser.parse(head: Data("CONNECT [2001:db8::1]:443 HTTP/1.1\r\nHost: [2001:db8::1]:443\r\n\r\n".utf8))
        XCTAssertEqual(request.kind, .connect)
        XCTAssertEqual(request.host, "2001:db8::1")
        XCTAssertEqual(request.port, 443)
    }

    func testConnectWithoutHostHeaderIsAccepted() throws {
        // Python's urllib sends CONNECT without a Host header.
        let request = try HTTPProxyParser.parse(head: Data("CONNECT example.com:443 HTTP/1.0\r\n\r\n".utf8))
        XCTAssertEqual(request.kind, .connect)
        XCTAssertEqual(request.host, "example.com")
        XCTAssertEqual(request.port, 443)
    }

    func testOriginFormUsesHostHeader() throws {
        let head = Data("POST /submit HTTP/1.0\r\nHost: api.example.com\r\nContent-Length: 3\r\n\r\n".utf8)
        let request = try HTTPProxyParser.parse(head: head)
        XCTAssertEqual(request.method, "POST")
        XCTAssertEqual(request.host, "api.example.com")
        XCTAssertEqual(request.port, 80)
        guard case .forward(let rewritten) = request.kind else { return XCTFail("Expected forward request") }
        let text = String(decoding: rewritten, as: UTF8.self)
        XCTAssertTrue(text.contains("Content-Length: 3\r\n"))
        XCTAssertTrue(text.contains("Host: api.example.com\r\n"))
    }

    func testMalformedRequestsAreRejected() {
        XCTAssertThrowsError(try HTTPProxyParser.parse(head: Data("hello\r\n\r\n".utf8)))
        XCTAssertThrowsError(try HTTPProxyParser.parse(head: Data("GET https://example.com/ HTTP/1.1\r\nHost: example.com\r\n\r\n".utf8)))
        XCTAssertThrowsError(try HTTPProxyParser.parse(head: Data("CONNECT badhost:99999 HTTP/1.1\r\n\r\n".utf8)))
    }
}
