using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;
using SSHeer.Core;

namespace SSHeer;

public sealed class Palette
{
    public Color Background { get; }
    public Color Sidebar { get; }
    public Color Card { get; }
    public Color Elevated { get; }
    public Color Border { get; }
    public Color BorderStrong { get; }
    public Color TextPrimary { get; }
    public Color TextSecondary { get; }
    public Color TextTertiary { get; }
    public Color Accent { get; }
    public Color AccentSecond { get; }
    public Color AccentSoft { get; }
    public Color Success { get; }
    public Color Warning { get; }
    public Color Danger { get; }
    public Color Field { get; }
    public Color Hover { get; }
    public Color SelectedRow { get; }
    public Color ShadowColor { get; }
    public Color OnAccent { get; }
    public double ShadowOpacity { get; }

    public Brush BackgroundBrush { get; }
    public Brush SidebarBrush { get; }
    public Brush CardBrush { get; }
    public Brush ElevatedBrush { get; }
    public Brush BorderBrush { get; }
    public Brush BorderStrongBrush { get; }
    public Brush TextPrimaryBrush { get; }
    public Brush TextSecondaryBrush { get; }
    public Brush TextTertiaryBrush { get; }
    public Brush AccentBrush { get; }
    public Brush AccentSecondBrush { get; }
    public Brush AccentSoftBrush { get; }
    public Brush SuccessBrush { get; }
    public Brush WarningBrush { get; }
    public Brush DangerBrush { get; }
    public Brush FieldBrush { get; }
    public Brush HoverBrush { get; }
    public Brush SelectedRowBrush { get; }
    public Brush OnAccentBrush { get; }
    public LinearGradientBrush AccentGradient { get; }
    public LinearGradientBrush AccentSecondGradient { get; }

    public Palette(
        Color background, Color sidebar, Color card, Color elevated, Color border, Color borderStrong,
        Color textPrimary, Color textSecondary, Color textTertiary, Color accent, Color accentSecond,
        Color accentSoft, Color success, Color warning, Color danger, Color field, Color hover,
        Color selectedRow, Color shadowColor, double shadowOpacity, Color onAccent)
    {
        Background = background;
        Sidebar = sidebar;
        Card = card;
        Elevated = elevated;
        Border = border;
        BorderStrong = borderStrong;
        TextPrimary = textPrimary;
        TextSecondary = textSecondary;
        TextTertiary = textTertiary;
        Accent = accent;
        AccentSecond = accentSecond;
        AccentSoft = accentSoft;
        Success = success;
        Warning = warning;
        Danger = danger;
        Field = field;
        Hover = hover;
        SelectedRow = selectedRow;
        ShadowColor = shadowColor;
        ShadowOpacity = shadowOpacity;
        OnAccent = onAccent;

        BackgroundBrush = Solid(background);
        SidebarBrush = Solid(sidebar);
        CardBrush = Solid(card);
        ElevatedBrush = Solid(elevated);
        BorderBrush = Solid(border);
        BorderStrongBrush = Solid(borderStrong);
        TextPrimaryBrush = Solid(textPrimary);
        TextSecondaryBrush = Solid(textSecondary);
        TextTertiaryBrush = Solid(textTertiary);
        AccentBrush = Solid(accent);
        AccentSecondBrush = Solid(accentSecond);
        AccentSoftBrush = Solid(accentSoft);
        SuccessBrush = Solid(success);
        WarningBrush = Solid(warning);
        DangerBrush = Solid(danger);
        FieldBrush = Solid(field);
        HoverBrush = Solid(hover);
        SelectedRowBrush = Solid(selectedRow);
        OnAccentBrush = Solid(onAccent);
        AccentGradient = Gradient(accent, accentSecond);
        AccentSecondGradient = Gradient(accentSecond, accent);
    }

    private static SolidColorBrush Solid(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    private static LinearGradientBrush Gradient(Color from, Color to)
    {
        var brush = new LinearGradientBrush(from, to, new Point(0, 0), new Point(1, 1));
        brush.Freeze();
        return brush;
    }

    public Color AlphaColor(Color color, double opacity)
    {
        return Color.FromArgb(
            (byte)Math.Clamp((int)Math.Round(opacity * 255), 0, 255), color.R, color.G, color.B);
    }

    public Brush Alpha(Color color, double opacity)
    {
        var brush = new SolidColorBrush(AlphaColor(color, opacity));
        brush.Freeze();
        return brush;
    }

    public Brush Alpha(Brush brush, double opacity)
    {
        if (brush is SolidColorBrush solid)
        {
            return Alpha(solid.Color, opacity);
        }
        return brush;
    }

    public Color ToneColor(StateTone tone) => tone switch
    {
        StateTone.Info => Accent,
        StateTone.Accent => Accent,
        StateTone.Success => Success,
        StateTone.Warning => Warning,
        StateTone.Danger => Danger,
        _ => TextTertiary,
    };

    public Brush ToneBrush(StateTone tone) => tone switch
    {
        StateTone.Info => AccentBrush,
        StateTone.Accent => AccentBrush,
        StateTone.Success => SuccessBrush,
        StateTone.Warning => WarningBrush,
        StateTone.Danger => DangerBrush,
        _ => TextTertiaryBrush,
    };

    public static Palette ForScheme(bool dark)
    {
        if (dark)
        {
            return new Palette(
                Hex(0x080D18), Hex(0x0C1222), Hex(0x11192C), Hex(0x172137), Hex(0x23304A), Hex(0x344465),
                Hex(0xF3F6FD), Hex(0x96A4BF), Hex(0x65738F), Hex(0x6A92FF), Hex(0x49C9EA), Hex(0x17294D),
                Hex(0x43DDA0), Hex(0xFFBC5E), Hex(0xFF6B78), Hex(0x0C1424), Hex(0x162138), Hex(0x182A4B),
                Colors.Black, 0.35, Colors.White);
        }
        return new Palette(
            Hex(0xF4F6FB), Hex(0xEDF1F9), Colors.White, Colors.White, Hex(0xDDE3EF), Hex(0xC6CFE1),
            Hex(0x111827), Hex(0x5D6B84), Hex(0x8B97AC), Hex(0x3F6BFF), Hex(0x2BB6DA), Hex(0xE7EDFF),
            Hex(0x159C68), Hex(0xC58014), Hex(0xDC4754), Hex(0xF6F8FC), Hex(0xE5EAF5), Hex(0xE4EBFF),
            Hex(0x1B2A4A), 0.07, Colors.White);
    }

    private static Color Hex(uint value) =>
        Color.FromRgb((byte)(value >> 16), (byte)(value >> 8), (byte)value);
}

public static class ThemeManager
{
    public static bool SystemIsDark()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            var value = key?.GetValue("AppsUseLightTheme");
            if (value != null)
            {
                return Convert.ToInt32(value) == 0;
            }
        }
        catch
        {
        }
        return false;
    }

    public static bool IsDark(ThemePreference preference) => preference switch
    {
        ThemePreference.Dark => true,
        ThemePreference.Light => false,
        _ => SystemIsDark(),
    };

    public static Palette PaletteFor(ThemePreference preference) => Palette.ForScheme(IsDark(preference));

    /// <summary>Switches the native title bar between light and dark.</summary>
    public static void ApplyTitleBarDark(Window window, bool dark)
    {
        try
        {
            var hwnd = new WindowInteropHelper(window).Handle;
            if (hwnd == IntPtr.Zero) return;
            var value = dark ? 1 : 0;
            // Attribute 20 is DWMWA_USE_IMMERSIVE_DARK_MODE on Windows 11 and
            // recent Windows 10; attribute 19 on older builds.
            if (DwmSetWindowAttribute(hwnd, 20, ref value, sizeof(int)) != 0)
            {
                DwmSetWindowAttribute(hwnd, 19, ref value, sizeof(int));
            }
        }
        catch
        {
        }
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
}
