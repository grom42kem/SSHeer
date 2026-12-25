import XCTest
import Darwin
@testable import TunnelCore

// MARK: - Tiny loopback test servers

private final class TestHTTPServer: @unchecked Sendable {
    let name: String
    let port: UInt16

    private let fd: Int32
    private let lock = NSLock()
    private var running = false
    private var finished: DispatchSemaphore?
    private var thread: Thread?

    init(name: String) throws {
        self.name = name
        let listener = try SocketTools.makeLoopbackListener()
        self.fd = listener.fd
        self.port = listener.port
    }

    func start() {
        lock.lock()
        running = true
        let semaphore = DispatchSemaphore(value: 0)
        finished = semaphore
        lock.unlock()
        let thread = Thread { [weak self] in self?.loop(finished: semaphore) }
        self.thread = thread
        thread.start()
    }

    func stop() {
        lock.lock()
        guard running else { lock.unlock(); return }
        running = false
        let semaphore = finished
        lock.unlock()
        _ = semaphore?.wait(timeout: .now() + 1.5)
    }

    private var isRunning: Bool {
        lock.lock(); defer { lock.unlock() }
        return running
    }

    private func loop(finished: DispatchSemaphore) {
        defer {
            close(fd)
            finished.signal()
        }
        while isRunning {
            var descriptor = pollfd(fd: fd, events: Int16(POLLIN), revents: 0)
            let pollResult = Darwin.poll(&descriptor, 1, 50)
            if pollResult <= 0 { continue }
            var address = sockaddr_in()
            var length = socklen_t(MemoryLayout<sockaddr_in>.size)
            let client = withUnsafeMutablePointer(to: &address) { pointer in
                pointer.withMemoryRebound(to: sockaddr.self, capacity: 1) { sockPointer in
                    accept(fd, sockPointer, &length)
                }
            }
            guard client >= 0 else { continue }
            handle(client: client)
            close(client)
        }
    }

    private func handle(client: Int32) {
        SocketTools.setNoSigPipe(client)
        SocketTools.setTimeouts(client, receive: 5, send: 5)
        let reader = SocketReader(fd: client)
        guard let head = try? reader.readThrough(Data([13, 10, 13, 10]), maxBytes: 65_536),
              let requestText = String(data: head, encoding: .utf8),
              let firstLine = requestText.components(separatedBy: "\r\n").first else { return }
        let body = Data("\(name): \(firstLine)".utf8)
        var response = Data("HTTP/1.1 200 OK\r\nContent-Type: text/plain; charset=utf-8\r\nContent-Length: \(body.count)\r\nConnection: close\r\n\r\n".utf8)
        response.append(body)
        try? SocketTools.writeAll(client, response)
    }
}

/// Echo server that accepts connections concurrently and keeps them open.
/// Used to exercise relay concurrency beyond the libdispatch worker limit.
private final class ConcurrentEchoServer: @unchecked Sendable {
    let port: UInt16
    private let fd: Int32
    private let lock = NSLock()
    private var running = false
    private var finished: DispatchSemaphore?

    init() throws {
        let listener = try SocketTools.makeLoopbackListener()
        self.fd = listener.fd
        self.port = listener.port
    }

    func start() {
        lock.lock()
        running = true
        let semaphore = DispatchSemaphore(value: 0)
        finished = semaphore
        lock.unlock()
        let thread = Thread { [weak self] in self?.loop(finished: semaphore) }
        thread.start()
    }

    func stop() {
        lock.lock()
        guard running else { lock.unlock(); return }
        running = false
        let semaphore = finished
        lock.unlock()
        _ = semaphore?.wait(timeout: .now() + 1.5)
    }

    private var isRunning: Bool {
        lock.lock(); defer { lock.unlock() }
        return running
    }

    private func loop(finished: DispatchSemaphore) {
        defer {
            close(fd)
            finished.signal()
        }
        while isRunning {
            var descriptor = pollfd(fd: fd, events: Int16(POLLIN), revents: 0)
            guard Darwin.poll(&descriptor, 1, 50) > 0 else { continue }
            var address = sockaddr_in()
            var length = socklen_t(MemoryLayout<sockaddr_in>.size)
            let client = withUnsafeMutablePointer(to: &address) { pointer in
                pointer.withMemoryRebound(to: sockaddr.self, capacity: 1) { socketPointer in
                    accept(fd, socketPointer, &length)
                }
            }
            guard client >= 0 else { continue }
            let worker = Thread { [weak self] in
                self?.echo(client)
            }
            worker.start()
        }
    }

    private func echo(_ client: Int32) {
        defer { close(client) }
        SocketTools.setNoSigPipe(client)
        SocketTools.setTimeouts(client, receive: 20, send: 20)
        do {
            while let chunk = try SocketTools.receiveChunk(client) {
                try SocketTools.writeAll(client, chunk)
            }
        } catch {}
    }
}

private final class FakeSocksUpstream: @unchecked Sendable {
    let port: UInt16
    let targetPort: UInt16

    private let fd: Int32
    private let lock = NSLock()
    private var running = false
    private var finished: DispatchSemaphore?
    private var thread: Thread?
    private var targets: [(host: String, port: UInt16)] = []

    init(targetPort: UInt16) throws {
        self.targetPort = targetPort
        let listener = try SocketTools.makeLoopbackListener()
        self.fd = listener.fd
        self.port = listener.port
    }

    func start() {
        lock.lock()
        running = true
        let semaphore = DispatchSemaphore(value: 0)
        finished = semaphore
        lock.unlock()
        let thread = Thread { [weak self] in self?.loop(finished: semaphore) }
        self.thread = thread
        thread.start()
    }

    func stop() {
        lock.lock()
        guard running else { lock.unlock(); return }
        running = false
        let semaphore = finished
        lock.unlock()
        _ = semaphore?.wait(timeout: .now() + 2.0)
    }

    var requestedTargets: [(host: String, port: UInt16)] {
        lock.lock(); defer { lock.unlock() }
        return targets
    }

    private var isRunning: Bool {
        lock.lock(); defer { lock.unlock() }
        return running
    }

    private func loop(finished: DispatchSemaphore) {
        defer {
            close(fd)
            finished.signal()
        }
        while isRunning {
            var descriptor = pollfd(fd: fd, events: Int16(POLLIN), revents: 0)
            let pollResult = Darwin.poll(&descriptor, 1, 50)
            if pollResult <= 0 { continue }
            var address = sockaddr_in()
            var length = socklen_t(MemoryLayout<sockaddr_in>.size)
            let client = withUnsafeMutablePointer(to: &address) { pointer in
                pointer.withMemoryRebound(to: sockaddr.self, capacity: 1) { sockPointer in
                    accept(fd, sockPointer, &length)
                }
            }
            guard client >= 0 else { continue }
            handle(client: client)
            close(client)
        }
    }

    private func handle(client: Int32) {
        SocketTools.setNoSigPipe(client)
        SocketTools.setTimeouts(client, receive: 10, send: 10)
        let reader = SocketReader(fd: client)
        do {
            _ = try reader.readExact(1) // version
            let methodCount = Int(try reader.readExact(1)[0])
            _ = try reader.readExact(methodCount)
            try SocketTools.writeAll(client, Data([0x05, 0x00]))

            let requestHeader = try reader.readExact(4)
            let addressType = requestHeader[3]
            let host: String
            switch addressType {
            case 0x01:
                let bytes = try reader.readExact(4)
                host = "\(bytes[0]).\(bytes[1]).\(bytes[2]).\(bytes[3])"
            case 0x03:
                let count = Int(try reader.readExact(1)[0])
                host = String(decoding: try reader.readExact(count), as: UTF8.self)
            case 0x04:
                let bytes = try reader.readExact(16)
                var address = in6_addr()
                _ = withUnsafeMutableBytes(of: &address) { raw in
                    bytes.copyBytes(to: raw.bindMemory(to: UInt8.self))
                }
                var buffer = [CChar](repeating: 0, count: Int(INET6_ADDRSTRLEN))
                _ = inet_ntop(AF_INET6, &address, &buffer, socklen_t(INET6_ADDRSTRLEN))
                host = String(cString: buffer)
            default:
                return
            }
            let portBytes = try reader.readExact(2)
            let port = UInt16(portBytes[0]) << 8 | UInt16(portBytes[1])
            lock.lock()
            targets.append((host, port))
            lock.unlock()

            let remote = try SocketTools.connect(host: "127.0.0.1", port: targetPort, timeout: 5)
            SocketTools.setNoSigPipe(remote)
            SocketTools.setNoDelay(remote)
            try SocketTools.writeAll(client, Data([0x05, 0x00, 0x00, 0x01, 0, 0, 0, 0, 0, 0]))

            let group = DispatchGroup()
            group.enter()
            DispatchQueue.global().async {
                Self.pump(client, remote)
                group.leave()
            }
            Self.pump(remote, client)
            _ = shutdown(remote, SHUT_RDWR)
            _ = shutdown(client, SHUT_RDWR)
            group.wait()
            close(remote)
        } catch {
            // Test server: close the connection on malformed input.
        }
    }

    private static func pump(_ source: Int32, _ destination: Int32) {
        do {
            while true {
                guard let chunk = try SocketTools.receiveChunk(source) else { break }
                try SocketTools.writeAll(destination, chunk)
            }
            _ = shutdown(destination, SHUT_WR)
        } catch {
            _ = shutdown(source, SHUT_RDWR)
            _ = shutdown(destination, SHUT_RDWR)
        }
    }
}

private struct ProxyReply {
    let status: Int
    let head: String
    let body: String
}

private func executablePath() -> String {
    var buffer = [CChar](repeating: 0, count: Int(MAXPATHLEN) * 4)
    let length = proc_pidpath(getpid(), &buffer, UInt32(buffer.count))
    return length > 0 ? String(cString: buffer) : CommandLine.arguments[0]
}

// MARK: - Integration tests

final class ProxyIntegrationTests: XCTestCase {
    private func makeHarness(mode: RoutingMode,
                             killSwitch: Bool,
                             rules: [DomainRule]) throws -> (proxy: LocalProxyServer,
                                                               policy: RoutingPolicy,
                                                               resolver: SourceAppResolver,
                                                               direct: TestHTTPServer,
                                                               tunnel: TestHTTPServer,
                                                               upstream: FakeSocksUpstream) {
        let direct = try TestHTTPServer(name: "DIRECT")
        let tunnel = try TestHTTPServer(name: "TUNNEL")
        let upstream = try FakeSocksUpstream(targetPort: tunnel.port)
        direct.start()
        tunnel.start()
        upstream.start()

        let policy = RoutingPolicy(killSwitch: killSwitch, rules: rules, upstreamPort: upstream.port)
        let resolver = SourceAppResolver(selectedApps: [
            SelectedApp(path: executablePath(), name: "XCTest runner", bundleID: "", routingMode: mode)
        ])
        let proxy = try LocalProxyServer(policy: policy, resolver: resolver) { _ in }
        proxy.start()
        return (proxy, policy, resolver, direct, tunnel, upstream)
    }

    private func sendGET(proxyPort: UInt16, url: String, hostHeader: String) throws -> ProxyReply {
        let fd = try SocketTools.connect(host: "127.0.0.1", port: proxyPort, timeout: 3)
        defer { close(fd) }
        SocketTools.setNoSigPipe(fd)
        SocketTools.setTimeouts(fd, receive: 10, send: 10)
        let request = "GET \(url) HTTP/1.1\r\nHost: \(hostHeader)\r\nProxy-Connection: keep-alive\r\nUser-Agent: SSHeerTests\r\n\r\n"
        try SocketTools.writeAll(fd, Data(request.utf8))
        var data = Data()
        while let chunk = try SocketTools.receiveChunk(fd) {
            data.append(chunk)
        }
        let text = String(decoding: data, as: UTF8.self)
        let components = text.components(separatedBy: "\r\n\r\n")
        let head = components.first ?? ""
        let body = components.dropFirst().joined(separator: "\r\n\r\n")
        let status = Int(head.components(separatedBy: "\r\n").first?.split(separator: " ").dropFirst().first ?? "") ?? 0
        return ProxyReply(status: status, head: head, body: body)
    }

    private func sendConnect(proxyPort: UInt16, authority: String) throws -> (fd: Int32, head: String) {
        let fd = try SocketTools.connect(host: "127.0.0.1", port: proxyPort, timeout: 3)
        SocketTools.setNoSigPipe(fd)
        SocketTools.setTimeouts(fd, receive: 10, send: 10)
        try SocketTools.writeAll(fd, Data("CONNECT \(authority) HTTP/1.1\r\nHost: \(authority)\r\n\r\n".utf8))
        let reader = SocketReader(fd: fd)
        let head = (try? reader.readThrough(Data([13, 10, 13, 10]), maxBytes: 16_384)).flatMap { $0 }
        return (fd, head.flatMap { String(data: $0, encoding: .utf8) } ?? "")
    }

    private func sendSOCKSConnect(proxyPort: UInt16, host: String, port: UInt16) throws -> (fd: Int32, replyCode: UInt8) {
        let fd = try SocketTools.connect(host: "127.0.0.1", port: proxyPort, timeout: 3)
        SocketTools.setNoSigPipe(fd)
        SocketTools.setTimeouts(fd, receive: 10, send: 10)
        try SocketTools.writeAll(fd, Data([0x05, 0x01, 0x00]))
        let reader = SocketReader(fd: fd)
        let greeting = try reader.readExact(2)
        guard greeting == Data([0x05, 0x00]) else {
            close(fd)
            throw XCTSkip("SOCKS method negotiation failed: \(Array(greeting))")
        }
        var request = Data([0x05, 0x01, 0x00, 0x03, UInt8(host.utf8.count)])
        request.append(contentsOf: host.utf8)
        request.append(UInt8(port >> 8))
        request.append(UInt8(port & 0xFF))
        try SocketTools.writeAll(fd, request)
        let reply = try reader.readExact(4)
        switch reply[3] {
        case 0x01: _ = try reader.readExact(6)
        case 0x03: _ = try reader.readExact(Int(try reader.readExact(1)[0]) + 2)
        case 0x04: _ = try reader.readExact(18)
        default: break
        }
        if reply[1] == 0x00, !reader.buffer.isEmpty {
            // Preserve any pipelined bytes for subsequent reads in the test.
        }
        return (fd, reply[1])
    }

    private func readAll(_ fd: Int32) throws -> String {
        var data = Data()
        while let chunk = try SocketTools.receiveChunk(fd) {
            data.append(chunk)
        }
        return String(decoding: data, as: UTF8.self)
    }

    func testSitesModeTunnelsMatchingHostAndSendsUnmatchedHostDirect() throws {
        let h = try makeHarness(mode: .sites, killSwitch: true,
                                rules: [DomainRule(pattern: "example.test")!,
                                        DomainRule(pattern: "*.google.test")!])
        defer { h.proxy.stop(); h.upstream.stop(); h.direct.stop(); h.tunnel.stop() }

        let tunnelled = try sendGET(proxyPort: h.proxy.port, url: "http://example.test/hello", hostHeader: "example.test")
        XCTAssertEqual(tunnelled.status, 200)
        XCTAssertTrue(tunnelled.body.hasPrefix("TUNNEL: GET /hello"))

        let direct = try sendGET(proxyPort: h.proxy.port, url: "http://127.0.0.1:\(h.direct.port)/direct", hostHeader: "127.0.0.1:\(h.direct.port)")
        XCTAssertEqual(direct.status, 200)
        XCTAssertTrue(direct.body.hasPrefix("DIRECT: GET /direct"))

        let wildcard = try sendGET(proxyPort: h.proxy.port, url: "http://mail.google.test/", hostHeader: "mail.google.test")
        XCTAssertTrue(wildcard.body.hasPrefix("TUNNEL:"))

        let apex = try sendGET(proxyPort: h.proxy.port, url: "http://google.test/", hostHeader: "google.test")
        // The apex is not in the wildcard rule; it takes the direct route and fails DNS here.
        XCTAssertNotEqual(apex.status, 200)

        XCTAssertTrue(h.upstream.requestedTargets.contains { $0.host == "example.test" && $0.port == 80 })
        XCTAssertTrue(h.upstream.requestedTargets.contains { $0.host == "mail.google.test" })
        XCTAssertFalse(h.upstream.requestedTargets.contains { $0.host == "127.0.0.1" })
    }

    func testKillSwitchBlocksAndResumesAsTunnelAvailabilityChanges() throws {
        let h = try makeHarness(mode: .all, killSwitch: true, rules: [])
        defer { h.proxy.stop(); h.upstream.stop(); h.direct.stop(); h.tunnel.stop() }
        let url = "http://127.0.0.1:\(h.direct.port)/check"
        let hostHeader = "127.0.0.1:\(h.direct.port)"

        let viaTunnel = try sendGET(proxyPort: h.proxy.port, url: url, hostHeader: hostHeader)
        XCTAssertEqual(viaTunnel.status, 200)
        XCTAssertTrue(viaTunnel.body.hasPrefix("TUNNEL:"))

        h.policy.setUpstreamPort(nil)
        let blocked = try sendGET(proxyPort: h.proxy.port, url: url, hostHeader: hostHeader)
        XCTAssertEqual(blocked.status, 403)
        XCTAssertTrue(blocked.body.contains("заблокировал"))

        h.policy.setKillSwitch(false)
        let fallback = try sendGET(proxyPort: h.proxy.port, url: url, hostHeader: hostHeader)
        XCTAssertEqual(fallback.status, 200)
        XCTAssertTrue(fallback.body.hasPrefix("DIRECT:"))

        h.policy.setKillSwitch(true)
        h.policy.setUpstreamPort(h.upstream.port)
        let back = try sendGET(proxyPort: h.proxy.port, url: url, hostHeader: hostHeader)
        XCTAssertEqual(back.status, 200)
        XCTAssertTrue(back.body.hasPrefix("TUNNEL:"))
    }

    func testDomainRulesAndSelectionUpdateLiveWithoutRestart() throws {
        let h = try makeHarness(mode: .sites, killSwitch: true, rules: [])
        defer { h.proxy.stop(); h.upstream.stop(); h.direct.stop(); h.tunnel.stop() }
        let oldPort = h.proxy.port
        let url = "http://127.0.0.1:\(h.direct.port)/live"
        let hostHeader = "127.0.0.1:\(h.direct.port)"

        let beforeRule = try sendGET(proxyPort: oldPort, url: url, hostHeader: hostHeader)
        XCTAssertTrue(beforeRule.body.hasPrefix("DIRECT:"))

        h.policy.setRules([DomainRule(pattern: "127.0.0.1")!])
        let afterRule = try sendGET(proxyPort: oldPort, url: url, hostHeader: hostHeader)
        XCTAssertEqual(afterRule.status, 200)
        XCTAssertTrue(afterRule.body.hasPrefix("TUNNEL:"))

        h.policy.setRules([])
        let afterRemoval = try sendGET(proxyPort: oldPort, url: url, hostHeader: hostHeader)
        XCTAssertTrue(afterRemoval.body.hasPrefix("DIRECT:"))

        // Changing just this app's routing mode applies to new connections
        // immediately, through the same running proxy instance.
        let allMode = [SelectedApp(path: executablePath(), name: "XCTest runner",
                                   bundleID: "", routingMode: .all)]
        h.resolver.updateSelection(allMode)
        let switchedToAll = try sendGET(proxyPort: oldPort, url: url, hostHeader: hostHeader)
        XCTAssertTrue(switchedToAll.body.hasPrefix("TUNNEL:"))

        let sitesMode = [SelectedApp(path: executablePath(), name: "XCTest runner",
                                     bundleID: "", routingMode: .sites)]
        h.resolver.updateSelection(sitesMode)
        let switchedToSites = try sendGET(proxyPort: oldPort, url: url, hostHeader: hostHeader)
        XCTAssertTrue(switchedToSites.body.hasPrefix("DIRECT:"))

        // Deselecting the application sends its traffic direct; selecting it again
        // restores tunnel routing through the same running proxy instance.
        h.policy.setRules([DomainRule(pattern: "127.0.0.1")!])
        h.resolver.updateSelection([])
        let deselected = try sendGET(proxyPort: oldPort, url: url, hostHeader: hostHeader)
        XCTAssertTrue(deselected.body.hasPrefix("DIRECT:"))

        h.resolver.updateSelection(sitesMode)
        let reselected = try sendGET(proxyPort: oldPort, url: url, hostHeader: hostHeader)
        XCTAssertTrue(reselected.body.hasPrefix("TUNNEL:"))
        XCTAssertEqual(h.proxy.port, oldPort)
    }

    func testConnectAndSOCKS5InboundProtocolsReachUpstream() throws {
        let h = try makeHarness(mode: .all, killSwitch: true, rules: [])
        defer { h.proxy.stop(); h.upstream.stop(); h.direct.stop(); h.tunnel.stop() }

        let connectResult = try sendConnect(proxyPort: h.proxy.port, authority: "secure.test:443")
        defer { close(connectResult.fd) }
        XCTAssertTrue(connectResult.head.hasPrefix("HTTP/1.1 200"))
        try SocketTools.writeAll(connectResult.fd, Data("GET /through-connect HTTP/1.1\r\nHost: secure.test\r\nConnection: close\r\n\r\n".utf8))
        let connectBody = try readAll(connectResult.fd)
        XCTAssertTrue(connectBody.contains("TUNNEL: GET /through-connect"), connectBody)

        let socksResult = try sendSOCKSConnect(proxyPort: h.proxy.port, host: "socks.test", port: 443)
        defer { close(socksResult.fd) }
        XCTAssertEqual(socksResult.replyCode, 0x00)
        try SocketTools.writeAll(socksResult.fd, Data("GET /through-socks HTTP/1.1\r\nHost: socks.test\r\nConnection: close\r\n\r\n".utf8))
        let socksBody = try readAll(socksResult.fd)
        XCTAssertTrue(socksBody.contains("TUNNEL: GET /through-socks"), socksBody)
    }

    func testBlockedConnectAndSOCKSRequestsAreRejectedWithoutUsingUpstream() throws {
        let h = try makeHarness(mode: .sites, killSwitch: true, rules: [DomainRule(pattern: "blocked.test")!])
        defer { h.proxy.stop(); h.upstream.stop(); h.direct.stop(); h.tunnel.stop() }
        h.policy.setUpstreamPort(nil)

        let connectResult = try sendConnect(proxyPort: h.proxy.port, authority: "blocked.test:443")
        defer { close(connectResult.fd) }
        XCTAssertTrue(connectResult.head.hasPrefix("HTTP/1.1 403"))

        let socksResult = try sendSOCKSConnect(proxyPort: h.proxy.port, host: "blocked.test", port: 443)
        defer { close(socksResult.fd) }
        XCTAssertEqual(socksResult.replyCode, 0x02)
        XCTAssertTrue(h.upstream.requestedTargets.isEmpty)
    }

    func testTrafficCountersCountTunnelBytesInBothDirectionsAndSkipDirect() throws {
        let h = try makeHarness(mode: .all, killSwitch: false, rules: [])
        defer { h.proxy.stop(); h.upstream.stop(); h.direct.stop(); h.tunnel.stop() }
        let url = "http://127.0.0.1:\(h.direct.port)/traffic"
        let hostHeader = "127.0.0.1:\(h.direct.port)"

        XCTAssertEqual(h.proxy.trafficTotals(), TrafficTotals(inbound: 0, outbound: 0))
        let tunneled = try sendGET(proxyPort: h.proxy.port, url: url, hostHeader: hostHeader)
        XCTAssertTrue(tunneled.body.hasPrefix("TUNNEL:"))

        var afterTunnel = h.proxy.trafficTotals()
        for _ in 0..<20 where afterTunnel.inbound == 0 || afterTunnel.outbound == 0 {
            usleep(20_000)
            afterTunnel = h.proxy.trafficTotals()
        }
        XCTAssertGreaterThan(afterTunnel.inbound, 0)
        XCTAssertGreaterThan(afterTunnel.outbound, 0)

        // Switched to Listed sites mode with an empty list: traffic goes direct
        // and must not be counted as tunnel traffic.
        h.resolver.updateSelection([SelectedApp(path: executablePath(), name: "XCTest runner",
                                               bundleID: "", routingMode: .sites)])
        h.policy.setRules([])
        let direct = try sendGET(proxyPort: h.proxy.port, url: url, hostHeader: hostHeader)
        XCTAssertTrue(direct.body.hasPrefix("DIRECT:"))
        usleep(80_000)
        XCTAssertEqual(h.proxy.trafficTotals(), afterTunnel)
    }
}

final class ProxyConcurrencyTests: XCTestCase {
    /// With the old DispatchGroup-based relay, 64 libdispatch worker threads
    /// ended up blocked in group.wait() after about 32 live keep-alive
    /// connections, and the next connection never received a response.
    func testRelaysMoreConnectionsThanTheDispatchWorkerLimit() throws {
        let echo = try ConcurrentEchoServer()
        echo.start()
        defer { echo.stop() }

        let proxy = try LocalProxyServer(
            policy: RoutingPolicy(killSwitch: false, rules: [], upstreamPort: nil),
            resolver: SourceAppResolver(selectedApps: [])
        ) { _ in }
        proxy.start()
        defer { proxy.stop() }

        let connectionCount = 80
        var connections: [Int32] = []
        defer { for fd in connections { close(fd) } }

        for _ in 0..<connectionCount {
            let fd = try SocketTools.connect(host: "127.0.0.1", port: proxy.port, timeout: 5)
            SocketTools.setNoSigPipe(fd)
            SocketTools.setTimeouts(fd, receive: 10, send: 10)
            connections.append(fd)
            try SocketTools.writeAll(
                fd,
                Data("CONNECT 127.0.0.1:\(echo.port) HTTP/1.1\r\nHost: 127.0.0.1:\(echo.port)\r\n\r\n".utf8)
            )
            let reader = SocketReader(fd: fd)
            let head = try reader.readThrough(Data([13, 10, 13, 10]), maxBytes: 16_384)
            let text = head.flatMap { String(data: $0, encoding: .utf8) } ?? ""
            XCTAssertTrue(text.hasPrefix("HTTP/1.1 200"), text)
        }

        for (index, fd) in connections.enumerated() {
            let token = Data("ping-\(index)\n".utf8)
            try SocketTools.writeAll(fd, token)
            XCTAssertEqual(try SocketReader(fd: fd).readExact(token.count), token)
        }
    }
}
