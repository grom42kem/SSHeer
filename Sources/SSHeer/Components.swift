import SwiftUI
import TunnelCore

// MARK: - Cards and page chrome

struct CardModifier: ViewModifier {
    @Environment(\.palette) private var p
    var padding: CGFloat = 20
    var fill: Color?
    var stroke: Color?

    func body(content: Content) -> some View {
        content
            .padding(padding)
            .frame(maxWidth: .infinity, alignment: .leading)
            .background(
                RoundedRectangle(cornerRadius: 18, style: .continuous)
                    .fill(fill ?? p.card)
            )
            .overlay(
                RoundedRectangle(cornerRadius: 18, style: .continuous)
                    .strokeBorder(stroke ?? p.border, lineWidth: 1)
            )
            .shadow(color: p.shadow, radius: 16, x: 0, y: 8)
    }
}

extension View {
    func card(padding: CGFloat = 20, fill: Color? = nil, stroke: Color? = nil) -> some View {
        modifier(CardModifier(padding: padding, fill: fill, stroke: stroke))
    }
}

struct PageTitle: View {
    @Environment(\.palette) private var p
    let title: String
    let subtitle: String

    var body: some View {
        VStack(alignment: .leading, spacing: 6) {
            Text(L10n.t(title))
                .font(.system(size: 30, weight: .bold, design: .rounded))
                .foregroundStyle(p.textPrimary)
            Text(L10n.t(subtitle))
                .font(.system(size: 13.5))
                .foregroundStyle(p.textSecondary)
                .fixedSize(horizontal: false, vertical: true)
        }
    }
}

struct AccentIcon: View {
    @Environment(\.palette) private var p
    let systemName: String
    var size: CGFloat = 16
    var tint: Color?

    var body: some View {
        Image(systemName: systemName)
            .font(.system(size: size, weight: .semibold))
            .foregroundStyle(tint ?? p.accent)
            .frame(width: size + 8, height: size + 8)
    }
}

struct PillBadge: View {
    let text: String
    var icon: String?
    var color: Color
    var monospaced: Bool = false

    var body: some View {
        HStack(spacing: 5) {
            if let icon {
                Image(systemName: icon).font(.system(size: 9.5, weight: .bold))
            }
            Text(L10n.t(text))
                .font(.system(size: 11.5, weight: .semibold, design: monospaced ? .monospaced : .rounded))
                .lineLimit(1)
        }
        .foregroundStyle(color)
        .padding(.horizontal, 9)
        .padding(.vertical, 5)
        .background(color.opacity(0.12), in: Capsule())
        .overlay(Capsule().strokeBorder(color.opacity(0.22), lineWidth: 1))
    }
}

struct SectionLabel: View {
    @Environment(\.palette) private var p
    let text: String
    var icon: String?

    var body: some View {
        HStack(spacing: 7) {
            if let icon {
                Image(systemName: icon)
                    .font(.system(size: 11, weight: .bold))
                    .foregroundStyle(p.accent)
            }
            Text(L10n.t(text).uppercased())
                .font(.system(size: 10.5, weight: .bold))
                .tracking(1.15)
                .foregroundStyle(p.textTertiary)
        }
    }
}

struct InfoBanner: View {
    enum Tone { case info, warning, success, danger }

    @Environment(\.palette) private var p
    let icon: String
    let text: String
    var tone: Tone = .info
    var actionTitle: String?
    var action: (() -> Void)?

    private var tint: Color {
        switch tone {
        case .info: return p.accent
        case .warning: return p.warning
        case .success: return p.success
        case .danger: return p.danger
        }
    }

    var body: some View {
        HStack(alignment: .top, spacing: 11) {
            Image(systemName: icon)
                .font(.system(size: 13, weight: .semibold))
                .foregroundStyle(tint)
                .frame(width: 22, height: 22)
                .background(tint.opacity(0.13), in: RoundedRectangle(cornerRadius: 7, style: .continuous))
            Text(L10n.t(text))
                .font(.system(size: 12.3))
                .foregroundStyle(p.textSecondary)
                .lineSpacing(2)
                .fixedSize(horizontal: false, vertical: true)
                .frame(maxWidth: .infinity, alignment: .leading)
            if let actionTitle, let action {
                Button(L10n.t(actionTitle), action: action)
                    .buttonStyle(GhostButtonStyle())
                    .fixedSize()
            }
        }
        .padding(12)
        .background(tint.opacity(0.07), in: RoundedRectangle(cornerRadius: 12, style: .continuous))
        .overlay(RoundedRectangle(cornerRadius: 12, style: .continuous).strokeBorder(tint.opacity(0.16), lineWidth: 1))
    }
}

struct EmptyState: View {
    @Environment(\.palette) private var p
    let icon: String
    let title: String
    let message: String

    var body: some View {
        VStack(spacing: 9) {
            Image(systemName: icon)
                .font(.system(size: 25, weight: .medium))
                .foregroundStyle(p.textTertiary)
                .frame(width: 54, height: 54)
                .background(p.field, in: RoundedRectangle(cornerRadius: 15, style: .continuous))
            Text(L10n.t(title))
                .font(.system(size: 14, weight: .semibold, design: .rounded))
                .foregroundStyle(p.textPrimary)
            Text(L10n.t(message))
                .font(.system(size: 12.3))
                .foregroundStyle(p.textSecondary)
                .multilineTextAlignment(.center)
                .lineSpacing(2)
                .frame(maxWidth: 360)
        }
        .frame(maxWidth: .infinity)
        .padding(.vertical, 28)
    }
}

struct Dot: View {
    let color: Color
    var size: CGFloat = 8
    var body: some View {
        Circle()
            .fill(color)
            .frame(width: size, height: size)
            .shadow(color: color.opacity(0.55), radius: 4)
    }
}

// MARK: - Buttons

struct PrimaryButtonStyle: ButtonStyle {
    @Environment(\.palette) private var p
    @Environment(\.isEnabled) private var isEnabled

    func makeBody(configuration: Configuration) -> some View {
        configuration.label
            .font(.system(size: 13, weight: .semibold, design: .rounded))
            .foregroundStyle(p.onAccent)
            .padding(.horizontal, 17)
            .padding(.vertical, 10)
            .background(
                RoundedRectangle(cornerRadius: 11, style: .continuous)
                    .fill(p.accentGradient)
            )
            .overlay(
                RoundedRectangle(cornerRadius: 11, style: .continuous)
                    .strokeBorder(Color.white.opacity(0.2), lineWidth: 1)
                    .blendMode(.overlay)
            )
            .shadow(color: p.accent.opacity(configuration.isPressed ? 0.1 : 0.26), radius: 10, x: 0, y: 5)
            .opacity(isEnabled ? 1 : 0.45)
            .scaleEffect(configuration.isPressed ? 0.978 : 1)
            .animation(.easeOut(duration: 0.12), value: configuration.isPressed)
    }
}

struct SecondaryButtonStyle: ButtonStyle {
    @Environment(\.palette) private var p
    @Environment(\.isEnabled) private var isEnabled

    func makeBody(configuration: Configuration) -> some View {
        configuration.label
            .font(.system(size: 12.5, weight: .semibold))
            .foregroundStyle(p.textPrimary)
            .padding(.horizontal, 14)
            .padding(.vertical, 8.5)
            .background(
                RoundedRectangle(cornerRadius: 10, style: .continuous)
                    .fill(configuration.isPressed ? p.hover : p.field)
            )
            .overlay(
                RoundedRectangle(cornerRadius: 10, style: .continuous)
                    .strokeBorder(p.border, lineWidth: 1)
            )
            .opacity(isEnabled ? 1 : 0.45)
            .scaleEffect(configuration.isPressed ? 0.982 : 1)
            .animation(.easeOut(duration: 0.1), value: configuration.isPressed)
    }
}

struct OutlineButtonStyle: ButtonStyle {
    @Environment(\.palette) private var p
    let tint: Color
    @Environment(\.isEnabled) private var isEnabled

    func makeBody(configuration: Configuration) -> some View {
        configuration.label
            .font(.system(size: 12.5, weight: .semibold))
            .foregroundStyle(tint)
            .padding(.horizontal, 14)
            .padding(.vertical, 8.5)
            .background(
                RoundedRectangle(cornerRadius: 10, style: .continuous)
                    .fill(tint.opacity(configuration.isPressed ? 0.18 : 0.09))
            )
            .overlay(
                RoundedRectangle(cornerRadius: 10, style: .continuous)
                    .strokeBorder(tint.opacity(0.31), lineWidth: 1)
            )
            .opacity(isEnabled ? 1 : 0.45)
            .scaleEffect(configuration.isPressed ? 0.982 : 1)
            .animation(.easeOut(duration: 0.1), value: configuration.isPressed)
    }
}

struct GhostButtonStyle: ButtonStyle {
    @Environment(\.palette) private var p
    @Environment(\.isEnabled) private var isEnabled

    func makeBody(configuration: Configuration) -> some View {
        configuration.label
            .font(.system(size: 12.3, weight: .semibold))
            .foregroundStyle(p.accent)
            .padding(.horizontal, 6)
            .padding(.vertical, 4)
            .opacity(configuration.isPressed ? 0.55 : (isEnabled ? 1 : 0.4))
    }
}

struct IconButtonStyle: ButtonStyle {
    @Environment(\.palette) private var p
    var tint: Color?
    var hoverTint: Color?

    func makeBody(configuration: Configuration) -> some View {
        configuration.label
            .font(.system(size: 12, weight: .semibold))
            .foregroundStyle(tint ?? p.textSecondary)
            .frame(width: 28, height: 28)
            .background(
                RoundedRectangle(cornerRadius: 8, style: .continuous)
                    .fill(configuration.isPressed ? (hoverTint ?? p.danger).opacity(0.18) : Color.clear)
            )
            .contentShape(Rectangle())
    }
}

// MARK: - Form pieces

struct FieldLabel: View {
    @Environment(\.palette) private var p
    let text: String
    var hint: String?

    var body: some View {
        HStack(spacing: 6) {
            Text(L10n.t(text))
                .font(.system(size: 12, weight: .semibold))
                .foregroundStyle(p.textSecondary)
            if let hint {
                Text(L10n.t(hint))
                    .font(.system(size: 11))
                    .foregroundStyle(p.textTertiary)
            }
            Spacer(minLength: 0)
        }
    }
}

struct FormTextField: View {
    @Environment(\.palette) private var p
    let placeholder: String
    @Binding var text: String
    var monospaced: Bool = false
    var disabled: Bool = false
    var error: Bool = false

    var body: some View {
        TextField(L10n.t(placeholder), text: $text)
            .textFieldStyle(.plain)
            .font(.system(size: 13.5, weight: .medium, design: monospaced ? .monospaced : .default))
            .foregroundStyle(p.textPrimary)
            .disabled(disabled)
            .padding(.horizontal, 12)
            .frame(height: 38)
            .background(
                RoundedRectangle(cornerRadius: 10, style: .continuous)
                    .fill(p.field)
            )
            .overlay(
                RoundedRectangle(cornerRadius: 10, style: .continuous)
                    .strokeBorder(error ? p.danger.opacity(0.65) : p.border, lineWidth: 1)
            )
            .opacity(disabled ? 0.65 : 1)
    }
}

struct SearchField: View {
    @Environment(\.palette) private var p
    let placeholder: String
    @Binding var text: String

    var body: some View {
        HStack(spacing: 8) {
            Image(systemName: "magnifyingglass")
                .font(.system(size: 12, weight: .semibold))
                .foregroundStyle(p.textTertiary)
            TextField(L10n.t(placeholder), text: $text)
                .textFieldStyle(.plain)
                .font(.system(size: 12.5))
                .foregroundStyle(p.textPrimary)
            if !text.isEmpty {
                Button {
                    text = ""
                } label: {
                    Image(systemName: "xmark.circle.fill")
                        .foregroundStyle(p.textTertiary)
                }
                .buttonStyle(.plain)
            }
        }
        .padding(.horizontal, 11)
        .frame(height: 34)
        .background(p.field, in: RoundedRectangle(cornerRadius: 10, style: .continuous))
        .overlay(RoundedRectangle(cornerRadius: 10, style: .continuous).strokeBorder(p.border, lineWidth: 1))
    }
}

struct ToggleRow: View {
    @Environment(\.palette) private var p
    let icon: String
    let title: String
    let subtitle: String
    @Binding var isOn: Bool
    var tint: Color?

    var body: some View {
        HStack(alignment: .top, spacing: 12) {
            Image(systemName: icon)
                .font(.system(size: 13, weight: .semibold))
                .foregroundStyle(tint ?? p.accent)
                .frame(width: 30, height: 30)
                .background((tint ?? p.accent).opacity(0.11), in: RoundedRectangle(cornerRadius: 9, style: .continuous))
            VStack(alignment: .leading, spacing: 3) {
                Text(L10n.t(title))
                    .font(.system(size: 13, weight: .semibold))
                    .foregroundStyle(p.textPrimary)
                Text(L10n.t(subtitle))
                    .font(.system(size: 11.7))
                    .foregroundStyle(p.textSecondary)
                    .lineSpacing(2)
                    .fixedSize(horizontal: false, vertical: true)
            }
            Spacer(minLength: 8)
            ToggleSwitch(isOn: $isOn, tint: tint ?? p.accent)
                .accessibilityLabel(L10n.t(title))
        }
    }
}

/// A small, fully palette-aware switch. Using our own control keeps the on-state
/// color consistent when the app switches between light and dark themes.
struct ToggleSwitch: View {
    @Environment(\.palette) private var p
    @Binding var isOn: Bool
    var tint: Color?

    private var knobOffset: CGFloat { isOn ? 17 : 0 }

    var body: some View {
        Button {
            withAnimation(.easeInOut(duration: 0.14)) {
                isOn.toggle()
            }
        } label: {
            ZStack(alignment: .leading) {
                Capsule()
                    .fill(isOn ? (tint ?? p.accent) : p.borderStrong.opacity(0.5))
                    .frame(width: 40, height: 23)
                Circle()
                    .fill(Color.white)
                    .frame(width: 17, height: 17)
                    .shadow(color: Color.black.opacity(0.18), radius: 1.5, x: 0, y: 1)
                    .offset(x: 3 + knobOffset)
            }
            .frame(width: 40, height: 23)
            .contentShape(Capsule())
        }
        .buttonStyle(.plain)
        .accessibilityValue(isOn ? L10n.s("Включено", "On") : L10n.s("Выключено", "Off"))
    }
}

struct TagLabel: View {
    @Environment(\.palette) private var p
    let text: String
    let tint: Color
    var body: some View {
        Text(L10n.t(text))
            .font(.system(size: 10.4, weight: .semibold, design: .rounded))
            .foregroundStyle(tint)
            .padding(.horizontal, 7)
            .padding(.vertical, 3)
            .background(tint.opacity(0.1), in: RoundedRectangle(cornerRadius: 5, style: .continuous))
    }
}

struct LogoMark: View {
    var size: CGFloat = 40
    var body: some View {
        ZStack {
            RoundedRectangle(cornerRadius: size * 0.29, style: .continuous)
                .fill(
                    LinearGradient(colors: [Color(hex: 0x3A69FF), Color(hex: 0x35C7E8)],
                                   startPoint: .topLeading, endPoint: .bottomTrailing)
                )
            RoundedRectangle(cornerRadius: size * 0.29, style: .continuous)
                .strokeBorder(Color.white.opacity(0.22), lineWidth: 1)
            Image(systemName: "network")
                .font(.system(size: size * 0.47, weight: .bold))
                .foregroundStyle(.white)
            Image(systemName: "lock.fill")
                .font(.system(size: size * 0.22, weight: .bold))
                .foregroundStyle(Color(hex: 0x295DFF))
                .padding(size * 0.075)
                .background(Color.white, in: Circle())
                .overlay(Circle().strokeBorder(Color.white.opacity(0.8), lineWidth: 1))
                .offset(x: size * 0.29, y: size * 0.28)
        }
        .frame(width: size, height: size)
        .shadow(color: Color(hex: 0x356BFF).opacity(0.32), radius: size * 0.18, x: 0, y: size * 0.1)
    }
}

struct HoverBackground<Content: View>: View {
    @Environment(\.palette) private var p
    var active: Bool = false
    @ViewBuilder let content: () -> Content
    @State private var hovering = false

    var body: some View {
        content()
            .background(
                RoundedRectangle(cornerRadius: 12, style: .continuous)
                    .fill(active ? p.selectedRow : (hovering ? p.hover : Color.clear))
            )
            .contentShape(RoundedRectangle(cornerRadius: 12, style: .continuous))
            .onHover { hovering = $0 }
    }
}
