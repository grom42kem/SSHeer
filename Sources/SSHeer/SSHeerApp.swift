import SwiftUI
import AppKit
import TunnelCore

@MainActor
final class AppDelegate: NSObject, NSApplicationDelegate {
    var onTerminate: (() -> Void)?

    func applicationWillTerminate(_ notification: Notification) {
        onTerminate?()
    }

    func applicationShouldTerminateAfterLastWindowClosed(_ sender: NSApplication) -> Bool {
        true
    }
}

@main
struct SSHeerApp: App {
    @NSApplicationDelegateAdaptor(AppDelegate.self) private var appDelegate
    @StateObject private var model = AppModel()

    var body: some Scene {
        WindowGroup {
            RootView()
                .environmentObject(model)
                .onAppear {
                    appDelegate.onTerminate = {
                        model.shutdownNow()
                    }
                }
        }
        .windowStyle(.hiddenTitleBar)
        .defaultSize(width: 1220, height: 800)
        .windowResizability(.contentMinSize)
        .commands {
            CommandMenu(L10n.s("Тоннель", "Tunnel")) {
                Button(L10n.s("Приложения", "Applications")) { model.page = .apps }
                    .keyboardShortcut("a", modifiers: [.command, .shift])
                Button(L10n.s("Сайты", "Sites")) { model.page = .sites }
                    .keyboardShortcut("s", modifiers: [.command, .shift])
                Button(L10n.s("Журнал", "Log")) { model.page = .logs }
                    .keyboardShortcut("l", modifiers: [.command, .shift])
                Divider()
                Button(tunnelMenuItemTitle) { tunnelMenuAction() }
                    .keyboardShortcut("t", modifiers: [.command, .shift])
            }
        }
    }

    private var tunnelMenuItemTitle: String {
        switch model.state {
        case .disconnected: return L10n.s("Подключить тоннель", "Connect tunnel")
        case .offline: return L10n.s("Повторить подключение", "Retry connection")
        default: return L10n.s("Отключить тоннель", "Disconnect tunnel")
        }
    }

    private func tunnelMenuAction() {
        switch model.state {
        case .disconnected: model.connect()
        case .offline: model.retryNow()
        default: model.disconnect()
        }
    }
}
