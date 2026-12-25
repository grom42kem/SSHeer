import XCTest
@testable import TunnelCore

final class SystemProxyParserTests: XCTestCase {
    func testProxySettingParser() {
        let text = "Enabled: Yes\nServer: 127.0.0.1\nPort: 41234\nAuthenticated Proxy Enabled: 0\n"
        let setting = SystemProxyManager.parseProxySetting(text)
        XCTAssertEqual(setting, ProxySetting(enabled: true, server: "127.0.0.1", port: 41234, authenticated: false))

        let disabled = "Enabled: No\nServer: 192.168.50.10\nPort: 8080\nAuthenticated Proxy Enabled: 0"
        XCTAssertEqual(SystemProxyManager.parseProxySetting(disabled)?.enabled, false)
        XCTAssertEqual(SystemProxyManager.parseProxySetting(disabled)?.server, "192.168.50.10")
    }

    func testAutoProxyParser() {
        let none = SystemProxyManager.parseAutoProxy("URL: (null)\nEnabled: No\n")
        XCTAssertNil(none.url)
        XCTAssertFalse(none.enabled)
        let pac = SystemProxyManager.parseAutoProxy("URL: http://example.test/proxy.pac\nEnabled: Yes\n")
        XCTAssertEqual(pac.url, "http://example.test/proxy.pac")
        XCTAssertTrue(pac.enabled)
    }

    func testBypassDomainsParser() {
        XCTAssertEqual(SystemProxyManager.parseBypassDomains("*.local\n169.254/16\n"), ["*.local", "169.254/16"])
        XCTAssertEqual(SystemProxyManager.parseBypassDomains("There aren't any bypass domains set on Wi-Fi.\n"), [])
    }

    func testServiceOrderParser() {
        let sample = """
        An asterisk (*) denotes that a network service is disabled.
        (1) USB 10/100/1000 LAN
        (Hardware Port: USB 10/100/1000 LAN, Device: en8)

        (2) Wi-Fi
        (Hardware Port: Wi-Fi, Device: en0)

        (3) VPN
        (Hardware Port: co.example.vpn, Device: )
        (*) Old VPN
        (Hardware Port: old.vpn, Device: utun4)
        """
        let services = SystemProxyManager.parseServiceOrder(sample)
        XCTAssertEqual(services.count, 3)
        XCTAssertEqual(services[1].name, "Wi-Fi")
        XCTAssertEqual(services[1].device, "en0")
        XCTAssertNil(services[2].device)
    }

    func testBackupRoundTripKeepsISO8601Date() throws {
        let directory = FileManager.default.temporaryDirectory.appendingPathComponent(UUID().uuidString)
        try FileManager.default.createDirectory(at: directory, withIntermediateDirectories: true)
        defer { try? FileManager.default.removeItem(at: directory) }
        let url = directory.appendingPathComponent("backup.json")
        let setting = ProxySetting(enabled: true, server: "10.0.0.1", port: 8080, authenticated: false)
        let backup = SystemProxyBackup(serviceName: "Wi-Fi", http: setting, https: setting, socks: setting,
                                       bypassDomains: ["*.local"], autoProxyURL: nil, autoProxyEnabled: false,
                                       autoDiscoveryEnabled: false, createdAt: Date(timeIntervalSince1970: 1_700_000_000))
        let encoder = JSONEncoder()
        encoder.dateEncodingStrategy = .iso8601
        try encoder.encode(backup).write(to: url)
        let decoded = try XCTUnwrap(try SystemProxyManager(backupURL: url).loadBackup())
        XCTAssertEqual(decoded.serviceName, "Wi-Fi")
        XCTAssertEqual(decoded.http.port, 8080)
        XCTAssertEqual(decoded.createdAt.timeIntervalSince1970, 1_700_000_000, accuracy: 1)
    }
}

final class SSHExplainTests: XCTestCase {
    func testAuthenticationFailureIsFatal() {
        let info = SSHManager.explain(raw: "grom@example.test: Permission denied (publickey).\n", exitCode: 255, wasReady: false)
        XCTAssertTrue(info.isFatal)
        XCTAssertTrue(info.message.contains("отклонил ключ"))
    }

    func testNetworkFailureIsRetryable() {
        let info = SSHManager.explain(raw: "ssh: connect to host example.test port 22: Connection refused\n", exitCode: 255, wasReady: false)
        XCTAssertFalse(info.isFatal)
        XCTAssertTrue(info.message.contains("отклонил подключение"))
    }

    func testHostKeyFailureIsFatal() {
        let info = SSHManager.explain(raw: "Host key verification failed.\n", exitCode: 255, wasReady: false)
        XCTAssertTrue(info.isFatal)
    }

    func testKeyPermissionsFailureIsFatal() {
        let info = SSHManager.explain(raw: "WARNING: UNPROTECTED PRIVATE KEY FILE!\nPermissions 0644 for key are too open.\n", exitCode: 255, wasReady: false)
        XCTAssertTrue(info.isFatal)
    }
}

final class LanguageAndCompatibilityTests: XCTestCase {
    override func tearDown() {
        L10n.current = .russian
        super.tearDown()
    }

    func testFirstSupportedSystemLanguageIsUsed() {
        XCTAssertEqual(AppLanguage.resolve(preferredLanguages: ["ru-RU", "en-US"]), .russian)
        XCTAssertEqual(AppLanguage.resolve(preferredLanguages: ["en-GB", "ru-RU"]), .english)
        XCTAssertEqual(AppLanguage.resolve(preferredLanguages: ["de-DE", "ru-RU"]), .russian)
    }

    func testUnsupportedSystemLanguageFallsBackToEnglish() {
        XCTAssertEqual(AppLanguage.resolve(preferredLanguages: ["de-DE", "fr-FR"]), .english)
        XCTAssertEqual(AppLanguage.resolve(preferredLanguages: []), .english)
    }

    func testInlineTranslationFollowsCurrentLanguage() {
        L10n.current = .russian
        XCTAssertEqual(L10n.s("Весь трафик", "All traffic"), "Весь трафик")
        L10n.current = .english
        XCTAssertEqual(L10n.s("Весь трафик", "All traffic"), "All traffic")
        XCTAssertEqual(L10n.bytes(0), "0 B")
    }

    func testSelectedAppDecodesLegacyDocumentWithoutRoutingMode() throws {
        let legacy = Data(#"{"path":"/Applications/Test.app","name":"Test","bundleID":"test.app"}"#.utf8)
        let decoded = try JSONDecoder().decode(SelectedApp.self, from: legacy)
        XCTAssertEqual(decoded.routingMode, .all)

        let modern = Data(#"{"path":"/Applications/Test.app","name":"Test","bundleID":"test.app","routingMode":"sites"}"#.utf8)
        XCTAssertEqual(try JSONDecoder().decode(SelectedApp.self, from: modern).routingMode, .sites)
    }
}
