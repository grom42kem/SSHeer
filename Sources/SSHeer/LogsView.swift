import SwiftUI
import TunnelCore

private enum LogFilter: Hashable {
    case all
    case category(LogCategory)

    var title: String {
        switch self {
        case .all: return L10n.t("Все")
        case .category(let category): return category.title
        }
    }

    var icon: String {
        switch self {
        case .all: return "text.alignleft"
        case .category(let category): return category.icon
        }
    }
}

struct LogsView: View {
    @EnvironmentObject private var model: AppModel
    @Environment(\.palette) private var p
    @State private var filter: LogFilter = .all

    private let filters: [LogFilter] = [.all, .category(.ssh), .category(.routing), .category(.system)]

    private var filtered: [LogEntry] {
        switch filter {
        case .all: return model.logs
        case .category(let category): return model.logs.filter { $0.category == category }
        }
    }

    var body: some View {
        VStack(alignment: .leading, spacing: 0) {
            HStack(alignment: .top) {
                PageTitle(title: "Журнал", subtitle: "SSH, системный прокси и решения маршрутизатора")
                Spacer(minLength: 12)
                Button {
                    model.clearLogs()
                } label: {
                    Label("Очистить", systemImage: "trash")
                }
                .buttonStyle(SecondaryButtonStyle())
                .disabled(model.logs.isEmpty)
                .padding(.top, 5)
            }
            .padding(.horizontal, 30)
            .padding(.top, 28)

            HStack(spacing: 7) {
                ForEach(filters, id: \.self) { item in
                    Button {
                        filter = item
                    } label: {
                        HStack(spacing: 5) {
                            Image(systemName: item.icon)
                                .font(.system(size: 9.5, weight: .bold))
                            Text(item.title)
                                .font(.system(size: 11.5, weight: .semibold))
                        }
                        .foregroundStyle(filter == item ? p.accent : p.textSecondary)
                        .padding(.horizontal, 11)
                        .padding(.vertical, 6)
                        .background(filter == item ? p.accentSoft : p.card.opacity(0.65), in: Capsule())
                        .overlay(Capsule().strokeBorder(filter == item ? p.accent.opacity(0.35) : p.border, lineWidth: 1))
                    }
                    .buttonStyle(.plain)
                }
                Spacer()
                Text(filteredCountLabel)
                    .font(.system(size: 10.8, weight: .medium))
                    .foregroundStyle(p.textTertiary)
                    .monospacedDigit()
            }
            .padding(.horizontal, 30)
            .padding(.top, 16)
            .padding(.bottom, 12)

            if filtered.isEmpty {
                EmptyState(icon: "text.alignleft",
                           title: "Журнал пуст",
                           message: "Здесь появятся сообщения SSH, изменения системного прокси и решения маршрутизатора.")
                    .card(padding: 10)
                    .padding(.horizontal, 30)
                Spacer(minLength: 0)
            } else {
                logsCard
                    .padding(.horizontal, 30)
                    .padding(.bottom, 24)
            }
        }
        .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .topLeading)
    }

    private var logsCard: some View {
        ScrollViewReader { proxy in
            ScrollView {
                LazyVStack(alignment: .leading, spacing: 0) {
                    ForEach(Array(filtered.enumerated()), id: \.element.id) { index, entry in
                        LogRow(entry: entry)
                        if index < filtered.count - 1 {
                            Divider()
                                .overlay(p.border.opacity(0.6))
                                .padding(.leading, 12)
                        }
                    }
                    Color.clear.frame(height: 1).id("logs-bottom")
                }
                .padding(.vertical, 6)
            }
            .background(p.card, in: RoundedRectangle(cornerRadius: 16, style: .continuous))
            .overlay(RoundedRectangle(cornerRadius: 16, style: .continuous).strokeBorder(p.border, lineWidth: 1))
            .shadow(color: p.shadow, radius: 14, x: 0, y: 6)
            .onAppear {
                proxy.scrollTo("logs-bottom", anchor: .bottom)
            }
            .onChange(of: model.logs.count) { _, _ in
                withAnimation(.easeOut(duration: 0.12)) {
                    proxy.scrollTo("logs-bottom", anchor: .bottom)
                }
            }
            .onChange(of: filter) { _, _ in
                proxy.scrollTo("logs-bottom", anchor: .bottom)
            }
        }
    }

    private var filteredCountLabel: String {
        let count = filtered.count
        if L10n.current == .russian {
            return count == 1 ? "1 запись" : "\(count) записей"
        }
        return count == 1 ? "1 entry" : "\(count) entries"
    }
}

private struct LogRow: View {
    @Environment(\.palette) private var p
    let entry: LogEntry

    private var categoryColor: Color {
        switch entry.category {
        case .ssh: return p.accent
        case .routing: return p.accentSecond
        case .system: return p.textSecondary
        }
    }

    private var levelColor: Color {
        switch entry.level {
        case .info: return p.textSecondary
        case .success: return p.success
        case .warning: return p.warning
        case .error: return p.danger
        }
    }

    private var levelIcon: String {
        switch entry.level {
        case .info: return "circle.fill"
        case .success: return "checkmark.circle.fill"
        case .warning: return "exclamationmark.triangle.fill"
        case .error: return "xmark.octagon.fill"
        }
    }

    var body: some View {
        HStack(alignment: .top, spacing: 9) {
            Text(entry.date.formatted(date: .omitted, time: .standard))
                .font(.system(size: 9.8, weight: .medium, design: .monospaced))
                .foregroundStyle(p.textTertiary)
                .frame(width: 66, alignment: .leading)
                .padding(.top, 2)

            HStack(spacing: 4) {
                Image(systemName: entry.category.icon)
                    .font(.system(size: 8.5, weight: .bold))
                Text(entry.category.title)
                    .font(.system(size: 9.5, weight: .semibold, design: .rounded))
            }
            .foregroundStyle(categoryColor)
            .padding(.horizontal, 7)
            .padding(.vertical, 3.5)
            .background(categoryColor.opacity(0.09), in: RoundedRectangle(cornerRadius: 5, style: .continuous))
            .frame(width: 78, alignment: .leading)

            Image(systemName: levelIcon)
                .font(.system(size: 8, weight: .bold))
                .foregroundStyle(levelColor)
                .padding(.top, 4)

            Text(entry.message)
                .font(.system(size: 11.4))
                .foregroundStyle(entry.level == .error ? p.danger : p.textPrimary)
                .lineSpacing(2)
                .textSelection(.enabled)
                .fixedSize(horizontal: false, vertical: true)
                .frame(maxWidth: .infinity, alignment: .leading)
        }
        .padding(.horizontal, 12)
        .padding(.vertical, 7)
    }
}
