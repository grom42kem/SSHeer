using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace SSHeer.Core;

public sealed class SourceAppInfo
{
    public int Pid { get; }
    public string ProcessPath { get; }
    public string DisplayName { get; }
    public string? BundleID { get; }
    public bool IsSelected { get; }
    public string? SelectedName { get; }
    public RoutingMode? RoutingMode { get; }

    public SourceAppInfo(
        int pid,
        string processPath,
        string displayName,
        string? bundleID,
        bool isSelected,
        string? selectedName,
        RoutingMode? routingMode = null)
    {
        Pid = pid;
        ProcessPath = processPath;
        DisplayName = displayName;
        BundleID = bundleID;
        IsSelected = isSelected;
        SelectedName = selectedName;
        RoutingMode = routingMode;
    }
}

public interface ISourceAppResolver
{
    SourceAppInfo? Resolve(ushort clientPort);
    void UpdateSelection(IReadOnlyList<SelectedApp> apps);
    IReadOnlyList<SelectedApp> Selection();
}

/// <summary>
/// Maps a loopback proxy connection back to the Windows application that owns it.
/// The owner PID is read from the kernel TCP table (GetExtendedTcpTable), then the
/// executable path and parent chain are resolved (covering browser and Electron
/// helper processes). Only APIs available to a regular, non-root user are used.
/// </summary>
public sealed class SourceAppResolver : ISourceAppResolver
{
    private readonly object _gate = new();
    private List<SelectedApp> _selectedApps = new();
    private readonly WindowsProcessTable _processTable = new();

    public SourceAppResolver(IEnumerable<SelectedApp>? selectedApps = null)
    {
        _selectedApps = selectedApps?.ToList() ?? new List<SelectedApp>();
    }

    public void UpdateSelection(IReadOnlyList<SelectedApp> apps)
    {
        lock (_gate)
        {
            _selectedApps = apps.ToList();
        }
    }

    public IReadOnlyList<SelectedApp> Selection()
    {
        lock (_gate)
        {
            return _selectedApps.ToArray();
        }
    }

    public SourceAppInfo? Resolve(ushort clientPort)
    {
        IReadOnlyList<SelectedApp> selection;
        lock (_gate)
        {
            selection = _selectedApps.ToArray();
        }
        if (selection.Count == 0) return null;

        var rootPids = TcpOwnerLookup.PidsForLocalPort(clientPort);
        if (rootPids.Count == 0) return null;

        SourceAppInfo? firstUnselected = null;
        foreach (var rootPid in rootPids)
        {
            var identities = _processTable.CollectIdentities(rootPid);
            if (identities.Count == 0) continue;

            foreach (var identity in identities)
            {
                var selected = selection.FirstOrDefault(app => Matches(app, identity.Path));
                if (selected != null)
                {
                    return new SourceAppInfo(
                        rootPid,
                        identities[0].Path,
                        selected.Name,
                        string.IsNullOrEmpty(selected.BundleID) ? null : selected.BundleID,
                        isSelected: true,
                        selectedName: selected.Name,
                        routingMode: selected.RoutingMode);
                }
            }

            var primary = identities[0];
            firstUnselected ??= new SourceAppInfo(
                rootPid,
                primary.Path,
                Path.GetFileName(primary.Path) is { Length: > 0 } name
                    ? name
                    : L10n.T("Неизвестное приложение"),
                bundleID: null,
                isSelected: false,
                selectedName: null);
        }
        return firstUnselected;
    }

    private static bool Matches(SelectedApp selected, string identityPath)
    {
        if (string.IsNullOrEmpty(selected.Path) || string.IsNullOrEmpty(identityPath)) return false;
        if (string.Equals(selected.Path, identityPath, StringComparison.OrdinalIgnoreCase)) return true;

        // On Windows an application is often more than one executable in the same
        // installation directory (Chrome and Chromium helpers, plugin-container,
        // Electron children, WebView2 processes). Treat those as the same app.
        if (!IsSameDirectoryHelper(selected.Path, identityPath)) return false;

        return true;
    }

    private static bool IsSameDirectoryHelper(string selectedPath, string identityPath)
    {
        try
        {
            var selectedDir = Path.GetDirectoryName(Path.GetFullPath(selectedPath));
            var identityDir = Path.GetDirectoryName(Path.GetFullPath(identityPath));
            if (selectedDir == null || identityDir == null) return false;
            if (!string.Equals(selectedDir, identityDir, StringComparison.OrdinalIgnoreCase)) return false;

            // Never treat a shared Windows directory as an application directory:
            // selecting curl.exe from System32 must not capture every system process.
            if (IsUnderDirectory(identityDir, Environment.GetFolderPath(Environment.SpecialFolder.Windows)))
            {
                return false;
            }
            if (string.Equals(identityDir, Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), StringComparison.OrdinalIgnoreCase) ||
                string.Equals(identityDir, Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static bool IsUnderDirectory(string directory, string parent)
    {
        if (string.IsNullOrEmpty(parent)) return false;
        var normalizedParent = Path.GetFullPath(parent).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var normalizedDir = Path.GetFullPath(directory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        return normalizedDir.Equals(normalizedParent, StringComparison.OrdinalIgnoreCase) ||
               normalizedDir.StartsWith(normalizedParent + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }
}

internal sealed class ProcessIdentity
{
    public int Pid { get; }
    public string Path { get; }

    public ProcessIdentity(int pid, string path)
    {
        Pid = pid;
        Path = path;
    }
}

/// <summary>Process table lookups with a short cache (parent map and image paths).</summary>
internal sealed class WindowsProcessTable
{
    private readonly object _gate = new();
    private Dictionary<int, int> _parents = new();
    private Dictionary<int, string> _names = new();
    private DateTime _snapshotAt = DateTime.MinValue;
    private readonly Dictionary<int, CacheEntry> _pathCache = new();

    private readonly record struct CacheEntry(string? Path, DateTime At);

    public List<ProcessIdentity> CollectIdentities(int rootPid)
    {
        EnsureSnapshot();
        var result = new List<ProcessIdentity>();
        var seen = new HashSet<int>();
        var queue = new Queue<int>();
        queue.Enqueue(rootPid);

        for (var depth = 0; depth < 5 && queue.Count > 0; depth++)
        {
            var next = new Queue<int>();
            while (queue.Count > 0)
            {
                var pid = queue.Dequeue();
                if (pid <= 0 || !seen.Add(pid)) continue;

                var path = ProcessPath(pid);
                if (!string.IsNullOrEmpty(path))
                {
                    result.Add(new ProcessIdentity(pid, path));
                }

                if (ParentOf(pid) is int parent && parent > 1 && !seen.Contains(parent))
                {
                    next.Enqueue(parent);
                }
            }
            queue = next;
        }
        return result;
    }

    private void EnsureSnapshot()
    {
        lock (_gate)
        {
            if (DateTime.UtcNow - _snapshotAt < TimeSpan.FromMilliseconds(600) && _parents.Count > 0) return;

            var parents = new Dictionary<int, int>();
            var names = new Dictionary<int, string>();
            var snapshot = NativeMethods.CreateToolhelp32Snapshot(NativeMethods.TH32CS_SNAPPROCESS, 0);
            if (snapshot != IntPtr.Zero && snapshot != new IntPtr(-1))
            {
                try
                {
                    var entry = new NativeMethods.PROCESSENTRY32W
                    {
                        dwSize = (uint)Marshal.SizeOf<NativeMethods.PROCESSENTRY32W>(),
                    };
                    if (NativeMethods.Process32FirstW(snapshot, ref entry))
                    {
                        do
                        {
                            var pid = (int)entry.th32ProcessID;
                            parents[pid] = (int)entry.th32ParentProcessID;
                            names[pid] = entry.szExeFile;
                        } while (NativeMethods.Process32NextW(snapshot, ref entry));
                    }
                }
                finally
                {
                    NativeMethods.CloseHandle(snapshot);
                }
            }

            _parents = parents;
            _names = names;
            _snapshotAt = DateTime.UtcNow;
        }
    }

    private int? ParentOf(int pid)
    {
        lock (_gate)
        {
            return _parents.TryGetValue(pid, out var parent) ? parent : null;
        }
    }

    private string? ProcessPath(int pid)
    {
        lock (_gate)
        {
            if (_pathCache.TryGetValue(pid, out var cached) &&
                DateTime.UtcNow - cached.At < TimeSpan.FromSeconds(5))
            {
                return cached.Path;
            }
        }

        var path = QueryProcessPath(pid);
        lock (_gate)
        {
            _pathCache[pid] = new CacheEntry(path, DateTime.UtcNow);
        }
        return path;
    }

    private static string? QueryProcessPath(int pid)
    {
        var handle = NativeMethods.OpenProcess(NativeMethods.PROCESS_QUERY_LIMITED_INFORMATION, false, (uint)pid);
        if (handle == IntPtr.Zero) return null;
        try
        {
            var capacity = 32768u;
            var buffer = new StringBuilder((int)capacity);
            if (!NativeMethods.QueryFullProcessImageNameW(handle, 0, buffer, ref capacity)) return null;
            return buffer.ToString();
        }
        finally
        {
            NativeMethods.CloseHandle(handle);
        }
    }
}

internal static class TcpOwnerLookup
{
    private const int AF_INET = 2;
    private const int TCP_TABLE_OWNER_PID_ALL = 5;
    private const uint ERROR_INSUFFICIENT_BUFFER = 122;
    private const uint ERROR_SUCCESS = 0;
    private const int ESTABLISHED = 5;
    private const int ROW_SIZE = 24;

    [StructLayout(LayoutKind.Sequential)]
    private struct MIB_TCPROW_OWNER_PID
    {
        public uint State;
        public uint LocalAddr;
        public uint LocalPort;
        public uint RemoteAddr;
        public uint RemotePort;
        public uint OwningPid;
    }

    [DllImport("iphlpapi.dll", SetLastError = true)]
    private static extern uint GetExtendedTcpTable(
        IntPtr pTcpTable,
        ref int dwOutBufLen,
        bool sort,
        int ipVersion,
        int tableClass,
        uint reserved);

    public static List<int> PidsForLocalPort(ushort localPort)
    {
        var result = new List<int>();
        try
        {
            var size = 0;
            var first = GetExtendedTcpTable(IntPtr.Zero, ref size, false, AF_INET, TCP_TABLE_OWNER_PID_ALL, 0);
            if (first != ERROR_INSUFFICIENT_BUFFER || size <= 0) return result;

            var buffer = Marshal.AllocHGlobal(size);
            try
            {
                var status = GetExtendedTcpTable(buffer, ref size, false, AF_INET, TCP_TABLE_OWNER_PID_ALL, 0);
                if (status != ERROR_SUCCESS) return result;

                var rowCount = Marshal.ReadInt32(buffer);
                var rowPtr = IntPtr.Add(buffer, 4);
                for (var i = 0; i < rowCount; i++)
                {
                    var row = Marshal.PtrToStructure<MIB_TCPROW_OWNER_PID>(IntPtr.Add(rowPtr, i * ROW_SIZE));
                    if ((int)row.State != ESTABLISHED) continue;
                    var port = (ushort)((row.LocalPort & 0xFF) << 8 | (row.LocalPort >> 8) & 0xFF);
                    if (port != localPort) continue;
                    var pid = (int)row.OwningPid;
                    if (pid > 0 && !result.Contains(pid)) result.Add(pid);
                }
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }
        catch
        {
            // Attribution is best-effort: unattributed traffic simply goes direct.
        }
        return result;
    }
}

internal static class NativeMethods
{
    public const uint TH32CS_SNAPPROCESS = 0x00000002;
    public const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct PROCESSENTRY32W
    {
        public uint dwSize;
        public uint cntUsage;
        public uint th32ProcessID;
        public IntPtr th32DefaultHeapID;
        public uint th32ModuleID;
        public uint cntThreads;
        public uint th32ParentProcessID;
        public int pcPriClassBase;
        public uint dwFlags;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string szExeFile;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern IntPtr CreateToolhelp32Snapshot(uint dwFlags, uint th32ProcessID);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern bool Process32FirstW(IntPtr hSnapshot, ref PROCESSENTRY32W lppe);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern bool Process32NextW(IntPtr hSnapshot, ref PROCESSENTRY32W lppe);

    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern bool CloseHandle(IntPtr hObject);

    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern IntPtr OpenProcess(uint dwDesiredAccess, bool bInheritHandle, uint dwProcessId);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern bool QueryFullProcessImageNameW(
        IntPtr hProcess,
        uint dwFlags,
        StringBuilder lpExeName,
        ref uint lpdwSize);
}
