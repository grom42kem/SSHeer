import SwiftUI
import AppKit

struct Palette {
    let background: Color
    let sidebar: Color
    let card: Color
    let elevated: Color
    let border: Color
    let borderStrong: Color
    let textPrimary: Color
    let textSecondary: Color
    let textTertiary: Color
    let accent: Color
    let accentSecond: Color
    let accentSoft: Color
    let success: Color
    let warning: Color
    let danger: Color
    let field: Color
    let hover: Color
    let selectedRow: Color
    let shadow: Color
    let onAccent: Color

    var accentGradient: LinearGradient {
        LinearGradient(colors: [accent, accentSecond], startPoint: .topLeading, endPoint: .bottomTrailing)
    }

    static func forScheme(_ scheme: ColorScheme) -> Palette {
        if scheme == .dark {
            return Palette(
                background: Color(hex: 0x080D18),
                sidebar: Color(hex: 0x0C1222),
                card: Color(hex: 0x11192C),
                elevated: Color(hex: 0x172137),
                border: Color(hex: 0x23304A),
                borderStrong: Color(hex: 0x344465),
                textPrimary: Color(hex: 0xF3F6FD),
                textSecondary: Color(hex: 0x96A4BF),
                textTertiary: Color(hex: 0x65738F),
                accent: Color(hex: 0x6A92FF),
                accentSecond: Color(hex: 0x49C9EA),
                accentSoft: Color(hex: 0x17294D),
                success: Color(hex: 0x43DDA0),
                warning: Color(hex: 0xFFBC5E),
                danger: Color(hex: 0xFF6B78),
                field: Color(hex: 0x0C1424),
                hover: Color(hex: 0x162138),
                selectedRow: Color(hex: 0x182A4B),
                shadow: Color.black.opacity(0.28),
                onAccent: Color.white
            )
        }
        return Palette(
            background: Color(hex: 0xF4F6FB),
            sidebar: Color(hex: 0xEDF1F9),
            card: Color(hex: 0xFFFFFF),
            elevated: Color(hex: 0xFFFFFF),
            border: Color(hex: 0xDDE3EF),
            borderStrong: Color(hex: 0xC6CFE1),
            textPrimary: Color(hex: 0x111827),
            textSecondary: Color(hex: 0x5D6B84),
            textTertiary: Color(hex: 0x8B97AC),
            accent: Color(hex: 0x3F6BFF),
            accentSecond: Color(hex: 0x2BB6DA),
            accentSoft: Color(hex: 0xE7EDFF),
            success: Color(hex: 0x159C68),
            warning: Color(hex: 0xC58014),
            danger: Color(hex: 0xDC4754),
            field: Color(hex: 0xF6F8FC),
            hover: Color(hex: 0xE5EAF5),
            selectedRow: Color(hex: 0xE4EBFF),
            shadow: Color(hex: 0x1B2A4A).opacity(0.07),
            onAccent: Color.white
        )
    }
}

extension Color {
    init(hex: UInt32, opacity: Double = 1) {
        let red = Double((hex >> 16) & 0xFF) / 255.0
        let green = Double((hex >> 8) & 0xFF) / 255.0
        let blue = Double(hex & 0xFF) / 255.0
        self.init(.sRGB, red: red, green: green, blue: blue, opacity: opacity)
    }
}

struct PaletteKey: EnvironmentKey {
    static let defaultValue = Palette.forScheme(.light)
}

extension EnvironmentValues {
    var palette: Palette {
        get { self[PaletteKey.self] }
        set { self[PaletteKey.self] = newValue }
    }
}
