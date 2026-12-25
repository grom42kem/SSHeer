import Foundation
import Darwin

public struct SSHeerConfig: Equatable, Sendable {
    public var host: String
    public var port: Int
    public var username: String
    public var keyPath: String?

    public init(host: String, port: Int, username: String, keyPath: String?) {
        self.host = host
        self.port = port
        self.username = username
        self.keyPath = keyPath
    }

    public func validated() throws -> SSHeerConfig {
        let trimmedHost = host.trimmingCharacters(in: .whitespacesAndNewlines)
        let trimmedUser = username.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !trimmedHost.isEmpty else {
            throw SSHConfigError.invalid("Укажите IP-адрес или имя сервера.")
        }
        guard !trimmedHost.hasPrefix("-"),
              !trimmedHost.contains("@"),
              !trimmedHost.contains(where: { $0.isWhitespace }),
              trimmedHost.unicodeScalars.allSatisfy({
                  CharacterSet(charactersIn: "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789.-:_[]%").contains($0)
              }) else {
            throw SSHConfigError.invalid("Некорректный адрес сервера. Укажите IP-адрес или доменное имя без логина и пробелов.")
        }
        guard !trimmedUser.isEmpty,
              !trimmedUser.hasPrefix("-"),
              trimmedUser.unicodeScalars.allSatisfy({
                  CharacterSet(charactersIn: "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789._-").contains($0)
              }) else {
            throw SSHConfigError.invalid("Некорректный логин. Используйте буквы, цифры, точку, дефис и подчёркивание.")
        }
        guard (1...65_535).contains(port) else {
            throw SSHConfigError.invalid("Порт должен быть в диапазоне 1–65535.")
        }

        var normalizedKey: String?
        if let rawKey = keyPath?.trimmingCharacters(in: .whitespacesAndNewlines), !rawKey.isEmpty {
            let expanded = (rawKey as NSString).expandingTildeInPath
            let url = URL(fileURLWithPath: expanded).standardizedFileURL
            var isDirectory: ObjCBool = false
            guard FileManager.default.fileExists(atPath: url.path, isDirectory: &isDirectory), !isDirectory.boolValue else {
                throw SSHConfigError.invalid(L10n.s("Файл ключа не найден: \(url.path)",
                                                   "Key file not found: \(url.path)"))
            }
            guard FileManager.default.isReadableFile(atPath: url.path) else {
                throw SSHConfigError.invalid(L10n.s("Нет доступа на чтение файла ключа: \(url.path)",
                                                   "No read access to the key file: \(url.path)"))
            }
            if let attributes = try? FileManager.default.attributesOfItem(atPath: url.path),
               let permissions = attributes[.posixPermissions] as? NSNumber,
               permissions.intValue & 0o077 != 0 {
                throw SSHConfigError.invalid(L10n.s("У файла ключа слишком открытые права. Выполните в Терминале: chmod 600 \"\(url.path)\"",
                                                   "The key file permissions are too open. Run in Terminal: chmod 600 \"\(url.path)\""))
            }
            normalizedKey = url.path
        }

        return SSHeerConfig(host: trimmedHost, port: port, username: trimmedUser, keyPath: normalizedKey)
    }
}

public enum SSHConfigError: Error, LocalizedError, Sendable {
    case invalid(String)
    case launchFailed(String)

    public var errorDescription: String? {
        switch self {
        case .invalid(let message), .launchFailed(let message): return L10n.t(message)
        }
    }
}

public struct SSHExitInfo: Equatable, Sendable {
    public let exitCode: Int32
    public let message: String
    public let isFatal: Bool
    public let rawTail: String

    public init(exitCode: Int32, message: String, isFatal: Bool, rawTail: String) {
        self.exitCode = exitCode
        self.message = message
        self.isFatal = isFatal
        self.rawTail = rawTail
    }
}

public enum SSHManagerEvent: Sendable {
    case log(attemptID: UUID, line: String)
    case ready(attemptID: UUID, port: UInt16)
    case ended(attemptID: UUID, info: SSHExitInfo, wasReady: Bool)
}

/// Owns a single ssh -D child process and reports readiness and exit details.
/// Reconnect policy lives in the app model.
public final class SSHManager: @unchecked Sendable {
    public var onEvent: (@Sendable (SSHManagerEvent) -> Void)?

    private let queue = DispatchQueue(label: "sshtunnel.ssh.manager")
    private var active: Attempt?

    private final class Attempt {
        let id: UUID
        let port: UInt16
        let process: Process
        let pipe: Pipe
        var buffer = ""
        var rawTail = ""
        var sawAuthenticated = false
        var portOpenSince: Date?
        var wasReady = false

        init(id: UUID, port: UInt16, process: Process, pipe: Pipe) {
            self.id = id
            self.port = port
            self.process = process
            self.pipe = pipe
        }
    }

    public init() {}

    /// Returns the identifier used for all events belonging to this attempt.
    public func connect(config: SSHeerConfig) -> UUID {
        let id = UUID()
        queue.async { [weak self] in
            self?.startAttempt(id: id, config: config)
        }
        return id
    }

    /// Asynchronous shutdown used by the UI. Its events are suppressed.
    public func disconnect() {
        queue.async { [weak self] in
            self?.cancelActive(wait: false)
        }
    }

    /// Blocks (briefly) so application termination always reaps ssh.
    public func terminateForShutdown() {
        let semaphore = DispatchSemaphore(value: 0)
        queue.async { [weak self] in
            self?.cancelActive(wait: true)
            semaphore.signal()
        }
        _ = semaphore.wait(timeout: .now() + 3.0)
    }

    private func startAttempt(id: UUID, config: SSHeerConfig) {
        cancelActive(wait: false)

        let validated: SSHeerConfig
        do {
            validated = try config.validated()
        } catch {
            sendEnded(id: id, info: SSHExitInfo(exitCode: 255, message: error.localizedDescription,
                                                 isFatal: true, rawTail: ""), wasReady: false)
            return
        }

        let listener: (fd: Int32, port: UInt16)
        do {
            listener = try SocketTools.makeLoopbackListener()
        } catch {
            sendEnded(id: id, info: SSHExitInfo(exitCode: 255,
                                                 message: L10n.s("Не удалось выделить локальный порт для SOCKS5: \(error.localizedDescription)",
                                                                 "Could not allocate a local port for SOCKS5: \(error.localizedDescription)"),
                                                 isFatal: true, rawTail: ""), wasReady: false)
            return
        }
        _ = Darwin.close(listener.fd)

        let process = Process()
        process.executableURL = URL(fileURLWithPath: "/usr/bin/ssh")
        process.arguments = Self.arguments(config: validated, localPort: listener.port)
        var environment = ProcessInfo.processInfo.environment
        environment["LC_ALL"] = "C"
        environment["LANG"] = "C"
        process.environment = environment
        process.standardInput = FileHandle.nullDevice

        let pipe = Pipe()
        process.standardOutput = pipe
        process.standardError = pipe

        let attempt = Attempt(id: id, port: listener.port, process: process, pipe: pipe)
        active = attempt

        pipe.fileHandleForReading.readabilityHandler = { [weak self] handle in
            let data = handle.availableData
            if data.isEmpty {
                handle.readabilityHandler = nil
                return
            }
            guard let self else { return }
            self.queue.async { self.consume(data, attemptID: id) }
        }
        process.terminationHandler = { [weak self] terminated in
            guard let self else { return }
            self.queue.async { self.processEnded(attemptID: id, status: terminated.terminationStatus) }
        }

        do {
            try process.run()
        } catch {
            pipe.fileHandleForReading.readabilityHandler = nil
            active = nil
            sendEnded(id: id, info: SSHExitInfo(exitCode: 255,
                                                 message: L10n.s("Не удалось запустить ssh: \(error.localizedDescription)",
                                                                 "Could not launch ssh: \(error.localizedDescription)"),
                                                 isFatal: true, rawTail: ""), wasReady: false)
            return
        }

        scheduleReadinessProbe(attemptID: id)
    }

    private static func arguments(config: SSHeerConfig, localPort: UInt16) -> [String] {
        var arguments: [String] = [
            "-N", "-T",
            "-o", "BatchMode=yes",
            "-o", "PasswordAuthentication=no",
            "-o", "KbdInteractiveAuthentication=no",
            "-o", "PubkeyAuthentication=yes",
            "-o", "PreferredAuthentications=publickey",
            "-o", "NumberOfPasswordPrompts=0",
            "-o", "ConnectTimeout=10",
            "-o", "ServerAliveInterval=10",
            "-o", "ServerAliveCountMax=3",
            "-o", "TCPKeepAlive=yes",
            "-o", "ExitOnForwardFailure=yes",
            "-o", "StrictHostKeyChecking=accept-new",
            "-o", "ForwardAgent=no",
            "-o", "ForwardX11=no",
            "-o", "ControlMaster=no",
            "-o", "ControlPath=none",
            "-o", "PermitLocalCommand=no",
            "-o", "LogLevel=VERBOSE"
        ]
        if let keyPath = config.keyPath, !keyPath.isEmpty {
            arguments += ["-i", keyPath, "-o", "IdentitiesOnly=yes"]
        }
        arguments += [
            "-D", "127.0.0.1:\(localPort)",
            "-p", String(config.port),
            "-l", config.username,
            config.host
        ]
        return arguments
    }

    public static func commandDescription(config: SSHeerConfig, localPort: UInt16? = nil) -> String {
        let destination = "\(config.username)@\(config.host):\(config.port)"
        if let localPort {
            return "ssh -N -D 127.0.0.1:\(localPort) \(destination)"
        }
        return "ssh \(destination)"
    }

    private func scheduleReadinessProbe(attemptID: UUID) {
        queue.asyncAfter(deadline: .now() + 0.15) { [weak self] in
            self?.checkReadiness(attemptID: attemptID)
        }
    }

    private func checkReadiness(attemptID: UUID) {
        guard let attempt = active, attempt.id == attemptID, !attempt.wasReady, attempt.process.isRunning else {
            return
        }
        let port = attempt.port
        DispatchQueue.global(qos: .utility).async { [weak self] in
            let reachable = SocketTools.probeLoopback(port: port, timeout: 0.2)
            self?.queue.async {
                guard let self, let attempt = self.active, attempt.id == attemptID,
                      attempt.process.isRunning, !attempt.wasReady else { return }
                if reachable {
                    if attempt.portOpenSince == nil { attempt.portOpenSince = Date() }
                    let waitedForPort = attempt.portOpenSince.map { Date().timeIntervalSince($0) } ?? 0
                    if attempt.sawAuthenticated || waitedForPort >= 1.25 {
                        attempt.wasReady = true
                        self.onEvent?(.ready(attemptID: attemptID, port: attempt.port))
                        return
                    }
                }
                self.queue.asyncAfter(deadline: .now() + 0.15) { [weak self] in
                    self?.checkReadiness(attemptID: attemptID)
                }
            }
        }
    }

    private func consume(_ data: Data, attemptID: UUID) {
        guard let attempt = active, attempt.id == attemptID else { return }
        guard let text = String(data: data, encoding: .utf8) else { return }
        let normalized = text.replacingOccurrences(of: "\r\n", with: "\n")
        attempt.rawTail = String((attempt.rawTail + normalized).suffix(16_384))
        attempt.buffer += normalized
        while let newline = attempt.buffer.firstIndex(of: "\n") {
            let line = String(attempt.buffer[..<newline]).trimmingCharacters(in: .whitespaces)
            attempt.buffer.removeSubrange(...newline)
            processLine(line, attempt: attempt)
        }
    }

    private func processLine(_ line: String, attempt: Attempt) {
        guard !line.isEmpty else { return }
        if line.contains("Authenticated to") || line.contains("Authenticated using") {
            attempt.sawAuthenticated = true
        }
        onEvent?(.log(attemptID: attempt.id, line: String(line.prefix(4096))))
    }

    private func processEnded(attemptID: UUID, status: Int32) {
        guard let attempt = active, attempt.id == attemptID else { return }
        attempt.pipe.fileHandleForReading.readabilityHandler = nil
        let remaining = attempt.pipe.fileHandleForReading.readDataToEndOfFile()
        if !remaining.isEmpty {
            consume(remaining, attemptID: attemptID)
        }
        if !attempt.buffer.isEmpty {
            let line = attempt.buffer.trimmingCharacters(in: .whitespaces)
            attempt.buffer.removeAll()
            processLine(line, attempt: attempt)
        }
        attempt.rawTail = String(attempt.rawTail.suffix(16_384))
        active = nil
        let info = Self.explain(raw: attempt.rawTail, exitCode: status, wasReady: attempt.wasReady)
        onEvent?(.ended(attemptID: attemptID, info: info, wasReady: attempt.wasReady))
    }

    private func sendEnded(id: UUID, info: SSHExitInfo, wasReady: Bool) {
        onEvent?(.ended(attemptID: id, info: info, wasReady: wasReady))
    }

    private func cancelActive(wait: Bool) {
        guard let attempt = active else { return }
        active = nil
        attempt.pipe.fileHandleForReading.readabilityHandler = nil
        attempt.process.terminationHandler = nil

        if attempt.process.isRunning {
            attempt.process.terminate()
        }

        if wait {
            let deadline = Date().addingTimeInterval(1.5)
            while attempt.process.isRunning, Date() < deadline {
                usleep(20_000)
            }
            if attempt.process.isRunning {
                kill(attempt.process.processIdentifier, SIGKILL)
            }
            attempt.process.waitUntilExit()
        } else {
            DispatchQueue.global(qos: .utility).async {
                let deadline = Date().addingTimeInterval(2.0)
                while attempt.process.isRunning, Date() < deadline {
                    usleep(40_000)
                }
                if attempt.process.isRunning {
                    kill(attempt.process.processIdentifier, SIGKILL)
                }
            }
        }
        try? attempt.pipe.fileHandleForReading.close()
        try? attempt.pipe.fileHandleForWriting.close()
    }

    public static func explain(raw: String, exitCode: Int32, wasReady: Bool) -> SSHExitInfo {
        let lower = raw.lowercased()
        let tail = String(raw.suffix(8_000))

        func result(_ message: String, fatal: Bool) -> SSHExitInfo {
            SSHExitInfo(exitCode: exitCode, message: L10n.t(message), isFatal: fatal, rawTail: tail)
        }

        if lower.contains("permission denied (publickey") || lower.contains("permission denied, please try again") {
            return result("Сервер отклонил ключ. Проверьте логин и добавьте открытый ключ в authorized_keys на сервере.", fatal: true)
        }
        if lower.contains("host key verification failed") || lower.contains("remote host identification has changed") {
            return result("Ключ хоста не совпадает с ~/.ssh/known_hosts. Подключение остановлено для безопасности.", fatal: true)
        }
        if lower.contains("unprotected private key file") || lower.contains("bad permissions") {
            return result("У файла ключа слишком открытые права. Выполните в Терминале: chmod 600 «путь к ключу».", fatal: true)
        }
        if lower.contains("load key") && lower.contains("no such file") {
            return result("Файл ключа не найден. Проверьте путь в разделе «Подключение».", fatal: true)
        }
        if lower.contains("invalid format") || lower.contains("error in libcrypto") || lower.contains("not a valid") {
            return result("SSH не смог прочитать закрытый ключ. Проверьте формат файла.", fatal: true)
        }
        if lower.contains("connection refused") {
            return result("Сервер отклонил подключение. Проверьте адрес и порт SSH.", fatal: false)
        }
        if lower.contains("operation timed out") || lower.contains("connection timed out") {
            return result("Сервер не отвечает. Проверьте адрес, порт и доступность сети.", fatal: false)
        }
        if lower.contains("could not resolve hostname") {
            return result("Не удалось найти сервер по имени. Проверьте адрес и DNS.", fatal: false)
        }
        if lower.contains("no route to host") || lower.contains("network is unreachable") {
            return result("Нет сетевого маршрута до сервера.", fatal: false)
        }
        if lower.contains("timed out, server not responding") || lower.contains("client_loop") {
            return result("Соединение с сервером потеряно.", fatal: false)
        }

        let lastLine = raw.split(whereSeparator: { $0 == "\n" || $0 == "\r" })
            .last.map { String($0).trimmingCharacters(in: .whitespaces) } ?? ""
        if wasReady {
            let normalizedLast = lastLine.lowercased()
            if normalizedLast.hasPrefix("transferred:") || normalizedLast.hasPrefix("bytes per second:") {
                return result("SSH-соединение закрыто.", fatal: false)
            }
            if lastLine.isEmpty {
                return result(L10n.s("SSH-соединение закрыто. Код выхода \(exitCode).",
                                     "SSH connection closed. Exit code \(exitCode)."), fatal: false)
            }
            return result(L10n.s("SSH-соединение закрыто. \(lastLine)", "SSH connection closed. \(lastLine)"), fatal: false)
        }
        if lastLine.isEmpty {
            return result(L10n.s("SSH завершился с кодом \(exitCode).",
                                 "SSH exited with code \(exitCode)."), fatal: false)
        }
        return result(lastLine, fatal: false)
    }
}
