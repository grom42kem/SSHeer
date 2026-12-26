using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace SSHeer;

/// <summary>
/// Gives the taskbar a high-resolution window icon. WPF sets ICON_SMALL from a
/// 16 px bitmap; on Windows 11 an unpinned taskbar button can use that small
/// icon directly, which makes the app look noticeably smaller than its
/// neighbours. Setting both the small and large window icons to the shell's
/// large executable icon keeps the taskbar icon at the same visual size as
/// other applications.
/// </summary>
public static class WindowIcon
{
    private const int WM_SETICON = 0x0080;
    private const int ICON_SMALL = 0;
    private const int ICON_BIG = 1;
    private const int ICON_SMALL2 = 2;

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern uint ExtractIconEx(
        string lpszFile,
        int nIconIndex,
        out IntPtr phiconLarge,
        out IntPtr phiconSmall,
        uint nIcons);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr hIcon);

    private static IntPtr _largeIcon;
    private static bool _loaded;

    public static void Apply(Window window)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero) return;
        Load();
        if (_largeIcon == IntPtr.Zero) return;

        SendMessage(hwnd, WM_SETICON, (IntPtr)ICON_BIG, _largeIcon);
        SendMessage(hwnd, WM_SETICON, (IntPtr)ICON_SMALL, _largeIcon);
        SendMessage(hwnd, WM_SETICON, (IntPtr)ICON_SMALL2, _largeIcon);
    }

    private static void Load()
    {
        if (_loaded) return;
        _loaded = true;
        var executable = Environment.ProcessPath;
        if (string.IsNullOrEmpty(executable)) return;
        if (ExtractIconEx(executable, 0, out var large, out var small, 1) > 0)
        {
            _largeIcon = large;
            if (small != IntPtr.Zero) DestroyIcon(small);
        }
    }
}
