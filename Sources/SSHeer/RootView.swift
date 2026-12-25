import SwiftUI
import TunnelCore

struct RootView: View {
    @EnvironmentObject private var model: AppModel
    @Environment(\.colorScheme) private var systemScheme

    private var effectiveScheme: ColorScheme {
        switch model.settings.theme {
        case .system: return systemScheme
        case .light: return .light
        case .dark: return .dark
        }
    }

    var body: some View {
        let palette = Palette.forScheme(effectiveScheme)
        HStack(spacing: 0) {
            SidebarView()
                .frame(width: 236)
            DetailContainer()
                .frame(maxWidth: .infinity, maxHeight: .infinity)
        }
        .frame(minWidth: 1080, minHeight: 680)
        .background(palette.background)
        .environment(\.palette, palette)
        .environment(\.locale, Locale(identifier: model.effectiveLanguage.localeIdentifier))
        .id("\(effectiveScheme == .dark ? "dark" : "light")-\(model.effectiveLanguage.rawValue)")
        .preferredColorScheme(model.settings.theme.preferredColorScheme)
        .task { model.bootstrap() }
        .onChange(of: model.settings.theme) { _, newValue in
            model.applyTheme(newValue)
        }
        .alert(item: $model.notice) { notice in
            if let goTo = notice.goTo {
                return Alert(
                    title: Text(notice.title),
                    message: Text(notice.message),
                    primaryButton: .default(Text(L10n.t(notice.primaryLabel ?? "Перейти"))) {
                        model.page = goTo
                    },
                    secondaryButton: .cancel(Text("Закрыть"))
                )
            }
            return Alert(
                title: Text(notice.title),
                message: Text(notice.message),
                dismissButton: .default(Text("Понятно"))
            )
        }
    }
}

private struct DetailContainer: View {
    @EnvironmentObject private var model: AppModel

    var body: some View {
        ZStack {
            PageBackdrop()
            switch model.page {
            case .overview:
                OverviewView()
            case .connection:
                ConnectionView()
            case .apps:
                AppsView()
            case .sites:
                SitesView()
            case .logs:
                LogsView()
            case .settings:
                SettingsView()
            }
        }
        .clipped()
    }
}

struct PageBackdrop: View {
    @Environment(\.palette) private var p

    var body: some View {
        ZStack {
            p.background
            RadialGradient(
                colors: [p.accent.opacity(0.13), .clear],
                center: .topTrailing,
                startRadius: 10,
                endRadius: 620
            )
            RadialGradient(
                colors: [p.accentSecond.opacity(0.07), .clear],
                center: .bottomLeading,
                startRadius: 20,
                endRadius: 520
            )
        }
        .ignoresSafeArea()
    }
}

struct PageScroll<Content: View>: View {
    @ViewBuilder let content: () -> Content

    var body: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: 20) {
                content()
            }
            .padding(.horizontal, 30)
            .padding(.top, 28)
            .padding(.bottom, 30)
            .frame(maxWidth: .infinity, alignment: .leading)
        }
        .scrollIndicators(.automatic)
    }
}
