import SwiftUI
import AppKit
import TunnelCore

struct SettingsView: View {
    @EnvironmentObject private var model: AppModel
    @Environment(\.palette) private var p

    private var version: String {
        let short = Bundle.main.object(forInfoDictionaryKey: "CFBundleShortVersionString") as? String ?? "1.0"
        let build = Bundle.main.object(forInfoDictionaryKey: "CFBundleVersion") as? String ?? "1"
        return "\(short) (\(build))"
    }

    var body: some View {
        PageScroll {
            PageTitle(title: "Настройки", subtitle: "Оформление, поведение и состояние системного прокси")

            appearanceCard

            HStack(alignment: .top, spacing: 18) {
                behaviourCard
                systemProxyCard
                    .frame(width: 300)
            }

            HStack(alignment: .top, spacing: 18) {
                limitationsCard
                aboutCard
                    .frame(width: 300)
            }
        }
    }

    // MARK: - Appearance

    private var appearanceCard: some View {
        VStack(alignment: .leading, spacing: 13) {
            HStack {
                SectionLabel(text: "Оформление", icon: "paintbrush.fill")
                Spacer()
                Text("Тема применяется сразу")
                    .font(.system(size: 10.4))
                    .foregroundStyle(p.textTertiary)
            }
            HStack(spacing: 10) {
                ForEach(ThemePreference.allCases) { theme in
                    ThemeChoice(theme: theme,
                                selected: model.settings.theme == theme) {
                        model.setTheme(theme)
                    }
                }
            }

            Divider().overlay(p.border)

            HStack(alignment: .center, spacing: 14) {
                VStack(alignment: .leading, spacing: 3) {
                    Text(L10n.s("Язык интерфейса", "Interface language"))
                        .font(.system(size: 12.7, weight: .semibold))
                        .foregroundStyle(p.textPrimary)
                    Text(L10n.s("По умолчанию — язык системы macOS. Для неподдерживаемых языков используется английский.",
                                "Defaults to the macOS system language. Unsupported languages fall back to English."))
                        .font(.system(size: 11.2))
                        .foregroundStyle(p.textSecondary)
                        .fixedSize(horizontal: false, vertical: true)
                }
                Spacer(minLength: 10)
                HStack(spacing: 6) {
                    ForEach(LanguagePreference.allCases) { preference in
                        Button {
                            model.setLanguage(preference)
                        } label: {
                            Text(preference.title)
                                .font(.system(size: 11.2, weight: .semibold))
                                .foregroundStyle(model.settings.language == preference ? p.accent : p.textSecondary)
                                .padding(.horizontal, 10)
                                .padding(.vertical, 6)
                                .background(
                                    model.settings.language == preference ? p.accentSoft : p.field,
                                    in: RoundedRectangle(cornerRadius: 8, style: .continuous)
                                )
                                .overlay(
                                    RoundedRectangle(cornerRadius: 8, style: .continuous)
                                        .strokeBorder(model.settings.language == preference ? p.accent.opacity(0.38) : p.border, lineWidth: 1)
                                )
                        }
                        .buttonStyle(.plain)
                    }
                }
            }
        }
        .card(padding: 18)
    }

    // MARK: - Behaviour

    private var behaviourCard: some View {
        VStack(alignment: .leading, spacing: 14) {
            SectionLabel(text: "Поведение", icon: "switch.2")
            ToggleRow(
                icon: "arrow.triangle.2.circlepath",
                title: "Автопереподключение",
                subtitle: "Повторять SSH-соединение при обрыве. Пауза растёт от 1 до 30 секунд; системный прокси и защита от утечек всё это время остаются активными.",
                isOn: Binding(get: { model.settings.autoReconnect },
                              set: { model.setAutoReconnect($0) })
            )
            Divider().overlay(p.border)
            ToggleRow(
                icon: "desktopcomputer",
                title: "Показывать системные приложения",
                subtitle: "Добавлять в список программ из /System/Applications. Полезно для Safari и стандартных утилит macOS.",
                isOn: Binding(get: { model.settings.showSystemApps },
                              set: { model.setShowSystemApps($0) })
            )
            Divider().overlay(p.border)
            HStack(spacing: 10) {
                Image(systemName: "info.circle")
                    .foregroundStyle(p.textTertiary)
                Text(L10n.s("Параметры сервера, список приложений и сайтов сохраняются локально в \(model.dataDirectory.path).",
                            "Server settings, the app list and the site list are stored locally in \(model.dataDirectory.path)."))
                    .font(.system(size: 10.6))
                    .foregroundStyle(p.textTertiary)
                    .lineSpacing(2)
                    .fixedSize(horizontal: false, vertical: true)
            }
        }
        .card(padding: 20)
    }

    // MARK: - System proxy

    private var systemProxyCard: some View {
        VStack(alignment: .leading, spacing: 12) {
            SectionLabel(text: "Системный прокси", icon: "network")

            HStack(spacing: 8) {
                Dot(color: model.systemProxyActive ? p.success : p.textTertiary)
                Text(model.systemProxyActive ? L10n.t("Перенаправлен в приложение") : L10n.t("Не изменён"))
                    .font(.system(size: 13, weight: .semibold, design: .rounded))
                    .foregroundStyle(p.textPrimary)
                    .fixedSize(horizontal: false, vertical: true)
            }

            if model.systemProxyActive {
                VStack(alignment: .leading, spacing: 5) {
                    infoRow(L10n.t("Служба"), model.activeServiceName ?? "—")
                    infoRow("HTTP · HTTPS · SOCKS5", model.proxyPort.map { "127.0.0.1:\($0)" } ?? "—")
                }
            } else {
                Text("При подключении HTTP-, HTTPS- и SOCKS-прокси macOS временно указывают на локальный маршрутизатор. Прежние значения сохраняются в резервной копии и возвращаются после отключения.")
                    .font(.system(size: 11.2))
                    .foregroundStyle(p.textSecondary)
                    .lineSpacing(2.3)
                    .fixedSize(horizontal: false, vertical: true)
            }

            if model.hasPendingProxyBackup, model.state == .disconnected {
                InfoBanner(
                    icon: "exclamationmark.triangle.fill",
                    text: "Системный прокси всё ещё может указывать на SSHeer. Верните сохранённые настройки.",
                    tone: .warning
                )
                Button {
                    model.restoreSystemProxyFromSettings()
                } label: {
                    Label("Восстановить системный прокси", systemImage: "arrow.uturn.backward")
                }
                .buttonStyle(SecondaryButtonStyle())
            } else if model.state != .disconnected {
                Label("Настройки вернутся автоматически после отключения", systemImage: "checkmark.circle")
                    .font(.system(size: 10.5))
                    .foregroundStyle(p.textTertiary)
                    .fixedSize(horizontal: false, vertical: true)
            }
        }
        .card(padding: 18)
    }

    private func infoRow(_ label: String, _ value: String) -> some View {
        HStack(alignment: .firstTextBaseline, spacing: 6) {
            Text(L10n.t(label))
                .font(.system(size: 10.2))
                .foregroundStyle(p.textTertiary)
            Spacer(minLength: 4)
            Text(value)
                .font(.system(size: 10.3, weight: .medium, design: .monospaced))
                .foregroundStyle(p.textSecondary)
                .lineLimit(1)
                .truncationMode(.middle)
        }
    }

    // MARK: - Limitations

    private var limitationsCard: some View {
        VStack(alignment: .leading, spacing: 12) {
            SectionLabel(text: "Как это работает", icon: "scope")
            limitRow(icon: "checkmark.circle.fill", tint: p.success,
                     text: "Перенаправляет TCP-соединения выбранных приложений через SSH SOCKS5: HTTP, HTTPS CONNECT и SOCKS5.")
            limitRow(icon: "checkmark.circle.fill", tint: p.success,
                     text: "Решения принимаются по хосту запроса и владельцу соединения. Список сайтов, режим и выбор приложений меняются на лету.")
            limitRow(icon: "checkmark.circle.fill", tint: p.success,
                     text: "Для тоннельных запросов имя сайта разрешает SSH-сервер — локального DNS-запроса для них нет.")
            Divider().overlay(p.border)
            limitRow(icon: "exclamationmark.triangle.fill", tint: p.warning,
                     text: "Нужен системный прокси macOS. Приложения с собственным сетевым стеком, UDP и QUIC не перехватываются.")
            limitRow(icon: "exclamationmark.triangle.fill", tint: p.warning,
                     text: "Это не TUN/VPN уровня ядра: ICMP и трафик в обход системного прокси остаются вне тоннеля.")
            limitRow(icon: "key.fill", tint: p.accent,
                     text: "Пароль SSH не запрашивается. Ключи, ssh-agent и known_hosts остаются в ~/.ssh; приложение лишь вызывает системный /usr/bin/ssh.")
        }
        .card(padding: 20)
    }

    private func limitRow(icon: String, tint: Color, text: String) -> some View {
        HStack(alignment: .top, spacing: 9) {
            Image(systemName: icon)
                .font(.system(size: 11.5, weight: .semibold))
                .foregroundStyle(tint)
                .frame(width: 16)
                .padding(.top, 1)
            Text(L10n.t(text))
                .font(.system(size: 11.4))
                .foregroundStyle(p.textSecondary)
                .lineSpacing(2)
                .fixedSize(horizontal: false, vertical: true)
        }
    }

    // MARK: - About

    private var aboutCard: some View {
        VStack(alignment: .leading, spacing: 12) {
            HStack(spacing: 11) {
                LogoMark(size: 44)
                VStack(alignment: .leading, spacing: 2) {
                    Text("SSHeer")
                        .font(.system(size: 16, weight: .bold, design: .rounded))
                        .foregroundStyle(p.textPrimary)
                    Text(L10n.s("Версия \(version)", "Version \(version)"))
                        .font(.system(size: 10.5, design: .monospaced))
                        .foregroundStyle(p.textTertiary)
                }
            }
            Text("Нативный клиент SSH-тоннеля для macOS. Ваши ключи и сервер остаются под вашим контролем.")
                .font(.system(size: 11.4))
                .foregroundStyle(p.textSecondary)
                .lineSpacing(2)
                .fixedSize(horizontal: false, vertical: true)
            Button {
                NSWorkspace.shared.open(model.dataDirectory)
            } label: {
                Label("Открыть папку профиля", systemImage: "folder")
            }
            .buttonStyle(SecondaryButtonStyle())
            Text("Логи и настройки не покидают этот Mac.")
                .font(.system(size: 10.3))
                .foregroundStyle(p.textTertiary)
        }
        .card(padding: 18)
    }
}

private struct ThemeChoice: View {
    @Environment(\.palette) private var p
    let theme: ThemePreference
    let selected: Bool
    let action: () -> Void

    var body: some View {
        Button(action: action) {
            VStack(alignment: .leading, spacing: 9) {
                preview
                    .frame(height: 58)
                HStack(spacing: 7) {
                    Image(systemName: theme.icon)
                        .font(.system(size: 12, weight: .semibold))
                        .foregroundStyle(selected ? p.accent : p.textSecondary)
                        .frame(width: 17)
                    VStack(alignment: .leading, spacing: 1) {
                        Text(theme.title)
                            .font(.system(size: 12.2, weight: .semibold))
                            .foregroundStyle(p.textPrimary)
                        Text(theme.subtitle)
                            .font(.system(size: 10.1))
                            .foregroundStyle(p.textTertiary)
                    }
                    Spacer(minLength: 0)
                    Image(systemName: selected ? "checkmark.circle.fill" : "circle")
                        .font(.system(size: 14, weight: .semibold))
                        .foregroundStyle(selected ? p.accent : p.borderStrong)
                }
            }
            .padding(10)
            .frame(maxWidth: .infinity, alignment: .leading)
            .background(
                RoundedRectangle(cornerRadius: 13, style: .continuous)
                    .fill(selected ? p.accentSoft.opacity(0.72) : p.field)
            )
            .overlay(
                RoundedRectangle(cornerRadius: 13, style: .continuous)
                    .strokeBorder(selected ? p.accent.opacity(0.55) : p.border, lineWidth: selected ? 1.5 : 1)
            )
            .contentShape(RoundedRectangle(cornerRadius: 13, style: .continuous))
        }
        .buttonStyle(.plain)
    }

    @ViewBuilder
    private var preview: some View {
        switch theme {
        case .system:
            HStack(spacing: 0) {
                swatch(Palette.forScheme(.light))
                swatch(Palette.forScheme(.dark))
            }
            .clipShape(RoundedRectangle(cornerRadius: 8, style: .continuous))
        case .light:
            swatch(Palette.forScheme(.light))
        case .dark:
            swatch(Palette.forScheme(.dark))
        }
    }

    private func swatch(_ palette: Palette) -> some View {
        ZStack {
            palette.background
            HStack(spacing: 4) {
                RoundedRectangle(cornerRadius: 3).fill(palette.sidebar).frame(width: 20)
                VStack(alignment: .leading, spacing: 3) {
                    RoundedRectangle(cornerRadius: 2).fill(palette.accent.opacity(0.7)).frame(width: 25, height: 4)
                    RoundedRectangle(cornerRadius: 2).fill(palette.textTertiary.opacity(0.4)).frame(width: 38, height: 3)
                    RoundedRectangle(cornerRadius: 2).fill(palette.textTertiary.opacity(0.25)).frame(width: 30, height: 3)
                }
                Spacer(minLength: 0)
                Circle().fill(palette.success.opacity(0.85)).frame(width: 7, height: 7)
                    .padding(.trailing, 5)
            }
            .padding(5)
        }
        .clipShape(RoundedRectangle(cornerRadius: 8, style: .continuous))
        .overlay(RoundedRectangle(cornerRadius: 8, style: .continuous).strokeBorder(Color.black.opacity(0.09), lineWidth: 1))
    }
}
