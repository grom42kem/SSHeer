import SwiftUI
import AppKit
import TunnelCore

struct AppsView: View {
    @EnvironmentObject private var model: AppModel
    @Environment(\.palette) private var p
    @State private var query = ""

    private var filteredApps: [InstalledApp] {
        let all = model.availableApps
        let needle = query.trimmingCharacters(in: .whitespacesAndNewlines)
        let matched = needle.isEmpty ? all : all.filter {
            $0.name.localizedCaseInsensitiveContains(needle)
                || $0.bundleID.localizedCaseInsensitiveContains(needle)
                || $0.path.localizedCaseInsensitiveContains(needle)
        }
        return matched.sorted { lhs, rhs in
            let lhsSelected = model.isSelected(lhs)
            let rhsSelected = model.isSelected(rhs)
            if lhsSelected != rhsSelected { return lhsSelected }
            return lhs.name.localizedStandardCompare(rhs.name) == .orderedAscending
        }
    }

    var body: some View {
        PageScroll {
            HStack(alignment: .top) {
                PageTitle(title: "Приложения",
                          subtitle: "Выберите программы, трафик которых должен идти через SSH-тоннель")
                Spacer(minLength: 12)
                PillBadge(text: L10n.s("Выбрано \(model.selectedCount)", "Selected \(model.selectedCount)"),
                          icon: "checkmark", color: p.accent)
                    .padding(.top, 7)
            }

            InfoBanner(
                icon: "info.circle.fill",
                text: L10n.s("Приложение использует системный HTTP/HTTPS/SOCKS-прокси macOS. Для каждого выбранного приложения выберите режим: весь трафик или только сайты из списка. Невыбранные приложения идут напрямую. Программы, игнорирующие системный прокси (а также UDP/QUIC), не перенаправляются; уже открытое приложение может потребовать перезапуска после подключения.",
                             "Applications use the macOS system HTTP/HTTPS/SOCKS proxy. For each selected application, choose a mode: all traffic or listed sites only. Unselected applications go direct. Programs that ignore the system proxy (as well as UDP/QUIC) cannot be redirected; an app that was already open may need a restart after connecting."),
                tone: .info
            )

            HStack(spacing: 10) {
                SearchField(placeholder: "Поиск по названию или bundle ID", text: $query)
                    .frame(width: 300)
                Spacer(minLength: 6)
                if !query.isEmpty {
                    Text(L10n.s("Найдено: \(filteredApps.count)", "Found: \(filteredApps.count)"))
                        .font(.system(size: 11))
                        .foregroundStyle(p.textSecondary)
                }
                Button {
                    model.refreshInstalledApps()
                } label: {
                    Label("Обновить", systemImage: "arrow.clockwise")
                }
                .buttonStyle(SecondaryButtonStyle())
                .help("Обновить список приложений")
            }

            if model.selectedCount == 0 {
                InfoBanner(
                    icon: "cursorarrow.click.2",
                    text: "Пока ничего не выбрано. Включите переключатель напротив нужного приложения. Тоннель применяется только к отмеченным программам.",
                    tone: .warning
                )
            }

            if filteredApps.isEmpty {
                EmptyState(icon: "magnifyingglass",
                           title: query.isEmpty ? "Приложения не найдены" : "Ничего не найдено",
                           message: query.isEmpty
                                ? "Нажмите кнопку обновления или включите показ системных приложений в настройках."
                                : "Попробуйте другое название или очистите поиск.")
                .card(padding: 12)
            } else {
                LazyVStack(spacing: 6) {
                    ForEach(filteredApps) { app in
                        AppRow(app: app)
                    }
                }
            }

            Text(L10n.s("Список сканируется из /Applications и ~/Applications\(model.settings.showSystemApps ? ", а также /System/Applications" : ""). Приложение определяется по владельцу TCP-соединения; для служебных процессов учитывается ответственный процесс.",
                        "The list is scanned from /Applications and ~/Applications\(model.settings.showSystemApps ? ", and /System/Applications" : ""). An application is identified by the owner of the TCP connection; helper processes use their responsible process."))
                .font(.system(size: 10.4))
                .foregroundStyle(p.textTertiary)
                .lineSpacing(2)
                .fixedSize(horizontal: false, vertical: true)
        }
    }
}

private struct AppRow: View {
    @EnvironmentObject private var model: AppModel
    @Environment(\.palette) private var p
    let app: InstalledApp
    @State private var hovering = false

    private var selected: Bool { model.isSelected(app) }
    private var selectedModel: SelectedApp? { model.selectedApp(for: app) }

    var body: some View {
        VStack(alignment: .leading, spacing: selected ? 8 : 0) {
            HStack(spacing: 12) {
                AppIconView(path: app.path, size: 34)
                VStack(alignment: .leading, spacing: 3) {
                    HStack(spacing: 7) {
                        Text(app.name)
                            .font(.system(size: 13.2, weight: .semibold))
                            .foregroundStyle(p.textPrimary)
                            .lineLimit(1)
                        if selected {
                            TagLabel(text: L10n.s("ЧЕРЕЗ ТОННЕЛЬ", "TUNNELED"), tint: p.accent)
                        }
                    }
                    Text(app.bundleID.isEmpty ? app.path : app.bundleID)
                        .font(.system(size: 10.1, design: .monospaced))
                        .foregroundStyle(p.textTertiary)
                        .lineLimit(1)
                        .truncationMode(.middle)
                }
                Spacer(minLength: 10)
                ToggleSwitch(isOn: Binding(get: { selected }, set: { _ in model.toggleApp(app) }),
                             tint: p.accent)
                    .accessibilityLabel(L10n.s("Направлять \(app.name) через тоннель",
                                               "Route \(app.name) through the tunnel"))
            }

            if let selectedModel {
                HStack(spacing: 7) {
                    Text(L10n.s("Маршрут:", "Route:"))
                        .font(.system(size: 10.4, weight: .semibold))
                        .foregroundStyle(p.textTertiary)
                        .fixedSize(horizontal: true, vertical: false)
                        .frame(width: 58, alignment: .leading)
                    AppModeButton(title: L10n.s("Весь трафик", "All traffic"),
                                  icon: "arrow.up.right.circle.fill",
                                  selected: selectedModel.routingMode == .all,
                                  tint: p.accent) {
                        model.setAppMode(path: app.path, mode: .all)
                    }
                    AppModeButton(title: L10n.s("Только сайты", "Listed sites"),
                                  icon: "list.bullet.rectangle",
                                  selected: selectedModel.routingMode == .sites,
                                  tint: p.accentSecond) {
                        model.setAppMode(path: app.path, mode: .sites)
                    }
                    Spacer(minLength: 0)
                }
                .padding(.leading, 46)
                .accessibilityElement(children: .contain)
            }
        }
        .padding(.horizontal, 12)
        .padding(.vertical, selected ? 9 : 8)
        .background(
            RoundedRectangle(cornerRadius: 13, style: .continuous)
                .fill(selected ? p.selectedRow.opacity(0.72) : (hovering ? p.hover.opacity(0.7) : p.card.opacity(0.8)))
        )
        .overlay(
            RoundedRectangle(cornerRadius: 13, style: .continuous)
                .strokeBorder(selected ? p.accent.opacity(0.3) : p.border, lineWidth: 1)
        )
        .contentShape(RoundedRectangle(cornerRadius: 13, style: .continuous))
        .onHover { hovering = $0 }
    }
}

private struct AppModeButton: View {
    @Environment(\.palette) private var p
    let title: String
    let icon: String
    let selected: Bool
    let tint: Color
    let action: () -> Void

    var body: some View {
        Button(action: action) {
            HStack(spacing: 5) {
                Image(systemName: selected ? "checkmark.circle.fill" : icon)
                    .font(.system(size: 10.5, weight: .semibold))
                Text(title)
                    .font(.system(size: 10.8, weight: .semibold))
            }
            .foregroundStyle(selected ? tint : p.textSecondary)
            .padding(.horizontal, 9)
            .padding(.vertical, 5)
            .background(selected ? tint.opacity(0.13) : p.field.opacity(0.65),
                        in: RoundedRectangle(cornerRadius: 8, style: .continuous))
            .overlay(
                RoundedRectangle(cornerRadius: 8, style: .continuous)
                    .strokeBorder(selected ? tint.opacity(0.42) : p.border, lineWidth: 1)
            )
            .contentShape(RoundedRectangle(cornerRadius: 8, style: .continuous))
        }
        .buttonStyle(.plain)
        .accessibilityAddTraits(selected ? .isSelected : [])
    }
}

struct AppIconView: View {
    let path: String
    var size: CGFloat = 34

    var body: some View {
        if let image = AppIconCache.icon(for: path) {
            Image(nsImage: image)
                .resizable()
                .interpolation(.high)
                .aspectRatio(contentMode: .fit)
                .frame(width: size, height: size)
        } else {
            Image(systemName: "app.fill")
                .font(.system(size: size * 0.55, weight: .medium))
                .foregroundStyle(.secondary)
                .frame(width: size, height: size)
                .background(Color.secondary.opacity(0.1), in: RoundedRectangle(cornerRadius: size * 0.25, style: .continuous))
        }
    }
}
