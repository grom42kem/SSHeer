import Foundation
import Darwin

public enum RoutingMode: String, Codable, CaseIterable, Identifiable, Sendable {
    case all
    case sites

    public var id: String { rawValue }
}

public struct SelectedApp: Codable, Hashable, Identifiable, Sendable {
    public var path: String
    public var name: String
    public var bundleID: String
    public var routingMode: RoutingMode

    public var id: String { path }

    public init(path: String, name: String, bundleID: String, routingMode: RoutingMode = .all) {
        self.path = path
        self.name = name
        self.bundleID = bundleID
        self.routingMode = routingMode
    }

    private enum CodingKeys: String, CodingKey {
        case path, name, bundleID, routingMode
    }

    public init(from decoder: Decoder) throws {
        let container = try decoder.container(keyedBy: CodingKeys.self)
        path = try container.decode(String.self, forKey: .path)
        name = try container.decode(String.self, forKey: .name)
        bundleID = try container.decodeIfPresent(String.self, forKey: .bundleID) ?? ""
        routingMode = try container.decodeIfPresent(RoutingMode.self, forKey: .routingMode) ?? .all
    }
}

public enum RouteAction: String, Sendable {
    case tunnel
    case direct
    case blocked
}

public enum RouteReason: String, Sendable {
    case allTunnel
    case siteTunnel
    case appNotSelected
    case notInList
    case tunnelUnavailableBlock
    case tunnelUnavailableFallback
}

public struct RouteDecision: Equatable, Sendable {
    public let action: RouteAction
    public let reason: RouteReason
    public let matchedRule: String?

    public init(action: RouteAction, reason: RouteReason, matchedRule: String? = nil) {
        self.action = action
        self.reason = reason
        self.matchedRule = matchedRule
    }
}

public struct RoutingSnapshot: Equatable, Sendable {
    public let killSwitch: Bool
    public let rules: [DomainRule]
    public let upstreamPort: UInt16?

    public var tunnelAvailable: Bool { upstreamPort != nil }
}

/// A site rule. Supported syntax:
///   example.com       — exact host
///   *.example.com     — any subdomain of example.com (not example.com itself)
///   203.0.113.7       — exact IPv4 / IPv6 address
///   10.0.0.0/8        — IPv4 / IPv6 network
public struct DomainRule: Codable, Hashable, Identifiable, Sendable {
    public enum Kind: String, Codable, Sendable {
        case exact
        case wildcard
        case ip
        case cidr
    }

    public let pattern: String
    public let kind: Kind
    public let value: String
    public let prefixLength: Int?

    public var id: String { pattern }

    public init?(pattern raw: String) {
        let lowered = raw.trimmingCharacters(in: .whitespacesAndNewlines).lowercased()
        guard !lowered.isEmpty, lowered.count <= 300 else { return nil }

        if lowered.hasPrefix("*.") {
            let rest = String(lowered.dropFirst(2))
            guard let domain = DomainRule.normalizedDomain(rest) else { return nil }
            self.pattern = "*." + domain
            self.kind = .wildcard
            self.value = domain
            self.prefixLength = nil
            return
        }

        if lowered.contains("/") {
            let parts = lowered.split(separator: "/", omittingEmptySubsequences: false)
            guard parts.count == 2,
                  let base = DomainRule.canonicalIP(String(parts[0])),
                  let prefix = Int(parts[1]) else { return nil }
            let maxPrefix = base.contains(":") ? 128 : 32
            guard prefix >= 0, prefix <= maxPrefix else { return nil }
            self.pattern = "\(base)/\(prefix)"
            self.kind = .cidr
            self.value = base
            self.prefixLength = prefix
            return
        }

        if let ip = DomainRule.canonicalIP(lowered) {
            self.pattern = ip
            self.kind = .ip
            self.value = ip
            self.prefixLength = nil
            return
        }

        guard let domain = DomainRule.normalizedDomain(lowered) else { return nil }
        self.pattern = domain
        self.kind = .exact
        self.value = domain
        self.prefixLength = nil
    }

    public func matches(host rawHost: String) -> Bool {
        let host = DomainRule.normalizeHost(rawHost)
        guard !host.isEmpty else { return false }

        switch kind {
        case .exact:
            // Adding a site's apex must also cover its usual www host (and
            // vice versa); otherwise `example.com` silently misses the URL
            // most people actually type.
            let wwwAlias: String
            if value.hasPrefix("www.") {
                wwwAlias = String(value.dropFirst(4))
            } else {
                wwwAlias = "www." + value
            }
            return host == value || host == wwwAlias
        case .wildcard:
            return host.hasSuffix("." + value) && host.count > value.count + 1
        case .ip:
            guard let a = DomainRule.addressBytes(host),
                  let b = DomainRule.addressBytes(value) else { return false }
            return a == b
        case .cidr:
            guard let prefixLength,
                  let a = DomainRule.addressBytes(host),
                  let b = DomainRule.addressBytes(value),
                  a.count == b.count else { return false }
            let fullBytes = prefixLength / 8
            let remainder = prefixLength % 8
            if fullBytes > 0, a.prefix(fullBytes) != b.prefix(fullBytes) { return false }
            if remainder > 0 {
                let mask = UInt8(truncatingIfNeeded: 0xFF << (8 - remainder))
                if (a[fullBytes] & mask) != (b[fullBytes] & mask) { return false }
            }
            return true
        }
    }

    public static func normalizeHost(_ raw: String) -> String {
        var host = raw.trimmingCharacters(in: .whitespacesAndNewlines).lowercased()
        if host.hasPrefix("["), host.hasSuffix("]") {
            host = String(host.dropFirst().dropLast())
        }
        while host.hasSuffix(".") { host.removeLast() }
        if let percent = host.firstIndex(of: "%") {
            // IPv6 zone identifiers are not part of the address for rule matching.
            host = String(host[..<percent])
        }
        return host
    }

    private static func normalizedDomain(_ input: String) -> String? {
        var domain = input
        while domain.hasSuffix(".") { domain.removeLast() }
        guard !domain.isEmpty, domain.count <= 253 else { return nil }
        let labels = domain.split(separator: ".", omittingEmptySubsequences: false)
        guard !labels.isEmpty else { return nil }
        for (index, label) in labels.enumerated() {
            guard !label.isEmpty, label.count <= 63 else { return nil }
            guard label.first != "-", label.last != "-" else { return nil }
            guard label.allSatisfy({ $0.isASCII && ($0.isLetter || $0.isNumber || $0 == "-") }) else {
                return nil
            }
            // A fully numeric final label is almost always a malformed IP address.
            if index == labels.count - 1, label.allSatisfy({ $0.isNumber }) { return nil }
        }
        return domain
    }

    private static func canonicalIP(_ input: String) -> String? {
        var host = input
        if host.hasPrefix("["), host.hasSuffix("]") {
            host = String(host.dropFirst().dropLast())
        }
        var v4 = in_addr()
        if inet_pton(AF_INET, host, &v4) == 1 {
            var buffer = [CChar](repeating: 0, count: Int(INET_ADDRSTRLEN))
            guard inet_ntop(AF_INET, &v4, &buffer, socklen_t(INET_ADDRSTRLEN)) != nil else { return nil }
            return String(cString: buffer)
        }
        var v6 = in6_addr()
        if inet_pton(AF_INET6, host, &v6) == 1 {
            var buffer = [CChar](repeating: 0, count: Int(INET6_ADDRSTRLEN))
            guard inet_ntop(AF_INET6, &v6, &buffer, socklen_t(INET6_ADDRSTRLEN)) != nil else { return nil }
            return String(cString: buffer)
        }
        return nil
    }

    private static func addressBytes(_ input: String) -> [UInt8]? {
        var host = input
        if host.hasPrefix("["), host.hasSuffix("]") {
            host = String(host.dropFirst().dropLast())
        }
        var v4 = in_addr()
        if inet_pton(AF_INET, host, &v4) == 1 {
            return withUnsafeBytes(of: &v4) { Array($0) }
        }
        var v6 = in6_addr()
        if inet_pton(AF_INET6, host, &v6) == 1 {
            return withUnsafeBytes(of: &v6) { Array($0) }
        }
        return nil
    }
}

public final class RoutingPolicy: @unchecked Sendable {
    private let lock = NSLock()
    private var killSwitch: Bool
    private var rules: [DomainRule]
    private var upstreamPort: UInt16?

    public init(killSwitch: Bool,
                rules: [DomainRule],
                upstreamPort: UInt16? = nil) {
        self.killSwitch = killSwitch
        self.rules = rules
        self.upstreamPort = upstreamPort
    }

    public func setKillSwitch(_ enabled: Bool) {
        lock.lock(); defer { lock.unlock() }
        self.killSwitch = enabled
    }

    public func setRules(_ rules: [DomainRule]) {
        lock.lock(); defer { lock.unlock() }
        self.rules = rules
    }

    public func setUpstreamPort(_ port: UInt16?) {
        lock.lock(); defer { lock.unlock() }
        self.upstreamPort = port
    }

    public func snapshot() -> RoutingSnapshot {
        lock.lock(); defer { lock.unlock() }
        return RoutingSnapshot(killSwitch: killSwitch, rules: rules, upstreamPort: upstreamPort)
    }

    /// `appMode` is the routing mode chosen for the application that owns the
    /// connection, or nil when the application is not in the tunnel list.
    public func decide(host: String, appMode: RoutingMode?) -> RouteDecision {
        lock.lock()
        let killSwitch = self.killSwitch
        let rules = self.rules
        let available = self.upstreamPort != nil
        lock.unlock()

        guard let appMode else {
            return RouteDecision(action: .direct, reason: .appNotSelected)
        }

        let matched = rules.first(where: { $0.matches(host: host) })

        if appMode == .sites, matched == nil {
            return RouteDecision(action: .direct, reason: .notInList)
        }

        if available {
            return RouteDecision(action: .tunnel,
                                 reason: appMode == .all ? .allTunnel : .siteTunnel,
                                 matchedRule: matched?.pattern)
        }

        if killSwitch {
            return RouteDecision(action: .blocked,
                                 reason: .tunnelUnavailableBlock,
                                 matchedRule: matched?.pattern)
        }

        return RouteDecision(action: .direct,
                             reason: .tunnelUnavailableFallback,
                             matchedRule: matched?.pattern)
    }
}
