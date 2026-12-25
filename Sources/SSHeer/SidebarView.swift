import SwiftUI
import TunnelCore

struct SidebarView: View {
    @EnvironmentObject private var model: AppModel
    @Environment(\.palette) private var p

    var body: some View {
        ZStack {
            p.sidebar.ignoresSafeArea()
            LinearGradient(
                colors: [p.accent.opacity(0.09), .clear],
                startPoint: .topLeading,
                endPoint: .center
            )
            .ignoresSafeArea()

            VStack(alignment: .leading, spacing: 0) {
                Color.clear.frame(height: 40)

                HStack(spacing: 11) {
                    LogoMark(size: 37)
                    VStack(alignment: .leading, spacing: 1) {
                        Text("SSHeer")
                            .font(.system(size: 17, weight: .bold, design: .rounded))
                            .foregroundStyle(p.textPrimary)
                        Text("защищённый маршрут")
                            .font(.system(size: 10.7, weight: .medium))
                            .foregroundStyle(p.textTertiary)
                    }
                    Spacer(minLength: 0)
                }
                .padding(.horizontal, 18)

                Spacer().frame(height: 25)

                VStack(spacing: 3) {
                    ForEach([AppPage.overview, .connection, .apps, .sites]) { page in
                        SidebarNavRow(page: page)
                    }
                }
                .padding(.horizontal, 12)

                Spacer(minLength: 14)

                SidebarStatusPanel()
                    .padding(.horizontal, 13)
                    .padding(.bottom, 13)

                VStack(spacing: 3) {
                    ForEach([AppPage.logs, .settings]) { page in
                        SidebarNavRow(page: page)
                    }
                }
                .padding(.horizontal, 12)
                .padding(.bottom, 12)
            }
        }
    }
}

private struct SidebarNavRow: View {
    @EnvironmentObject private var model: AppModel
    @Environment(\.palette) private var p
    let page: AppPage
    @State private var hovering = false

    private var isSelected: Bool { model.page == page }

    private var badge: String? {
        switch page {
        case .apps where model.selectedCount > 0:
            return "\(model.selectedCount)"
        case .sites where !model.rules.isEmpty:
            return "\(model.rules.count)"
        default:
            return nil
        }
    }

    var body: some View {
        Button {
            model.page = page
        } label: {
            HStack(spacing: 11) {
                Image(systemName: page.icon)
                    .font(.system(size: 12.5, weight: .semibold))
                    .symbolRenderingMode(.hierarchical)
                    .foregroundStyle(isSelected ? p.accent : p.textSecondary)
                    .frame(width: 18)
                Text(page.title)
                    .font(.system(size: 13.3, weight: isSelected ? .semibold : .medium))
                    .foregroundStyle(isSelected ? p.textPrimary : p.textSecondary)
                Spacer(minLength: 4)
                if let badge {
                    Text(badge)
                        .font(.system(size: 10.5, weight: .semibold, design: .rounded))
                        .foregroundStyle(isSelected ? p.accent : p.textTertiary)
                        .padding(.horizontal, 6)
                        .padding(.vertical, 2.5)
                        .background((isSelected ? p.accent.opacity(0.12) : p.field), in: Capsule())
                }
            }
            .padding(.horizontal, 11)
            .frame(height: 38)
            .background(
                RoundedRectangle(cornerRadius: 11, style: .continuous)
                    .fill(isSelected ? p.selectedRow : (hovering ? p.hover : Color.clear))
            )
            .overlay(alignment: .leading) {
                if isSelected {
                    Capsule()
                        .fill(p.accent)
                        .frame(width: 3, height: 17)
                        .offset(x: -1)
                }
            }
            .contentShape(RoundedRectangle(cornerRadius: 11, style: .continuous))
        }
        .buttonStyle(.plain)
        .onHover { hovering = $0 }
    }
}

private struct SidebarStatusPanel: View {
    @EnvironmentObject private var model: AppModel
    @Environment(\.palette) private var p

    private var tint: Color { model.state.tint(p) }

    var body: some View {
        VStack(alignment: .leading, spacing: 11) {
            HStack(spacing: 8) {
                StatusOrb(state: model.state, size: 26)
                VStack(alignment: .leading, spacing: 1) {
                    Text(model.state.title)
                        .font(.system(size: 12.5, weight: .semibold, design: .rounded))
                        .foregroundStyle(p.textPrimary)
                        .lineLimit(1)
                    Text(statusSubtitle)
                        .font(.system(size: 10.4))
                        .foregroundStyle(p.textSecondary)
                        .lineLimit(2)
                }
                Spacer(minLength: 0)
            }

            if model.state.isSessionActive, !model.settings.host.isEmpty {
                HStack(spacing: 6) {
                    Image(systemName: "server.rack")
                        .font(.system(size: 9.5, weight: .semibold))
                        .foregroundStyle(p.textTertiary)
                    Text("\(model.settings.username)@\(model.settings.host):\(model.settings.port)")
                        .font(.system(size: 10.6, weight: .medium, design: .monospaced))
                        .foregroundStyle(p.textSecondary)
                        .lineLimit(1)
                        .truncationMode(.middle)
                }
            }

            action
        }
        .padding(13)
        .background(
            RoundedRectangle(cornerRadius: 16, style: .continuous)
                .fill(p.card)
        )
        .overlay(
            RoundedRectangle(cornerRadius: 16, style: .continuous)
                .strokeBorder(model.state.isSessionActive ? tint.opacity(0.28) : p.border, lineWidth: 1)
        )
        .shadow(color: p.shadow, radius: 12, x: 0, y: 5)
    }

    private var statusSubtitle: String {
        switch model.state {
        case .disconnected: return L10n.t("готов к подключению")
        case .connecting: return L10n.t("проверяем SSH…")
        case .connected: return L10n.t("системный прокси активен")
        case .reconnecting: return L10n.t("ждём восстановления SSH")
        case .offline: return L10n.t("защита остаётся включённой")
        }
    }

    @ViewBuilder
    private var action: some View {
        switch model.state {
        case .disconnected:
            Button {
                model.connect()
            } label: {
                Label("Подключить", systemImage: "bolt.fill")
                    .frame(maxWidth: .infinity)
            }
            .buttonStyle(PrimaryButtonStyle())
        case .offline:
            VStack(spacing: 5) {
                Button {
                    model.retryNow()
                } label: {
                    Label("Повторить", systemImage: "arrow.clockwise")
                        .frame(maxWidth: .infinity)
                }
                .buttonStyle(PrimaryButtonStyle())
                Button("Отключить") { model.disconnect() }
                    .buttonStyle(.plain)
                    .font(.system(size: 11.2, weight: .semibold))
                    .foregroundStyle(p.danger)
                    .padding(.top, 1)
            }
        default:
            Button {
                model.disconnect()
            } label: {
                Label("Отключить", systemImage: "stop.fill")
                    .frame(maxWidth: .infinity)
            }
            .buttonStyle(OutlineButtonStyle(tint: p.danger))
        }
    }
}
