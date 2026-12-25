import SwiftUI
import TunnelCore

struct SitesView: View {
    @EnvironmentObject private var model: AppModel
    @Environment(\.palette) private var p
    @State private var domainText = ""

    var body: some View {
        PageScroll {
            HStack(alignment: .top) {
                PageTitle(title: "Сайты", subtitle: "Домены и адреса для приложений в режиме «Только сайты»")
                Spacer(minLength: 12)
                HStack(spacing: 7) {
                    if model.state == .connected, model.appsInSitesModeCount > 0 {
                        PillBadge(text: L10n.s("На лету", "Live"), icon: "bolt.fill", color: p.success)
                    }
                    PillBadge(text: ruleCountText, icon: "list.bullet", color: p.accent)
                }
                .padding(.top, 7)
            }

            modeBanner

            HStack(alignment: .top, spacing: 18) {
                VStack(alignment: .leading, spacing: 18) {
                    addRuleCard
                    rulesList
                }
                VStack(alignment: .leading, spacing: 18) {
                    syntaxCard
                    killSwitchBanner
                }
                    .frame(width: 300)
            }
        }
        .onChange(of: domainText) { _, _ in
            model.clearDomainInputError()
        }
    }

    @ViewBuilder
    private var modeBanner: some View {
        if model.appsInSitesModeCount > 0 {
            InfoBanner(
                icon: "bolt.fill",
                text: L10n.s("Список применяется к приложениям в режиме «Только сайты» (\(model.appsInSitesModeCount)): совпавшие сайты идут через тоннель, остальные — напрямую. Изменения списка применяются сразу, без переподключения.",
                             "The list applies to apps in “Listed sites” mode (\(model.appsInSitesModeCount)): matching sites go through the tunnel, the rest go direct. List changes apply immediately, without reconnecting."),
                tone: .success
            )
        } else {
            InfoBanner(
                icon: "arrow.triangle.branch",
                text: L10n.s("Список сохранён, но пока не применяется: ни одному приложению не выбран режим «Только сайты». Настройте режим для приложения в разделе «Приложения».",
                             "The list is saved but not applied yet: no application is in “Listed sites” mode. Choose a mode for an app in the Applications section."),
                tone: .warning,
                actionTitle: L10n.s("Настроить приложения", "Configure applications"),
                action: { model.page = .apps }
            )
        }
    }

    private var ruleCountText: String {
        let count = model.rules.count
        return L10n.s("\(count) правил", count == 1 ? "1 rule" : "\(count) rules")
    }

    private var addRuleCard: some View {
        VStack(alignment: .leading, spacing: 13) {
            SectionLabel(text: "Добавить правило", icon: "plus.circle.fill")

            HStack(spacing: 9) {
                FormTextField(
                    placeholder: "example.com или *.example.com",
                    text: $domainText,
                    monospaced: true,
                    error: model.domainInputError != nil
                )
                .onSubmit { addDomain() }
                Button {
                    addDomain()
                } label: {
                    Label("Добавить", systemImage: "plus")
                }
                .buttonStyle(PrimaryButtonStyle())
            }

            if let error = model.domainInputError {
                Label(error, systemImage: "exclamationmark.triangle.fill")
                    .font(.system(size: 11.3, weight: .medium))
                    .foregroundStyle(p.danger)
                    .fixedSize(horizontal: false, vertical: true)
            }

            Text("Введите один домен или IP-адрес и нажмите Return. Список сохраняется автоматически; при активном сеансе правило применяется к новым соединениям без переподключения.")
                .font(.system(size: 10.8))
                .foregroundStyle(p.textTertiary)
                .lineSpacing(2)
                .fixedSize(horizontal: false, vertical: true)

            Button {
                if let first = ["*.google.com", "example.com", "10.0.0.0/8"].randomElement() {
                    domainText = first
                }
            } label: {
                Label("Подставить пример", systemImage: "wand.and.stars")
            }
            .buttonStyle(GhostButtonStyle())
        }
        .card(padding: 20)
    }

    private var syntaxCard: some View {
        VStack(alignment: .leading, spacing: 12) {
            SectionLabel(text: "Синтаксис", icon: "curlybraces")
            syntaxRow("example.com", L10n.s("этот сайт и www.example.com", "this site and www.example.com"))
            syntaxRow("*.google.com", "все поддомены; сам google.com — отдельно")
            syntaxRow("203.0.113.7", "точный IPv4- или IPv6-адрес")
            syntaxRow("10.0.0.0/8", "подсеть IPv4 или IPv6")
            Divider().overlay(p.border)
            Text("Регистр букв и точка в конце не важны. Точный домен также покрывает вариант с www. Символ * можно использовать только как «*.домен».")
                .font(.system(size: 10.4))
                .foregroundStyle(p.textTertiary)
                .lineSpacing(2)
                .fixedSize(horizontal: false, vertical: true)
        }
        .card(padding: 18)
    }

    private func syntaxRow(_ pattern: String, _ explanation: String) -> some View {
        VStack(alignment: .leading, spacing: 2) {
            Text(pattern)
                .font(.system(size: 11.7, weight: .semibold, design: .monospaced))
                .foregroundStyle(p.accent)
            Text(L10n.t(explanation))
                .font(.system(size: 10.6))
                .foregroundStyle(p.textSecondary)
                .fixedSize(horizontal: false, vertical: true)
        }
    }

    private var rulesList: some View {
        VStack(alignment: .leading, spacing: 10) {
            HStack {
                SectionLabel(text: "Список сайтов", icon: "list.bullet")
                Spacer()
                if !model.rules.isEmpty {
                    Button("Очистить список") { model.clearDomains() }
                        .buttonStyle(GhostButtonStyle())
                }
            }

            if model.rules.isEmpty {
                EmptyState(icon: "globe",
                           title: "Список сайтов пуст",
                           message: "Добавьте домен или IP-адрес выше. В режиме «Список сайтов» только эти адреса пойдут через тоннель, остальные — напрямую.")
                    .card(padding: 12)
            } else {
                VStack(spacing: 0) {
                    ForEach(Array(model.rules.enumerated()), id: \.element.id) { index, rule in
                        DomainRuleRow(rule: rule) {
                            model.removeDomain(rule.pattern)
                        }
                        if index < model.rules.count - 1 {
                            Divider()
                                .overlay(p.border.opacity(0.75))
                                .padding(.leading, 43)
                        }
                    }
                }
                .padding(.horizontal, 8)
                .padding(.vertical, 4)
                .background(p.card, in: RoundedRectangle(cornerRadius: 16, style: .continuous))
                .overlay(RoundedRectangle(cornerRadius: 16, style: .continuous).strokeBorder(p.border, lineWidth: 1))
                .shadow(color: p.shadow, radius: 12, x: 0, y: 5)
            }
        }
    }

    private var killSwitchBanner: some View {
        InfoBanner(
            icon: "lock.shield.fill",
            text: model.settings.killSwitch
                ? L10n.s("Защита от утечек включена. Если тоннель недоступен, сайты из списка блокируются для приложений в режиме «Только сайты», а трафик приложений в режиме «Весь трафик» блокируется целиком. Несовпавшие сайты идут напрямую.",
                         "Leak protection is on. If the tunnel is down, listed sites are blocked for apps in “Listed sites” mode, while apps in “All traffic” mode are blocked entirely. Unlisted sites still go direct.")
                : L10n.s("Защита от утечек выключена. Если тоннель недоступен, сайты из списка временно идут напрямую, как и остальной трафик.",
                         "Leak protection is off. If the tunnel is down, listed sites temporarily go direct along with the rest of the traffic."),
            tone: model.settings.killSwitch ? .info : .warning
        )
    }

    private func addDomain() {
        let trimmed = domainText.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !trimmed.isEmpty else {
            model.domainInputError = L10n.s("Введите домен, например example.com.",
                                            "Enter a domain, for example example.com.")
            return
        }
        if model.addDomain(trimmed) {
            domainText = ""
        }
    }
}

private struct DomainRuleRow: View {
    @Environment(\.palette) private var p
    let rule: DomainRule
    let onDelete: () -> Void
    @State private var hovering = false

    private var kindTitle: String {
        switch rule.kind {
        case .exact: return "ТОЧНЫЙ"
        case .wildcard: return "ПОДДОМЕНЫ"
        case .ip: return "IP"
        case .cidr: return "ПОДСЕТЬ"
        }
    }

    private var kindIcon: String {
        switch rule.kind {
        case .exact: return "globe"
        case .wildcard: return "asterisk"
        case .ip: return "number"
        case .cidr: return "network"
        }
    }

    private var kindColor: Color {
        switch rule.kind {
        case .exact: return p.accent
        case .wildcard: return p.accentSecond
        case .ip: return p.success
        case .cidr: return p.warning
        }
    }

    var body: some View {
        HStack(spacing: 10) {
            Image(systemName: kindIcon)
                .font(.system(size: 11, weight: .bold))
                .foregroundStyle(kindColor)
                .frame(width: 28, height: 28)
                .background(kindColor.opacity(0.10), in: RoundedRectangle(cornerRadius: 8, style: .continuous))
            Text(rule.pattern)
                .font(.system(size: 12.8, weight: .medium, design: .monospaced))
                .foregroundStyle(p.textPrimary)
                .lineLimit(1)
                .truncationMode(.middle)
            TagLabel(text: kindTitle, tint: kindColor)
            Spacer(minLength: 6)
            Button {
                onDelete()
            } label: {
                Image(systemName: "trash")
                    .font(.system(size: 11.3, weight: .semibold))
            }
            .buttonStyle(IconButtonStyle(tint: hovering ? p.danger : p.textTertiary, hoverTint: p.danger))
            .help(L10n.s("Удалить правило \(rule.pattern)", "Remove rule \(rule.pattern)"))
        }
        .padding(.horizontal, 8)
        .padding(.vertical, 8)
        .background(hovering ? p.hover.opacity(0.55) : Color.clear, in: RoundedRectangle(cornerRadius: 10, style: .continuous))
        .onHover { hovering = $0 }
    }
}
