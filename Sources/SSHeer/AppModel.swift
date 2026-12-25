import Foundation
import SwiftUI
import AppKit
import Combine
import TunnelCore

@MainActor
final class AppModel: ObservableObject {
    @Published var settings: AppSettings
    @Published var page: AppPage = .overview
    @Published var state: ConnectionState = .disconnected
    @Published var logs: [LogEntry] = []
    @Published var activities: [ActivityItem] = []
    @Published var stats = SessionStats()
    @Published var systemProxyActive = false
    @Published var proxyPort: UInt16?
    @Published var activeServiceName: String?
    @Published var installedApps: [InstalledApp] = []
    @Published var notice: Notice?
    @Published var domainInputError: String?
    @Published var portText: String
    @Published var unattributedCount = 0
    @Published var lastError: String?
    @Published var lastConnectedAt: Date?
    @Published var isRefreshingApps = false
    @Published private(set) var effectiveLanguage: AppLanguage
    @Published var showSSHGuide = false

    let dataDirectory: URL
    let configURL: URL
    let proxyManager: SystemProxyManager
    let sshManager = SSHManager()

    private var policy: RoutingPolicy?
    private var resolver: SourceAppResolver?
    private var proxyServer: LocalProxyServer?
    private var currentAttemptID: UUID?
    private var retryWorkItem: DispatchWorkItem?
    private var retryToken = UUID()
    private var retryCount = 0
    private var trafficTimer: Timer?
    private var bootstrapped = false
    private var isShuttingDown = false

    var rules: [DomainRule] {
        settings.domainPatterns.compactMap { DomainRule(pattern: $0) }
    }

    var selectedPaths: Set<String> {
        Set(settings.selectedApps.map(\.path))
    }

    var selectedCount: Int { settings.selectedApps.count }

    var appsInAllTrafficModeCount: Int {
        settings.selectedApps.filter { $0.routingMode == .all }.count
    }

    var appsInSitesModeCount: Int {
        settings.selectedApps.filter { $0.routingMode == .sites }.count
    }

    var connectionFieldsLocked: Bool {
        switch state {
        case .connecting, .connected, .reconnecting:
            return true
        case .offline, .disconnected:
            return false
        }
    }

    var hasPendingProxyBackup: Bool {
        proxyManager.hasPendingBackup()
    }

    var appearanceDescription: String {
        settings.theme.title
    }

    /// Applications that should be shown in the list: installed apps plus any
    /// selected app whose bundle is no longer in the scanned folders.
    var availableApps: [InstalledApp] {
        var result = installedApps
        let known = Set(result.map(\.path))
        for selected in settings.selectedApps where !known.contains(selected.path) {
            result.append(InstalledApp(selected: selected))
        }
        return result
    }

    init() {
        let directory = Self.makeDataDirectory()
        try? FileManager.default.createDirectory(at: directory, withIntermediateDirectories: true)
        self.dataDirectory = directory
        self.configURL = directory.appendingPathComponent("config.json")
        self.proxyManager = SystemProxyManager(backupURL: directory.appendingPathComponent("proxy-backup.json"))
        let loaded = Self.loadSettings(from: directory.appendingPathComponent("config.json"))
        self.settings = loaded
        self.portText = String(loaded.port)
        let language = loaded.language.resolved()
        self.effectiveLanguage = language
        L10n.current = language

        sshManager.onEvent = { [weak self] event in
            Task { @MainActor [weak self] in
                self?.handleSSHEvent(event)
            }
        }
        refreshInstalledApps()
    }

    private static func makeDataDirectory() -> URL {
        let base = FileManager.default.urls(for: .applicationSupportDirectory, in: .userDomainMask).first
            ?? FileManager.default.homeDirectoryForCurrentUser.appendingPathComponent("Library/Application Support", isDirectory: true)
        let directory = base.appendingPathComponent("SSHeer", isDirectory: true)
        let legacyDirectory = base.appendingPathComponent("SSHTunnel", isDirectory: true)
        let fileManager = FileManager.default
        if !fileManager.fileExists(atPath: directory.path),
           fileManager.fileExists(atPath: legacyDirectory.path) {
            do {
                try fileManager.moveItem(at: legacyDirectory, to: directory)
            } catch {
                // If the old directory cannot be moved, keep using it rather
                // than losing the user's servers, keys and site rules.
                return legacyDirectory
            }
        }
        return directory
    }

    private static func loadSettings(from url: URL) -> AppSettings {
        guard let data = try? Data(contentsOf: url),
              let decoded = try? JSONDecoder().decode(AppSettings.self, from: data) else {
            return AppSettings()
        }
        return decoded
    }

    func bootstrap() {
        guard !bootstrapped else { return }
        bootstrapped = true
        applyTheme(settings.theme)
        refreshInstalledApps()

        appendLog(L10n.s("SSHeer запущен. Профиль: \(dataDirectory.path)",
                         "SSHeer started. Profile: \(dataDirectory.path)"),
                  category: .system, level: .info)
        if proxyManager.hasPendingBackup() {
            do {
                if try proxyManager.restoreFromBackup() {
                    appendLog(L10n.t("Восстановлен системный прокси после предыдущего сеанса."),
                              category: .system, level: .warning)
                }
            } catch {
                appendLog(L10n.s("Не удалось автоматически восстановить системный прокси: \(error.localizedDescription)",
                                 "Could not restore the system proxy automatically: \(error.localizedDescription)"),
                          category: .system, level: .error)
                notice = Notice(title: L10n.t("Системный прокси требует восстановления"),
                                message: L10n.s("Настройки прокси остались от предыдущего сеанса. Откройте «Настройки» и нажмите «Восстановить системный прокси».\n\n\(error.localizedDescription)",
                                                 "Proxy settings are left over from the previous session. Open Settings and press “Restore system proxy”.\n\n\(error.localizedDescription)"),
                                goTo: .settings, primaryLabel: L10n.t("Открыть настройки"))
            }
        }
    }

    func saveSettings() {
        do {
            try FileManager.default.createDirectory(at: dataDirectory, withIntermediateDirectories: true)
            let encoder = JSONEncoder()
            encoder.outputFormatting = [.prettyPrinted, .sortedKeys]
            let data = try encoder.encode(settings)
            try data.write(to: configURL, options: .atomic)
        } catch {
            appendLog(L10n.s("Не удалось сохранить настройки: \(error.localizedDescription)",
                             "Could not save settings: \(error.localizedDescription)"),
                      category: .system, level: .error)
        }
    }

    // MARK: - Appearance and static preferences

    func applyTheme(_ theme: ThemePreference) {
        NSApp.appearance = theme.nsAppearance
    }

    func setTheme(_ theme: ThemePreference) {
        guard settings.theme != theme else { return }
        settings.theme = theme
        saveSettings()
        applyTheme(theme)
        appendLog(L10n.s("Оформление: \(theme.title.lowercased()).",
                         "Appearance: \(theme.title.lowercased())."),
                  category: .system, level: .info)
    }

    func setAutoReconnect(_ enabled: Bool) {
        guard settings.autoReconnect != enabled else { return }
        settings.autoReconnect = enabled
        saveSettings()
        if !enabled, case .reconnecting = state {
            cancelRetry()
            state = .offline(lastError ?? L10n.t("Автоматическое переподключение выключено."))
        }
        appendLog(L10n.s("Автопереподключение \(enabled ? "включено" : "выключено").",
                         "Auto-reconnect \(enabled ? "enabled" : "disabled")."),
                  category: .ssh, level: .info)
    }

    func setShowSystemApps(_ enabled: Bool) {
        guard settings.showSystemApps != enabled else { return }
        settings.showSystemApps = enabled
        saveSettings()
        refreshInstalledApps()
    }

    func setLanguage(_ preference: LanguagePreference) {
        guard settings.language != preference else { return }
        settings.language = preference
        saveSettings()
        let language = preference.resolved()
        L10n.current = language
        effectiveLanguage = language
        appendLog(L10n.s("Язык интерфейса изменён.", "Interface language changed."),
                  category: .system, level: .info)
    }

    func refreshInstalledApps() {
        isRefreshingApps = true
        installedApps = AppDiscovery.scan(includeSystemApps: settings.showSystemApps)
        isRefreshingApps = false
    }

    // MARK: - Connection configuration

    func setHost(_ value: String) {
        guard !connectionFieldsLocked else { return }
        settings.host = value
        saveSettings()
    }

    func setUsername(_ value: String) {
        guard !connectionFieldsLocked else { return }
        settings.username = value
        saveSettings()
    }

    func setKeyPath(_ value: String) {
        guard !connectionFieldsLocked else { return }
        settings.keyPath = value
        saveSettings()
    }

    func setPortText(_ value: String) {
        guard !connectionFieldsLocked else { return }
        let digits = String(value.filter(\.isNumber).prefix(5))
        portText = digits
        settings.port = Int(digits) ?? 0
        saveSettings()
    }

    private func makeSSHConfig() -> SSHeerConfig {
        SSHeerConfig(host: settings.host,
                        port: settings.port,
                        username: settings.username,
                        keyPath: settings.keyPath.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty ? nil : settings.keyPath)
    }

    // MARK: - Applications

    func isSelected(_ app: InstalledApp) -> Bool {
        selectedPaths.contains(app.path)
    }

    func selectedApp(for app: InstalledApp) -> SelectedApp? {
        settings.selectedApps.first(where: { $0.path == app.path })
    }

    func toggleApp(_ app: InstalledApp) {
        if let index = settings.selectedApps.firstIndex(where: { $0.path == app.path }) {
            settings.selectedApps.remove(at: index)
            appendLog(L10n.s("Приложение «\(app.name)» исключено из тоннеля.",
                             "App “\(app.name)” was removed from the tunnel."),
                      category: .routing, level: .info)
        } else {
            settings.selectedApps.append(SelectedApp(path: app.path, name: app.name,
                                                     bundleID: app.bundleID,
                                                     routingMode: settings.routingMode))
            appendLog(L10n.s("Приложение «\(app.name)» добавлено в тоннель. Выберите для него режим маршрутизации.",
                             "App “\(app.name)” was added to the tunnel. Choose its routing mode."),
                      category: .routing, level: .info)
        }
        saveSettings()
        resolver?.updateSelection(settings.selectedApps)
        if state.isSessionActive {
            appendLog(L10n.s("Выбор приложений применён без переподключения.",
                             "Application selection applied without reconnecting."),
                      category: .routing, level: .info)
        }
    }

    // MARK: - Routing rules

    func setAppMode(path: String, mode: RoutingMode) {
        guard let index = settings.selectedApps.firstIndex(where: { $0.path == path }) else { return }
        guard settings.selectedApps[index].routingMode != mode else { return }
        let name = settings.selectedApps[index].name
        settings.selectedApps[index].routingMode = mode
        saveSettings()
        resolver?.updateSelection(settings.selectedApps)
        let modeName = mode == .all
            ? L10n.s("Весь трафик", "All traffic")
            : L10n.s("Только сайты из списка", "Listed sites only")
        appendLog(L10n.s("Режим для «\(name)»: «\(modeName)». Применено без переподключения.",
                         "Mode for “\(name)”: “\(modeName)”. Applied without reconnecting."),
                  category: .routing, level: .info)
    }

    func setKillSwitch(_ enabled: Bool) {
        guard settings.killSwitch != enabled else { return }
        settings.killSwitch = enabled
        saveSettings()
        policy?.setKillSwitch(enabled)
        appendLog(L10n.s("Защита от утечек при недоступном тоннеле \(enabled ? "включена" : "выключена").",
                         "Leak protection while the tunnel is unavailable: \(enabled ? "on" : "off")."),
                  category: .routing, level: .info)
    }

    func clearDomainInputError() {
        if domainInputError != nil { domainInputError = nil }
    }

    @discardableResult
    func addDomain(_ raw: String) -> Bool {
        domainInputError = nil
        guard let rule = DomainRule(pattern: raw) else {
            domainInputError = L10n.t("Некорректное правило. Примеры: example.com, *.google.com, 10.0.0.0/8.")
            return false
        }
        guard !settings.domainPatterns.contains(rule.pattern) else {
            domainInputError = L10n.s("Правило «\(rule.pattern)» уже есть в списке.",
                                      "Rule “\(rule.pattern)” is already in the list.")
            return false
        }
        settings.domainPatterns.append(rule.pattern)
        saveSettings()
        policy?.setRules(rules)
        if appsInSitesModeCount > 0 {
            appendLog(L10n.s("Добавлено правило \(rule.pattern) — применено без переподключения.",
                             "Rule \(rule.pattern) added — applied without reconnecting."),
                      category: .routing, level: .success)
        } else {
            appendLog(L10n.s("Правило \(rule.pattern) сохранено. Оно действует для приложений в режиме «Только сайты».",
                             "Rule \(rule.pattern) saved. It applies to applications in “Listed sites only” mode."),
                      category: .routing, level: .info)
        }
        return true
    }

    func removeDomain(_ pattern: String) {
        settings.domainPatterns.removeAll { $0 == pattern }
        saveSettings()
        policy?.setRules(rules)
        appendLog(L10n.s("Правило \(pattern) удалено — применено без переподключения.",
                         "Rule \(pattern) removed — applied without reconnecting."),
                  category: .routing, level: .info)
    }

    func clearDomains() {
        guard !settings.domainPatterns.isEmpty else { return }
        settings.domainPatterns.removeAll()
        saveSettings()
        policy?.setRules([])
        appendLog(L10n.s("Список сайтов очищен — применено без переподключения.",
                         "Site list cleared — applied without reconnecting."),
                  category: .routing, level: .info)
    }

    // MARK: - Connection lifecycle

    func connect() {
        guard state == .disconnected else { return }
        guard !systemProxyActive else {
            notice = Notice(title: L10n.s("Системный прокси ещё активен", "System proxy is still active"),
                            message: L10n.s("Сначала восстановите системный прокси в настройках, затем подключитесь снова.",
                                             "Restore the system proxy in Settings first, then connect again."),
                            goTo: .settings, primaryLabel: L10n.s("Открыть настройки", "Open Settings"))
            return
        }
        guard validateConfigurationForConnect() else { return }

        let newPolicy = RoutingPolicy(killSwitch: settings.killSwitch,
                                      rules: rules,
                                      upstreamPort: nil)
        let newResolver = SourceAppResolver(selectedApps: settings.selectedApps)
        let server: LocalProxyServer
        do {
            server = try LocalProxyServer(policy: newPolicy, resolver: newResolver) { [weak self] event in
                Task { @MainActor [weak self] in
                    self?.handleProxyEvent(event)
                }
            }
        } catch {
            appendLog(L10n.s("Не удалось запустить локальный прокси: \(error.localizedDescription)",
                             "Could not start the local proxy: \(error.localizedDescription)"),
                      category: .system, level: .error)
            notice = Notice(title: L10n.s("Локальный прокси не запустился", "The local proxy did not start"),
                            message: error.localizedDescription)
            return
        }

        server.start()
        do {
            let backup = try proxyManager.apply(port: server.port)
            self.policy = newPolicy
            self.resolver = newResolver
            self.proxyServer = server
            self.systemProxyActive = true
            self.proxyPort = server.port
            self.activeServiceName = backup.serviceName
        } catch {
            server.stop()
            appendLog(L10n.s("Не удалось включить системный прокси: \(error.localizedDescription)",
                             "Could not enable the system proxy: \(error.localizedDescription)"),
                      category: .system, level: .error)
            notice = Notice(title: L10n.s("Не удалось включить системный прокси", "Could not enable the system proxy"),
                            message: error.localizedDescription)
            return
        }

        retryCount = 0
        cancelRetry()
        stats = SessionStats()
        activities.removeAll()
        unattributedCount = 0
        lastConnectedAt = nil
        lastError = nil

        appendLog(L10n.s("Системный прокси службы «\(activeServiceName ?? "сеть")» → 127.0.0.1:\(server.port).",
                         "System proxy for “\(activeServiceName ?? "network")” → 127.0.0.1:\(server.port)."),
                  category: .system, level: .info)
        let routingSummary = L10n.s(
            "Режимы приложений: \(appsInAllTrafficModeCount) — весь трафик, \(appsInSitesModeCount) — только сайты из списка; защита от утечек \(settings.killSwitch ? "включена" : "выключена").",
            "App routing: \(appsInAllTrafficModeCount) all traffic, \(appsInSitesModeCount) listed sites only; leak protection \(settings.killSwitch ? "on" : "off")."
        )
        appendLog(routingSummary, category: .routing, level: .info)
        state = .connecting
        startTrafficTimer()
        startSSHAttempt()
    }

    private func validateConfigurationForConnect() -> Bool {
        do {
            _ = try makeSSHConfig().validated()
        } catch {
            notice = Notice(title: L10n.s("Проверьте параметры подключения", "Check the connection settings"),
                            message: error.localizedDescription,
                            goTo: .connection, primaryLabel: L10n.s("Открыть подключение", "Open Connection"))
            return false
        }
        if settings.selectedApps.isEmpty {
            notice = Notice(title: L10n.s("Выберите приложения", "Choose applications"),
                            message: L10n.s("Отметьте хотя бы одно приложение, трафик которого должен идти через тоннель. Остальные приложения продолжат работать напрямую.",
                                             "Select at least one application whose traffic should go through the tunnel. All other applications will keep working directly."),
                            goTo: .apps, primaryLabel: L10n.s("Выбрать приложения", "Choose applications"))
            return false
        }
        if appsInSitesModeCount > 0, rules.isEmpty {
            notice = Notice(title: L10n.s("Добавьте сайты", "Add sites"),
                            message: L10n.s("Для приложений в режиме «Только сайты» нужен хотя бы один домен или IP-адрес. Добавьте правило в разделе «Сайты» или переключите эти приложения на режим «Весь трафик».",
                                             "Applications in “Listed sites only” mode need at least one domain or IP address. Add a rule in Sites or switch those applications to “All traffic”."),
                            goTo: .sites, primaryLabel: L10n.s("Перейти к сайтам", "Open Sites"))
            return false
        }
        return true
    }

    private func startSSHAttempt() {
        guard state != .disconnected else { return }
        retryWorkItem = nil
        state = .connecting

        let config: SSHeerConfig
        do {
            config = try makeSSHConfig().validated()
        } catch {
            let message = error.localizedDescription
            lastError = message
            state = .offline(message)
            appendLog(L10n.s("Проверьте параметры SSH: \(message)", "Check SSH settings: \(message)"),
                      category: .ssh, level: .error)
            return
        }

        let attemptID = sshManager.connect(config: config)
        currentAttemptID = attemptID
        let keyDescription = config.keyPath.map { ($0 as NSString).lastPathComponent } ?? "ssh-agent / ~/.ssh"
        appendLog(L10n.s("SSH: подключение к \(config.username)@\(config.host):\(config.port) (ключ: \(keyDescription))…",
                         "SSH: connecting to \(config.username)@\(config.host):\(config.port) (key: \(keyDescription))…"),
                  category: .ssh, level: .info)
    }

    private func scheduleReconnect() {
        retryCount += 1
        let attemptNumber = retryCount
        let delays = [1, 2, 4, 8, 15, 30]
        let delay = delays[min(attemptNumber - 1, delays.count - 1)]
        state = .reconnecting(attempt: attemptNumber)

        let token = UUID()
        retryToken = token
        retryWorkItem?.cancel()
        let work = DispatchWorkItem { [weak self] in
            Task { @MainActor [weak self] in
                self?.retryTimerFired(token: token)
            }
        }
        retryWorkItem = work
        DispatchQueue.main.asyncAfter(deadline: .now() + Double(delay), execute: work)
        appendLog(L10n.s("Повторное подключение через \(delay) с (попытка \(attemptNumber)).",
                         "Reconnecting in \(delay) s (attempt \(attemptNumber))."),
                  category: .ssh, level: .warning)
    }

    private func retryTimerFired(token: UUID) {
        guard token == retryToken, case .reconnecting = state else { return }
        retryWorkItem = nil
        startSSHAttempt()
    }

    func retryNow() {
        guard case .offline = state else { return }
        retryCount = 0
        cancelRetry()
        startSSHAttempt()
    }

    private func cancelRetry() {
        retryWorkItem?.cancel()
        retryWorkItem = nil
        retryToken = UUID()
    }

    func disconnect() {
        guard state != .disconnected || systemProxyActive || proxyServer != nil else { return }
        currentAttemptID = nil
        sshManager.disconnect()
        cancelRetry()
        retryCount = 0
        policy?.setUpstreamPort(nil)
        state = .disconnected
        lastError = nil
        stats = SessionStats()

        guard systemProxyActive else {
            stopLocalServices()
            return
        }

        do {
            try proxyManager.restoreFromBackup()
            systemProxyActive = false
            stopLocalServices()
            appendLog(L10n.s("Тоннель остановлен. Системный прокси восстановлен.",
                             "Tunnel stopped. The system proxy was restored."),
                      category: .system, level: .success)
        } catch {
            // Keep the router alive but let all traffic fall back to direct so a
            // failed restore cannot leave the Mac without connectivity.
            policy?.setUpstreamPort(nil)
            policy?.setKillSwitch(false)
            appendLog(L10n.s("Не удалось вернуть системный прокси: \(error.localizedDescription)",
                             "Could not restore the system proxy: \(error.localizedDescription)"),
                      category: .system, level: .error)
            notice = Notice(title: L10n.s("Не удалось вернуть системный прокси", "Could not restore the system proxy"),
                            message: L10n.s("Системный прокси всё ещё указывает на SSHeer. Нажмите «Восстановить системный прокси» в настройках или перезапустите приложение.\n\n\(error.localizedDescription)",
                                             "The system proxy still points to SSHeer. Use “Restore system proxy” in Settings or restart the app.\n\n\(error.localizedDescription)"),
                            goTo: .settings, primaryLabel: L10n.s("Открыть настройки", "Open Settings"))
        }
    }

    func restoreSystemProxyFromSettings() {
        guard state == .disconnected else {
            notice = Notice(title: L10n.s("Сначала отключите тоннель", "Disconnect the tunnel first"),
                            message: L10n.s("Системный прокси восстанавливается автоматически при отключении тоннеля.",
                                             "The system proxy is restored automatically when the tunnel disconnects."))
            return
        }
        do {
            let restored = try proxyManager.restoreFromBackup()
            if restored {
                stopLocalServices()
                appendLog(L10n.s("Системный прокси восстановлен вручную.",
                                 "The system proxy was restored manually."),
                          category: .system, level: .success)
            }
        } catch {
            appendLog(L10n.s("Повторное восстановление прокси не удалось: \(error.localizedDescription)",
                             "Restoring the proxy again failed: \(error.localizedDescription)"),
                      category: .system, level: .error)
            notice = Notice(title: L10n.s("Системный прокси не восстановлен", "The system proxy was not restored"),
                            message: L10n.s("Проверьте настройки сети вручную или перезапустите приложение.\n\n\(error.localizedDescription)",
                                             "Check the network settings manually or restart the app.\n\n\(error.localizedDescription)"))
        }
    }

    private func startTrafficTimer() {
        trafficTimer?.invalidate()
        let timer = Timer(timeInterval: 0.4, repeats: true) { [weak self] _ in
            Task { @MainActor [weak self] in
                self?.refreshTrafficFromServer()
            }
        }
        RunLoop.main.add(timer, forMode: .common)
        trafficTimer = timer
    }

    private func refreshTrafficFromServer() {
        guard let server = proxyServer else { return }
        let totals = server.trafficTotals()
        if stats.bytesIn != totals.inbound || stats.bytesOut != totals.outbound {
            stats.bytesIn = totals.inbound
            stats.bytesOut = totals.outbound
        }
    }

    private func stopLocalServices() {
        trafficTimer?.invalidate()
        trafficTimer = nil
        proxyServer?.stop()
        proxyServer = nil
        policy = nil
        resolver = nil
        proxyPort = nil
        activeServiceName = nil
        systemProxyActive = false
    }

    /// Called synchronously from applicationWillTerminate.
    func shutdownNow() {
        guard !isShuttingDown else { return }
        isShuttingDown = true
        currentAttemptID = nil
        cancelRetry()
        sshManager.terminateForShutdown()
        if systemProxyActive || proxyManager.hasPendingBackup() {
            _ = try? proxyManager.restoreFromBackup()
        }
        proxyServer?.stop()
        proxyServer = nil
        policy = nil
        resolver = nil
        systemProxyActive = false
    }

    func clearLogs() {
        logs.removeAll()
    }

    // MARK: - Events

    private func handleSSHEvent(_ event: SSHManagerEvent) {
        switch event {
        case .log(let attemptID, let line):
            guard attemptID == currentAttemptID else { return }
            let lower = line.lowercased()
            let level: LogLevel = lower.contains("warning") || lower.contains("error") ? .warning : .info
            appendLog("SSH: \(line)", category: .ssh, level: level)

        case .ready(let attemptID, let port):
            guard attemptID == currentAttemptID, state != .disconnected else { return }
            policy?.setUpstreamPort(port)
            retryCount = 0
            state = .connected
            lastConnectedAt = Date()
            lastError = nil
            appendLog(L10n.s("SSH-тоннель установлен: \(settings.username)@\(settings.host):\(settings.port). SOCKS5 → 127.0.0.1:\(port).",
                             "SSH tunnel is up: \(settings.username)@\(settings.host):\(settings.port). SOCKS5 → 127.0.0.1:\(port)."),
                      category: .ssh, level: .success)

        case .ended(let attemptID, let info, let wasReady):
            guard attemptID == currentAttemptID, state != .disconnected else { return }
            currentAttemptID = nil
            policy?.setUpstreamPort(nil)
            lastError = info.message
            appendLog(L10n.s(wasReady ? "SSH-соединение потеряно: " : "SSH не подключился: ",
                             wasReady ? "SSH connection lost: " : "SSH did not connect: ") + info.message,
                      category: .ssh, level: .error)
            if info.isFatal || !settings.autoReconnect {
                state = .offline(info.message)
                if info.isFatal {
                    appendLog(L10n.t("Автопереподключение не выполняется: проверьте логин, ключ или known_hosts."),
                              category: .ssh, level: .warning)
                }
            } else {
                scheduleReconnect()
            }
        }
    }

    private func handleProxyEvent(_ event: ProxyEvent) {
        switch event {
        case .routed(let host, let port, let decision, let app, let transport):
            guard let app, app.isSelected else {
                if app == nil, !settings.selectedApps.isEmpty { unattributedCount += 1 }
                return
            }
            switch decision.action {
            case .tunnel: stats.tunnel += 1
            case .direct: stats.direct += 1
            case .blocked: stats.blocked += 1
            }
            let appName = app.selectedName ?? app.displayName
            let item = ActivityItem(date: Date(), host: host, port: port, action: decision.action,
                                    headline: decision.outcomeTitle, detail: decision.outcomeDetail,
                                    appName: appName, transport: transport)
            insertActivity(item)
            appendLog("\(appName): \(host):\(port) → \(decision.outcomeTitle) · \(decision.outcomeDetail).",
                      category: .routing, level: decision.action == .blocked ? .warning : .info)

        case .failed(let host, let port, let message, let app, let transport):
            guard let app, app.isSelected else {
                if app == nil, !settings.selectedApps.isEmpty { unattributedCount += 1 }
                return
            }
            stats.failed += 1
            let appName = app.selectedName ?? app.displayName
            let item = ActivityItem(date: Date(), host: host, port: port, action: nil,
                                    headline: L10n.s("Ошибка соединения", "Connection error"), detail: message,
                                    appName: appName, transport: transport)
            insertActivity(item)
            appendLog("\(appName): \(host):\(port) — \(message)", category: .routing, level: .error)
        }
    }

    private func insertActivity(_ item: ActivityItem) {
        activities.insert(item, at: 0)
        if activities.count > 60 {
            activities.removeLast(activities.count - 60)
        }
    }

    func appendLog(_ message: String, category: LogCategory, level: LogLevel, date: Date = Date()) {
        logs.append(LogEntry(date: date, category: category, level: level, message: message))
        if logs.count > 700 {
            logs.removeFirst(logs.count - 700)
        }
    }
}
