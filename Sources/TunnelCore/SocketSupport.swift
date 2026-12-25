import Foundation
import Darwin

public struct NetworkFailure: Error, LocalizedError, Sendable {
    public let message: String

    public init(_ message: String) {
        self.message = L10n.t(message)
    }

    public var errorDescription: String? { message }
}

public enum SocketTools {
    public static func makeLoopbackListener(port: UInt16 = 0) throws -> (fd: Int32, port: UInt16) {
        let fd = socket(AF_INET, SOCK_STREAM, 0)
        guard fd >= 0 else { throw failure("socket") }

        var yes: Int32 = 1
        setsockopt(fd, SOL_SOCKET, SO_REUSEADDR, &yes, socklen_t(MemoryLayout<Int32>.size))
        setNoSigPipe(fd)

        var address = sockaddr_in()
        address.sin_len = UInt8(MemoryLayout<sockaddr_in>.size)
        address.sin_family = sa_family_t(AF_INET)
        address.sin_port = 0
        address.sin_addr = in_addr(s_addr: inet_addr("127.0.0.1"))

        let bindResult: Int32 = withUnsafePointer(to: &address) { pointer in
            pointer.withMemoryRebound(to: sockaddr.self, capacity: 1) { sockPointer in
                Darwin.bind(fd, sockPointer, socklen_t(MemoryLayout<sockaddr_in>.size))
            }
        }
        guard bindResult == 0 else {
            let message = failure("bind").localizedDescription
            close(fd)
            throw NetworkFailure(message)
        }
        guard listen(fd, 256) == 0 else {
            let message = failure("listen").localizedDescription
            close(fd)
            throw NetworkFailure(message)
        }
        guard let assigned = localPort(of: fd) else {
            close(fd)
            throw NetworkFailure("Не удалось определить локальный порт прокси.")
        }
        return (fd, assigned)
    }

    public static func localPort(of fd: Int32) -> UInt16? {
        var address = sockaddr_in()
        var length = socklen_t(MemoryLayout<sockaddr_in>.size)
        let result = withUnsafeMutablePointer(to: &address) { pointer in
            pointer.withMemoryRebound(to: sockaddr.self, capacity: 1) { sockPointer in
                getsockname(fd, sockPointer, &length)
            }
        }
        guard result == 0 else { return nil }
        return UInt16(bigEndian: address.sin_port)
    }

    public static func setNoSigPipe(_ fd: Int32) {
        var yes: Int32 = 1
        setsockopt(fd, SOL_SOCKET, SO_NOSIGPIPE, &yes, socklen_t(MemoryLayout<Int32>.size))
    }

    public static func setNoDelay(_ fd: Int32) {
        var yes: Int32 = 1
        setsockopt(fd, IPPROTO_TCP, TCP_NODELAY, &yes, socklen_t(MemoryLayout<Int32>.size))
    }

    /// A timeout of zero disables the timeout.
    public static func setTimeouts(_ fd: Int32, receive: TimeInterval, send: TimeInterval) {
        var receiveValue = timeval(tv_sec: Int(receive), tv_usec: Int32((receive - floor(receive)) * 1_000_000))
        var sendValue = timeval(tv_sec: Int(send), tv_usec: Int32((send - floor(send)) * 1_000_000))
        setsockopt(fd, SOL_SOCKET, SO_RCVTIMEO, &receiveValue, socklen_t(MemoryLayout<timeval>.size))
        setsockopt(fd, SOL_SOCKET, SO_SNDTIMEO, &sendValue, socklen_t(MemoryLayout<timeval>.size))
    }

    private struct PendingConnection {
        let fd: Int32
        let originalFlags: Int32
    }

    /// Starts a non-blocking connection to every resolved address in parallel
    /// and returns the first socket that succeeds. Trying addresses one after
    /// another made direct routes wait several seconds for each dead CDN
    /// address before reaching a working one (the tunnel path never had that
    /// delay because ssh resolves and connects on the server side).
    public static func connect(host: String, port: UInt16, timeout: TimeInterval) throws -> Int32 {
        var hints = addrinfo()
        hints.ai_family = AF_UNSPEC
        hints.ai_socktype = SOCK_STREAM
        hints.ai_protocol = IPPROTO_TCP
        var ipv6 = in6_addr()
        let isIPv6Literal = inet_pton(AF_INET6, host, &ipv6) == 1
        hints.ai_flags = isIPv6Literal ? 0 : AI_ADDRCONFIG

        var resultPointer: UnsafeMutablePointer<addrinfo>?
        let gai = getaddrinfo(host, String(port), &hints, &resultPointer)
        guard gai == 0, let first = resultPointer else {
            let detail = String(cString: gai_strerror(gai))
            throw NetworkFailure(L10n.s("Не удалось разрешить адрес «\(host)»: \(detail)",
                                        "Could not resolve the address “\(host)”: \(detail)"))
        }
        defer { freeaddrinfo(first) }

        let deadline = Date().addingTimeInterval(timeout)
        var cursor: UnsafeMutablePointer<addrinfo>? = first
        var lastError = L10n.t("нет доступных адресов")
        var pending: [PendingConnection] = []

        while let info = cursor, pending.count < 16 {
            let pointer = info.pointee
            cursor = pointer.ai_next

            let fd = socket(pointer.ai_family, pointer.ai_socktype, pointer.ai_protocol)
            guard fd >= 0 else {
                lastError = String(cString: strerror(errno))
                continue
            }
            setNoSigPipe(fd)
            setNoDelay(fd)

            let originalFlags = fcntl(fd, F_GETFL, 0)
            if originalFlags >= 0 {
                _ = fcntl(fd, F_SETFL, originalFlags | O_NONBLOCK)
            }

            let connectResult = Darwin.connect(fd, pointer.ai_addr, pointer.ai_addrlen)
            if connectResult == 0 {
                if originalFlags >= 0 {
                    _ = fcntl(fd, F_SETFL, originalFlags)
                }
                for other in pending { close(other.fd) }
                return fd
            }

            if errno == EINPROGRESS {
                pending.append(PendingConnection(fd: fd, originalFlags: originalFlags))
            } else {
                lastError = String(cString: strerror(errno))
                close(fd)
            }
        }

        if pending.isEmpty {
            throw NetworkFailure(L10n.s("Не удалось подключиться к \(host):\(port) — \(lastError)",
                                        "Could not connect to \(host):\(port) — \(lastError)"))
        }

        while !pending.isEmpty {
            let remaining = deadline.timeIntervalSinceNow
            if remaining <= 0.05 {
                lastError = L10n.t("таймаут")
                break
            }

            var descriptors = pending.map { pollfd(fd: $0.fd, events: Int16(POLLOUT), revents: 0) }
            let pollResult = descriptors.withUnsafeMutableBufferPointer { buffer in
                Darwin.poll(buffer.baseAddress, nfds_t(buffer.count),
                            Int32(min(max(remaining, 0.05), 0.25) * 1000))
            }
            if pollResult < 0 {
                if errno == EINTR { continue }
                lastError = String(cString: strerror(errno))
                break
            }
            if pollResult == 0 { continue }

            var winner: (fd: Int32, flags: Int32)?
            var failedIndices: [Int] = []
            for index in descriptors.indices where descriptors[index].revents != 0 {
                var socketError: Int32 = 0
                var length = socklen_t(MemoryLayout<Int32>.size)
                _ = getsockopt(pending[index].fd, SOL_SOCKET, SO_ERROR, &socketError, &length)
                if socketError == 0 {
                    winner = (pending[index].fd, pending[index].originalFlags)
                    break
                }
                lastError = String(cString: strerror(socketError))
                failedIndices.append(index)
            }

            if let winner {
                for attempt in pending where attempt.fd != winner.fd { close(attempt.fd) }
                if winner.flags >= 0 {
                    _ = fcntl(winner.fd, F_SETFL, winner.flags)
                }
                return winner.fd
            }

            for index in failedIndices.reversed() {
                close(pending[index].fd)
                pending.remove(at: index)
            }
        }

        for attempt in pending { close(attempt.fd) }
        throw NetworkFailure(L10n.s("Не удалось подключиться к \(host):\(port) — \(lastError)",
                                    "Could not connect to \(host):\(port) — \(lastError)"))
    }

    public static func probeLoopback(port: UInt16, timeout: TimeInterval = 0.3) -> Bool {
        guard let fd = try? connect(host: "127.0.0.1", port: port, timeout: timeout) else {
            return false
        }
        close(fd)
        return true
    }

    public static func writeAll(_ fd: Int32, _ data: Data) throws {
        guard !data.isEmpty else { return }
        try data.withUnsafeBytes { rawBuffer in
            guard let base = rawBuffer.bindMemory(to: UInt8.self).baseAddress else { return }
            var sent = 0
            while sent < data.count {
                let count = Darwin.send(fd, base + sent, data.count - sent, 0)
                if count > 0 {
                    sent += count
                } else if count < 0, errno == EINTR {
                    continue
                } else if count < 0, errno == EAGAIN || errno == EWOULDBLOCK {
                    throw NetworkFailure("Таймаут отправки данных.")
                } else if count < 0 {
                    throw NetworkFailure(L10n.s("Ошибка отправки данных: \(String(cString: strerror(errno))).",
                                                "Error sending data: \(String(cString: strerror(errno)))."))
                } else {
                    throw NetworkFailure("Соединение закрыто при отправке данных.")
                }
            }
        }
    }

    /// Returns nil on an orderly EOF.
    public static func receiveChunk(_ fd: Int32, maxBytes: Int = 65_536) throws -> Data? {
        var buffer = [UInt8](repeating: 0, count: maxBytes)
        while true {
            let count = buffer.withUnsafeMutableBytes { rawBuffer in
                Darwin.recv(fd, rawBuffer.baseAddress, rawBuffer.count, 0)
            }
            if count > 0 {
                return Data(buffer.prefix(count))
            }
            if count == 0 { return nil }
            if errno == EINTR { continue }
            if errno == EAGAIN || errno == EWOULDBLOCK {
                throw NetworkFailure("Таймаут ожидания данных.")
            }
            throw NetworkFailure(L10n.s("Ошибка чтения данных: \(String(cString: strerror(errno))).",
                                        "Error reading data: \(String(cString: strerror(errno)))."))
        }
    }

    private static func failure(_ operation: String) -> NetworkFailure {
        let code = errno
        return NetworkFailure("\(operation): \(String(cString: strerror(code)))")
    }
}

final class SocketReader {
    let fd: Int32
    var buffer = Data()

    init(fd: Int32) {
        self.fd = fd
    }

    func prepend(_ data: Data) {
        guard !data.isEmpty else { return }
        buffer = data + buffer
    }

    func readExact(_ count: Int) throws -> Data {
        guard count >= 0 else { throw NetworkFailure("Некорректный размер данных.") }
        while buffer.count < count {
            guard let chunk = try SocketTools.receiveChunk(fd) else {
                throw NetworkFailure("Соединение закрыто до получения полного ответа.")
            }
            buffer.append(chunk)
        }
        let result = Data(buffer.prefix(count))
        buffer.removeFirst(count)
        return result
    }

    /// Reads up to and including the delimiter, keeping any bytes that follow it buffered.
    /// Returns nil only when the peer closed the connection before any bytes were received.
    func readThrough(_ delimiter: Data, maxBytes: Int) throws -> Data? {
        while true {
            if let range = buffer.range(of: delimiter) {
                let header = Data(buffer[..<range.upperBound])
                buffer.removeSubrange(..<range.upperBound)
                return header
            }
            guard buffer.count <= maxBytes else {
                throw NetworkFailure("Слишком большой заголовок запроса.")
            }
            guard let chunk = try SocketTools.receiveChunk(fd) else {
                if buffer.isEmpty { return nil }
                throw NetworkFailure("Соединение закрыто до завершения заголовка.")
            }
            buffer.append(chunk)
        }
    }
}
