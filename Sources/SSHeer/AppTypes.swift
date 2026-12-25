import Foundation
import SwiftUI
import AppKit
import TunnelCore

enum ThemePreference: String, Codable, CaseIterable, Identifiable {
    case system
    case light
    case dark

    var id: String { rawValue }

    var title: String {
        switch self {
        case .system: return L10n.t("Системная")
        case .light: return L10n.t("Светлая")
        case .dark: return L10n.t("Тёмная")
        }
    }

    var icon: String {
        switch self {
        case .system: return "circle.lefthalf.filled"
        case .light: return "sun.max.fill"
        case .dark: return "moon.stars.fill"
        }
    }

    var subtitle: String {
        switch self {
        case .system: return L10n.t("Как в macOS")
        case .light: return L10n.t("Дневной режим")
        case .dark: return L10n.t("Ночной режим")
        }
    }

    var preferredColorScheme: ColorScheme? {
        switch self {
        case .system: return nil
        case .light: return .light
        case .dark: return .dark
        }
    }

    var nsAppearance: NSAppearance? {
        switch self {
        case .system: return nil
        case .light: return NSAppearance(named: .aqua)
        case .dark: return NSAppearance(named: .darkAqua)
        }
    }
}

enum AppPage: String, CaseIterable, Identifiable {
    case overview
    case connection
    case apps
    case sites
    case logs
    case settings

    var id: String { rawValue }

    var title: String {
        switch self {
        case .overview: return L10n.t("Обзор")
        case .connection: return L10n.t("Подключение")
        case .apps: return L10n.t("Приложения")
        case .sites: return L10n.t("Сайты")
        case .logs: return L10n.t("Журнал")
        case .settings: return L10n.t("Настройки")
        }
    }

    var icon: String {
        switch self {
        case .overview: return "square.grid.2x2.fill"
        case .connection: return "server.rack"
        case .apps: return "square.stack.3d.up.fill"
        case .sites: return "globe"
        case .logs: return "text.alignleft"
        case .settings: return "gearshape.fill"
        }
    }
}

struct AppSettings: Codable, Equatable {
    var schemaVersion: Int = 2
    var host: String = ""
    var port: Int = 22
    var username: String = ""
    var keyPath: String = ""
    var selectedApps: [SelectedApp] = []
    var domainPatterns: [String] = []
    var routingMode: RoutingMode = .all
    var killSwitch: Bool = true
    var autoReconnect: Bool = true
    var theme: ThemePreference = .system
    var showSystemApps: Bool = false
    var language: LanguagePreference = .system

    init() {}

    private enum CodingKeys: String, CodingKey {
        case host, port, username, keyPath, selectedApps, domainPatterns
        case routingMode, killSwitch, autoReconnect, theme, showSystemApps
        case schemaVersion, language
    }

    init(from decoder: Decoder) throws {
        let container = try decoder.container(keyedBy: CodingKeys.self)
        schemaVersion = try container.decodeIfPresent(Int.self, forKey: .schemaVersion) ?? 1
        host = try container.decodeIfPresent(String.self, forKey: .host) ?? ""
        port = try container.decodeIfPresent(Int.self, forKey: .port) ?? 22
        username = try container.decodeIfPresent(String.self, forKey: .username) ?? ""
        keyPath = try container.decodeIfPresent(String.self, forKey: .keyPath) ?? ""
        selectedApps = try container.decodeIfPresent([SelectedApp].self, forKey: .selectedApps) ?? []
        domainPatterns = try container.decodeIfPresent([String].self, forKey: .domainPatterns) ?? []
        routingMode = try container.decodeIfPresent(RoutingMode.self, forKey: .routingMode) ?? .all
        killSwitch = try container.decodeIfPresent(Bool.self, forKey: .killSwitch) ?? true
        autoReconnect = try container.decodeIfPresent(Bool.self, forKey: .autoReconnect) ?? true
        theme = try container.decodeIfPresent(ThemePreference.self, forKey: .theme) ?? .system
        showSystemApps = try container.decodeIfPresent(Bool.self, forKey: .showSystemApps) ?? false
        language = try container.decodeIfPresent(LanguagePreference.self, forKey: .language) ?? .system

        if schemaVersion < 2 {
            // Before per-app routing existed, one global routing mode applied to
            // every selected application. Preserve that choice on migration.
            let legacyMode = routingMode
            selectedApps = selectedApps.map { app in
                var migrated = app
                migrated.routingMode = legacyMode
                return migrated
            }
            schemaVersion = 2
        }
    }
}

struct InstalledApp: Identifiable, Hashable {
    let path: String
    let name: String
    let bundleID: String

    var id: String { path }

    init(path: String, name: String, bundleID: String) {
        self.path = path
        self.name = name
        self.bundleID = bundleID
    }

    init(selected: SelectedApp) {
        self.path = selected.path
        self.name = selected.name
        self.bundleID = selected.bundleID
    }

    var selectedModel: SelectedApp {
        SelectedApp(path: path, name: name, bundleID: bundleID)
    }
}

enum ConnectionState: Equatable {
    case disconnected
    case connecting
    case connected
    case reconnecting(attempt: Int)
    case offline(String)

    var isSessionActive: Bool {
        if case .disconnected = self { return false }
        return true
    }

    var isTunnelAvailable: Bool {
        if case .connected = self { return true }
        return false
    }

    var title: String {
        switch self {
        case .disconnected: return L10n.t("Тоннель выключен")
        case .connecting: return L10n.t("Подключение…")
        case .connected: return L10n.t("Тоннель активен")
        case .reconnecting: return L10n.t("Переподключение…")
        case .offline: return L10n.t("Тоннель недоступен")
        }
    }

    var subtitle: String {
        switch self {
        case .disconnected:
            return L10n.t("Трафик идёт напрямую, системный прокси не изменён")
        case .connecting:
            return L10n.t("Устанавливаем SSH-соединение и проверяем SOCKS5")
        case .connected:
            return L10n.t("Трафик выбранных приложений защищён")
        case .reconnecting(let attempt):
            return L10n.s("Попытка \(attempt). Системный прокси остаётся под контролем",
                          "Attempt \(attempt). The system proxy stays under control")
        case .offline:
            return L10n.t("SSH-соединение не установлено")
        }
    }
}

enum LogCategory: String, CaseIterable, Identifiable {
    case ssh
    case routing
    case system

    var id: String { rawValue }

    var title: String {
        switch self {
        case .ssh: return "SSH"
        case .routing: return L10n.t("Маршруты")
        case .system: return L10n.t("Система")
        }
    }

    var icon: String {
        switch self {
        case .ssh: return "key.horizontal.fill"
        case .routing: return "arrow.triangle.branch"
        case .system: return "gearshape.2.fill"
        }
    }
}

enum LogLevel {
    case info
    case success
    case warning
    case error
}

struct LogEntry: Identifiable {
    let id = UUID()
    let date: Date
    let category: LogCategory
    let level: LogLevel
    let message: String
}

struct ActivityItem: Identifiable {
    let id = UUID()
    let date: Date
    let host: String
    let port: UInt16
    let action: RouteAction?
    let headline: String
    let detail: String
    let appName: String?
    let transport: ProxyTransport
}

struct SessionStats: Equatable {
    var tunnel = 0
    var direct = 0
    var blocked = 0
    var failed = 0
    var bytesIn: UInt64 = 0
    var bytesOut: UInt64 = 0
}

struct Notice: Identifiable {
    let id = UUID()
    let title: String
    let message: String
    var goTo: AppPage?
    var primaryLabel: String?
}

extension RouteDecision {
    var outcomeTitle: String {
        switch action {
        case .blocked: return L10n.t("Заблокировано")
        case .tunnel: return L10n.t("Через тоннель")
        case .direct:
            return reason == .notInList ? L10n.t("Напрямую · вне списка") : L10n.t("Напрямую")
        }
    }

    var outcomeDetail: String {
        switch reason {
        case .allTunnel: return L10n.t("режим «Весь трафик»")
        case .siteTunnel:
            if let matchedRule {
                return L10n.s("правило \(matchedRule)", "rule \(matchedRule)")
            }
            return L10n.t("правило списка")
        case .appNotSelected: return L10n.t("приложение не выбрано")
        case .notInList: return L10n.t("приложение выбрано, сайта нет в списке")
        case .tunnelUnavailableBlock: return L10n.t("тоннель недоступен · защита от утечек")
        case .tunnelUnavailableFallback: return L10n.t("тоннель недоступен · резервный прямой маршрут")
        }
    }
}

extension ProxyTransport {
    var title: String {
        switch self {
        case .http: return "HTTP"
        case .connect: return "HTTPS CONNECT"
        case .socks5: return "SOCKS5"
        }
    }
}
