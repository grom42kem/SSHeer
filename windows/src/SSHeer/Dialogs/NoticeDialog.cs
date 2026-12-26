using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using SSHeer.Core;

namespace SSHeer.Dialogs;

public sealed class NoticeDialog : Window
{
    public NoticeDialog(Notice notice, Palette palette)
    {
        Title = "SSHeer";
        Width = 470;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        Background = palette.BackgroundBrush;
        FontFamily = Ui.BodyFont;

        var stack = new StackPanel();
        var top = new StackPanel { Orientation = Orientation.Horizontal };
        var iconTile = Ui.IconTile(Icons.Info, palette.Accent, palette, 34, 16, 10);
        iconTile.Margin = new Thickness(0, 0, 12, 0);
        top.Children.Add(iconTile);
        var title = Ui.Text(notice.Title, 16, FontWeights.SemiBold, palette.TextPrimaryBrush, Ui.DisplayFont,
            wrap: true);
        title.VerticalAlignment = VerticalAlignment.Center;
        title.MaxWidth = 350;
        top.Children.Add(title);
        stack.Children.Add(top);

        var message = Ui.Text(notice.Message, 12.2, FontWeights.Normal, palette.TextSecondaryBrush, wrap: true,
            lineHeight: 18);
        message.Margin = new Thickness(0, 12, 0, 0);
        stack.Children.Add(message);

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 20, 0, 0),
        };
        if (notice.GoTo != null)
        {
            var close = Ui.Button(L10n.S("Закрыть", "Close"), ButtonKind.Secondary, palette, () => DialogResult = false);
            buttons.Children.Add(close);
            var primaryLabel = notice.PrimaryLabel ?? L10n.S("Перейти", "Go");
            var go = Ui.Button(primaryLabel, ButtonKind.Primary, palette, () => DialogResult = true);
            go.Margin = new Thickness(9, 0, 0, 0);
            buttons.Children.Add(go);
        }
        else
        {
            var ok = Ui.Button(L10n.S("Понятно", "Got it"), ButtonKind.Primary, palette, () => DialogResult = true);
            buttons.Children.Add(ok);
        }
        stack.Children.Add(buttons);

        Content = new Border
        {
            Padding = new Thickness(24),
            Background = palette.BackgroundBrush,
            Child = stack,
        };
        SourceInitialized += (_, _) => ThemeManager.ApplyTitleBarDark(this, palette.Background.R < 80);
        KeyDown += (_, args) =>
        {
            if (args.Key == System.Windows.Input.Key.Escape) DialogResult = false;
        };
    }
}
