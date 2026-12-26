using System.Diagnostics;
using System.Globalization;
using Microsoft.Win32;

namespace SSHeer.Core;

public sealed class InstalledApp
{
    public string Path { get; }
    public string Name { get; }
    public string BundleID { get; }

    public InstalledApp(string path, string name, string bundleID)
    {
        Path = path;
        Name = name;
        BundleID = bundleID;
    }

    public InstalledApp(SelectedApp selected) : this(selected.Path, selected.Name, selected.BundleID)
    {
    }
}

/// <summary>
/// Windows application discovery. Shortcuts in the Start Menu are the desktop
/// equivalent of /Applications bundles; registered "App Paths" catch applications
/// without shortcuts. The optional system list adds executables from
/// C:\Windows\System32 (useful for curl and PowerShell).
/// </summary>
public static class AppDiscovery
{
    public static List<InstalledApp> Scan(bool includeSystemApps)
    {
        var ownPath = Environment.ProcessPath ?? "";
        var found = new Dictionary<string, InstalledApp>(StringComparer.OrdinalIgnoreCase);

        void Add(string rawPath, string? preferredName = null)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(rawPath)) return;
                var expanded = Environment.ExpandEnvironmentVariables(rawPath.Trim().Trim('"'));
                if (expanded.Length == 0) return;
                var path = System.IO.Path.GetFullPath(expanded);
                if (!path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return;
                if (!File.Exists(path)) return;
                if (string.Equals(path, ownPath, StringComparison.OrdinalIgnoreCase)) return;
                if (found.ContainsKey(path)) return;

                var name = preferredName?.Trim();
                if (string.IsNullOrEmpty(name))
                {
                    name = ReadFileDescription(path) ?? System.IO.Path.GetFileNameWithoutExtension(path);
                }
                if (string.IsNullOrEmpty(name)) return;
                found[path] = new InstalledApp(path, name, "");
            }
            catch
            {
                // A single unreadable shortcut must not abort discovery.
            }
        }

        foreach (var root in StartMenuRoots())
        {
            try
            {
                if (!Directory.Exists(root)) continue;
                foreach (var lnk in Directory.EnumerateFiles(root, "*.lnk", SearchOption.AllDirectories))
                {
                    try
                    {
                        var attributes = File.GetAttributes(lnk);
                        if ((attributes & FileAttributes.Hidden) != 0) continue;
                    }
                    catch
                    {
                        continue;
                    }

                    var shortcutName = System.IO.Path.GetFileNameWithoutExtension(lnk);
                    if (LooksLikeUninstaller(shortcutName)) continue;
                    var shortcut = ReadShortcut(lnk);
                    if (shortcut == null) continue;
                    if (LooksLikeUninstaller(System.IO.Path.GetFileName(shortcut.Value.Target), shortcut.Value.Arguments)) continue;
                    Add(shortcut.Value.Target, shortcutName);
                }
            }
            catch
            {
                // Ignore an inaccessible Start Menu root.
            }
        }

        foreach (var hive in new[] { Registry.CurrentUser, Registry.LocalMachine })
        {
            try
            {
                using var key = hive.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths");
                if (key == null) continue;
                foreach (var subName in key.GetSubKeyNames())
                {
                    using var sub = key.OpenSubKey(subName);
                    if (sub?.GetValue(null) is not string target) continue;
                    var display = ReadFileDescription(target) ?? System.IO.Path.GetFileNameWithoutExtension(subName);
                    Add(target, display);
                }
            }
            catch
            {
                // Ignore registry access failures.
            }
        }

        if (includeSystemApps)
        {
            // Windows has no /System/Applications equivalent: the useful built-in
            // network tools are a handful of executables, while Store apps run in
            // AppContainers and cannot use a loopback proxy without an exemption.
            var system32 = Environment.SystemDirectory;
            var tools = new (string File, string Name)[]
            {
                ("curl.exe", "curl"),
                ("cmd.exe", "Command Prompt"),
                ("wsl.exe", "Windows Subsystem for Linux"),
                ("ftp.exe", "FTP"),
                ("certutil.exe", "certutil"),
                ("bitsadmin.exe", "bitsadmin"),
                ("notepad.exe", "Notepad"),
                ("mstsc.exe", "Remote Desktop Connection"),
            };
            foreach (var (file, name) in tools)
            {
                var path = System.IO.Path.Combine(system32, file);
                if (File.Exists(path)) Add(path, name);
            }
            var powershell = System.IO.Path.Combine(system32, "WindowsPowerShell", "v1.0", "powershell.exe");
            if (File.Exists(powershell)) Add(powershell, "Windows PowerShell");
            var pwsh = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "PowerShell", "7", "pwsh.exe");
            if (File.Exists(pwsh)) Add(pwsh, "PowerShell 7");
        }

        var list = found.Values.ToList();
        list.Sort((a, b) =>
        {
            var byName = string.Compare(a.Name, b.Name, CultureInfo.CurrentCulture, CompareOptions.IgnoreCase);
            return byName != 0 ? byName : string.Compare(a.Path, b.Path, StringComparison.OrdinalIgnoreCase);
        });
        return list;
    }

    private static IEnumerable<string> StartMenuRoots()
    {
        var common = Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu);
        var user = Environment.GetFolderPath(Environment.SpecialFolder.StartMenu);
        if (!string.IsNullOrEmpty(common)) yield return System.IO.Path.Combine(common, "Programs");
        if (!string.IsNullOrEmpty(user)) yield return System.IO.Path.Combine(user, "Programs");
    }

    private static bool LooksLikeUninstaller(string name, string? arguments = null)
    {
        var lower = name.ToLowerInvariant();
        if (lower.StartsWith("uninstall", StringComparison.Ordinal) ||
            lower.StartsWith("удалить", StringComparison.Ordinal) ||
            lower.StartsWith("деинсталл", StringComparison.Ordinal) ||
            lower.Contains("uninstall", StringComparison.Ordinal) ||
            lower.Contains("деинсталл", StringComparison.Ordinal))
        {
            return true;
        }
        if (arguments != null && arguments.Contains("uninstall", StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    private static (string Target, string Arguments)? ReadShortcut(string lnkPath)
    {
        try
        {
            var shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType == null) return null;
            dynamic shell = Activator.CreateInstance(shellType)!;
            dynamic shortcut = shell.CreateShortcut(lnkPath);
            string target = shortcut.TargetPath;
            string arguments = shortcut.Arguments;
            if (string.IsNullOrWhiteSpace(target)) return null;
            return (target, arguments ?? "");
        }
        catch
        {
            return null;
        }
    }

    public static string? ReadFileDescription(string path)
    {
        try
        {
            var info = FileVersionInfo.GetVersionInfo(path);
            var description = info.FileDescription?.Trim();
            return string.IsNullOrEmpty(description) ? null : description;
        }
        catch
        {
            return null;
        }
    }

    public static string NameForExecutable(string path)
    {
        return ReadFileDescription(path) ?? System.IO.Path.GetFileNameWithoutExtension(path);
    }
}
