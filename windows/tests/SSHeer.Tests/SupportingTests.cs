using System.Net;
using System.Net.Sockets;
using SSHeer.Core;

namespace SSHeer.Tests;

internal static class SupportingTests
{
    [Test]
    public static void AuthenticationFailureIsFatal()
    {
        var info = SSHManager.Explain("grom@example.test: Permission denied (publickey).\n", 255, false);
        Assert.True(info.IsFatal);
        Assert.Contains("отклонил ключ", info.Message);
    }

    [Test]
    public static void NetworkFailureIsRetryable()
    {
        var info = SSHManager.Explain("ssh: connect to host example.test port 22: Connection refused\n", 255, false);
        Assert.False(info.IsFatal);
        Assert.Contains("отклонил подключение", info.Message);
    }

    [Test]
    public static void HostKeyFailureIsFatal()
    {
        var info = SSHManager.Explain("Host key verification failed.\n", 255, false);
        Assert.True(info.IsFatal);
    }

    [Test]
    public static void KeyPermissionsFailureIsFatal()
    {
        var info = SSHManager.Explain(
            "WARNING: UNPROTECTED PRIVATE KEY FILE!\nPermissions 0644 for key are too open.\n", 255, false);
        Assert.True(info.IsFatal);
        Assert.Contains("открытые права", info.Message);
        Assert.Contains("icacls", info.Message);
    }

    [Test]
    public static void WindowsKeyAclErrorIsExplained()
    {
        var info = SSHManager.Explain(
            "Permissions for 'C:\\Users\\alice\\.ssh\\id_ed25519' are too open.\n", 255, false);
        Assert.True(info.IsFatal);
        Assert.Contains("icacls", info.Message);
    }

    [Test]
    public static void SshConfigValidationRejectsUnsafeValues()
    {
        Assert.Throws<SSHConfigException>(() => new SSHeerConfig("", 22, "alice", null).Validated());
        Assert.Throws<SSHConfigException>(() => new SSHeerConfig("-oProxyCommand=x", 22, "alice", null).Validated());
        Assert.Throws<SSHConfigException>(() => new SSHeerConfig("user@host", 22, "alice", null).Validated());
        Assert.Throws<SSHConfigException>(() => new SSHeerConfig("host", 0, "alice", null).Validated());
        Assert.Throws<SSHConfigException>(() => new SSHeerConfig("host", 70000, "alice", null).Validated());
        Assert.Throws<SSHConfigException>(() => new SSHeerConfig("host", 22, "bad user", null).Validated());
        Assert.Throws<SSHConfigException>(() => new SSHeerConfig("host", 22, "-alice", null).Validated());
    }

    [Test]
    public static void SshConfigValidatesAndExpandsKeyPath()
    {
        var directory = TempDirectory();
        try
        {
            var key = Path.Combine(directory, "id_ed25519");
            File.WriteAllText(key, "test key");
            var validated = new SSHeerConfig(" server.example ", 2222, " alice ", $"  {key}  ").Validated();
            Assert.Equal("server.example", validated.Host);
            Assert.Equal("alice", validated.Username);
            Assert.Equal(Path.GetFullPath(key), validated.KeyPath);

            Assert.Throws<SSHConfigException>(() =>
                new SSHeerConfig("server", 22, "alice", Path.Combine(directory, "missing")).Validated());
            Assert.Throws<SSHConfigException>(() =>
                new SSHeerConfig("server", 22, "alice", directory).Validated());

            var expanded = SSHeerConfig.ExpandKeyPath("~/.ssh/id_ed25519");
            Assert.Equal(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                ".ssh", "id_ed25519"), expanded);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Test]
    public static void SystemToolsListIncludesCurlWhenPresent()
    {
        var curl = Path.Combine(Environment.SystemDirectory, "curl.exe");
        if (!File.Exists(curl)) return;
        var apps = AppDiscovery.Scan(includeSystemApps: true);
        Assert.True(apps.Any(app => string.Equals(app.Path, curl, StringComparison.OrdinalIgnoreCase)),
            "curl.exe should be discoverable with system tools enabled");
    }

    [Test]
    public static void FirstSupportedSystemLanguageIsUsed()
    {
        Assert.Equal(AppLanguage.Russian, SystemLanguages.Resolve(new[] { "ru-RU", "en-US" }));
        Assert.Equal(AppLanguage.English, SystemLanguages.Resolve(new[] { "en-GB", "ru-RU" }));
        Assert.Equal(AppLanguage.Russian, SystemLanguages.Resolve(new[] { "de-DE", "ru-RU" }));
    }

    [Test]
    public static void UnsupportedSystemLanguageFallsBackToEnglish()
    {
        Assert.Equal(AppLanguage.English, SystemLanguages.Resolve(new[] { "de-DE", "fr-FR" }));
        Assert.Equal(AppLanguage.English, SystemLanguages.Resolve(Array.Empty<string>()));
    }

    [Test]
    public static void InlineTranslationFollowsCurrentLanguage()
    {
        try
        {
            L10n.Current = AppLanguage.Russian;
            Assert.Equal("Весь трафик", L10n.S("Весь трафик", "All traffic"));
            L10n.Current = AppLanguage.English;
            Assert.Equal("All traffic", L10n.S("Весь трафик", "All traffic"));
            Assert.Equal("0 B", L10n.Bytes(0));
            Assert.Equal("Through tunnel", L10n.T("Через тоннель"));
        }
        finally
        {
            L10n.Current = AppLanguage.Russian;
        }
    }

    [Test]
    public static void LegacySettingsMigrationKeepsGlobalRoutingMode()
    {
        var directory = TempDirectory();
        try
        {
            var path = Path.Combine(directory, "config.json");
            File.WriteAllText(path,
                """
                {
                  "host": "example.test",
                  "port": 2222,
                  "username": "user",
                  "routingMode": "sites",
                  "domainPatterns": ["example.com"],
                  "selectedApps": [
                    {"path": "C:\\Apps\\Test.exe", "name": "Test", "bundleID": ""}
                  ]
                }
                """);
            var settings = AppSettingsStore.Load(path);
            Assert.Equal(2, settings.SchemaVersion);
            Assert.Equal(RoutingMode.Sites, settings.RoutingMode);
            Assert.Equal(1, settings.SelectedApps.Count);
            Assert.Equal(RoutingMode.Sites, settings.SelectedApps[0].RoutingMode);
            Assert.Equal("example.test", settings.Host);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Test]
    public static void ModernPerAppModesSurviveRoundTrip()
    {
        var directory = TempDirectory();
        try
        {
            var path = Path.Combine(directory, "config.json");
            var settings = new AppSettings
            {
                Host = "server.example",
                Port = 2200,
                Username = "alice",
                KeyPath = @"C:\Users\alice\.ssh\id_ed25519",
                KillSwitch = false,
                AutoReconnect = false,
                Theme = ThemePreference.Dark,
                Language = LanguagePreference.English,
                ShowSystemApps = true,
                DomainPatterns = { "example.com", "*.google.com", "10.0.0.0/8" },
            };
            settings.SelectedApps.Add(new SelectedApp(@"C:\Program Files\App\app.exe", "App", "", RoutingMode.Sites));
            settings.SelectedApps.Add(new SelectedApp(@"C:\Program Files\Other\other.exe", "Other", "", RoutingMode.All));
            AppSettingsStore.Save(path, settings);

            var loaded = AppSettingsStore.Load(path);
            Assert.Equal(settings.Host, loaded.Host);
            Assert.Equal(settings.Port, loaded.Port);
            Assert.Equal(settings.Username, loaded.Username);
            Assert.Equal(settings.KeyPath, loaded.KeyPath);
            Assert.False(loaded.KillSwitch);
            Assert.False(loaded.AutoReconnect);
            Assert.Equal(ThemePreference.Dark, loaded.Theme);
            Assert.Equal(LanguagePreference.English, loaded.Language);
            Assert.True(loaded.ShowSystemApps);
            Assert.SequenceEqual(settings.DomainPatterns, loaded.DomainPatterns);
            Assert.Equal(2, loaded.SelectedApps.Count);
            Assert.Equal(RoutingMode.Sites, loaded.SelectedApps[0].RoutingMode);
            Assert.Equal(RoutingMode.All, loaded.SelectedApps[1].RoutingMode);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Test]
    public static void ProxyApplyAndRestoreKeepExactOriginalState()
    {
        var directory = TempDirectory();
        try
        {
            var backend = new FakeProxyBackend
            {
                Current = new WindowsProxyState
                {
                    Flags = WinInetProxyBackend.PROXY_TYPE_DIRECT |
                            WinInetProxyBackend.PROXY_TYPE_AUTO_DETECT |
                            WinInetProxyBackend.PROXY_TYPE_AUTO_PROXY_URL,
                    ProxyServer = "10.0.0.5:8080",
                    Bypass = "*.local;169.254/16",
                    AutoConfigUrl = "http://pac.example/proxy.pac",
                },
            };
            var manager = new SystemProxyManager(Path.Combine(directory, "proxy-backup.json"), backend);
            var backup = manager.Apply(41234);

            Assert.True(manager.HasPendingBackup());
            Assert.Equal("10.0.0.5:8080", backup.ProxyServer);
            Assert.Equal("http://pac.example/proxy.pac", backup.AutoConfigUrl);

            var applied = backend.Current;
            Assert.Equal(WinInetProxyBackend.PROXY_TYPE_DIRECT | WinInetProxyBackend.PROXY_TYPE_PROXY,
                applied.Flags & 0x0F);
            Assert.Equal("http=127.0.0.1:41234;https=127.0.0.1:41234;socks=127.0.0.1:41234", applied.ProxyServer);
            Assert.False(applied.AutoDetectEnabled);
            Assert.False(applied.AutoProxyEnabled);

            Assert.True(manager.RestoreFromBackup());
            Assert.False(manager.HasPendingBackup());
            Assert.Equal(backup.Flags, backend.Current.Flags);
            Assert.Equal("10.0.0.5:8080", backend.Current.ProxyServer);
            Assert.Equal("*.local;169.254/16", backend.Current.Bypass);
            Assert.Equal("http://pac.example/proxy.pac", backend.Current.AutoConfigUrl);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Test]
    public static void AuthenticatedProxyIsNotOverwritten()
    {
        var directory = TempDirectory();
        try
        {
            var backend = new FakeProxyBackend
            {
                Current = new WindowsProxyState
                {
                    Flags = WinInetProxyBackend.PROXY_TYPE_DIRECT | WinInetProxyBackend.PROXY_TYPE_PROXY,
                    ProxyServer = "user:secret@10.0.0.5:8080",
                    Bypass = "",
                },
            };
            var manager = new SystemProxyManager(Path.Combine(directory, "proxy-backup.json"), backend);
            Assert.Throws<SystemProxyException>(() => manager.Apply(40000));
            Assert.False(manager.HasPendingBackup());
            Assert.Equal("user:secret@10.0.0.5:8080", backend.Current.ProxyServer);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Test]
    public static void FailedRestoreKeepsBackupForRetry()
    {
        var directory = TempDirectory();
        try
        {
            var backend = new FakeProxyBackend
            {
                Current = new WindowsProxyState
                {
                    Flags = WinInetProxyBackend.PROXY_TYPE_DIRECT,
                    ProxyServer = "old:3128",
                    Bypass = "localhost",
                },
            };
            var manager = new SystemProxyManager(Path.Combine(directory, "proxy-backup.json"), backend);
            manager.Apply(40001);
            backend.IgnoreWrites = true;
            Assert.Throws<SystemProxyException>(() => manager.RestoreFromBackup());
            Assert.True(manager.HasPendingBackup(), "A failed restore must keep the backup");
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Test]
    public static void WinInetProxyCanBeRead()
    {
        // Read-only check: this validates the WinINet option structure without
        // changing the current user's real proxy settings.
        var state = new WinInetProxyBackend().Read();
        Assert.NotNull(state);
        Assert.NotNull(state.ProxyServer);
        Assert.NotNull(state.Bypass);
    }

    [Test]
    public static async Task CurrentProcessIsAttributedThroughTcpTable()
    {
        var listener = SocketTools.MakeLoopbackListener();
        try
        {
            var resolver = new SourceAppResolver(new[]
            {
                new SelectedApp(Environment.ProcessPath!, "SSHeer tests", "", RoutingMode.All),
            });

            using var client = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
            await client.ConnectAsync(listener.Socket.LocalEndPoint!).ConfigureAwait(false);
            using var accepted = await listener.Socket.AcceptAsync().ConfigureAwait(false);
            var clientPort = (ushort)((IPEndPoint)client.LocalEndPoint!).Port;

            SourceAppInfo? info = null;
            for (var attempt = 0; attempt < 20 && info == null; attempt++)
            {
                info = resolver.Resolve(clientPort);
                if (info == null) await Task.Delay(25).ConfigureAwait(false);
            }
            Assert.NotNull(info, "The test process owns the client socket and must be attributed");
            Assert.True(info!.IsSelected);
            Assert.Equal(RoutingMode.All, info.RoutingMode);
        }
        finally
        {
            listener.Socket.Dispose();
        }
    }

    [Test]
    public static void WinInetProxyServerFormatIsProtocolSpecific()
    {
        var state = SystemProxyManager.AppliedState(45678);
        Assert.Equal("http=127.0.0.1:45678;https=127.0.0.1:45678;socks=127.0.0.1:45678", state.ProxyServer);
        Assert.Equal("127.0.0.1;localhost;[::1]", state.Bypass);
    }

    private static string TempDirectory()
    {
        var directory = Path.Combine(Path.GetTempPath(), "ssheer-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        return directory;
    }
}

internal sealed class FakeProxyBackend : ISystemProxyBackend
{
    public WindowsProxyState Current { get; set; } = new();
    public bool IgnoreWrites { get; set; }

    public WindowsProxyState Read()
    {
        return new WindowsProxyState
        {
            Flags = Current.Flags,
            ProxyServer = Current.ProxyServer,
            Bypass = Current.Bypass,
            AutoConfigUrl = Current.AutoConfigUrl,
        };
    }

    public void Write(WindowsProxyState state)
    {
        if (IgnoreWrites) return;
        Current = new WindowsProxyState
        {
            Flags = state.Flags,
            ProxyServer = state.ProxyServer,
            Bypass = state.Bypass,
            AutoConfigUrl = state.AutoConfigUrl,
        };
    }
}
