import Foundation
import AppKit

enum AppDiscovery {
    static func scan(includeSystemApps: Bool) -> [InstalledApp] {
        let fileManager = FileManager.default
        let home = fileManager.homeDirectoryForCurrentUser
        var roots: [URL] = [
            URL(fileURLWithPath: "/Applications", isDirectory: true),
            home.appendingPathComponent("Applications", isDirectory: true)
        ]
        if includeSystemApps {
            roots.append(URL(fileURLWithPath: "/System/Applications", isDirectory: true))
        }

        let ownBundlePath = Bundle.main.bundleURL.standardizedFileURL.path
        var found: [String: InstalledApp] = [:]

        for root in roots {
            guard fileManager.fileExists(atPath: root.path),
                  let enumerator = fileManager.enumerator(
                    at: root,
                    includingPropertiesForKeys: [.isDirectoryKey, .isPackageKey],
                    options: [.skipsHiddenFiles, .skipsPackageDescendants],
                    errorHandler: { _, _ in true }
                  ) else { continue }

            for case let url as URL in enumerator {
                guard url.pathExtension.lowercased() == "app" else { continue }
                let path = url.standardizedFileURL.path
                guard path != ownBundlePath, found[path] == nil else { continue }
                if let app = readApp(at: url) {
                    found[path] = app
                }
                if found.count > 700 { break }
            }
        }

        return found.values.sorted {
            $0.name.localizedStandardCompare($1.name) == .orderedAscending
        }
    }

    static func readApp(at url: URL) -> InstalledApp? {
        let infoURL = url.appendingPathComponent("Contents/Info.plist")
        guard let data = try? Data(contentsOf: infoURL),
              let plist = try? PropertyListSerialization.propertyList(from: data, format: nil) as? [String: Any] else {
            return nil
        }
        let bundleID = (plist["CFBundleIdentifier"] as? String) ?? ""
        let infoName = (plist["CFBundleDisplayName"] as? String)
            ?? (plist["CFBundleName"] as? String)
        var name = infoName?.trimmingCharacters(in: .whitespacesAndNewlines) ?? ""
        if name.isEmpty {
            name = FileManager.default.displayName(atPath: url.path)
        }
        if name.hasSuffix(".app") { name = String(name.dropLast(4)) }
        guard !name.isEmpty else { return nil }
        return InstalledApp(path: url.standardizedFileURL.path, name: name, bundleID: bundleID)
    }
}

enum AppIconCache {
    private static let cache = NSCache<NSString, NSImage>()

    static func icon(for path: String) -> NSImage? {
        if let cached = cache.object(forKey: path as NSString) { return cached }
        let image = NSWorkspace.shared.icon(forFile: path)
        image.size = NSSize(width: 64, height: 64)
        cache.setObject(image, forKey: path as NSString)
        return image
    }
}
