using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SSHeer.Core;

/// <summary>The effective WinINet (per-user) proxy configuration.</summary>
public sealed class WindowsProxyState
{
    public uint Flags { get; set; }
    public string ProxyServer { get; set; } = "";
    public string Bypass { get; set; } = "";
    public string? AutoConfigUrl { get; set; }

    public bool ProxyEnabled => (Flags & WinInetProxyBackend.PROXY_TYPE_PROXY) != 0;
    public bool AutoProxyEnabled => (Flags & WinInetProxyBackend.PROXY_TYPE_AUTO_PROXY_URL) != 0;
    public bool AutoDetectEnabled => (Flags & WinInetProxyBackend.PROXY_TYPE_AUTO_DETECT) != 0;

    public bool IsAuthenticatedProxy =>
        ProxyEnabled && ProxyServer.Contains('@', StringComparison.Ordinal);

    public bool EquivalentTo(WindowsProxyState other)
    {
        return (Flags & 0x0000000F) == (other.Flags & 0x0000000F) &&
               string.Equals(ProxyServer, other.ProxyServer, StringComparison.Ordinal) &&
               string.Equals(Bypass, other.Bypass, StringComparison.Ordinal) &&
               string.Equals(AutoConfigUrl ?? "", other.AutoConfigUrl ?? "", StringComparison.Ordinal);
    }
}

public sealed class SystemProxyBackup
{
    public string ServiceName { get; set; } = "LAN (WinINet)";
    public uint Flags { get; set; }
    public string ProxyServer { get; set; } = "";
    public string Bypass { get; set; } = "";
    public string? AutoConfigUrl { get; set; }
    public DateTime CreatedAt { get; set; }

    [JsonIgnore]
    public WindowsProxyState State => new()
    {
        Flags = Flags,
        ProxyServer = ProxyServer,
        Bypass = Bypass,
        AutoConfigUrl = AutoConfigUrl,
    };
}

public sealed class SystemProxyException : Exception
{
    public SystemProxyException(string message) : base(L10n.T(message))
    {
    }

    public SystemProxyException(string russian, string english) : base(L10n.S(russian, english))
    {
    }
}

public interface ISystemProxyBackend
{
    WindowsProxyState Read();
    void Write(WindowsProxyState state);
}

/// <summary>
/// Applies a temporary system-wide HTTP/HTTPS/SOCKS proxy pointing at the
/// loopback router. Windows stores this per user in WinINet; the pre-existing
/// configuration is saved to disk before the first change and restored afterwards.
/// </summary>
public sealed class SystemProxyManager
{
    public const string ServiceName = "LAN (WinINet)";
    public const uint PROXY_TYPE_DIRECT = 0x1;
    public const uint PROXY_TYPE_PROXY = 0x2;
    public const uint PROXY_TYPE_AUTO_PROXY_URL = 0x4;
    public const uint PROXY_TYPE_AUTO_DETECT = 0x8;

    public string BackupURL { get; }

    private readonly ISystemProxyBackend _backend;

    public SystemProxyManager(string backupPath, ISystemProxyBackend? backend = null)
    {
        BackupURL = backupPath;
        _backend = backend ?? new WinInetProxyBackend();
    }

    public bool HasPendingBackup() => File.Exists(BackupURL);

    public SystemProxyBackup? LoadBackup()
    {
        if (!File.Exists(BackupURL)) return null;
        var json = File.ReadAllText(BackupURL);
        var backup = JsonSerializer.Deserialize<SystemProxyBackup>(json, JsonOptions());
        if (backup == null) return null;
        return backup;
    }

    private static JsonSerializerOptions JsonOptions()
    {
        return new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            WriteIndented = true,
            ReadCommentHandling = JsonCommentHandling.Skip,
        };
    }

    private void WriteBackup(SystemProxyBackup backup)
    {
        var directory = Path.GetDirectoryName(BackupURL);
        if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
        var json = JsonSerializer.Serialize(backup, JsonOptions());
        var temporary = BackupURL + ".tmp";
        File.WriteAllText(temporary, json);
        File.Move(temporary, BackupURL, overwrite: true);
    }

    /// <summary>Applies the loopback proxy. Returns the saved original configuration.
    /// If anything fails, the original configuration is restored before throwing.</summary>
    public SystemProxyBackup Apply(ushort port)
    {
        if (HasPendingBackup())
        {
            RestoreFromBackup();
        }

        WindowsProxyState original;
        try
        {
            original = _backend.Read();
        }
        catch (Exception error)
        {
            throw new SystemProxyException(
                $"Не удалось прочитать настройки системного прокси: {error.Message}",
                $"Could not read the system proxy settings: {error.Message}");
        }

        if (original.IsAuthenticatedProxy)
        {
            throw new SystemProxyException(
                "В системном прокси Windows уже включена авторизация. Отключите его вручную в параметрах прокси Windows, чтобы приложение могло безопасно сохранить и восстановить настройки.",
                "The Windows system proxy already has authentication enabled. Disable it manually in the Windows proxy settings so the app can safely save and restore your settings.");
        }

        var backup = new SystemProxyBackup
        {
            ServiceName = ServiceName,
            Flags = original.Flags,
            ProxyServer = original.ProxyServer,
            Bypass = original.Bypass,
            AutoConfigUrl = original.AutoConfigUrl,
            CreatedAt = DateTime.UtcNow,
        };

        try
        {
            WriteBackup(backup);
        }
        catch (Exception error)
        {
            throw new SystemProxyException(
                $"Не удалось сохранить резервную копию прокси: {error.Message}",
                $"Could not save the proxy backup: {error.Message}");
        }

        try
        {
            _backend.Write(AppliedState(port));
            VerifyApplied(port);
        }
        catch
        {
            try
            {
                RestoreBackup(backup);
            }
            catch
            {
                // The original failure is more useful; the backup stays on disk.
            }
            throw;
        }
        return backup;
    }

    public static WindowsProxyState AppliedState(ushort port)
    {
        return new WindowsProxyState
        {
            Flags = PROXY_TYPE_DIRECT | PROXY_TYPE_PROXY,
            ProxyServer = FormatProxyServer(port),
            Bypass = DefaultBypass,
            AutoConfigUrl = "",
        };
    }

    public static string FormatProxyServer(ushort port) =>
        $"http=127.0.0.1:{port};https=127.0.0.1:{port};socks=127.0.0.1:{port}";

    public static string DefaultBypass => "127.0.0.1;localhost;[::1]";

    /// <summary>Restores the saved configuration and removes the backup on success.
    /// Returns true when a backup existed.</summary>
    public bool RestoreFromBackup()
    {
        var backup = LoadBackup();
        if (backup == null) return false;
        RestoreBackup(backup);
        return true;
    }

    private void RestoreBackup(SystemProxyBackup backup)
    {
        try
        {
            _backend.Write(backup.State);
            var current = _backend.Read();
            if (!current.EquivalentTo(backup.State))
            {
                throw new SystemProxyException(
                    "Не удалось вернуть прежние настройки прокси: система сохранила другие значения.",
                    "Could not restore the previous proxy settings: the system kept different values.");
            }
        }
        catch (SystemProxyException)
        {
            throw;
        }
        catch (Exception error)
        {
            throw new SystemProxyException(
                $"Не удалось вернуть прежние настройки прокси: {error.Message}",
                $"Could not restore the previous proxy settings: {error.Message}");
        }

        try
        {
            File.Delete(BackupURL);
        }
        catch
        {
            // A leftover backup is harmless: it still holds the correct values
            // and will be restored on the next launch.
        }
    }

    private void VerifyApplied(ushort port)
    {
        var expected = AppliedState(port);
        var current = _backend.Read();
        var expectedFlags = PROXY_TYPE_DIRECT | PROXY_TYPE_PROXY;
        var currentFlags = current.Flags & 0x0000000F;
        if (currentFlags != expectedFlags ||
            !string.Equals(current.ProxyServer, expected.ProxyServer, StringComparison.Ordinal) ||
            !string.Equals(current.Bypass, expected.Bypass, StringComparison.Ordinal))
        {
            throw new SystemProxyException(
                $"Не удалось применить системный прокси: он не указывает на 127.0.0.1:{port}.",
                $"Could not apply the system proxy: it does not point to 127.0.0.1:{port}.");
        }
    }
}

/// <summary>
/// WinINet per-connection proxy options. This is the same data the Windows
/// Settings app edits; using the API keeps PAC, auto-detection and manual proxy
/// values consistent and notifies running applications.
/// </summary>
public sealed class WinInetProxyBackend : ISystemProxyBackend
{
    public const uint PROXY_TYPE_DIRECT = 0x1;
    public const uint PROXY_TYPE_PROXY = 0x2;
    public const uint PROXY_TYPE_AUTO_PROXY_URL = 0x4;
    public const uint PROXY_TYPE_AUTO_DETECT = 0x8;

    private const int INTERNET_OPTION_REFRESH = 37;
    private const int INTERNET_OPTION_SETTINGS_CHANGED = 39;
    private const int INTERNET_OPTION_PER_CONNECTION_OPTION = 75;

    private const int INTERNET_PER_CONN_FLAGS = 1;
    private const int INTERNET_PER_CONN_PROXY_SERVER = 2;
    private const int INTERNET_PER_CONN_PROXY_BYPASS = 3;
    private const int INTERNET_PER_CONN_AUTOCONFIG_URL = 4;

    [StructLayout(LayoutKind.Sequential)]
    private struct INTERNET_PER_CONN_OPTION_LISTW
    {
        public int dwSize;
        public IntPtr pszConnection;
        public int dwOptionCount;
        public int dwOptionError;
        public IntPtr pOptions;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct INTERNET_PER_CONN_OPTIONW
    {
        public int dwOption;
        public IntPtr Value;
    }

    [DllImport("wininet.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool InternetQueryOptionW(
        IntPtr hInternet,
        int dwOption,
        ref INTERNET_PER_CONN_OPTION_LISTW lpBuffer,
        ref int lpdwBufferLength);

    [DllImport("wininet.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool InternetSetOptionW(
        IntPtr hInternet,
        int dwOption,
        ref INTERNET_PER_CONN_OPTION_LISTW lpBuffer,
        int dwBufferLength);

    [DllImport("wininet.dll", SetLastError = true)]
    private static extern bool InternetSetOptionW(
        IntPtr hInternet,
        int dwOption,
        IntPtr lpBuffer,
        int dwBufferLength);

    [DllImport("kernel32.dll", ExactSpelling = true)]
    private static extern IntPtr GlobalFree(IntPtr hMem);

    public WindowsProxyState Read()
    {
        var optionSize = Marshal.SizeOf<INTERNET_PER_CONN_OPTIONW>();
        var optionsPtr = Marshal.AllocHGlobal(optionSize * 4);
        try
        {
            for (var i = 0; i < 4; i++)
            {
                var option = new INTERNET_PER_CONN_OPTIONW
                {
                    dwOption = i switch
                    {
                        0 => INTERNET_PER_CONN_FLAGS,
                        1 => INTERNET_PER_CONN_PROXY_SERVER,
                        2 => INTERNET_PER_CONN_PROXY_BYPASS,
                        _ => INTERNET_PER_CONN_AUTOCONFIG_URL,
                    },
                    Value = IntPtr.Zero,
                };
                Marshal.StructureToPtr(option, IntPtr.Add(optionsPtr, i * optionSize), false);
            }

            var list = new INTERNET_PER_CONN_OPTION_LISTW
            {
                dwSize = Marshal.SizeOf<INTERNET_PER_CONN_OPTION_LISTW>(),
                pszConnection = IntPtr.Zero,
                dwOptionCount = 4,
                dwOptionError = 0,
                pOptions = optionsPtr,
            };
            var size = list.dwSize;
            if (!InternetQueryOptionW(IntPtr.Zero, INTERNET_OPTION_PER_CONNECTION_OPTION, ref list, ref size))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error());
            }

            uint flags = 0;
            string proxy = "";
            string bypass = "";
            string? autoConfigUrl = null;

            for (var i = 0; i < 4; i++)
            {
                var option = Marshal.PtrToStructure<INTERNET_PER_CONN_OPTIONW>(IntPtr.Add(optionsPtr, i * optionSize));
                try
                {
                    switch (option.dwOption)
                    {
                        case INTERNET_PER_CONN_FLAGS:
                            flags = (uint)option.Value.ToInt64();
                            break;
                        case INTERNET_PER_CONN_PROXY_SERVER:
                            proxy = option.Value == IntPtr.Zero ? "" : Marshal.PtrToStringUni(option.Value) ?? "";
                            break;
                        case INTERNET_PER_CONN_PROXY_BYPASS:
                            bypass = option.Value == IntPtr.Zero ? "" : Marshal.PtrToStringUni(option.Value) ?? "";
                            break;
                        case INTERNET_PER_CONN_AUTOCONFIG_URL:
                            autoConfigUrl = option.Value == IntPtr.Zero ? null : Marshal.PtrToStringUni(option.Value);
                            break;
                    }
                }
                finally
                {
                    // String options returned by InternetQueryOption are allocated
                    // with GlobalAlloc and must be freed by the caller.
                    if (option.dwOption != INTERNET_PER_CONN_FLAGS && option.Value != IntPtr.Zero)
                    {
                        GlobalFree(option.Value);
                    }
                }
            }

            return new WindowsProxyState
            {
                Flags = flags,
                ProxyServer = proxy,
                Bypass = bypass,
                AutoConfigUrl = autoConfigUrl,
            };
        }
        finally
        {
            Marshal.FreeHGlobal(optionsPtr);
        }
    }

    public void Write(WindowsProxyState state)
    {
        var optionSize = Marshal.SizeOf<INTERNET_PER_CONN_OPTIONW>();
        var optionsPtr = Marshal.AllocHGlobal(optionSize * 4);
        var allocations = new List<IntPtr>();
        try
        {
            var proxyPtr = AllocateString(state.ProxyServer ?? "", allocations);
            var bypassPtr = AllocateString(state.Bypass ?? "", allocations);
            var autoConfigPtr = AllocateString(state.AutoConfigUrl ?? "", allocations);

            void SetOption(int index, int option, IntPtr value)
            {
                var data = new INTERNET_PER_CONN_OPTIONW { dwOption = option, Value = value };
                Marshal.StructureToPtr(data, IntPtr.Add(optionsPtr, index * optionSize), false);
            }

            SetOption(0, INTERNET_PER_CONN_FLAGS, (IntPtr)state.Flags);
            SetOption(1, INTERNET_PER_CONN_PROXY_SERVER, proxyPtr);
            SetOption(2, INTERNET_PER_CONN_PROXY_BYPASS, bypassPtr);
            SetOption(3, INTERNET_PER_CONN_AUTOCONFIG_URL, autoConfigPtr);

            var list = new INTERNET_PER_CONN_OPTION_LISTW
            {
                dwSize = Marshal.SizeOf<INTERNET_PER_CONN_OPTION_LISTW>(),
                pszConnection = IntPtr.Zero,
                dwOptionCount = 4,
                dwOptionError = 0,
                pOptions = optionsPtr,
            };
            if (!InternetSetOptionW(IntPtr.Zero, INTERNET_OPTION_PER_CONNECTION_OPTION, ref list, list.dwSize))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error());
            }
        }
        finally
        {
            FreeAllocations(allocations);
            Marshal.FreeHGlobal(optionsPtr);
        }

        // Tell WinINet applications that the settings changed.
        InternetSetOptionW(IntPtr.Zero, INTERNET_OPTION_SETTINGS_CHANGED, IntPtr.Zero, 0);
        InternetSetOptionW(IntPtr.Zero, INTERNET_OPTION_REFRESH, IntPtr.Zero, 0);
    }

    private static IntPtr AllocateString(string value, List<IntPtr> allocations)
    {
        var pointer = Marshal.StringToHGlobalUni(value);
        allocations.Add(pointer);
        return pointer;
    }

    private static void FreeAllocations(List<IntPtr> allocations)
    {
        foreach (var pointer in allocations)
        {
            Marshal.FreeHGlobal(pointer);
        }
    }
}
