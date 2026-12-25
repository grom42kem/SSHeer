import Foundation

public struct HTTPProxyRequest: Equatable, Sendable {
    public enum Kind: Equatable, Sendable {
        case connect
        case forward(originFormHead: Data)
    }

    public let kind: Kind
    public let method: String
    public let host: String
    public let port: UInt16
}

public enum HTTPProxyParser {
    /// Parses a complete HTTP request head (including the terminating blank line).
    /// CONNECT requests are tunnel requests; every other method is handled as a
    /// one-request-per-connection plain HTTP forward proxy request.
    public static func parse(head: Data) throws -> HTTPProxyRequest {
        guard let text = String(data: head, encoding: .utf8) else {
            throw NetworkFailure("HTTP-заголовок не является корректным UTF-8.")
        }
        let lines = text.components(separatedBy: "\r\n")
        guard let requestLine = lines.first, !requestLine.isEmpty else {
            throw NetworkFailure("Пустая строка HTTP-запроса.")
        }
        let parts = requestLine.split(separator: " ", omittingEmptySubsequences: true).map(String.init)
        guard parts.count == 3, parts[2].hasPrefix("HTTP/1.") else {
            throw NetworkFailure("Некорректная строка HTTP-запроса.")
        }
        let method = parts[0]
        let target = parts[1]
        let version = parts[2]

        var headers: [(name: String, value: String)] = []
        for line in lines.dropFirst() {
            if line.isEmpty { break }
            guard let colon = line.firstIndex(of: ":") else {
                throw NetworkFailure("Некорректный HTTP-заголовок.")
            }
            let name = String(line[..<colon]).trimmingCharacters(in: .whitespaces)
            let value = String(line[line.index(after: colon)...]).trimmingCharacters(in: .whitespaces)
            if !name.isEmpty { headers.append((name, value)) }
        }

        func headerValue(_ name: String) -> String? {
            headers.first(where: { $0.name.lowercased() == name })?.value
        }

        if method.uppercased() == "CONNECT" {
            guard let (host, port) = parseHostPort(target, defaultPort: 443), !host.isEmpty else {
                throw NetworkFailure("Некорректный адрес в CONNECT-запросе.")
            }
            return HTTPProxyRequest(kind: .connect, method: "CONNECT", host: host, port: port)
        }

        var host: String?
        var port: UInt16 = 80
        var originTarget = target

        if target.lowercased().hasPrefix("http://") {
            guard let components = URLComponents(string: target), let componentHost = components.host else {
                throw NetworkFailure("Некорректный абсолютный HTTP-адрес.")
            }
            host = componentHost
            if let componentPort = components.port {
                guard let parsed = UInt16(exactly: componentPort), parsed > 0 else {
                    throw NetworkFailure("Некорректный порт в HTTP-адресе.")
                }
                port = parsed
            }
            let path = components.percentEncodedPath.isEmpty ? "/" : components.percentEncodedPath
            originTarget = path
            if let query = components.percentEncodedQuery {
                originTarget += "?" + query
            }
        } else if target.lowercased().hasPrefix("https://") {
            throw NetworkFailure("HTTPS-запросы должны использовать метод CONNECT.")
        } else if target.hasPrefix("/") || target == "*" {
            guard let hostHeader = headerValue("host"),
                  let (headerHost, headerPort) = parseHostPort(hostHeader, defaultPort: 80) else {
                throw NetworkFailure("В HTTP-запросе отсутствует заголовок Host.")
            }
            host = headerHost
            port = headerPort
        } else {
            throw NetworkFailure("Неподдерживаемая форма HTTP-запроса.")
        }

        guard let resolvedHost = host, !resolvedHost.isEmpty else {
            throw NetworkFailure("Не удалось определить сайт HTTP-запроса.")
        }
        guard !containsUnsafeHostCharacters(resolvedHost) else {
            throw NetworkFailure("Некорректный адрес сайта в HTTP-запросе.")
        }

        var rebuilt: [String] = ["\(method) \(originTarget) \(version)"]
        var hasHostHeader = false
        for (name, value) in headers {
            let lower = name.lowercased()
            if ["proxy-connection", "proxy-authorization", "connection", "keep-alive"].contains(lower) {
                continue
            }
            if lower == "host" {
                hasHostHeader = true
                rebuilt.append("Host: \(value)")
            } else {
                rebuilt.append("\(name): \(value)")
            }
        }
        if !hasHostHeader {
            rebuilt.append("Host: \(hostHeaderValue(host: resolvedHost, port: port))")
        }
        rebuilt.append("Connection: close")

        guard let rebuiltData = (rebuilt.joined(separator: "\r\n") + "\r\n\r\n").data(using: .utf8) else {
            throw NetworkFailure("Не удалось подготовить HTTP-запрос.")
        }
        return HTTPProxyRequest(kind: .forward(originFormHead: rebuiltData),
                                method: method,
                                host: resolvedHost,
                                port: port)
    }

    public static func parseHostPort(_ authority: String, defaultPort: UInt16) -> (host: String, port: UInt16)? {
        let value = authority.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !value.isEmpty, !value.contains("/"), !value.contains("@") else { return nil }

        if value.hasPrefix("[") {
            guard let closing = value.firstIndex(of: "]") else { return nil }
            let host = String(value[value.index(after: value.startIndex)..<closing])
            let remainder = value[value.index(after: closing)...]
            if remainder.isEmpty { return (host, defaultPort) }
            guard remainder.first == ":" else { return nil }
            guard let port = portNumber(String(remainder.dropFirst())) else { return nil }
            return (host, port)
        }

        let colonCount = value.filter { $0 == ":" }.count
        if colonCount == 1, let colon = value.lastIndex(of: ":") {
            let host = String(value[..<colon])
            let portText = String(value[value.index(after: colon)...])
            guard !host.isEmpty, let port = portNumber(portText) else { return nil }
            return (host, port)
        }
        if colonCount > 1 {
            // A bare IPv6 literal.
            return (value, defaultPort)
        }
        return (value, defaultPort)
    }

    private static func portNumber(_ text: String) -> UInt16? {
        guard let value = UInt16(text), value > 0 else { return nil }
        return value
    }

    private static func hostHeaderValue(host: String, port: UInt16) -> String {
        let renderedHost = host.contains(":") ? "[\(host)]" : host
        return port == 80 ? renderedHost : "\(renderedHost):\(port)"
    }

    private static func containsUnsafeHostCharacters(_ host: String) -> Bool {
        if host.unicodeScalars.contains(where: { CharacterSet.whitespacesAndNewlines.contains($0)
            || CharacterSet.controlCharacters.contains($0) }) { return true }
        return host.contains("/") || host.contains("@") || host.contains("\\")
    }
}
