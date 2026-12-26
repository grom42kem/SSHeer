using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using SSHeer.Core;

namespace SSHeer;

public static class Ui
{
    public static readonly FontFamily BodyFont = new("Segoe UI Variable Text, Segoe UI");
    public static readonly FontFamily DisplayFont = new("Segoe UI Variable Display, Segoe UI");
    public static readonly FontFamily MonoFont = new("Cascadia Mono, Consolas");
    public static readonly FontFamily IconFont = new(FindIconFont());

    private static string FindIconFont()
    {
        try
        {
            foreach (var candidate in new[] { "Segoe Fluent Icons", "Segoe MDL2 Assets" })
            {
                if (Fonts.SystemFontFamilies.Any(family =>
                        string.Equals(family.Source, candidate, StringComparison.OrdinalIgnoreCase)))
                {
                    return candidate;
                }
            }
        }
        catch
        {
        }
        return "Segoe MDL2 Assets";
    }

    public static TextBlock Text(
        string text,
        double size = 13,
        FontWeight? weight = null,
        Brush? foreground = null,
        FontFamily? family = null,
        bool wrap = false,
        double? lineHeight = null)
    {
        var block = new TextBlock
        {
            Text = text,
            FontSize = size,
            FontWeight = weight ?? FontWeights.Normal,
            FontFamily = family ?? BodyFont,
            Foreground = foreground ?? Brushes.Black,
            TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap,
        };
        if (wrap && lineHeight != null)
        {
            block.LineHeight = lineHeight.Value;
            block.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
        }
        return block;
    }

    public static TextBlock Mono(string text, double size = 11.5, FontWeight? weight = null, Brush? foreground = null) =>
        Text(text, size, weight, foreground, MonoFont);

    public static TextBlock Icon(string glyph, double size, Brush foreground)
    {
        var block = Text(glyph, size, FontWeights.Normal, foreground, IconFont);
        block.VerticalAlignment = VerticalAlignment.Center;
        block.HorizontalAlignment = HorizontalAlignment.Center;
        return block;
    }

    public static StackPanel V(double spacing, params FrameworkElement[] children) => Stack(Orientation.Vertical, spacing, children);

    public static StackPanel H(double spacing, params FrameworkElement[] children) => Stack(Orientation.Horizontal, spacing, children);

    public static StackPanel Stack(Orientation orientation, double spacing, params FrameworkElement[] children)
    {
        var panel = new StackPanel { Orientation = orientation };
        var first = true;
        foreach (var child in children)
        {
            if (!first && spacing > 0)
            {
                if (orientation == Orientation.Vertical)
                {
                    child.Margin = new Thickness(child.Margin.Left, child.Margin.Top + spacing,
                        child.Margin.Right, child.Margin.Bottom);
                }
                else
                {
                    child.Margin = new Thickness(child.Margin.Left + spacing, child.Margin.Top,
                        child.Margin.Right, child.Margin.Bottom);
                }
            }
            panel.Children.Add(child);
            first = false;
        }
        return panel;
    }

    public static Grid Columns(double gap, params (GridLength Width, FrameworkElement Child)[] columns)
    {
        var grid = new Grid();
        for (var i = 0; i < columns.Length; i++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = columns[i].Width });
            var child = columns[i].Child;
            if (i > 0 && gap > 0)
            {
                child.Margin = new Thickness(child.Margin.Left + gap, child.Margin.Top,
                    child.Margin.Right, child.Margin.Bottom);
            }
            Grid.SetColumn(child, i);
            grid.Children.Add(child);
        }
        return grid;
    }

    public static Grid Rows(double gap, params (GridLength Height, FrameworkElement Child)[] rows)
    {
        var grid = new Grid();
        for (var i = 0; i < rows.Length; i++)
        {
            grid.RowDefinitions.Add(new RowDefinition { Height = rows[i].Height });
            var child = rows[i].Child;
            if (i > 0 && gap > 0)
            {
                child.Margin = new Thickness(child.Margin.Left, child.Margin.Top + gap,
                    child.Margin.Right, child.Margin.Bottom);
            }
            Grid.SetRow(child, i);
            grid.Children.Add(child);
        }
        return grid;
    }

    public static Border Card(
        UIElement child,
        Palette palette,
        double padding = 20,
        double radius = 18,
        Brush? fill = null,
        Brush? stroke = null,
        bool shadow = true)
    {
        return new Border
        {
            Child = child,
            Padding = new Thickness(padding),
            Background = fill ?? palette.CardBrush,
            BorderBrush = stroke ?? palette.BorderBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(radius),
            Effect = shadow ? Shadow(palette) : null,
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };
    }

    public static DropShadowEffect Shadow(Palette palette, double blur = 16, double depth = 6)
    {
        return new DropShadowEffect
        {
            BlurRadius = blur,
            ShadowDepth = depth,
            Direction = 270,
            Color = palette.ShadowColor,
            Opacity = palette.ShadowOpacity,
            RenderingBias = RenderingBias.Performance,
        };
    }

    public static Border Divider(Palette palette, double opacity = 1)
    {
        return new Border
        {
            Height = 1,
            Background = palette.Alpha(palette.Border, opacity),
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };
    }

    public static UIElement SectionLabel(string text, string? icon, Palette palette)
    {
        var content = new StackPanel { Orientation = Orientation.Horizontal };
        if (!string.IsNullOrEmpty(icon))
        {
            var iconBlock = Icon(icon, 11, palette.AccentBrush);
            iconBlock.Margin = new Thickness(0, 0, 7, 0);
            content.Children.Add(iconBlock);
        }
        content.Children.Add(Text(L10n.T(text).ToUpperInvariant(), 10.5, FontWeights.Bold, palette.TextTertiaryBrush));
        return content;
    }

    public static Border Pill(string text, string? icon, Brush tint, Palette palette, bool mono = false)
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal };
        if (!string.IsNullOrEmpty(icon))
        {
            var iconBlock = Icon(icon, 9.5, tint);
            iconBlock.Margin = new Thickness(0, 0, 5, 0);
            panel.Children.Add(iconBlock);
        }
        panel.Children.Add(Text(L10n.T(text), 11.5, FontWeights.SemiBold, tint, mono ? MonoFont : BodyFont));
        return new Border
        {
            Child = panel,
            Padding = new Thickness(9, 5, 9, 5),
            Background = palette.Alpha(tint, 0.12),
            BorderBrush = palette.Alpha(tint, 0.22),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(9),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
        };
    }

    public static Border Tag(string text, Brush tint, Palette palette)
    {
        return new Border
        {
            Child = Text(L10n.T(text), 10.4, FontWeights.SemiBold, tint),
            Padding = new Thickness(7, 3, 7, 3),
            Background = palette.Alpha(tint, 0.10),
            CornerRadius = new CornerRadius(5),
            VerticalAlignment = VerticalAlignment.Center,
        };
    }

    public static Border Banner(
        string icon,
        string text,
        StateTone tone,
        Palette palette,
        string? actionTitle = null,
        Action? action = null)
    {
        var tint = palette.ToneColor(tone);
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        if (action != null) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var iconBox = new Border
        {
            Width = 22,
            Height = 22,
            CornerRadius = new CornerRadius(7),
            Background = palette.Alpha(tint, 0.13),
            Margin = new Thickness(0, 0, 11, 0),
            VerticalAlignment = VerticalAlignment.Top,
            Child = Icon(icon, 12, palette.Alpha(tint, 1)),
        };
        Grid.SetColumn(iconBox, 0);
        grid.Children.Add(iconBox);

        var label = Text(L10n.T(text), 12.3, FontWeights.Normal, palette.TextSecondaryBrush, wrap: true,
            lineHeight: 17);
        label.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(label, 1);
        grid.Children.Add(label);

        if (action != null)
        {
            var button = Button(actionTitle != null ? L10n.T(actionTitle) : "", ButtonKind.Ghost, palette, action);
            button.VerticalAlignment = VerticalAlignment.Center;
            button.Margin = new Thickness(10, 0, 0, 0);
            Grid.SetColumn(button, 2);
            grid.Children.Add(button);
        }

        return new Border
        {
            Child = grid,
            Padding = new Thickness(12),
            Background = palette.Alpha(tint, 0.07),
            BorderBrush = palette.Alpha(tint, 0.16),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
        };
    }

    public static Border IconTile(string glyph, Color tint, Palette palette, double box = 26, double iconSize = 11.5,
        double radius = 8)
    {
        return new Border
        {
            Width = box,
            Height = box,
            CornerRadius = new CornerRadius(radius),
            Background = palette.Alpha(tint, 0.11),
            VerticalAlignment = VerticalAlignment.Center,
            Child = Icon(glyph, iconSize, new SolidColorBrush(tint)),
        };
    }

    public static StackPanel EmptyState(string icon, string title, string message, Palette palette)
    {
        var box = new Border
        {
            Width = 54,
            Height = 54,
            CornerRadius = new CornerRadius(15),
            Background = palette.FieldBrush,
            Child = Icon(icon, 25, palette.TextTertiaryBrush),
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        var titleBlock = Text(L10n.T(title), 14, FontWeights.SemiBold, palette.TextPrimaryBrush);
        titleBlock.HorizontalAlignment = HorizontalAlignment.Center;
        var messageBlock = Text(L10n.T(message), 12.3, FontWeights.Normal, palette.TextSecondaryBrush, wrap: true,
            lineHeight: 18);
        messageBlock.TextAlignment = TextAlignment.Center;
        messageBlock.MaxWidth = 360;
        messageBlock.HorizontalAlignment = HorizontalAlignment.Center;

        var panel = V(9, box, titleBlock, messageBlock);
        panel.HorizontalAlignment = HorizontalAlignment.Stretch;
        panel.Margin = new Thickness(0, 28, 0, 28);
        return panel;
    }

    public static ActionButton Button(string text, ButtonKind kind, Palette palette, Action onClick,
        string? icon = null, bool enabled = true, string? tooltip = null)
    {
        return new ActionButton(palette, kind, text, icon, onClick, enabled, tooltip);
    }

    public static Grid LogoMark(Palette palette, double size)
    {
        var grid = new Grid
        {
            Width = size,
            Height = size,
            Effect = new DropShadowEffect
            {
                BlurRadius = size * 0.36,
                ShadowDepth = size * 0.2,
                Direction = 270,
                Color = Color.FromRgb(0x35, 0x6B, 0xFF),
                Opacity = 0.32,
            },
        };
        var background = new Border
        {
            CornerRadius = new CornerRadius(size * 0.29),
            Background = palette.AccentGradient,
            Child = Ui.Icon(Icons.Globe, size * 0.47, Brushes.White),
        };
        if (background.Child is TextBlock globe) globe.FontWeight = FontWeights.Bold;
        grid.Children.Add(background);
        grid.Children.Add(new Border
        {
            CornerRadius = new CornerRadius(size * 0.29),
            BorderBrush = new SolidColorBrush(Color.FromArgb(51, 255, 255, 255)),
            BorderThickness = new Thickness(1),
        });
        var badge = new Border
        {
            Width = size * 0.3,
            Height = size * 0.3,
            CornerRadius = new CornerRadius(size * 0.15),
            Background = Brushes.White,
            BorderBrush = new SolidColorBrush(Color.FromArgb(204, 255, 255, 255)),
            BorderThickness = new Thickness(1),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, 0, 0),
            Child = Ui.Icon(Icons.Lock, size * 0.17, new SolidColorBrush(Color.FromRgb(0x29, 0x5D, 0xFF))),
        };
        if (badge.Child is TextBlock lockIcon) lockIcon.FontWeight = FontWeights.Bold;
        grid.Children.Add(badge);
        return grid;
    }

    public static Border Dot(Color color, double size = 8)
    {
        return new Border
        {
            Width = size,
            Height = size,
            CornerRadius = new CornerRadius(size * 0.3),
            Background = new SolidColorBrush(color),
            VerticalAlignment = VerticalAlignment.Center,
        };
    }

    public static Border NumberBadge(string number, Color tint, Palette palette, double size = 26, double fontSize = 11)
    {
        return new Border
        {
            Width = size,
            Height = size,
            CornerRadius = new CornerRadius(size / 2),
            Background = palette.Alpha(tint, 0.11),
            Child = Text(number, fontSize, FontWeights.Bold, new SolidColorBrush(tint), DisplayFont),
            VerticalAlignment = VerticalAlignment.Center,
        };
    }

    public static Border CircleIcon(string glyph, Color tint, Palette palette, double size = 26, double iconSize = 11)
    {
        return new Border
        {
            Width = size,
            Height = size,
            CornerRadius = new CornerRadius(size / 2),
            Background = palette.Alpha(tint, 0.11),
            Child = Icon(glyph, iconSize, new SolidColorBrush(tint)),
            VerticalAlignment = VerticalAlignment.Center,
        };
    }

    public static Color Blend(Color from, Color to, double amount)
    {
        byte Mix(byte a, byte b) => (byte)Math.Clamp((int)Math.Round(a + (b - a) * amount), 0, 255);
        return Color.FromArgb(Mix(from.A, to.A), Mix(from.R, to.R), Mix(from.G, to.G), Mix(from.B, to.B));
    }

    public static void SetToolTip(FrameworkElement element, string? text)
    {
        if (!string.IsNullOrEmpty(text)) ToolTipService.SetToolTip(element, text);
    }
}

public enum ButtonKind
{
    Primary,
    Secondary,
    Outline,
    Ghost,
    Icon,
}

public sealed class ActionButton : Border
{
    private readonly Palette _palette;
    private readonly ButtonKind _kind;
    private readonly Action _onClick;
    private readonly TextBlock _iconBlock;
    private readonly TextBlock _labelBlock;
    private bool _hovering;
    private bool _pressed;
    private bool _enabled = true;

    public ActionButton(
        Palette palette,
        ButtonKind kind,
        string text,
        string? icon,
        Action onClick,
        bool enabled = true,
        string? tooltip = null)
    {
        _palette = palette;
        _kind = kind;
        _onClick = onClick;
        Focusable = true;
        SnapsToDevicePixels = true;

        _iconBlock = Ui.Icon(icon ?? "", kind == ButtonKind.Primary ? 12.5 : 11.5,
            kind switch
            {
                ButtonKind.Primary => palette.OnAccentBrush,
                ButtonKind.Outline => palette.DangerBrush,
                ButtonKind.Ghost => palette.AccentBrush,
                ButtonKind.Icon => palette.TextSecondaryBrush,
                _ => palette.AccentBrush,
            });
        _iconBlock.Visibility = string.IsNullOrEmpty(icon) ? Visibility.Collapsed : Visibility.Visible;
        _labelBlock = Ui.Text(L10n.T(text), kind switch
        {
            ButtonKind.Primary => 13,
            ButtonKind.Secondary => 12.5,
            ButtonKind.Outline => 12.5,
            ButtonKind.Ghost => 12.3,
            _ => 12,
        }, FontWeights.SemiBold, kind switch
        {
            ButtonKind.Primary => palette.OnAccentBrush,
            ButtonKind.Outline => palette.DangerBrush,
            ButtonKind.Ghost => palette.AccentBrush,
            ButtonKind.Icon => palette.TextSecondaryBrush,
            _ => palette.TextPrimaryBrush,
        });
        _labelBlock.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
        _labelBlock.VerticalAlignment = VerticalAlignment.Center;

        var content = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        if (_iconBlock.Visibility == Visibility.Visible)
        {
            content.Children.Add(_iconBlock);
        }
        if (_labelBlock.Visibility == Visibility.Visible)
        {
            if (content.Children.Count > 0) _labelBlock.Margin = new Thickness(6, 0, 0, 0);
            content.Children.Add(_labelBlock);
        }
        Child = content;

        switch (kind)
        {
            case ButtonKind.Primary:
                CornerRadius = new CornerRadius(11);
                Padding = new Thickness(17, 10, 17, 10);
                BorderThickness = new Thickness(1);
                BorderBrush = new SolidColorBrush(Color.FromArgb(51, 255, 255, 255));
                break;
            case ButtonKind.Secondary:
                CornerRadius = new CornerRadius(10);
                Padding = new Thickness(14, 8.5, 14, 8.5);
                BorderThickness = new Thickness(1);
                break;
            case ButtonKind.Outline:
                CornerRadius = new CornerRadius(10);
                Padding = new Thickness(14, 8.5, 14, 8.5);
                BorderThickness = new Thickness(1);
                break;
            case ButtonKind.Ghost:
                CornerRadius = new CornerRadius(8);
                Padding = new Thickness(6, 4, 6, 4);
                BorderThickness = new Thickness(0);
                break;
            default:
                CornerRadius = new CornerRadius(8);
                Padding = new Thickness(4);
                BorderThickness = new Thickness(0);
                Width = 28;
                Height = 28;
                break;
        }

        Cursor = Cursors.Hand;
        ApplyBackground(false);
        if (!string.IsNullOrEmpty(tooltip)) ToolTipService.SetToolTip(this, tooltip);
        var name = !string.IsNullOrEmpty(text) ? text : tooltip;
        if (!string.IsNullOrEmpty(name)) AutomationProperties.SetName(this, name);

        MouseEnter += (_, _) =>
        {
            _hovering = true;
            ApplyBackground(false);
        };
        MouseLeave += (_, _) =>
        {
            _hovering = false;
            _pressed = false;
            ApplyBackground(false);
        };
        MouseLeftButtonDown += (_, args) =>
        {
            if (!_enabled) return;
            _pressed = true;
            Focus();
            ApplyBackground(true);
            args.Handled = true;
        };
        MouseLeftButtonUp += (_, args) =>
        {
            if (!_enabled) return;
            var fire = _pressed;
            _pressed = false;
            ApplyBackground(false);
            args.Handled = true;
            if (fire) _onClick();
        };
        LostMouseCapture += (_, _) =>
        {
            _pressed = false;
            ApplyBackground(false);
        };
        KeyDown += (_, args) =>
        {
            if (!_enabled) return;
            if (args.Key is Key.Enter or Key.Space)
            {
                args.Handled = true;
                _onClick();
            }
        };
        SetEnabled(enabled);
    }

    public void SetEnabled(bool enabled)
    {
        _enabled = enabled;
        IsEnabled = enabled;
        Opacity = enabled ? 1 : 0.45;
        Cursor = enabled ? Cursors.Hand : Cursors.Arrow;
        ApplyBackground(false);
    }

    public void SetLabel(string text)
    {
        _labelBlock.Text = L10n.T(text);
        _labelBlock.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
    }

    public void SetIcon(string? glyph)
    {
        _iconBlock.Text = glyph ?? "";
        _iconBlock.Visibility = string.IsNullOrEmpty(glyph) ? Visibility.Collapsed : Visibility.Visible;
    }

    private void ApplyBackground(bool pressed)
    {
        if (!_enabled)
        {
            switch (_kind)
            {
                case ButtonKind.Primary:
                    Background = _palette.AccentGradient;
                    BorderBrush = new SolidColorBrush(Color.FromArgb(51, 255, 255, 255));
                    break;
                case ButtonKind.Secondary:
                    Background = _palette.FieldBrush;
                    BorderBrush = _palette.BorderBrush;
                    break;
                case ButtonKind.Outline:
                    Background = _palette.Alpha(_palette.Danger, 0.09);
                    BorderBrush = _palette.Alpha(_palette.Danger, 0.31);
                    break;
                default:
                    Background = Brushes.Transparent;
                    break;
            }
            return;
        }

        switch (_kind)
        {
            case ButtonKind.Primary:
            {
                var lighten = pressed ? 0.10 : (_hovering ? 0.14 : 0.0);
                var from = Ui.Blend(_palette.Accent, Colors.White, lighten);
                var to = Ui.Blend(_palette.AccentSecond, Colors.White, lighten);
                var gradient = new LinearGradientBrush(from, to, new Point(0, 0), new Point(1, 1));
                gradient.Freeze();
                Background = gradient;
                BorderBrush = new SolidColorBrush(Color.FromArgb((byte)(pressed ? 70 : 51), 255, 255, 255));
                break;
            }
            case ButtonKind.Secondary:
                Background = pressed ? _palette.HoverBrush : (_hovering ? _palette.HoverBrush : _palette.FieldBrush);
                BorderBrush = _palette.BorderBrush;
                break;
            case ButtonKind.Outline:
                Background = _palette.Alpha(_palette.Danger, pressed ? 0.18 : (_hovering ? 0.14 : 0.09));
                BorderBrush = _palette.Alpha(_palette.Danger, 0.31);
                break;
            case ButtonKind.Ghost:
                Background = pressed
                    ? _palette.Alpha(_palette.Accent, 0.12)
                    : (_hovering ? _palette.Alpha(_palette.Accent, 0.08) : Brushes.Transparent);
                break;
            default:
                Background = pressed
                    ? _palette.Alpha(_palette.Danger, 0.18)
                    : (_hovering ? _palette.HoverBrush : Brushes.Transparent);
                _iconBlock.Foreground = _hovering ? _palette.DangerBrush : _palette.TextSecondaryBrush;
                break;
        }
    }
}

public sealed class ToggleSwitch : Border
{
    private readonly Palette _palette;
    private readonly Color _tint;
    private readonly Ellipse _thumb;
    private readonly Action<bool>? _onToggled;
    private bool _enabled = true;
    public bool IsOn { get; private set; }

    public ToggleSwitch(Palette palette, bool isOn, Color tint, Action<bool>? onToggled = null)
    {
        _palette = palette;
        _tint = tint;
        _onToggled = onToggled;
        Width = 40;
        Height = 23;
        CornerRadius = new CornerRadius(11.5);
        Cursor = Cursors.Hand;
        Focusable = true;
        SnapsToDevicePixels = true;

        var canvas = new Canvas { Width = 40, Height = 23, IsHitTestVisible = false };
        _thumb = new Ellipse
        {
            Width = 17,
            Height = 17,
            Fill = Brushes.White,
            Effect = new DropShadowEffect
            {
                BlurRadius = 2,
                ShadowDepth = 1,
                Direction = 270,
                Color = Colors.Black,
                Opacity = 0.18,
            },
        };
        canvas.Children.Add(_thumb);
        Child = canvas;

        SetOn(isOn, false);
        MouseLeftButtonUp += (_, args) =>
        {
            if (!_enabled) return;
            Toggle();
            args.Handled = true;
        };
        KeyDown += (_, args) =>
        {
            if (!_enabled) return;
            if (args.Key is Key.Enter or Key.Space)
            {
                args.Handled = true;
                Toggle();
            }
        };
        AutomationProperties.SetName(this, "Toggle");
    }

    public void SetOn(bool value, bool animate)
    {
        IsOn = value;
        Background = value
            ? new SolidColorBrush(_tint)
            : _palette.Alpha(_palette.BorderStrong, 0.5);
        Canvas.SetLeft(_thumb, value ? 20 : 3);
        Canvas.SetTop(_thumb, 3);
    }

    public void SetEnabled(bool enabled)
    {
        _enabled = enabled;
        IsEnabled = enabled;
        Opacity = enabled ? 1 : 0.45;
        Cursor = enabled ? Cursors.Hand : Cursors.Arrow;
    }

    private void Toggle()
    {
        SetOn(!IsOn, true);
        _onToggled?.Invoke(IsOn);
    }
}

/// <summary>Rounded text field with a placeholder overlay and focus/error border.</summary>
public sealed class FormField
{
    public Border Root { get; }
    public TextBox Box { get; }
    public TextBlock Placeholder { get; }

    private readonly Palette _palette;
    private bool _error;
    private bool _enabled = true;

    public FormField(
        Palette palette,
        string placeholder,
        string text,
        bool monospaced = false,
        bool enabled = true,
        double height = 38)
    {
        _palette = palette;
        Box = new TextBox
        {
            Text = text,
            BorderThickness = new Thickness(0),
            Background = Brushes.Transparent,
            Foreground = palette.TextPrimaryBrush,
            CaretBrush = palette.AccentBrush,
            SelectionBrush = palette.Alpha(palette.Accent, 0.35),
            FontFamily = monospaced ? Ui.MonoFont : Ui.BodyFont,
            FontSize = 13.5,
            FontWeight = FontWeights.Medium,
            Padding = new Thickness(0),
            VerticalContentAlignment = VerticalAlignment.Center,
            AcceptsReturn = false,
        };
        SpellCheck.SetIsEnabled(Box, false);
        AutomationProperties.SetName(Box, placeholder);
        Placeholder = Ui.Text(placeholder, 13.2, FontWeights.Normal, palette.TextTertiaryBrush,
            monospaced ? Ui.MonoFont : Ui.BodyFont);
        Placeholder.VerticalAlignment = VerticalAlignment.Center;
        Placeholder.IsHitTestVisible = false;
        Placeholder.TextTrimming = TextTrimming.CharacterEllipsis;
        Placeholder.Visibility = string.IsNullOrEmpty(text) ? Visibility.Visible : Visibility.Collapsed;

        var grid = new Grid();
        grid.Children.Add(Box);
        grid.Children.Add(Placeholder);

        Root = new Border
        {
            Child = grid,
            Height = height,
            Padding = new Thickness(11, 0, 11, 0),
            Background = palette.FieldBrush,
            BorderBrush = palette.BorderBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            SnapsToDevicePixels = true,
        };

        Box.TextChanged += (_, _) =>
        {
            Placeholder.Visibility = string.IsNullOrEmpty(Box.Text) ? Visibility.Visible : Visibility.Collapsed;
        };
        Box.GotKeyboardFocus += (_, _) => UpdateBorder();
        Box.LostKeyboardFocus += (_, _) => UpdateBorder();
        Root.MouseLeftButtonDown += (_, _) =>
        {
            if (_enabled && !Box.IsKeyboardFocusWithin)
            {
                Box.Focus();
            }
        };
        SetEnabled(enabled);
    }

    public string Text
    {
        get => Box.Text;
        set
        {
            if (Box.Text != value) Box.Text = value;
        }
    }

    public void SetError(bool error)
    {
        _error = error;
        UpdateBorder();
    }

    public void SetEnabled(bool enabled)
    {
        _enabled = enabled;
        Box.IsEnabled = enabled;
        Root.Opacity = enabled ? 1 : 0.65;
        Root.Cursor = enabled ? Cursors.IBeam : Cursors.Arrow;
        UpdateBorder();
    }

    private void UpdateBorder()
    {
        if (!_enabled)
        {
            Root.BorderBrush = _palette.BorderBrush;
        }
        else if (Box.IsKeyboardFocusWithin)
        {
            Root.BorderBrush = _palette.Alpha(_palette.Accent, 0.75);
        }
        else
        {
            Root.BorderBrush = _error ? _palette.Alpha(_palette.Danger, 0.65) : _palette.BorderBrush;
        }
    }
}

public sealed class SearchField
{
    public Border Root { get; }
    public TextBox Box { get; }
    public TextBlock Placeholder { get; }

    public SearchField(Palette palette, string placeholder, string text = "")
    {
        Box = new TextBox
        {
            Text = text,
            BorderThickness = new Thickness(0),
            Background = Brushes.Transparent,
            Foreground = palette.TextPrimaryBrush,
            CaretBrush = palette.AccentBrush,
            SelectionBrush = palette.Alpha(palette.Accent, 0.35),
            FontFamily = Ui.BodyFont,
            FontSize = 12.5,
            Padding = new Thickness(0),
            VerticalContentAlignment = VerticalAlignment.Center,
        };
        SpellCheck.SetIsEnabled(Box, false);
        AutomationProperties.SetName(Box, placeholder);
        Placeholder = Ui.Text(placeholder, 12.5, FontWeights.Normal, palette.TextTertiaryBrush);
        Placeholder.VerticalAlignment = VerticalAlignment.Center;
        Placeholder.IsHitTestVisible = false;
        Placeholder.TextTrimming = TextTrimming.CharacterEllipsis;
        Placeholder.Visibility = string.IsNullOrEmpty(text) ? Visibility.Visible : Visibility.Collapsed;

        var icon = Ui.Icon(Icons.Search, 12, palette.TextTertiaryBrush);
        icon.Margin = new Thickness(0, 0, 8, 0);
        var clear = new ActionButton(palette, ButtonKind.Icon, "", Icons.Close, () => Box.Text = "", enabled: true);
        clear.Width = 24;
        clear.Height = 24;
        clear.Padding = new Thickness(0);
        clear.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
        clear.SetIcon(Icons.Close);
        clear.Background = Brushes.Transparent;
        clear.BorderThickness = new Thickness(0);

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(icon, 0);
        grid.Children.Add(icon);
        Grid.SetColumn(Box, 1);
        grid.Children.Add(Box);
        Grid.SetColumn(Placeholder, 1);
        grid.Children.Add(Placeholder);
        Grid.SetColumn(clear, 2);
        grid.Children.Add(clear);

        Root = new Border
        {
            Child = grid,
            Height = 34,
            Padding = new Thickness(11, 0, 5, 0),
            Background = palette.FieldBrush,
            BorderBrush = palette.BorderBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
        };

        Box.TextChanged += (_, _) =>
        {
            var empty = string.IsNullOrEmpty(Box.Text);
            Placeholder.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
            clear.Visibility = empty ? Visibility.Collapsed : Visibility.Visible;
        };
        Box.GotKeyboardFocus += (_, _) => Root.BorderBrush = palette.Alpha(palette.Accent, 0.75);
        Box.LostKeyboardFocus += (_, _) => Root.BorderBrush = palette.BorderBrush;
    }
}

/// <summary>Status badge and pill shared by the sidebar and pages.</summary>
public static class StatusViews
{
    public static string Glyph(ConnectionState state) => state.Kind switch
    {
        ConnectionKind.Connected => Icons.Check,
        ConnectionKind.Connecting => Icons.Sync,
        ConnectionKind.Reconnecting => Icons.Refresh,
        ConnectionKind.Offline => Icons.Warning,
        _ => Icons.Power,
    };

    /// <summary>A rounded-square status tile. Busy states rotate the glyph instead
    /// of drawing a circular progress ring, so the whole UI keeps one shape language.</summary>
    public static Grid Orb(ConnectionState state, Palette palette, double size = 56)
    {
        var tint = palette.ToneColor(state.Tone);
        var busy = state.Kind is ConnectionKind.Connecting or ConnectionKind.Reconnecting;
        var grid = new Grid
        {
            Width = size * 1.5,
            Height = size * 1.5,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
        };

        grid.Children.Add(new Border
        {
            Width = size * 1.42,
            Height = size * 1.42,
            CornerRadius = new CornerRadius(size * 0.43),
            Background = palette.Alpha(tint, busy ? 0.11 : 0.07),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false,
        });

        if (busy)
        {
            grid.Children.Add(new Border
            {
                Width = size * 1.2,
                Height = size * 1.2,
                CornerRadius = new CornerRadius(size * 0.37),
                BorderBrush = palette.Alpha(tint, 0.35),
                BorderThickness = new Thickness(Math.Max(1.5, size * 0.045)),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                IsHitTestVisible = false,
            });
        }

        var gradient = new LinearGradientBrush(
            tint,
            Color.FromArgb(180, tint.R, tint.G, tint.B),
            new Point(0, 0),
            new Point(1, 1));
        gradient.Freeze();

        var icon = Ui.Icon(Glyph(state), size * 0.42, Brushes.White);
        icon.FontWeight = FontWeights.Bold;
        if (busy)
        {
            icon.RenderTransformOrigin = new Point(0.5, 0.5);
            var rotate = new RotateTransform();
            icon.RenderTransform = rotate;
            var animation = new DoubleAnimation(0, 360, TimeSpan.FromSeconds(1.2))
            {
                RepeatBehavior = RepeatBehavior.Forever,
            };
            rotate.BeginAnimation(RotateTransform.AngleProperty, animation);
        }

        grid.Children.Add(new Border
        {
            Width = size,
            Height = size,
            CornerRadius = new CornerRadius(size * 0.30),
            Background = gradient,
            Child = icon,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Effect = new DropShadowEffect
            {
                BlurRadius = size * 0.32,
                ShadowDepth = size * 0.12,
                Direction = 270,
                Color = tint,
                Opacity = 0.30,
            },
        });
        grid.Children.Add(new Border
        {
            Width = size,
            Height = size,
            CornerRadius = new CornerRadius(size * 0.30),
            BorderBrush = new SolidColorBrush(Color.FromArgb(43, 255, 255, 255)),
            BorderThickness = new Thickness(1),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false,
        });
        return grid;
    }

    public static Border Pill(ConnectionState state, Palette palette)
    {
        var tint = palette.ToneColor(state.Tone);
        var brush = new SolidColorBrush(tint);
        var content = Ui.H(6,
            Ui.Icon(Glyph(state), 10.5, brush),
            Ui.Text(state.ShortLabel, 11.2, FontWeights.SemiBold, brush));
        return new Border
        {
            Child = content,
            Padding = new Thickness(9, 5, 10, 5),
            Background = palette.Alpha(tint, 0.11),
            BorderBrush = palette.Alpha(tint, 0.20),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(9),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
        };
    }
}

/// <summary>Extracts application icons through the shell; cached per path.</summary>
public static class IconCache
{
    private static readonly Dictionary<string, ImageSource?> Cache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly object Gate = new();

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SHFILEINFOW
    {
        public IntPtr hIcon;
        public int iIcon;
        public uint dwAttributes;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string szDisplayName;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)]
        public string szTypeName;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SHGetFileInfoW(
        string pszPath,
        uint dwFileAttributes,
        ref SHFILEINFOW psfi,
        uint cbFileInfo,
        uint uFlags);

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr hIcon);

    public static ImageSource? Get(string path)
    {
        lock (Gate)
        {
            if (Cache.TryGetValue(path, out var cached)) return cached;
        }

        ImageSource? result = null;
        try
        {
            var info = new SHFILEINFOW();
            var handle = SHGetFileInfoW(path, 0, ref info, (uint)Marshal.SizeOf<SHFILEINFOW>(), 0x100);
            if (handle != IntPtr.Zero && info.hIcon != IntPtr.Zero)
            {
                var source = Imaging.CreateBitmapSourceFromHIcon(
                    info.hIcon,
                    Int32Rect.Empty,
                    BitmapSizeOptions.FromEmptyOptions());
                source.Freeze();
                DestroyIcon(info.hIcon);
                result = source;
            }
        }
        catch
        {
        }

        lock (Gate)
        {
            Cache[path] = result;
        }
        return result;
    }

    public static FrameworkElement AppIcon(string path, Palette palette, double size = 34)
    {
        var image = Get(path);
        if (image != null)
        {
            var element = new Image
            {
                Source = image,
                Width = size,
                Height = size,
                Stretch = Stretch.Uniform,
                VerticalAlignment = VerticalAlignment.Center,
            };
            RenderOptions.SetBitmapScalingMode(element, BitmapScalingMode.HighQuality);
            return element;
        }

        return new Border
        {
            Width = size,
            Height = size,
            CornerRadius = new CornerRadius(size * 0.25),
            Background = palette.Alpha(palette.TextSecondary, 0.1),
            Child = Ui.Icon(Icons.Apps, size * 0.55, palette.TextSecondaryBrush),
            VerticalAlignment = VerticalAlignment.Center,
        };
    }
}
