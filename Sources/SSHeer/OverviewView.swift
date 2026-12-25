import SwiftUI
import TunnelCore

struct OverviewView: View {
    @EnvironmentObject private var model: AppModel

    /// Both panels of the first row receive this minimum height, so their
    /// visible surfaces always line up.
    private var topPanelHeight: CGFloat {
        if case .offline = model.state { return 380 }
        return 272
    }

    var body: some View {
        PageScroll {
            HStack(alignment: .top, spacing: 12) {
                PageTitle(title: "Обзор", subtitle: "Личный SSH-шлюз для трафика выбранных приложений")
                Spacer(minLength: 12)
                StatusPill(state: model.state)
                    .padding(.top, 6)
            }

            HStack(alignment: .top, spacing: 18) {
                ConnectionHeroView(minHeight: topPanelHeight)
                AppRoutingSummaryCard(minHeight: topPanelHeight)
                    .frame(width: 300)
            }

            KillSwitchStrip()

            StatsRow()

            HStack(alignment: .top, spacing: 18) {
                RecentActivityCard()
                SystemProxyStatusCard()
                    .frame(width: 300)
            }
        }
    }
}

// MARK: - Hero

private struct ConnectionHeroView: View {
    @EnvironmentObject private var model: AppModel
    @Environment(\.palette) private var p
    let minHeight: CGFloat

    private var tint: Color { model.state.tint(p) }
    private var hasEndpoint: Bool {
        !model.settings.host.trimmingCharacters(in: .whitespaces).isEmpty
            && !model.settings.username.trimmingCharacters(in: .whitespaces).isEmpty
    }
    private var endpointText: String {
        guard hasEndpoint else { return "Сервер не настроен" }
        return "\(model.settings.username)@\(model.settings.host):\(model.settings.port)"
    }
    private var localProxyText: String {
        if let port = model.proxyPort {
            return "127.0.0.1:\(port)"
        }
        return L10n.t("Не запущен")
    }

    var body: some View {
        VStack(alignment: .leading, spacing: 16) {
            HStack(alignment: .center, spacing: 6) {
                StatusOrb(state: model.state, size: 50)
                VStack(alignment: .leading, spacing: 4) {
                    Text(model.state.title)
                        .font(.system(size: 23, weight: .bold, design: .rounded))
                        .foregroundStyle(p.textPrimary)
                    Text(model.state.subtitle)
                        .font(.system(size: 12.3))
                        .foregroundStyle(p.textSecondary)
                        .fixedSize(horizontal: false, vertical: true)
                }
                Spacer(minLength: 0)
                if case .connected = model.state, let date = model.lastConnectedAt {
                    Text(L10n.s("с \(date.formatted(date: .omitted, time: .shortened))",
                                "since \(date.formatted(date: .omitted, time: .shortened))"))
                        .font(.system(size: 10.5, weight: .medium, design: .monospaced))
                        .foregroundStyle(p.textTertiary)
                        .padding(.top, 2)
                }
            }

            if case .offline(let message) = model.state {
                HStack(alignment: .top, spacing: 10) {
                    Image(systemName: "exclamationmark.triangle.fill")
                        .font(.system(size: 13, weight: .bold))
                        .foregroundStyle(p.danger)
                    VStack(alignment: .leading, spacing: 3) {
                        Text("SSH-соединение не установлено")
                            .font(.system(size: 12.3, weight: .semibold))
                            .foregroundStyle(p.textPrimary)
                        Text(message)
                            .font(.system(size: 11.7))
                            .foregroundStyle(p.textSecondary)
                            .lineSpacing(2)
                            .fixedSize(horizontal: false, vertical: true)
                        Text(model.settings.killSwitch
                             ? L10n.t("Защита от утечек активна: трафик, который должен идти через тоннель, заблокирован.")
                             : L10n.t("Защита от утечек выключена: трафик идёт напрямую."))
                            .font(.system(size: 10.8, weight: .medium))
                            .foregroundStyle(p.textTertiary)
                            .fixedSize(horizontal: false, vertical: true)
                            .padding(.top, 2)
                    }
                }
                .padding(11)
                .frame(maxWidth: .infinity, alignment: .leading)
                .background(p.danger.opacity(0.08), in: RoundedRectangle(cornerRadius: 11, style: .continuous))
                .overlay(RoundedRectangle(cornerRadius: 11, style: .continuous).strokeBorder(p.danger.opacity(0.18), lineWidth: 1))
            }

            HStack(spacing: 9) {
                heroInfo(icon: "server.rack", label: "SSH-СЕРВЕР", value: endpointText)
                heroInfo(icon: "point.3.connected.trianglepath.dotted", label: "ЛОКАЛЬНЫЙ SOCKS5", value: localProxyText)
            }

            heroActions
        }
        .padding(21)
        .frame(maxWidth: .infinity, minHeight: minHeight, alignment: .top)
        .background {
            ZStack {
                RoundedRectangle(cornerRadius: 19, style: .continuous).fill(p.card)
                RoundedRectangle(cornerRadius: 19, style: .continuous)
                    .fill(LinearGradient(colors: [tint.opacity(0.17), tint.opacity(0.03), .clear],
                                         startPoint: .topTrailing, endPoint: .center))
            }
            .clipShape(RoundedRectangle(cornerRadius: 19, style: .continuous))
        }
        .overlay(
            RoundedRectangle(cornerRadius: 19, style: .continuous)
                .strokeBorder(tint.opacity(model.state.isSessionActive ? 0.3 : 0.11), lineWidth: 1)
        )
        .shadow(color: p.shadow, radius: 18, x: 0, y: 8)
    }

    private func heroInfo(icon: String, label: String, value: String) -> some View {
        HStack(spacing: 9) {
            Image(systemName: icon)
                .font(.system(size: 11.5, weight: .semibold))
                .foregroundStyle(tint)
                .frame(width: 25, height: 25)
                .background(tint.opacity(0.11), in: RoundedRectangle(cornerRadius: 7, style: .continuous))
            VStack(alignment: .leading, spacing: 2) {
                Text(L10n.t(label))
                    .font(.system(size: 8.8, weight: .bold))
                    .tracking(0.8)
                    .foregroundStyle(p.textTertiary)
                Text(value)
                    .font(.system(size: 10.8, weight: .medium, design: .monospaced))
                    .foregroundStyle(p.textPrimary)
                    .lineLimit(1)
                    .truncationMode(.middle)
            }
            Spacer(minLength: 0)
        }
        .padding(.horizontal, 9)
        .padding(.vertical, 8)
        .frame(maxWidth: .infinity, alignment: .leading)
        .background(p.field.opacity(0.72), in: RoundedRectangle(cornerRadius: 10, style: .continuous))
        .overlay(RoundedRectangle(cornerRadius: 10, style: .continuous).strokeBorder(p.border.opacity(0.8), lineWidth: 1))
    }

    @ViewBuilder
    private var heroActions: some View {
        HStack(spacing: 9) {
            switch model.state {
            case .disconnected:
                if hasEndpoint {
                    Button {
                        model.connect()
                    } label: {
                        Label("Подключить", systemImage: "bolt.fill")
                    }
                    .buttonStyle(PrimaryButtonStyle())
                    Button("Изменить") { model.page = .connection }
                        .buttonStyle(SecondaryButtonStyle())
                    Spacer(minLength: 0)
                    if !model.settings.autoReconnect {
                        Label("Автоподключение выкл.", systemImage: "wifi.slash")
                            .font(.system(size: 10.2))
                            .foregroundStyle(p.textTertiary)
                    }
                } else {
                    Button {
                        model.page = .connection
                    } label: {
                        Label("Настроить подключение", systemImage: "arrow.right")
                    }
                    .buttonStyle(PrimaryButtonStyle())
                    Text("Укажите IP и логин — ключ уже на этом Mac")
                        .font(.system(size: 11))
                        .foregroundStyle(p.textTertiary)
                    Spacer(minLength: 0)
                }
            case .connecting, .reconnecting:
                ProgressView()
                    .controlSize(.small)
                    .tint(p.accent)
                Text("Устанавливаем SSH-соединение…")
                    .font(.system(size: 11.7, weight: .medium))
                    .foregroundStyle(p.textSecondary)
                Spacer(minLength: 0)
                Button {
                    model.disconnect()
                } label: {
                    Label("Отключить", systemImage: "stop.fill")
                }
                .buttonStyle(OutlineButtonStyle(tint: p.danger))
            case .connected:
                Button {
                    model.disconnect()
                } label: {
                    Label("Отключить", systemImage: "stop.fill")
                }
                .buttonStyle(OutlineButtonStyle(tint: p.danger))
                Label("Трафик выбранных приложений идёт через SSH", systemImage: "lock.shield.fill")
                    .font(.system(size: 10.8, weight: .medium))
                    .foregroundStyle(p.textSecondary)
                    .lineLimit(2)
                Spacer(minLength: 0)
            case .offline:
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
            }
        }
    }
}

// MARK: - Per-app routing summary

private struct AppRoutingSummaryCard: View {
    @EnvironmentObject private var model: AppModel
    @Environment(\.palette) private var p
    let minHeight: CGFloat

    var body: some View {
        VStack(alignment: .leading, spacing: 11) {
            SectionLabel(text: "Режимы приложений", icon: "square.stack.3d.up.fill")
            Text("У каждого приложения свой маршрут")
                .font(.system(size: 14.3, weight: .semibold, design: .rounded))
                .foregroundStyle(p.textPrimary)
                .fixedSize(horizontal: false, vertical: true)

            HStack(spacing: 8) {
                ModeCountTile(icon: "arrow.up.right.circle.fill",
                              title: "Весь трафик", count: model.appsInAllTrafficModeCount,
                              tint: p.accent)
                ModeCountTile(icon: "list.bullet.rectangle",
                              title: "Только сайты", count: model.appsInSitesModeCount,
                              tint: p.accentSecond)
            }

            Text(model.appsInSitesModeCount > 0
                 ? L10n.s("Список сайтов применяется к приложениям в режиме «Только сайты». Остальные идут по своему режиму.",
                          "The site list applies to apps in “Listed sites” mode. Other apps follow their own mode.")
                 : L10n.s("Список сайтов пока не используется: ни одному приложению не выбран режим «Только сайты».",
                          "The site list is not in use yet: no application is set to “Listed sites” mode."))
                .font(.system(size: 10.4))
                .foregroundStyle(p.textSecondary)
                .lineSpacing(1.8)
                .fixedSize(horizontal: false, vertical: true)

            Button {
                model.page = .apps
            } label: {
                Label("Настроить приложения", systemImage: "slider.horizontal.3")
            }
            .buttonStyle(GhostButtonStyle())
        }
        .padding(18)
        .frame(maxWidth: .infinity, minHeight: minHeight, alignment: .top)
        .background(p.card, in: RoundedRectangle(cornerRadius: 18, style: .continuous))
        .overlay(RoundedRectangle(cornerRadius: 18, style: .continuous).strokeBorder(p.border, lineWidth: 1))
        .shadow(color: p.shadow, radius: 16, x: 0, y: 8)
    }
}

private struct ModeCountTile: View {
    @Environment(\.palette) private var p
    let icon: String
    let title: String
    let count: Int
    let tint: Color

    var body: some View {
        VStack(alignment: .leading, spacing: 5) {
            HStack(spacing: 5) {
                Image(systemName: icon)
                    .font(.system(size: 10.5, weight: .semibold))
                    .foregroundStyle(tint)
                Text(L10n.t(title))
                    .font(.system(size: 10.5, weight: .semibold))
                    .foregroundStyle(p.textSecondary)
                    .lineLimit(1)
                    .minimumScaleFactor(0.85)
            }
            Text("\(count)")
                .font(.system(size: 24, weight: .bold, design: .rounded))
                .foregroundStyle(p.textPrimary)
                .monospacedDigit()
        }
        .padding(.horizontal, 10)
        .padding(.vertical, 9)
        .frame(maxWidth: .infinity, alignment: .leading)
        .background(tint.opacity(0.07), in: RoundedRectangle(cornerRadius: 10, style: .continuous))
        .overlay(RoundedRectangle(cornerRadius: 10, style: .continuous).strokeBorder(tint.opacity(0.16), lineWidth: 1))
    }
}

// MARK: - Kill switch

private struct KillSwitchStrip: View {
    @EnvironmentObject private var model: AppModel
    @Environment(\.palette) private var p

    private var tint: Color { model.settings.killSwitch ? p.success : p.textTertiary }

    var body: some View {
        HStack(spacing: 12) {
            Image(systemName: "lock.shield.fill")
                .font(.system(size: 15, weight: .semibold))
                .foregroundStyle(tint)
                .frame(width: 34, height: 34)
                .background(tint.opacity(0.11), in: RoundedRectangle(cornerRadius: 10, style: .continuous))

            VStack(alignment: .leading, spacing: 2) {
                Text("Защита от утечек")
                    .font(.system(size: 13, weight: .semibold))
                    .foregroundStyle(p.textPrimary)
                Text(L10n.s("Если SSH-тоннель недоступен, блокируется только тот трафик, который должен был идти через него: весь трафик приложений в режиме «Весь трафик» и только сайты из списка для остальных.",
                            "If the SSH tunnel is down, only traffic that was supposed to use it is blocked: everything for apps in “All traffic” mode, and only listed sites for the others."))
                    .font(.system(size: 11.2))
                    .foregroundStyle(p.textSecondary)
                    .fixedSize(horizontal: false, vertical: true)
            }

            Spacer(minLength: 10)

            Text(model.settings.killSwitch ? L10n.s("Включена", "On") : L10n.s("Выключена", "Off"))
                .font(.system(size: 11.2, weight: .semibold, design: .rounded))
                .foregroundStyle(tint)
                .lineLimit(1)

            ToggleSwitch(isOn: Binding(get: { model.settings.killSwitch },
                                       set: { model.setKillSwitch($0) }),
                         tint: p.success)
                .accessibilityLabel(L10n.s("Защита от утечек", "Leak protection"))
        }
        .padding(.horizontal, 16)
        .padding(.vertical, 11)
        .background(p.card, in: RoundedRectangle(cornerRadius: 15, style: .continuous))
        .overlay(
            RoundedRectangle(cornerRadius: 15, style: .continuous)
                .strokeBorder(model.settings.killSwitch ? p.success.opacity(0.25) : p.border, lineWidth: 1)
        )
        .shadow(color: p.shadow, radius: 12, x: 0, y: 5)
    }
}

// MARK: - Stats

private struct StatsRow: View {
    @EnvironmentObject private var model: AppModel

    var body: some View {
        let items: [StatItem] = [
            StatItem(icon: "square.stack.3d.up.fill",
                     title: L10n.s("Приложений", "Applications"), value: "\(model.selectedCount)",
                     detail: L10n.s("выбрано для тоннеля", "selected for tunnel"), tintKey: .accent),
            StatItem(icon: "globe",
                     title: L10n.s("Правил сайтов", "Site rules"), value: "\(model.rules.count)",
                     detail: L10n.s("в списке сайтов", "in the site list"), tintKey: .cyan),
            StatItem(icon: "arrow.down.left",
                     title: L10n.s("Входящий", "Inbound"), value: L10n.bytes(model.stats.bytesIn),
                     detail: L10n.s("через тоннель", "via tunnel"), tintKey: .cyan),
            StatItem(icon: "arrow.up.right",
                     title: L10n.s("Исходящий", "Outbound"), value: L10n.bytes(model.stats.bytesOut),
                     detail: L10n.s("через тоннель", "via tunnel"), tintKey: .success),
            StatItem(icon: "hand.raised.fill",
                     title: L10n.s("Заблокировано", "Blocked"), value: "\(model.stats.blocked)",
                     detail: L10n.s("защитой от утечек", "by leak protection"), tintKey: .warning)
        ]
        HStack(spacing: 12) {
            ForEach(items) { item in
                StatTile(item: item)
            }
        }
    }
}

private struct StatItem: Identifiable {
    enum TintKey { case accent, cyan, success, warning }
    let id = UUID()
    let icon: String
    let title: String
    let value: String
    let detail: String
    let tintKey: TintKey
}

private struct StatTile: View {
    @Environment(\.palette) private var p
    let item: StatItem

    private var tint: Color {
        switch item.tintKey {
        case .accent: return p.accent
        case .cyan: return p.accentSecond
        case .success: return p.success
        case .warning: return p.warning
        }
    }

    var body: some View {
        VStack(alignment: .leading, spacing: 6) {
            HStack {
                Image(systemName: item.icon)
                    .font(.system(size: 11.5, weight: .semibold))
                    .foregroundStyle(tint)
                    .frame(width: 26, height: 26)
                    .background(tint.opacity(0.11), in: RoundedRectangle(cornerRadius: 8, style: .continuous))
                Spacer(minLength: 0)
            }
            Text(item.value)
                .font(.system(size: 26, weight: .bold, design: .rounded))
                .foregroundStyle(p.textPrimary)
                .monospacedDigit()
                .padding(.top, 2)
            Text(item.title)
                .font(.system(size: 12, weight: .semibold))
                .foregroundStyle(p.textPrimary)
            Text(item.detail)
                .font(.system(size: 10.4))
                .foregroundStyle(p.textTertiary)
                .lineLimit(1)
        }
        .frame(maxWidth: .infinity, alignment: .leading)
        .card(padding: 14)
    }
}

// MARK: - Recent activity

private struct RecentActivityCard: View {
    @EnvironmentObject private var model: AppModel
    @Environment(\.palette) private var p

    var body: some View {
        VStack(alignment: .leading, spacing: 12) {
            HStack {
                SectionLabel(text: "Последние запросы", icon: "waveform.path.ecg")
                Spacer()
                if !model.activities.isEmpty {
                    Button("Журнал") { model.page = .logs }
                        .buttonStyle(GhostButtonStyle())
                }
            }
            if model.activities.isEmpty {
                EmptyState(icon: "antenna.radiowaves.left.and.right",
                           title: "Пока тихо",
                           message: "Подключитесь и откройте сайт в выбранном приложении — здесь появятся решения маршрутизатора.")
            } else {
                VStack(spacing: 1) {
                    ForEach(Array(model.activities.prefix(5))) { item in
                        ActivityRow(item: item)
                    }
                }
            }
        }
        .card(padding: 18)
    }
}

struct ActivityRow: View {
    @Environment(\.palette) private var p
    let item: ActivityItem

    private var tint: Color {
        guard let action = item.action else { return p.danger }
        switch action {
        case .tunnel: return p.success
        case .direct: return p.textSecondary
        case .blocked: return p.warning
        }
    }

    private var icon: String {
        guard let action = item.action else { return "exclamationmark" }
        switch action {
        case .tunnel: return "arrow.up.right"
        case .direct: return "arrow.right"
        case .blocked: return "hand.raised.fill"
        }
    }

    var body: some View {
        HStack(spacing: 10) {
            Image(systemName: icon)
                .font(.system(size: 10.5, weight: .bold))
                .foregroundStyle(tint)
                .frame(width: 25, height: 25)
                .background(tint.opacity(0.11), in: RoundedRectangle(cornerRadius: 7, style: .continuous))

            VStack(alignment: .leading, spacing: 2) {
                Text("\(item.host):\(item.port)")
                    .font(.system(size: 11.8, weight: .semibold, design: .monospaced))
                    .foregroundStyle(p.textPrimary)
                    .lineLimit(1)
                    .truncationMode(.middle)
                Text("\(item.appName ?? "—") · \(item.transport.title) · \(item.detail)")
                    .font(.system(size: 10.3))
                    .foregroundStyle(p.textSecondary)
                    .lineLimit(1)
                    .truncationMode(.tail)
            }
            Spacer(minLength: 6)
            VStack(alignment: .trailing, spacing: 2) {
                Text(item.headline)
                    .font(.system(size: 10.7, weight: .semibold))
                    .foregroundStyle(tint)
                    .lineLimit(1)
                Text(item.date.formatted(date: .omitted, time: .standard))
                    .font(.system(size: 9.6, design: .monospaced))
                    .foregroundStyle(p.textTertiary)
            }
            .frame(minWidth: 82, alignment: .trailing)
        }
        .padding(.vertical, 7)
        .padding(.horizontal, 2)
    }
}

// MARK: - System proxy status

private struct SystemProxyStatusCard: View {
    @EnvironmentObject private var model: AppModel
    @Environment(\.palette) private var p

    var body: some View {
        VStack(alignment: .leading, spacing: 12) {
            SectionLabel(text: "Системный прокси", icon: "network")

            HStack(spacing: 8) {
                Dot(color: model.systemProxyActive ? p.success : p.textTertiary)
                Text(model.systemProxyActive ? L10n.t("Активен") : L10n.t("Не изменён"))
                    .font(.system(size: 13, weight: .semibold, design: .rounded))
                    .foregroundStyle(p.textPrimary)
                Spacer(minLength: 0)
            }

            if model.systemProxyActive {
                VStack(alignment: .leading, spacing: 5) {
                    infoLine(label: L10n.t("Служба"), value: model.activeServiceName ?? "—")
                    infoLine(label: "HTTP / HTTPS / SOCKS5", value: model.proxyPort.map { "127.0.0.1:\($0)" } ?? "—")
                    infoLine(label: L10n.s("Запросов через тоннель", "Tunnel requests"),
                             value: "\(model.stats.tunnel)")
                }
            }

            Text(model.systemProxyActive
                 ? L10n.t("Выбранные приложения идут через тоннель. Остальные приложения получают прямой маршрут. При отключении прежние настройки вернутся.")
                 : L10n.t("При подключении HTTP, HTTPS и SOCKS-прокси macOS временно указывают на локальный маршрутизатор. Прежние настройки сохраняются и возвращаются после отключения."))
                .font(.system(size: 11))
                .foregroundStyle(p.textSecondary)
                .lineSpacing(2.3)
                .fixedSize(horizontal: false, vertical: true)

            if model.unattributedCount > 0 {
                HStack(alignment: .top, spacing: 7) {
                    Image(systemName: "questionmark.circle.fill")
                        .foregroundStyle(p.warning)
                    Text(L10n.s("\(model.unattributedCount) соединений не удалось связать с приложением — они идут напрямую. Перезапустите выбранное приложение после подключения.",
                                "\(model.unattributedCount) connections could not be associated with an application — they go direct. Restart the selected application after connecting."))
                        .font(.system(size: 10.2))
                        .foregroundStyle(p.textSecondary)
                        .lineSpacing(1.6)
                        .fixedSize(horizontal: false, vertical: true)
                }
                .padding(9)
                .background(p.warning.opacity(0.08), in: RoundedRectangle(cornerRadius: 9, style: .continuous))
            }

            HStack(spacing: 6) {
                Image(systemName: "info.circle")
                Text("Учитывается трафик, который использует системный прокси macOS. UDP и QUIC не перехватываются.")
            }
            .font(.system(size: 10.2))
            .foregroundStyle(p.textTertiary)
            .fixedSize(horizontal: false, vertical: true)
        }
        .card(padding: 18)
    }

    private func infoLine(label: String, value: String) -> some View {
        HStack(alignment: .firstTextBaseline, spacing: 8) {
            Text(label)
                .font(.system(size: 10.3))
                .foregroundStyle(p.textTertiary)
            Spacer(minLength: 5)
            Text(value)
                .font(.system(size: 10.4, weight: .medium, design: .monospaced))
                .foregroundStyle(p.textSecondary)
                .lineLimit(1)
                .truncationMode(.middle)
        }
    }
}
