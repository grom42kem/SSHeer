import Foundation
import Darwin

public struct SourceAppInfo: Equatable, Sendable {
    public let pid: Int32
    public let processPath: String
    public let displayName: String
    public let bundleID: String?
    public let isSelected: Bool
    public let selectedName: String?
    public let routingMode: RoutingMode?

    public init(pid: Int32, processPath: String, displayName: String, bundleID: String?,
                isSelected: Bool, selectedName: String?, routingMode: RoutingMode? = nil) {
        self.pid = pid
        self.processPath = processPath
        self.displayName = displayName
        self.bundleID = bundleID
        self.isSelected = isSelected
        self.selectedName = selectedName
        self.routingMode = routingMode
    }
}

/// Maps a loopback proxy connection back to the macOS application that owns it.
///
/// macOS gives us no peer PID on a TCP socket, so we use lsof for the loopback
/// connection and then resolve the responsible process (important for browser
/// and Electron helpers). This intentionally uses only APIs available to a
/// regular, non-root user.
public final class SourceAppResolver: @unchecked Sendable {
    private let lock = NSLock()
    private var selectedApps: [SelectedApp] = []
    private var bundleCache: [String: (bundleIDs: Set<String>, name: String?)] = [:]

    private typealias ResponsiblePIDFunction = @convention(c) (pid_t) -> pid_t
    private static let responsibleFunction: ResponsiblePIDFunction? = {
        guard let handle = dlopen(nil, RTLD_NOW),
              let symbol = dlsym(handle, "responsibility_get_pid_responsible_for_pid") else {
            return nil
        }
        return unsafeBitCast(symbol, to: ResponsiblePIDFunction.self)
    }()

    public init(selectedApps: [SelectedApp] = []) {
        self.selectedApps = selectedApps
    }

    public func updateSelection(_ apps: [SelectedApp]) {
        lock.lock(); defer { lock.unlock() }
        selectedApps = apps
    }

    public func selection() -> [SelectedApp] {
        lock.lock(); defer { lock.unlock() }
        return selectedApps
    }

    /// Resolves the application for a connection accepted from loopback. `clientPort`
    /// is the local port of the client end of the TCP connection (the peer port
    /// reported by accept()).
    public func resolve(clientPort: UInt16) -> SourceAppInfo? {
        let selection = selection()
        guard !selection.isEmpty else { return nil }
        guard let rootPIDs = lookupPIDs(clientPort: clientPort), !rootPIDs.isEmpty else { return nil }

        var firstUnselected: SourceAppInfo?
        for rootPID in rootPIDs {
            let identities = collectIdentities(startingAt: rootPID)
            guard !identities.isEmpty else { continue }

            for identity in identities {
                if let selected = selection.first(where: { matches(selected: $0, identity: identity) }) {
                    return SourceAppInfo(pid: rootPID,
                                         processPath: identities.first?.path ?? identity.path,
                                         displayName: selected.name,
                                         bundleID: identity.bundleIDs.first(where: { $0 == selected.bundleID })
                                            ?? identity.bundleIDs.sorted().first,
                                         isSelected: true,
                                         selectedName: selected.name,
                                         routingMode: selected.routingMode)
                }
            }

            let primary = identities.first
            if firstUnselected == nil {
                firstUnselected = SourceAppInfo(pid: rootPID,
                                                processPath: primary?.path ?? "",
                                                displayName: primary.map { URL(fileURLWithPath: $0.path).lastPathComponent } ?? L10n.t("Неизвестное приложение"),
                                                bundleID: primary?.bundleIDs.sorted().first,
                                                isSelected: false,
                                                selectedName: nil)
            }
        }
        return firstUnselected
    }

    private struct Identity {
        let pid: pid_t
        let path: String
        let bundleIDs: Set<String>
    }

    private func matches(selected: SelectedApp, identity: Identity) -> Bool {
        if !selected.bundleID.isEmpty, identity.bundleIDs.contains(selected.bundleID) {
            return true
        }
        if !selected.path.isEmpty {
            if identity.path == selected.path { return true }
            if identity.path.hasPrefix(selected.path + "/") { return true }
        }
        return false
    }

    private func collectIdentities(startingAt rootPID: pid_t) -> [Identity] {
        var seen = Set<pid_t>()
        var queue: [pid_t] = [rootPID]
        var result: [Identity] = []

        for _ in 0..<5 {
            var next: [pid_t] = []
            for pid in queue where !seen.contains(pid) {
                seen.insert(pid)

                if let info = identity(for: pid) {
                    result.append(info)
                }

                if let responsible = Self.responsibleFunction?(pid), responsible > 1, !seen.contains(responsible) {
                    next.append(responsible)
                }
                if let parent = parentPID(of: pid), parent > 1, !seen.contains(parent) {
                    next.append(parent)
                }
            }
            if next.isEmpty { break }
            queue = next
        }
        return result
    }

    private func identity(for pid: pid_t) -> Identity? {
        guard let path = processPath(pid: pid), !path.isEmpty else { return nil }

        lock.lock()
        let cached = bundleCache[path]
        lock.unlock()

        let bundleInfo: (bundleIDs: Set<String>, name: String?)
        if let cached {
            bundleInfo = cached
        } else {
            bundleInfo = Self.readEnclosingBundles(forExecutablePath: path)
            lock.lock()
            bundleCache[path] = bundleInfo
            lock.unlock()
        }
        return Identity(pid: pid, path: path, bundleIDs: bundleInfo.bundleIDs)
    }

    private static func readEnclosingBundles(forExecutablePath path: String) -> (bundleIDs: Set<String>, name: String?) {
        var ids = Set<String>()
        var name: String?
        var url = URL(fileURLWithPath: path)
        while url.path != "/" {
            if url.pathExtension == "app" {
                if let bundle = Bundle(path: url.path) {
                    if let identifier = bundle.bundleIdentifier, !identifier.isEmpty {
                        ids.insert(identifier)
                    }
                    if let display = bundle.object(forInfoDictionaryKey: "CFBundleDisplayName") as? String
                        ?? bundle.object(forInfoDictionaryKey: "CFBundleName") as? String {
                        name = display
                    }
                }
            }
            url.deleteLastPathComponent()
        }
        return (ids, name)
    }

    private func lookupPIDs(clientPort: UInt16) -> [pid_t]? {
        if let pids = lookupPIDsViaLibproc(clientPort: clientPort), !pids.isEmpty {
            return pids
        }
        return lookupPIDsViaLsof(clientPort: clientPort)
    }

    /// Finds the owning process directly from the kernel's socket tables.
    ///
    /// The previous implementation spawned `lsof` for every proxied connection
    /// (about 50 ms plus a full process scan each time). A browser loads a page
    /// over dozens of connections, so that overhead turned into a noticeable
    /// page-load delay. `libproc` exposes the same data without launching a
    /// helper process and takes only a few milliseconds.
    private func lookupPIDsViaLibproc(clientPort: UInt16) -> [pid_t]? {
        let count = proc_listallpids(nil, 0)
        guard count > 0 else { return nil }
        var pids = [pid_t](repeating: 0, count: Int(count) + 64)
        let got = proc_listallpids(&pids, Int32(pids.count * MemoryLayout<pid_t>.size))
        guard got > 0 else { return nil }

        let fdCapacity = 4096
        var fileDescriptors = [proc_fdinfo](repeating: proc_fdinfo(), count: fdCapacity)
        let fdBufferSize = Int32(fdCapacity * MemoryLayout<proc_fdinfo>.size)
        var matches: [pid_t] = []

        for index in 0..<Int(got) {
            let pid = pids[index]
            guard pid > 0, !matches.contains(pid) else { continue }

            let bytes = proc_pidinfo(pid, PROC_PIDLISTFDS, 0, &fileDescriptors, fdBufferSize)
            guard bytes > 0 else { continue }
            let fdCount = min(Int(bytes) / MemoryLayout<proc_fdinfo>.size, fdCapacity)

            for fdIndex in 0..<fdCount {
                let descriptor = fileDescriptors[fdIndex]
                guard descriptor.proc_fdtype == UInt32(PROX_FDTYPE_SOCKET) else { continue }

                var socketInfo = socket_fdinfo()
                let result = proc_pidfdinfo(pid, descriptor.proc_fd, PROC_PIDFDSOCKETINFO,
                                            &socketInfo, Int32(MemoryLayout<socket_fdinfo>.size))
                guard result > 0 else { continue }
                let socket = socketInfo.psi
                guard socket.soi_protocol == IPPROTO_TCP else { continue }
                let tcp = socket.soi_proto.pri_tcp
                guard tcp.tcpsi_state == TSI_S_ESTABLISHED else { continue }

                let localPort = UInt16(bigEndian: UInt16(truncatingIfNeeded: tcp.tcpsi_ini.insi_lport))
                if localPort == clientPort {
                    matches.append(pid)
                    break
                }
            }
        }
        return matches
    }

    private func lookupPIDsViaLsof(clientPort: UInt16) -> [pid_t]? {
        let process = Process()
        process.executableURL = URL(fileURLWithPath: "/usr/sbin/lsof")
        process.arguments = [
            "-nP", "-a", "-iTCP:\(clientPort)", "-sTCP:ESTABLISHED", "-Fpcn"
        ]
        let pipe = Pipe()
        process.standardOutput = pipe
        process.standardError = FileHandle.nullDevice
        do {
            try process.run()
        } catch {
            return nil
        }
        let data = pipe.fileHandleForReading.readDataToEndOfFile()
        process.waitUntilExit()
        guard process.terminationStatus == 0 else { return nil }

        let text = String(decoding: data, as: UTF8.self)
        var currentPID: pid_t?
        var pids = [pid_t]()

        for line in text.split(whereSeparator: { $0 == "\n" || $0 == "\r" }) {
            guard let first = line.first else { continue }
            if first == "p" {
                currentPID = pid_t(line.dropFirst())
            } else if first == "n", let pid = currentPID {
                for endpoint in line.dropFirst().split(separator: ",") {
                    let endpointString = String(endpoint)
                    let localSide = endpointString.components(separatedBy: "->").first ?? endpointString
                    let localPort = localSide.split(separator: ":").last.flatMap { UInt16($0) }
                    if localPort == clientPort, !pids.contains(pid) {
                        pids.append(pid)
                    }
                }
            }
        }
        return pids
    }

    private func processPath(pid: pid_t) -> String? {
        var buffer = [CChar](repeating: 0, count: Int(MAXPATHLEN) * 4)
        let length = proc_pidpath(pid, &buffer, UInt32(buffer.count))
        guard length > 0 else { return nil }
        return String(cString: buffer)
    }

    private func parentPID(of pid: pid_t) -> pid_t? {
        var info = proc_bsdinfo()
        let size = Int32(MemoryLayout<proc_bsdinfo>.size)
        let result = proc_pidinfo(pid, PROC_PIDTBSDINFO, 0, &info, size)
        guard result == size else { return nil }
        return pid_t(info.pbi_ppid)
    }
}
