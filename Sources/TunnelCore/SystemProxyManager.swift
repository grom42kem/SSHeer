import Foundation

public struct ProxySetting: Codable, Equatable, Sendable {
    public var enabled: Bool
    public var server: String
    public var port: Int
    public var authenticated: Bool

    public init(enabled: Bool, server: String, port: Int, authenticated: Bool) {
        self.enabled = enabled
        self.server = server
        self.port = port
        self.authenticated = authenticated
    }
}

public struct SystemProxyBackup: Codable, Equatable, Sendable {
    public var serviceName: String
    public var http: ProxySetting
    public var https: ProxySetting
    public var socks: ProxySetting
    public var bypassDomains: [String]
    public var autoProxyURL: String?
    public var autoProxyEnabled: Bool
    public var autoDiscoveryEnabled: Bool
    public var createdAt: Date

    public init(serviceName: String, http: ProxySetting, https: ProxySetting, socks: ProxySetting,
                bypassDomains: [String], autoProxyURL: String?, autoProxyEnabled: Bool,
                autoDiscoveryEnabled: Bool, createdAt: Date = Date()) {
        self.serviceName = serviceName
        self.http = http
        self.https = https
        self.socks = socks
        self.bypassDomains = bypassDomains
        self.autoProxyURL = autoProxyURL
        self.autoProxyEnabled = autoProxyEnabled
        self.autoDiscoveryEnabled = autoDiscoveryEnabled
        self.createdAt = createdAt
    }
}

public enum SystemProxyError: Error, LocalizedError, Sendable {
    case noActiveService
    case authenticatedProxyUnsupported(String)
    case commandFailed(command: String, detail: String)
    case verificationFailed(String)
    case restoreFailed(String)

    public var errorDescription: String? {
        switch self {
        case .noActiveService:
            return L10n.t("Не удалось определить активное сетевое подключение (Wi‑Fi или Ethernet).")
        case .authenticatedProxyUnsupported(let service):
            return L10n.s("В службе «\(service)» уже включён прокси с паролем. Отключите его вручную в настройках сети, чтобы приложение могло безопасно сохранить и восстановить настройки.",
                          "The “\(service)” service already has a password-protected proxy enabled. Disable it manually in Network settings so the app can safely save and restore your settings.")
        case .commandFailed(let command, let detail):
            return L10n.s("networksetup не выполнил команду «\(command)»: \(detail)",
                          "networksetup could not run the command “\(command)”: \(detail)")
        case .verificationFailed(let message):
            return L10n.s("Не удалось применить системный прокси: \(message)",
                          "Could not apply the system proxy: \(message)")
        case .restoreFailed(let detail):
            return L10n.s("Не удалось вернуть прежние настройки прокси: \(detail)",
                          "Could not restore the previous proxy settings: \(detail)")
        }
    }
}

struct CommandResult: Sendable {
    let status: Int32
    let stdout: String
    let stderr: String
}

protocol CommandRunning {
    func run(executable: String, arguments: [String]) throws -> CommandResult
}

struct ProcessCommandRunner: CommandRunning {
    func run(executable: String, arguments: [String]) throws -> CommandResult {
        let process = Process()
        process.executableURL = URL(fileURLWithPath: executable)
        process.arguments = arguments
        let outputPipe = Pipe()
        let errorPipe = Pipe()
        process.standardOutput = outputPipe
        process.standardError = errorPipe
        try process.run()
        let outputData = outputPipe.fileHandleForReading.readDataToEndOfFile()
        let errorData = errorPipe.fileHandleForReading.readDataToEndOfFile()
        process.waitUntilExit()
        return CommandResult(status: process.terminationStatus,
                             stdout: String(decoding: outputData, as: UTF8.self),
                             stderr: String(decoding: errorData, as: UTF8.self))
    }
}

/// Applies a temporary system-wide HTTP/HTTPS/SOCKS proxy pointing at the
/// loopback router. The pre-existing proxy configuration is saved to disk
/// before the first change and restored afterwards.
public final class SystemProxyManager: @unchecked Sendable {
    public let backupURL: URL
    private let runner: CommandRunning
    private let networksetup = "/usr/sbin/networksetup"
    private let routeTool = "/sbin/route"

    public init(backupURL: URL) {
        self.backupURL = backupURL
        self.runner = ProcessCommandRunner()
    }

    init(backupURL: URL, runner: CommandRunning) {
        self.backupURL = backupURL
        self.runner = runner
    }

    public func hasPendingBackup() -> Bool {
        FileManager.default.fileExists(atPath: backupURL.path)
    }

    public func loadBackup() throws -> SystemProxyBackup? {
        guard FileManager.default.fileExists(atPath: backupURL.path) else { return nil }
        let data = try Data(contentsOf: backupURL)
        let decoder = JSONDecoder()
        decoder.dateDecodingStrategy = .iso8601
        return try decoder.decode(SystemProxyBackup.self, from: data)
    }

    /// Applies the loopback proxy. Returns the saved original configuration.
    /// If anything fails, the original configuration is restored before throwing.
    @discardableResult
    public func apply(port: UInt16) throws -> SystemProxyBackup {
        if hasPendingBackup() {
            _ = try restoreFromBackup()
        }
        let service = try primaryServiceName()
        let backup = try readBackup(service: service)
        if backup.http.authenticated || backup.https.authenticated || backup.socks.authenticated {
            throw SystemProxyError.authenticatedProxyUnsupported(service)
        }
        try writeBackup(backup)

        do {
            try runNetworksetup(["-setautoproxystate", service, "off"])
            try runNetworksetup(["-setproxyautodiscovery", service, "off"])
            try runNetworksetup(["-setproxybypassdomains", service, "127.0.0.1", "localhost", "::1"])
            try runNetworksetup(["-setwebproxy", service, "127.0.0.1", String(port)])
            try runNetworksetup(["-setsecurewebproxy", service, "127.0.0.1", String(port)])
            try runNetworksetup(["-setsocksfirewallproxy", service, "127.0.0.1", String(port)])
            try runNetworksetup(["-setwebproxystate", service, "on"])
            try runNetworksetup(["-setsecurewebproxystate", service, "on"])
            try runNetworksetup(["-setsocksfirewallproxystate", service, "on"])

            try verifyApplied(service: service, port: port)
        } catch {
            try? restoreBackup(backup)
            throw error
        }
        return backup
    }

    /// Restores the saved configuration and removes the backup on success.
    /// Returns true when a backup existed.
    @discardableResult
    public func restoreFromBackup() throws -> Bool {
        guard let backup = try loadBackup() else { return false }
        try restoreBackup(backup)
        return true
    }

    private func restoreBackup(_ backup: SystemProxyBackup) throws {
        let service = backup.serviceName
        var failures: [String] = []

        func attempt(_ arguments: [String]) {
            do {
                try runNetworksetup(arguments)
            } catch {
                failures.append(error.localizedDescription)
            }
        }

        // PAC / auto-discovery.
        if backup.autoProxyEnabled, let url = backup.autoProxyURL, !url.isEmpty {
            attempt(["-setautoproxyurl", service, url])
            attempt(["-setautoproxystate", service, "on"])
        } else {
            attempt(["-setautoproxystate", service, "off"])
        }
        attempt(["-setproxyautodiscovery", service, backup.autoDiscoveryEnabled ? "on" : "off"])

        if backup.bypassDomains.isEmpty {
            attempt(["-setproxybypassdomains", service, "Empty"])
        } else {
            attempt(["-setproxybypassdomains", service] + backup.bypassDomains)
        }

        restore(setting: backup.http, service: service,
                setCommand: "-setwebproxy", stateCommand: "-setwebproxystate",
                attempt: attempt)
        restore(setting: backup.https, service: service,
                setCommand: "-setsecurewebproxy", stateCommand: "-setsecurewebproxystate",
                attempt: attempt)
        restore(setting: backup.socks, service: service,
                setCommand: "-setsocksfirewallproxy", stateCommand: "-setsocksfirewallproxystate",
                attempt: attempt)

        if failures.isEmpty {
            try? FileManager.default.removeItem(at: backupURL)
        } else {
            throw SystemProxyError.restoreFailed(failures.joined(separator: " • "))
        }
    }

    private func restore(setting: ProxySetting, service: String,
                         setCommand: String, stateCommand: String,
                         attempt: ([String]) -> Void) {
        if !setting.server.isEmpty, setting.port > 0 {
            attempt([setCommand, service, setting.server, String(setting.port)])
        }
        attempt([stateCommand, service, setting.enabled ? "on" : "off"])
    }

    private func verifyApplied(service: String, port: UInt16) throws {
        let checks: [(String, String)] = [
            ("-getwebproxy", "HTTP"),
            ("-getsecurewebproxy", "HTTPS"),
            ("-getsocksfirewallproxy", "SOCKS")
        ]
        for (command, label) in checks {
            let result = try runRawNetworksetup([command, service])
            guard result.status == 0, let setting = Self.parseProxySetting(result.stdout) else {
                throw SystemProxyError.verificationFailed(L10n.s("не удалось прочитать настройки \(label).",
                                                                   "could not read the \(label) settings."))
            }
            guard setting.enabled, setting.server == "127.0.0.1", setting.port == Int(port) else {
                throw SystemProxyError.verificationFailed(L10n.s("\(label)-прокси не указывает на 127.0.0.1:\(port).",
                                                                   "the \(label) proxy does not point to 127.0.0.1:\(port)."))
            }
        }
        let auto = try runRawNetworksetup(["-getautoproxyurl", service])
        let autoState = Self.parseAutoProxy(auto.stdout)
        guard !autoState.enabled else {
            throw SystemProxyError.verificationFailed(L10n.t("не удалось отключить автоматический прокси (PAC)."))
        }
    }

    // MARK: - Reading and writing configuration

    private func readBackup(service: String) throws -> SystemProxyBackup {
        let http = try readSetting(command: "-getwebproxy", service: service)
        let https = try readSetting(command: "-getsecurewebproxy", service: service)
        let socks = try readSetting(command: "-getsocksfirewallproxy", service: service)

        let auto = try runNetworksetup(["-getautoproxyurl", service])
        let autoState = Self.parseAutoProxy(auto)
        let discovery = try runNetworksetup(["-getproxyautodiscovery", service])
        let discoveryOn = discovery
            .split(separator: ":", maxSplits: 1)
            .last
            .map { $0.trimmingCharacters(in: .whitespacesAndNewlines).lowercased() == "on" } ?? false
        let bypass = try runNetworksetup(["-getproxybypassdomains", service])
        let domains = Self.parseBypassDomains(bypass)

        return SystemProxyBackup(serviceName: service, http: http, https: https, socks: socks,
                                 bypassDomains: domains,
                                 autoProxyURL: autoState.url,
                                 autoProxyEnabled: autoState.enabled,
                                 autoDiscoveryEnabled: discoveryOn)
    }

    private func readSetting(command: String, service: String) throws -> ProxySetting {
        let output = try runNetworksetup([command, service])
        guard let setting = Self.parseProxySetting(output) else {
            throw SystemProxyError.verificationFailed(L10n.s("не удалось разобрать вывод \(command).",
                                                               "could not parse the output of \(command)."))
        }
        return setting
    }

    private func writeBackup(_ backup: SystemProxyBackup) throws {
        let directory = backupURL.deletingLastPathComponent()
        try FileManager.default.createDirectory(at: directory, withIntermediateDirectories: true)
        let encoder = JSONEncoder()
        encoder.outputFormatting = [.prettyPrinted, .sortedKeys]
        encoder.dateEncodingStrategy = .iso8601
        let data = try encoder.encode(backup)
        try data.write(to: backupURL, options: .atomic)
    }

    private func primaryServiceName() throws -> String {
        let routeResult = try runRaw(executable: routeTool, arguments: ["-n", "get", "default"])
        var interface: String?
        if routeResult.status == 0 {
            for line in routeResult.stdout.components(separatedBy: .newlines) {
                let trimmed = line.trimmingCharacters(in: .whitespaces)
                if trimmed.hasPrefix("interface:") {
                    interface = String(trimmed.dropFirst("interface:".count)).trimmingCharacters(in: .whitespaces)
                }
            }
        }

        let order = try runNetworksetup(["-listnetworkserviceorder"])
        let services = Self.parseServiceOrder(order)
        if let interface, let match = services.first(where: { $0.device == interface }) {
            return match.name
        }
        if let wifi = services.first(where: { $0.name == "Wi-Fi" && !($0.device ?? "").isEmpty }) {
            return wifi.name
        }
        if let first = services.first(where: { !($0.device ?? "").isEmpty }) {
            return first.name
        }
        throw SystemProxyError.noActiveService
    }

    // MARK: - Command helpers

    @discardableResult
    private func runNetworksetup(_ arguments: [String]) throws -> String {
        let result = try runRawNetworksetup(arguments)
        guard result.status == 0 else {
            let detail = result.stderr.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty
                ? result.stdout.trimmingCharacters(in: .whitespacesAndNewlines)
                : result.stderr.trimmingCharacters(in: .whitespacesAndNewlines)
            throw SystemProxyError.commandFailed(command: (["networksetup"] + arguments).joined(separator: " "),
                                                  detail: detail.isEmpty ? L10n.s("код \(result.status)", "exit code \(result.status)") : detail)
        }
        return result.stdout
    }

    private func runRawNetworksetup(_ arguments: [String]) throws -> CommandResult {
        try runRaw(executable: networksetup, arguments: arguments)
    }

    private func runRaw(executable: String, arguments: [String]) throws -> CommandResult {
        try runner.run(executable: executable, arguments: arguments)
    }

    // MARK: - Pure parsers (also covered by unit tests)

    static func parseProxySetting(_ text: String) -> ProxySetting? {
        var values: [String: String] = [:]
        for line in text.components(separatedBy: .newlines) {
            guard let colon = line.firstIndex(of: ":") else { continue }
            let key = String(line[..<colon]).trimmingCharacters(in: .whitespaces).lowercased()
            let value = String(line[line.index(after: colon)...]).trimmingCharacters(in: .whitespaces)
            values[key] = value
        }
        guard let enabledText = values["enabled"], let server = values["server"],
              let portText = values["port"], let port = Int(portText) else { return nil }
        let enabled = enabledText.lowercased() == "yes" || enabledText.lowercased() == "on"
        let authenticated = (values["authenticated proxy enabled"] ?? "0") == "1"
        return ProxySetting(enabled: enabled, server: server, port: port, authenticated: authenticated)
    }

    static func parseAutoProxy(_ text: String) -> (url: String?, enabled: Bool) {
        var url: String?
        var enabled = false
        for line in text.components(separatedBy: .newlines) {
            guard let colon = line.firstIndex(of: ":") else { continue }
            let key = String(line[..<colon]).trimmingCharacters(in: .whitespaces).lowercased()
            let value = String(line[line.index(after: colon)...]).trimmingCharacters(in: .whitespaces)
            if key == "url" {
                url = (value.isEmpty || value == "(null)") ? nil : value
            } else if key == "enabled" {
                enabled = value.lowercased() == "yes" || value.lowercased() == "on"
            }
        }
        return (url, enabled)
    }

    static func parseBypassDomains(_ text: String) -> [String] {
        if text.lowercased().contains("aren't any bypass") || text.lowercased().contains("aren’t any bypass") {
            return []
        }
        return text.components(separatedBy: .newlines)
            .map { $0.trimmingCharacters(in: .whitespacesAndNewlines) }
            .filter { !$0.isEmpty && !$0.lowercased().contains("bypass domain") }
    }

    static func parseServiceOrder(_ text: String) -> [(name: String, device: String?)] {
        var result: [(String, String?)] = []
        var pendingName: String?

        for rawLine in text.components(separatedBy: .newlines) {
            let line = rawLine.trimmingCharacters(in: .whitespaces)
            guard !line.isEmpty else { continue }

            if line.hasPrefix("("), let close = line.firstIndex(of: ")") {
                let inside = line[line.index(after: line.startIndex)..<close]
                if Int(inside) != nil {
                    pendingName = String(line[line.index(after: close)...]).trimmingCharacters(in: .whitespaces)
                    continue
                }
            }
            if let name = pendingName, line.hasPrefix("(Hardware Port:") {
                var device: String?
                if let range = line.range(of: "Device:") {
                    var tail = String(line[range.upperBound...])
                    if let closing = tail.firstIndex(of: ")") { tail = String(tail[..<closing]) }
                    let trimmed = tail.trimmingCharacters(in: .whitespaces)
                    device = trimmed.isEmpty ? nil : trimmed
                }
                result.append((name, device))
                pendingName = nil
            }
        }
        return result
    }
}
