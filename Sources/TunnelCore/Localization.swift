import Foundation

public enum AppLanguage: String, Codable, Sendable {
    case english = "en"
    case russian = "ru"

    public var localeIdentifier: String {
        switch self {
        case .english: return "en_US"
        case .russian: return "ru_RU"
        }
    }

    /// The first supported language from the system's preferred-language list.
    /// Unsupported systems fall back to English.
    public static func systemPreferred() -> AppLanguage {
        resolve(preferredLanguages: Locale.preferredLanguages)
    }

    public static func resolve(preferredLanguages: [String]) -> AppLanguage {
        for identifier in preferredLanguages {
            let lower = identifier.lowercased()
            if lower.hasPrefix("ru") { return .russian }
            if lower.hasPrefix("en") { return .english }
        }
        return .english
    }
}

public enum LanguagePreference: String, Codable, CaseIterable, Identifiable {
    case system
    case english
    case russian

    public var id: String { rawValue }

    public var title: String {
        switch self {
        case .system: return L10n.s("Системный", "System")
        case .english: return "English"
        case .russian: return "Русский"
        }
    }

    public func resolved() -> AppLanguage {
        switch self {
        case .system: return AppLanguage.systemPreferred()
        case .english: return .english
        case .russian: return .russian
        }
    }
}

/// Localization for strings evaluated at runtime (model text, formatted labels,
/// dialogs). Static SwiftUI literals are localized by the .lproj resources in
/// the app bundle; both mechanisms use the same English translation table.
public enum L10n {
    public static var current: AppLanguage = .russian

    private static let englishTable: [String: String] = {
        guard let path = Bundle.main.path(forResource: "en", ofType: "lproj"),
              let dictionary = NSDictionary(contentsOfFile: path + "/Localizable.strings") as? [String: String] else {
            return [:]
        }
        return dictionary
    }()

    /// Translates a Russian source string. Unknown keys are returned unchanged.
    public static func t(_ russian: String) -> String {
        guard current == .english else { return russian }
        return englishTable[russian] ?? russian
    }

    /// Inline bilingual text for values built with interpolation.
    public static func s(_ russian: String, _ english: String) -> String {
        current == .russian ? russian : english
    }

    /// Formats a localized template with CVarArg values.
    public static func f(_ russianFormat: String, _ arguments: CVarArg...) -> String {
        let template = current == .russian ? russianFormat : (englishTable[russianFormat] ?? russianFormat)
        return String(format: template, arguments: arguments)
    }

    public static func bytes(_ value: UInt64) -> String {
        let units: [String] = current == .russian
            ? ["Б", "КБ", "МБ", "ГБ", "ТБ"]
            : ["B", "KB", "MB", "GB", "TB"]
        var amount = Double(value)
        var unit = 0
        while amount >= 1024, unit < units.count - 1 {
            amount /= 1024
            unit += 1
        }
        if unit == 0 { return "\(value) \(units[0])" }
        if amount >= 100 {
            return String(format: "%.0f %@", amount, units[unit])
        }
        return String(format: "%.1f %@", amount, units[unit])
    }
}
