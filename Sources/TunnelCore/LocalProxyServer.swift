import Foundation
import Darwin

public enum ProxyTransport: String, Sendable {
    case http
    case connect
    case socks5
}

public enum ProxyEvent: Sendable {
    case routed(host: String, port: UInt16, decision: RouteDecision, app: SourceAppInfo?, transport: ProxyTransport)
    case failed(host: String, port: UInt16, message: String, app: SourceAppInfo?, transport: ProxyTransport)
}

public struct TrafficTotals: Equatable, Sendable {
    public let inbound: UInt64
    public let outbound: UInt64

    public init(inbound: UInt64, outbound: UInt64) {
        self.inbound = inbound
        self.outbound = outbound
    }
}

private enum TrafficDirection {
    case inbound
    case outbound
}

private final class TrafficCounter: @unchecked Sendable {
    private let lock = NSLock()
    private var inbound: UInt64 = 0
    private var outbound: UInt64 = 0

    func add(_ direction: TrafficDirection, _ count: Int) {
        guard count > 0 else { return }
        lock.lock(); defer { lock.unlock() }
        switch direction {
        case .inbound: inbound &+= UInt64(count)
        case .outbound: outbound &+= UInt64(count)
        }
    }

    func snapshot() -> TrafficTotals {
        lock.lock(); defer { lock.unlock() }
        return TrafficTotals(inbound: inbound, outbound: outbound)
    }
}

/// A loopback-only, mixed HTTP CONNECT and SOCKS5 proxy. Each connection is
/// classified from its target host and owning application, then sent either to
/// the local SSH SOCKS5 forwarder, straight to the destination, or blocked.
public final class LocalProxyServer: @unchecked Sendable {
    public let port: UInt16

    private let listenFD: Int32
    private let policy: RoutingPolicy
    private let resolver: SourceAppResolver
    private let eventHandler: @Sendable (ProxyEvent) -> Void
    private let traffic = TrafficCounter()

    private let lock = NSLock()
    private var running = false
    private var activeSockets = Set<Int32>()
    private var acceptFinished: DispatchSemaphore?
    private var acceptThread: Thread?

    public init(policy: RoutingPolicy,
                resolver: SourceAppResolver,
                eventHandler: @escaping @Sendable (ProxyEvent) -> Void) throws {
        let listener = try SocketTools.makeLoopbackListener()
        self.listenFD = listener.fd
        self.port = listener.port
        self.policy = policy
        self.resolver = resolver
        self.eventHandler = eventHandler
    }

    public func start() {
        lock.lock()
        guard !running else { lock.unlock(); return }
        running = true
        activeSockets.removeAll()
        let finished = DispatchSemaphore(value: 0)
        acceptFinished = finished
        lock.unlock()

        let thread = Thread { [weak self] in self?.acceptLoop(finished: finished) }
        thread.name = "sshtunnel.proxy.accept"
        thread.qualityOfService = .userInitiated
        acceptThread = thread
        thread.start()
    }

    public func stop() {
        lock.lock()
        guard running else { lock.unlock(); return }
        running = false
        for fd in activeSockets {
            _ = shutdown(fd, SHUT_RDWR)
        }
        let finished = acceptFinished
        lock.unlock()
        _ = finished?.wait(timeout: .now() + 1.5)
        lock.lock()
        acceptThread = nil
        lock.unlock()
    }

    /// Bytes of tunnel-routed selected-app traffic observed by this server.
    public func trafficTotals() -> TrafficTotals {
        traffic.snapshot()
    }

    private func acceptLoop(finished: DispatchSemaphore) {
        defer {
            close(listenFD)
            finished.signal()
        }

        while true {
            lock.lock()
            let shouldRun = running
            lock.unlock()
            if !shouldRun { break }

            var descriptor = pollfd(fd: listenFD, events: Int16(POLLIN), revents: 0)
            let pollResult = Darwin.poll(&descriptor, 1, 250)
            if pollResult < 0 {
                if errno == EINTR { continue }
                break
            }
            if pollResult == 0 { continue }

            var address = sockaddr_in()
            var length = socklen_t(MemoryLayout<sockaddr_in>.size)
            let fd = withUnsafeMutablePointer(to: &address) { pointer in
                pointer.withMemoryRebound(to: sockaddr.self, capacity: 1) { sockPointer in
                    accept(listenFD, sockPointer, &length)
                }
            }
            if fd < 0 {
                if errno == EINTR || errno == ECONNABORTED || errno == EWOULDBLOCK { continue }
                if errno == EBADF || errno == EINVAL { break }
                continue
            }
            SocketTools.setNoSigPipe(fd)
            SocketTools.setNoDelay(fd)
            let clientPort = UInt16(bigEndian: address.sin_port)

            guard track(fd) else {
                close(fd)
                continue
            }
            // Connection handlers stay alive for the lifetime of a browser
            // keep-alive connection. The global DispatchQueue has a small
            // worker-thread limit on macOS; after enough connections every
            // worker ended up waiting in relay(), so the whole proxy stalled.
            // A dedicated lightweight thread per connection has no such pool.
            let worker = Thread { [weak self] in
                autoreleasepool {
                    self?.handleClient(fd: fd, clientPort: clientPort)
                }
            }
            worker.name = "sshtunnel.proxy.connection"
            worker.stackSize = 256 * 1024
            worker.start()
        }
    }

    private func track(_ fd: Int32) -> Bool {
        lock.lock(); defer { lock.unlock() }
        guard running else { return false }
        activeSockets.insert(fd)
        return true
    }

    private func untrackAndClose(_ fd: Int32) {
        lock.lock(); defer { lock.unlock() }
        guard activeSockets.remove(fd) != nil else { return }
        _ = Darwin.close(fd)
    }

    private func handleClient(fd: Int32, clientPort: UInt16) {
        defer {
            untrackAndClose(fd)
        }

        SocketTools.setTimeouts(fd, receive: 15, send: 15)
        do {
            let reader = SocketReader(fd: fd)
            let firstByte = try reader.readExact(1)[0]
            if firstByte == 0x05 {
                try handleSOCKS5(clientFD: fd, reader: reader, clientPort: clientPort)
            } else {
                reader.prepend(Data([firstByte]))
                try handleHTTP(clientFD: fd, reader: reader, clientPort: clientPort)
            }
        } catch {
            // The peer disconnected or sent something that was not a proxy request.
            // Per-connection diagnostics are emitted by the protocol handlers.
        }
    }

    // MARK: - HTTP proxy

    private func handleHTTP(clientFD: Int32, reader: SocketReader, clientPort: UInt16) throws {
        let head: Data
        do {
            guard let received = try reader.readThrough(Data([13, 10, 13, 10]), maxBytes: 65_536) else {
                return
            }
            head = received
        } catch {
            try? SocketTools.writeAll(clientFD, httpErrorResponse(status: "400 Bad Request",
                                                                  message: "Некорректный HTTP-запрос."))
            return
        }

        let request: HTTPProxyRequest
        do {
            request = try HTTPProxyParser.parse(head: head)
        } catch {
            try? SocketTools.writeAll(clientFD, httpErrorResponse(status: "400 Bad Request",
                                                                  message: error.localizedDescription))
            return
        }

        let transport: ProxyTransport = request.kind == .connect ? .connect : .http
        let app = resolver.resolve(clientPort: clientPort)
        let appMode = (app?.isSelected == true) ? app?.routingMode : nil
        let decision = policy.decide(host: request.host, appMode: appMode)
        emit(.routed(host: request.host, port: request.port, decision: decision, app: app, transport: transport))

        if decision.action == .blocked {
            try? SocketTools.writeAll(clientFD, httpErrorResponse(
                status: "403 Forbidden",
                message: blockedMessage(host: request.host)
            ))
            return
        }

        let extra = reader.buffer
        reader.buffer.removeAll(keepingCapacity: false)

        let upstreamFD: Int32
        do {
            upstreamFD = try openUpstream(host: request.host, port: request.port, decision: decision)
        } catch {
            emit(.failed(host: request.host, port: request.port, message: error.localizedDescription,
                         app: app, transport: transport))
            try? SocketTools.writeAll(clientFD, httpErrorResponse(
                status: "502 Bad Gateway",
                message: L10n.s("Не удалось открыть соединение с \(request.host): \(error.localizedDescription)",
                                "Could not open a connection to \(request.host): \(error.localizedDescription)")
            ))
            return
        }

        guard track(upstreamFD) else {
            close(upstreamFD)
            return
        }
        defer { untrackAndClose(upstreamFD) }

        switch request.kind {
        case .connect:
            try SocketTools.writeAll(clientFD, Data("HTTP/1.1 200 Connection Established\r\nProxy-Agent: SSHeer\r\n\r\n".utf8))
            relay(client: clientFD, upstream: upstreamFD, clientInitial: extra, idleTimeout: 600,
                  countTraffic: decision.action == .tunnel)
        case .forward(let originHead):
            try SocketTools.writeAll(upstreamFD, originHead)
            if decision.action == .tunnel { traffic.add(.outbound, originHead.count) }
            if !extra.isEmpty {
                try SocketTools.writeAll(upstreamFD, extra)
                if decision.action == .tunnel { traffic.add(.outbound, extra.count) }
            }
            relay(client: clientFD, upstream: upstreamFD, clientInitial: Data(), idleTimeout: 120,
                  countTraffic: decision.action == .tunnel)
        }
    }

    private func httpErrorResponse(status: String, message: String) -> Data {
        let body = message + "\r\n"
        let bodyData = Data(body.utf8)
        let head = "HTTP/1.1 \(status)\r\n" +
            "Content-Type: text/plain; charset=utf-8\r\n" +
            "Content-Length: \(bodyData.count)\r\n" +
            "Connection: close\r\n" +
            "Proxy-Agent: SSHeer\r\n\r\n"
        return Data(head.utf8) + bodyData
    }

    private func blockedMessage(host: String) -> String {
        L10n.s("SSHeer заблокировал доступ к \(host): тоннель недоступен, включена защита от утечек.",
               "SSHeer blocked access to \(host): the tunnel is unavailable and leak protection is on.")
    }

    // MARK: - SOCKS5 proxy

    private func handleSOCKS5(clientFD: Int32, reader: SocketReader, clientPort: UInt16) throws {
        let methodCountData = try reader.readExact(1)
        let methodCount = Int(methodCountData[0])
        let methods = methodCount > 0 ? try reader.readExact(methodCount) : Data()
        guard methods.contains(0x00) else {
            try? SocketTools.writeAll(clientFD, Data([0x05, 0xFF]))
            return
        }
        try SocketTools.writeAll(clientFD, Data([0x05, 0x00]))

        let requestHead = try reader.readExact(4)
        guard requestHead[0] == 0x05 else {
            try? SocketTools.writeAll(clientFD, socksReply(0x01))
            return
        }
        let command = requestHead[1]
        let addressType = requestHead[3]

        let target: (host: String, port: UInt16)
        do {
            let host = try readSocksHost(reader: reader, addressType: addressType)
            let portData = try reader.readExact(2)
            let port = UInt16(portData[0]) << 8 | UInt16(portData[1])
            guard port > 0, !host.isEmpty else {
                try? SocketTools.writeAll(clientFD, socksReply(0x08))
                return
            }
            target = (host, port)
        } catch {
            try? SocketTools.writeAll(clientFD, socksReply(0x08))
            return
        }

        guard command == 0x01 else {
            try? SocketTools.writeAll(clientFD, socksReply(0x07))
            return
        }

        let app = resolver.resolve(clientPort: clientPort)
        let appMode = (app?.isSelected == true) ? app?.routingMode : nil
        let decision = policy.decide(host: target.host, appMode: appMode)
        emit(.routed(host: target.host, port: target.port, decision: decision, app: app, transport: .socks5))

        if decision.action == .blocked {
            try? SocketTools.writeAll(clientFD, socksReply(0x02))
            return
        }

        let extra = reader.buffer
        reader.buffer.removeAll(keepingCapacity: false)

        let upstreamFD: Int32
        do {
            upstreamFD = try openUpstream(host: target.host, port: target.port, decision: decision)
        } catch {
            emit(.failed(host: target.host, port: target.port, message: error.localizedDescription,
                         app: app, transport: .socks5))
            try? SocketTools.writeAll(clientFD, socksReply(0x01))
            return
        }

        guard track(upstreamFD) else {
            close(upstreamFD)
            return
        }
        defer { untrackAndClose(upstreamFD) }
        try SocketTools.writeAll(clientFD, socksReply(0x00))
        relay(client: clientFD, upstream: upstreamFD, clientInitial: extra, idleTimeout: 600,
              countTraffic: decision.action == .tunnel)
    }

    private func socksReply(_ code: UInt8) -> Data {
        Data([0x05, code, 0x00, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00])
    }

    private func readSocksHost(reader: SocketReader, addressType: UInt8) throws -> String {
        switch addressType {
        case 0x01:
            let bytes = try reader.readExact(4)
            return "\(bytes[0]).\(bytes[1]).\(bytes[2]).\(bytes[3])"
        case 0x03:
            let lengthByte = try reader.readExact(1)[0]
            let bytes = try reader.readExact(Int(lengthByte))
            guard let host = String(data: bytes, encoding: .utf8), !host.isEmpty else {
                throw NetworkFailure("Некорректное доменное имя в SOCKS5-запросе.")
            }
            return host
        case 0x04:
            let bytes = try reader.readExact(16)
            var address = in6_addr()
            _ = withUnsafeMutableBytes(of: &address) { raw in
                bytes.copyBytes(to: raw.bindMemory(to: UInt8.self))
            }
            var buffer = [CChar](repeating: 0, count: Int(INET6_ADDRSTRLEN))
            guard inet_ntop(AF_INET6, &address, &buffer, socklen_t(INET6_ADDRSTRLEN)) != nil else {
                throw NetworkFailure("Некорректный IPv6-адрес в SOCKS5-запросе.")
            }
            return String(cString: buffer)
        default:
            throw NetworkFailure("Неподдерживаемый тип адреса SOCKS5.")
        }
    }

    // MARK: - Upstream and relay

    private func openUpstream(host: String, port: UInt16, decision: RouteDecision) throws -> Int32 {
        switch decision.action {
        case .blocked:
            throw NetworkFailure("Маршрут заблокирован политикой.")
        case .direct:
            let fd = try SocketTools.connect(host: host, port: port, timeout: 12)
            SocketTools.setNoSigPipe(fd)
            SocketTools.setNoDelay(fd)
            return fd
        case .tunnel:
            guard let upstreamPort = policy.snapshot().upstreamPort else {
                throw NetworkFailure("Тоннель стал недоступен до открытия соединения.")
            }
            let fd = try SocketTools.connect(host: "127.0.0.1", port: upstreamPort, timeout: 8)
            SocketTools.setNoSigPipe(fd)
            SocketTools.setNoDelay(fd)
            SocketTools.setTimeouts(fd, receive: 20, send: 20)
            do {
                try Socks5Client.connect(fd: fd, host: host, port: port)
                SocketTools.setTimeouts(fd, receive: 0, send: 0)
                return fd
            } catch {
                close(fd)
                throw error
            }
        }
    }

    private func relay(client: Int32, upstream: Int32, clientInitial: Data, idleTimeout: TimeInterval,
                       countTraffic: Bool) {
        // Relay both directions in this single thread using non-blocking I/O
        // and poll(). The old implementation started the reverse pump on the
        // same global DispatchQueue and waited for it in a DispatchGroup. With
        // ~32 live connections all workers were blocked in group.wait(), so
        // connections stopped being served and the proxy appeared to hang.
        for fd in [client, upstream] {
            let flags = fcntl(fd, F_GETFL, 0)
            if flags >= 0 {
                _ = fcntl(fd, F_SETFL, flags | O_NONBLOCK)
            }
            SocketTools.setTimeouts(fd, receive: 0, send: 0)
        }

        let counter: TrafficCounter? = countTraffic ? traffic : nil
        var clientToUpstream = clientInitial
        var upstreamToClient = Data()
        var clientEOF = false
        var upstreamEOF = false
        var clientWriteClosed = false
        var upstreamWriteClosed = false
        let bufferLimit = 512 * 1024
        var lastActivity = Date()

        while true {
            if clientEOF && clientToUpstream.isEmpty && !upstreamWriteClosed {
                _ = shutdown(upstream, SHUT_WR)
                upstreamWriteClosed = true
            }
            if upstreamEOF && upstreamToClient.isEmpty && !clientWriteClosed {
                _ = shutdown(client, SHUT_WR)
                clientWriteClosed = true
            }
            if clientEOF && upstreamEOF && clientToUpstream.isEmpty && upstreamToClient.isEmpty {
                break
            }

            let wait = lastActivity.addingTimeInterval(idleTimeout).timeIntervalSinceNow
            if wait <= 0 { break }

            var clientEvents: Int16 = 0
            if !clientEOF, clientToUpstream.count < bufferLimit { clientEvents |= Int16(POLLIN) }
            if !upstreamToClient.isEmpty { clientEvents |= Int16(POLLOUT) }
            var upstreamEvents: Int16 = 0
            if !upstreamEOF, upstreamToClient.count < bufferLimit { upstreamEvents |= Int16(POLLIN) }
            if !clientToUpstream.isEmpty { upstreamEvents |= Int16(POLLOUT) }

            var descriptors = [
                pollfd(fd: client, events: clientEvents, revents: 0),
                pollfd(fd: upstream, events: upstreamEvents, revents: 0)
            ]
            let pollResult = descriptors.withUnsafeMutableBufferPointer { buffer in
                Darwin.poll(buffer.baseAddress, nfds_t(buffer.count),
                            Int32(min(wait, 1.0) * 1000))
            }
            if pollResult < 0 {
                if errno == EINTR { continue }
                break
            }
            if pollResult == 0 { continue }

            if descriptors[0].revents & Int16(POLLIN | POLLHUP) != 0, !clientEOF,
               clientToUpstream.count < bufferLimit {
                do {
                    let received = try Self.receiveAvailable(client, into: &clientToUpstream, limit: bufferLimit)
                    if received.bytes > 0 { lastActivity = Date() }
                    if received.eof { clientEOF = true }
                } catch { break }
            }
            if descriptors[1].revents & Int16(POLLIN | POLLHUP) != 0, !upstreamEOF,
               upstreamToClient.count < bufferLimit {
                do {
                    let received = try Self.receiveAvailable(upstream, into: &upstreamToClient, limit: bufferLimit)
                    if received.bytes > 0 { lastActivity = Date() }
                    if received.eof { upstreamEOF = true }
                } catch { break }
            }

            if !clientToUpstream.isEmpty {
                do {
                    let sent = try Self.sendAvailable(upstream, from: &clientToUpstream)
                    if sent > 0 {
                        counter?.add(.outbound, sent)
                        lastActivity = Date()
                    }
                } catch { break }
            }
            if !upstreamToClient.isEmpty {
                do {
                    let sent = try Self.sendAvailable(client, from: &upstreamToClient)
                    if sent > 0 {
                        counter?.add(.inbound, sent)
                        lastActivity = Date()
                    }
                } catch { break }
            }

            if descriptors[0].revents & Int16(POLLERR | POLLNVAL) != 0
                || descriptors[1].revents & Int16(POLLERR | POLLNVAL) != 0 {
                break
            }
        }
    }

    private static func receiveAvailable(_ fd: Int32, into buffer: inout Data,
                                         limit: Int) throws -> (bytes: Int, eof: Bool) {
        var bufferBytes = [UInt8](repeating: 0, count: 65_536)
        var received = 0
        while buffer.count < limit {
            let count = bufferBytes.withUnsafeMutableBytes { raw -> Int in
                Darwin.recv(fd, raw.baseAddress, raw.count, 0)
            }
            if count > 0 {
                buffer.append(contentsOf: bufferBytes[0..<count])
                received += count
            } else if count == 0 {
                return (received, true)
            } else if errno == EINTR {
                continue
            } else if errno == EAGAIN || errno == EWOULDBLOCK {
                break
            } else {
                throw NetworkFailure(L10n.s("Ошибка чтения данных: \(String(cString: strerror(errno))).",
                                            "Error reading data: \(String(cString: strerror(errno)))."))
            }
        }
        return (received, false)
    }

    private static func sendAvailable(_ fd: Int32, from buffer: inout Data) throws -> Int {
        guard !buffer.isEmpty else { return 0 }
        var sent = 0
        try buffer.withUnsafeBytes { raw in
            guard let base = raw.bindMemory(to: UInt8.self).baseAddress else { return }
            while sent < raw.count {
                let count = Darwin.send(fd, base + sent, raw.count - sent, 0)
                if count > 0 {
                    sent += count
                } else if count < 0, errno == EINTR {
                    continue
                } else if count < 0, errno == EAGAIN || errno == EWOULDBLOCK {
                    break
                } else if count < 0 {
                    throw NetworkFailure(L10n.s("Ошибка отправки данных: \(String(cString: strerror(errno))).",
                                                "Error sending data: \(String(cString: strerror(errno)))."))
                } else {
                    throw NetworkFailure("Соединение закрыто при отправке данных.")
                }
            }
        }
        if sent > 0 { buffer.removeFirst(sent) }
        return sent
    }

    private func emit(_ event: ProxyEvent) {
        eventHandler(event)
    }
}

enum Socks5Client {
    static func connect(fd: Int32, host: String, port: UInt16) throws {
        let reader = SocketReader(fd: fd)

        try SocketTools.writeAll(fd, Data([0x05, 0x01, 0x00]))
        let methodReply = try reader.readExact(2)
        guard methodReply[0] == 0x05, methodReply[1] == 0x00 else {
            throw NetworkFailure("SSH SOCKS5 не принял метод без пароля.")
        }

        var request = Data([0x05, 0x01, 0x00])
        request.append(try encodedAddress(host: host, port: port))
        try SocketTools.writeAll(fd, request)

        let reply = try reader.readExact(4)
        guard reply[0] == 0x05 else {
            throw NetworkFailure("Некорректный ответ SSH SOCKS5.")
        }
        guard reply[1] == 0x00 else {
            throw NetworkFailure(L10n.s("SSH SOCKS5 не смог открыть \(host):\(port) (код \(reply[1])).",
                                        "SSH SOCKS5 could not open \(host):\(port) (code \(reply[1]))."))
        }
        switch reply[3] {
        case 0x01:
            _ = try reader.readExact(4 + 2)
        case 0x03:
            let length = try reader.readExact(1)[0]
            _ = try reader.readExact(Int(length) + 2)
        case 0x04:
            _ = try reader.readExact(16 + 2)
        default:
            throw NetworkFailure("Неподдерживаемый тип адреса в ответе SSH SOCKS5.")
        }
    }

    static func encodedAddress(host: String, port: UInt16) throws -> Data {
        let normalized = DomainRule.normalizeHost(host)
        let cleanHost = host.hasPrefix("[") && host.hasSuffix("]")
            ? String(host.dropFirst().dropLast())
            : host

        var address = in_addr()
        if inet_pton(AF_INET, normalized, &address) == 1 {
            var data = Data([0x01])
            withUnsafeBytes(of: &address) { data.append(contentsOf: $0) }
            appendPort(port, to: &data)
            return data
        }

        var address6 = in6_addr()
        if inet_pton(AF_INET6, normalized, &address6) == 1 {
            var data = Data([0x04])
            withUnsafeBytes(of: &address6) { data.append(contentsOf: $0) }
            appendPort(port, to: &data)
            return data
        }

        let domainBytes = Array(cleanHost.utf8)
        guard !domainBytes.isEmpty, domainBytes.count <= 255 else {
            throw NetworkFailure("Слишком длинное доменное имя для SOCKS5.")
        }
        var data = Data([0x03, UInt8(domainBytes.count)])
        data.append(contentsOf: domainBytes)
        appendPort(port, to: &data)
        return data
    }

    private static func appendPort(_ port: UInt16, to data: inout Data) {
        data.append(UInt8(port >> 8))
        data.append(UInt8(port & 0xFF))
    }
}
