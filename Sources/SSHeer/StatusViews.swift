import SwiftUI
import TunnelCore

extension ConnectionState {
    var symbol: String {
        switch self {
        case .disconnected: return "power"
        case .connecting: return "arrow.triangle.2.circlepath"
        case .connected: return "checkmark"
        case .reconnecting: return "arrow.clockwise"
        case .offline: return "exclamationmark"
        }
    }

    func tint(_ p: Palette) -> Color {
        switch self {
        case .disconnected: return p.textTertiary
        case .connecting: return p.accent
        case .connected: return p.success
        case .reconnecting: return p.warning
        case .offline: return p.danger
        }
    }

    var shortLabel: String {
        switch self {
        case .disconnected: return L10n.s("Выключен", "Off")
        case .connecting: return L10n.s("Подключение", "Connecting")
        case .connected: return L10n.s("Активен", "Active")
        case .reconnecting: return L10n.s("Переподключение", "Reconnecting")
        case .offline: return L10n.s("Недоступен", "Unavailable")
        }
    }
}

struct StatusOrb: View {
    @Environment(\.palette) private var p
    let state: ConnectionState
    var size: CGFloat = 56
    @State private var rotating = false

    private var isBusy: Bool {
        switch state {
        case .connecting, .reconnecting: return true
        default: return false
        }
    }

    var body: some View {
        ZStack {
            Circle()
                .fill(state.tint(p).opacity(0.10))
                .frame(width: size * 1.42, height: size * 1.42)
            if isBusy {
                Circle()
                    .trim(from: 0.08, to: 0.48)
                    .stroke(state.tint(p).opacity(0.65),
                            style: StrokeStyle(lineWidth: max(2, size * 0.055), lineCap: .round))
                    .frame(width: size * 1.22, height: size * 1.22)
                    .rotationEffect(.degrees(rotating ? 360 : 0))
                    .animation(.linear(duration: 1.1).repeatForever(autoreverses: false), value: rotating)
                    .onAppear { rotating = true }
            }
            Circle()
                .fill(
                    LinearGradient(colors: [state.tint(p), state.tint(p).opacity(0.68)],
                                   startPoint: .topLeading, endPoint: .bottomTrailing)
                )
                .frame(width: size, height: size)
                .shadow(color: state.tint(p).opacity(0.36), radius: size * 0.22, x: 0, y: size * 0.13)
            Image(systemName: state.symbol)
                .font(.system(size: size * 0.37, weight: .bold))
                .foregroundStyle(Color.white)
        }
        .frame(width: size * 1.5, height: size * 1.5)
    }
}

struct StatusPill: View {
    @Environment(\.palette) private var p
    let state: ConnectionState

    var body: some View {
        HStack(spacing: 6) {
            Circle().fill(state.tint(p)).frame(width: 6, height: 6)
            Text(state.shortLabel)
                .font(.system(size: 11.2, weight: .semibold, design: .rounded))
        }
        .foregroundStyle(state.tint(p))
        .padding(.horizontal, 10)
        .padding(.vertical, 6)
        .background(state.tint(p).opacity(0.11), in: Capsule())
        .overlay(Capsule().strokeBorder(state.tint(p).opacity(0.2), lineWidth: 1))
    }
}
