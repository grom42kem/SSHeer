import SwiftUI
import AppKit
import TunnelCore

struct ConnectionView: View {
    @EnvironmentObject private var model: AppModel
    @Environment(\.palette) private var p

    private var portIsInvalid: Bool {
        model.portText.isEmpty || (Int(model.portText) ?? 0) > 65535 || (Int(model.portText) ?? 0) < 1
    }

    var body: some View {
        PageScroll {
            HStack(alignment: .top) {
                PageTitle(title: "Подключение", subtitle: "Сервер, логин и ключ для SSH-тоннеля")
                Spacer(minLength: 12)
                HStack(spacing: 8) {
                    Button {
                        model.showSSHGuide = true
                    } label: {
                        Label(L10n.s("Инструкция по SSH", "SSH setup guide"), systemImage: "book.fill")
                    }
                    .buttonStyle(SecondaryButtonStyle())
                    .padding(.top, 3)
                    StatusPill(state: model.state)
                        .padding(.top, 6)
                }
            }

            if model.settings.host.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty
                || model.settings.username.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty {
                InfoBanner(
                    icon: "key.horizontal.fill",
                    text: L10n.s("Впервые настраиваете SSH-доступ? Откройте пошаговую инструкцию: создание ключа на Mac, добавление его на сервер и проверка входа.",
                                 "New to SSH? Open the step-by-step guide: create a key on this Mac, add it to the server and verify the login."),
                    tone: .info,
                    actionTitle: L10n.s("Открыть инструкцию", "Open guide"),
                    action: { model.showSSHGuide = true }
                )
            }

            HStack(alignment: .top, spacing: 18) {
                serverCard
                KeyHelpCard()
                    .frame(width: 300)
            }

            if !model.settings.selectedApps.isEmpty || !model.rules.isEmpty {
                InfoBanner(
                    icon: "checkmark.seal.fill",
                    text: summaryText,
                    tone: .success
                )
            }
        }
        .sheet(isPresented: $model.showSSHGuide) {
            SSHSetupGuideView()
                .environmentObject(model)
        }
    }

    private var summaryText: String {
        let apps = model.selectedCount
        let sites = model.rules.count
        let modeCounts = L10n.s("\(model.appsInAllTrafficModeCount) весь трафик, \(model.appsInSitesModeCount) по списку",
                                "\(model.appsInAllTrafficModeCount) all traffic, \(model.appsInSitesModeCount) listed")
        return L10n.s("Профиль: \(apps) прил. · \(sites) правил · \(modeCounts) · защита от утечек \(model.settings.killSwitch ? "вкл." : "выкл.")",
                      "Profile: \(apps) apps · \(sites) rules · \(modeCounts) · leak protection \(model.settings.killSwitch ? "on" : "off")")
    }

    private var serverCard: some View {
        VStack(alignment: .leading, spacing: 16) {
            HStack {
                SectionLabel(text: "SSH-сервер", icon: "server.rack")
                Spacer()
                if model.connectionFieldsLocked {
                    Label("Заблокировано на время сеанса", systemImage: "lock.fill")
                        .font(.system(size: 10.4, weight: .medium))
                        .foregroundStyle(p.textTertiary)
                }
            }

            VStack(alignment: .leading, spacing: 13) {
                HStack(alignment: .bottom, spacing: 12) {
                    VStack(alignment: .leading, spacing: 6) {
                        FieldLabel(text: "Адрес сервера или IP")
                        FormTextField(
                            placeholder: "203.0.113.10 или server.example.com",
                            text: Binding(get: { model.settings.host }, set: { model.setHost($0) }),
                            monospaced: true,
                            disabled: model.connectionFieldsLocked
                        )
                    }
                    VStack(alignment: .leading, spacing: 6) {
                        FieldLabel(text: "Порт SSH")
                        FormTextField(
                            placeholder: "22",
                            text: Binding(get: { model.portText }, set: { model.setPortText($0) }),
                            monospaced: true,
                            disabled: model.connectionFieldsLocked,
                            error: portIsInvalid && !model.portText.isEmpty
                        )
                    }
                    .frame(width: 92)
                }

                VStack(alignment: .leading, spacing: 6) {
                    FieldLabel(text: "Логин")
                    FormTextField(
                        placeholder: "имя пользователя на сервере",
                        text: Binding(get: { model.settings.username }, set: { model.setUsername($0) }),
                        monospaced: true,
                        disabled: model.connectionFieldsLocked
                    )
                }

                VStack(alignment: .leading, spacing: 6) {
                    FieldLabel(text: "Приватный ключ", hint: "оставьте пустым для ssh-agent / ~/.ssh")
                    HStack(spacing: 8) {
                        FormTextField(
                            placeholder: "Авто: ssh-agent, ~/.ssh/id_rsa, ~/.ssh/id_ed25519…",
                            text: Binding(get: { model.settings.keyPath }, set: { model.setKeyPath($0) }),
                            monospaced: true,
                            disabled: model.connectionFieldsLocked
                        )
                        Button("Выбрать…") { chooseKey() }
                            .buttonStyle(SecondaryButtonStyle())
                            .disabled(model.connectionFieldsLocked)
                        if !model.settings.keyPath.isEmpty {
                            Button("Авто") { model.setKeyPath("") }
                                .buttonStyle(GhostButtonStyle())
                                .disabled(model.connectionFieldsLocked)
                        }
                    }
                }

                Text("Пароль не запрашивается и не хранится. Используется только вход по ключу.")
                    .font(.system(size: 10.8))
                    .foregroundStyle(p.textTertiary)
            }

            Divider().overlay(p.border)

            actionRow
        }
        .card(padding: 20)
    }

    @ViewBuilder
    private var actionRow: some View {
        switch model.state {
        case .disconnected:
            HStack(spacing: 9) {
                Button {
                    model.connect()
                } label: {
                    Label("Подключить", systemImage: "bolt.fill")
                }
                .buttonStyle(PrimaryButtonStyle())
                Button("Приложения") { model.page = .apps }
                    .buttonStyle(SecondaryButtonStyle())
                Button("Сайты") { model.page = .sites }
                    .buttonStyle(SecondaryButtonStyle())
                Spacer(minLength: 0)
            }
        case .offline:
            VStack(alignment: .leading, spacing: 10) {
                if let message = model.lastError {
                    Text(message)
                        .font(.system(size: 11.3))
                        .foregroundStyle(p.textSecondary)
                        .lineLimit(3)
                        .fixedSize(horizontal: false, vertical: true)
                }
                HStack(spacing: 9) {
                    Button {
                        model.retryNow()
                    } label: {
                        Label("Повторить", systemImage: "arrow.clockwise")
                    }
                    .buttonStyle(PrimaryButtonStyle())
                    Button {
                        model.disconnect()
                    } label: {
                        Label("Отключить", systemImage: "stop.fill")
                    }
                    .buttonStyle(OutlineButtonStyle(tint: p.danger))
                    Spacer(minLength: 0)
                    Text("Поля можно изменить перед повтором")
                        .font(.system(size: 10.3))
                        .foregroundStyle(p.textTertiary)
                }
            }
        case .connecting, .connected, .reconnecting:
            HStack(spacing: 9) {
                Button {
                    model.disconnect()
                } label: {
                    Label("Отключить", systemImage: "stop.fill")
                }
                .buttonStyle(OutlineButtonStyle(tint: p.danger))
                Spacer(minLength: 0)
                Text(model.state == .connected
                     ? L10n.t("Чтобы изменить сервер, сначала отключите тоннель.")
                     : L10n.t("Параметры станут доступны после остановки тоннеля."))
                    .font(.system(size: 10.3))
                    .foregroundStyle(p.textTertiary)
            }
        }
    }

    private func chooseKey() {
        let panel = NSOpenPanel()
        panel.title = L10n.t("Выберите приватный ключ SSH")
        panel.message = L10n.t("Ключ остаётся на этом Mac. Приложение только передаёт путь команде ssh.")
        panel.prompt = L10n.t("Выбрать")
        panel.canChooseFiles = true
        panel.canChooseDirectories = false
        panel.allowsMultipleSelection = false
        panel.showsHiddenFiles = true
        let sshDirectory = FileManager.default.homeDirectoryForCurrentUser.appendingPathComponent(".ssh", isDirectory: true)
        if FileManager.default.fileExists(atPath: sshDirectory.path) {
            panel.directoryURL = sshDirectory
        }
        if panel.runModal() == .OK, let url = panel.url {
            model.setKeyPath(url.path)
        }
    }
}

private struct KeyHelpCard: View {
    @EnvironmentObject private var model: AppModel
    @Environment(\.palette) private var p

    var body: some View {
        VStack(alignment: .leading, spacing: 15) {
            SectionLabel(text: "Доступ по ключу", icon: "key.horizontal.fill")
            Text("Как это работает")
                .font(.system(size: 15, weight: .semibold, design: .rounded))
                .foregroundStyle(p.textPrimary)

            step(number: "1", icon: "square.stack.3d.up.fill",
                 title: "Выберите приложения",
                 text: "Только их трафик будет идти через тоннель. Остальные приложения останутся напрямую.")
            step(number: "2", icon: "key.fill",
                 title: "SSH-ключ уже на Mac",
                 text: "Оставьте поле ключа пустым: сработают ssh-agent и ключи по умолчанию из ~/.ssh. Либо укажите файл вручную.")
            step(number: "3", icon: "bolt.fill",
                 title: "Подключитесь",
                 text: "Приложение поднимет ssh -D (SOCKS5), временно настроит системный прокси и будет следить за соединением.")

            Divider().overlay(p.border)

            InfoBanner(
                icon: "checkmark.shield.fill",
                text: "Новый ключ хоста принимается при первом подключении и сохраняется в ~/.ssh/known_hosts. Если ключ изменится, SSH остановится.",
                tone: .info
            )
            Button {
                model.showSSHGuide = true
            } label: {
                Label(L10n.s("Полная инструкция по настройке", "Full setup guide"), systemImage: "book.fill")
            }
            .buttonStyle(SecondaryButtonStyle())
        }
        .card(padding: 20)
    }

    private func step(number: String, icon: String, title: String, text: String) -> some View {
        HStack(alignment: .top, spacing: 11) {
            ZStack {
                Circle()
                    .fill(p.accent.opacity(0.11))
                    .frame(width: 27, height: 27)
                Text(number)
                    .font(.system(size: 11, weight: .bold, design: .rounded))
                    .foregroundStyle(p.accent)
            }
            VStack(alignment: .leading, spacing: 3) {
                HStack(spacing: 5) {
                    Image(systemName: icon)
                        .font(.system(size: 10.5, weight: .semibold))
                        .foregroundStyle(p.textSecondary)
                    Text(L10n.t(title))
                        .font(.system(size: 12.3, weight: .semibold))
                        .foregroundStyle(p.textPrimary)
                }
                Text(L10n.t(text))
                    .font(.system(size: 11.2))
                    .foregroundStyle(p.textSecondary)
                    .lineSpacing(2)
                    .fixedSize(horizontal: false, vertical: true)
            }
        }
    }
}
