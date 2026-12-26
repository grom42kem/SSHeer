using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using SSHeer.Core;

namespace SSHeer;

public sealed class SidebarControl : UserControl
{
    private readonly AppModel _model;
    private readonly Palette _p;
    private readonly Dictionary<AppPage, NavRow> _rows = new();
    private readonly ContentControl _statusHost = new();
    private string _statusSignature = "";

    public SidebarControl(AppModel model, Palette palette)
    {
        _model = model;
        _p = palette;
        Width = 236;
        Background = palette.SidebarBrush;
        Content = Build();
        Refresh();
    }

    private FrameworkElement Build()
    {
        var root = new Grid { Background = _p.SidebarBrush, ClipToBounds = true };
        var glow = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0),
            EndPoint = new Point(0.6, 0.55),
        };
        glow.GradientStops.Add(new GradientStop(_p.AlphaColor(_p.Accent, 0.09), 0));
        glow.GradientStops.Add(new GradientStop(Colors.Transparent, 1));
        root.Children.Add(new Border { Background = glow, IsHitTestVisible = false });

        var layout = new Grid();
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var top = new StackPanel();
        var logoRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = new Thickness(18, 40, 18, 0),
        };
        logoRow.Children.Add(Ui.LogoMark(_p, 37));
        var brand = new StackPanel { Margin = new Thickness(11, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        brand.Children.Add(Ui.Text("SSHeer", 17, FontWeights.Bold, _p.TextPrimaryBrush, Ui.DisplayFont));
        var brandSubtitle = Ui.Text(L10n.T("защищённый маршрут"), 10.7, FontWeights.Medium, _p.TextTertiaryBrush);
        brandSubtitle.Margin = new Thickness(0, 1, 0, 0);
        brand.Children.Add(brandSubtitle);
        logoRow.Children.Add(brand);
        top.Children.Add(logoRow);

        var topNav = new StackPanel { Margin = new Thickness(12, 25, 12, 0) };
        AddNav(topNav, AppPage.Overview, Icons.Grid, "Обзор");
        AddNav(topNav, AppPage.Connection, Icons.Server, "Подключение");
        AddNav(topNav, AppPage.Apps, Icons.Apps, "Приложения");
        AddNav(topNav, AppPage.Sites, Icons.Globe, "Сайты");
        top.Children.Add(topNav);
        Grid.SetRow(top, 0);
        layout.Children.Add(top);

        _statusHost.Margin = new Thickness(13, 0, 13, 13);
        _statusHost.VerticalAlignment = VerticalAlignment.Bottom;
        Grid.SetRow(_statusHost, 2);
        layout.Children.Add(_statusHost);

        var bottomNav = new StackPanel { Margin = new Thickness(12, 0, 12, 12) };
        AddNav(bottomNav, AppPage.Logs, Icons.Document, "Журнал");
        AddNav(bottomNav, AppPage.Settings, Icons.Settings, "Настройки");
        Grid.SetRow(bottomNav, 3);
        layout.Children.Add(bottomNav);

        root.Children.Add(layout);
        return root;
    }

    private void AddNav(StackPanel parent, AppPage page, string icon, string title)
    {
        var row = new NavRow(_p, icon, L10n.T(title), page, _model);
        row.Margin = new Thickness(0, 1, 0, 1);
        _rows[page] = row;
        parent.Children.Add(row);
    }

    public void Refresh()
    {
        foreach (var (page, row) in _rows)
        {
            row.SetSelected(_model.Page == page);
            if (page == AppPage.Apps)
            {
                row.SetBadge(_model.SelectedCount > 0 ? _model.SelectedCount.ToString() : null);
            }
            else if (page == AppPage.Sites)
            {
                row.SetBadge(_model.Rules.Count > 0 ? _model.Rules.Count.ToString() : null);
            }
        }

        var signature = string.Join("|", _model.State.Kind, _model.State.Attempt, _model.State.Message,
            _model.Settings.Host, _model.Settings.Username, _model.Settings.Port);
        if (signature != _statusSignature)
        {
            _statusSignature = signature;
            _statusHost.Content = BuildStatusPanel();
        }
    }

    private Border BuildStatusPanel()
    {
        var state = _model.State;
        var tint = _p.ToneColor(state.Tone);
        var stack = new StackPanel();
        var statusRow = new Grid();
        statusRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        statusRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var orb = StatusViews.Orb(state, _p, 26);
        orb.Margin = new Thickness(-6, -6, 2, -6);
        Grid.SetColumn(orb, 0);
        statusRow.Children.Add(orb);
        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var title = Ui.Text(state.Title, 12.5, FontWeights.SemiBold, _p.TextPrimaryBrush, Ui.DisplayFont);
        title.TextTrimming = TextTrimming.CharacterEllipsis;
        texts.Children.Add(title);
        var subtitle = Ui.Text(StatusSubtitle(state.Kind), 10.4, FontWeights.Normal, _p.TextSecondaryBrush,
            wrap: true, lineHeight: 13);
        subtitle.Margin = new Thickness(0, 1, 0, 0);
        texts.Children.Add(subtitle);
        Grid.SetColumn(texts, 1);
        statusRow.Children.Add(texts);
        stack.Children.Add(statusRow);

        if (state.IsSessionActive && !string.IsNullOrEmpty(_model.Settings.Host))
        {
            var endpointRow = new Grid { Margin = new Thickness(0, 11, 0, 0) };
            endpointRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            endpointRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var icon = Ui.Icon(Icons.Server, 9.5, _p.TextTertiaryBrush);
            icon.Margin = new Thickness(0, 0, 6, 0);
            Grid.SetColumn(icon, 0);
            endpointRow.Children.Add(icon);
            var endpoint = Ui.Mono(
                $"{_model.Settings.Username}@{_model.Settings.Host}:{_model.Settings.Port}",
                10.6, FontWeights.Medium, _p.TextSecondaryBrush);
            endpoint.TextTrimming = TextTrimming.CharacterEllipsis;
            Grid.SetColumn(endpoint, 1);
            endpointRow.Children.Add(endpoint);
            stack.Children.Add(endpointRow);
        }

        UIElement action = state.Kind switch
        {
            ConnectionKind.Disconnected => FullWidth(Ui.Button("Подключить", ButtonKind.Primary, _p, _model.Connect, Icons.Bolt)),
            ConnectionKind.Offline => BuildOfflineAction(),
            _ => FullWidth(Ui.Button("Отключить", ButtonKind.Outline, _p, _model.Disconnect, Icons.Stop)),
        };
        var actionWrapper = new Border { Child = action, Margin = new Thickness(0, 11, 0, 0) };
        stack.Children.Add(actionWrapper);

        return new Border
        {
            Child = stack,
            Padding = new Thickness(13),
            Background = _p.CardBrush,
            BorderBrush = state.IsSessionActive ? _p.Alpha(tint, 0.28) : _p.BorderBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(16),
            Effect = Ui.Shadow(_p, 12, 5),
        };
    }

    private static UIElement FullWidth(ActionButton button)
    {
        button.HorizontalAlignment = HorizontalAlignment.Stretch;
        return button;
    }

    private StackPanel BuildOfflineAction()
    {
        var stack = new StackPanel();
        var retry = Ui.Button("Повторить", ButtonKind.Primary, _p, _model.RetryNow, Icons.Refresh);
        retry.HorizontalAlignment = HorizontalAlignment.Stretch;
        stack.Children.Add(retry);
        var disconnect = Ui.Button("Отключить", ButtonKind.Ghost, _p, _model.Disconnect);
        disconnect.HorizontalAlignment = HorizontalAlignment.Center;
        disconnect.Margin = new Thickness(0, 4, 0, 0);
        stack.Children.Add(disconnect);
        return stack;
    }

    private static string StatusSubtitle(ConnectionKind kind) => kind switch
    {
        ConnectionKind.Disconnected => L10n.T("готов к подключению"),
        ConnectionKind.Connecting => L10n.T("проверяем SSH…"),
        ConnectionKind.Connected => L10n.T("системный прокси активен"),
        ConnectionKind.Reconnecting => L10n.T("ждём восстановления SSH"),
        _ => L10n.T("защита остаётся включённой"),
    };
}

public sealed class NavRow : Border
{
    private readonly Palette _p;
    private readonly AppPage _page;
    private readonly AppModel _model;
    private readonly TextBlock _icon;
    private readonly TextBlock _label;
    private readonly Border _indicator;
    private readonly Border _badge;
    private readonly TextBlock _badgeLabel;
    private bool _selected;
    private bool _hovering;

    public NavRow(Palette palette, string iconGlyph, string labelText, AppPage page, AppModel model)
    {
        _p = palette;
        _page = page;
        _model = model;
        Height = 38;
        CornerRadius = new CornerRadius(11);
        Cursor = System.Windows.Input.Cursors.Hand;
        Background = Brushes.Transparent;

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        _icon = Ui.Icon(iconGlyph, 12.5, palette.TextSecondaryBrush);
        _icon.Margin = new Thickness(11, 0, 11, 0);
        Grid.SetColumn(_icon, 0);
        grid.Children.Add(_icon);

        _label = Ui.Text(labelText, 13.3, FontWeights.Medium, palette.TextSecondaryBrush);
        _label.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(_label, 1);
        grid.Children.Add(_label);

        _badgeLabel = Ui.Text("", 10.5, FontWeights.SemiBold, palette.TextTertiaryBrush, Ui.DisplayFont);
        _badge = new Border
        {
            Child = _badgeLabel,
            Padding = new Thickness(6, 2.5, 6, 2.5),
            CornerRadius = new CornerRadius(7),
            Background = palette.FieldBrush,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 10, 0),
            Visibility = Visibility.Collapsed,
        };
        Grid.SetColumn(_badge, 2);
        grid.Children.Add(_badge);

        _indicator = new Border
        {
            Width = 3,
            Height = 17,
            CornerRadius = new CornerRadius(1.5),
            Background = palette.AccentBrush,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(-1, 0, 0, 0),
            Visibility = Visibility.Collapsed,
        };
        grid.Children.Add(_indicator);
        Child = grid;

        MouseLeftButtonUp += (_, args) =>
        {
            args.Handled = true;
            _model.Navigate(_page);
        };
        MouseEnter += (_, _) =>
        {
            _hovering = true;
            UpdateBackground();
        };
        MouseLeave += (_, _) =>
        {
            _hovering = false;
            UpdateBackground();
        };
    }

    public void SetSelected(bool selected)
    {
        _selected = selected;
        _icon.Foreground = selected ? _p.AccentBrush : _p.TextSecondaryBrush;
        _label.Foreground = selected ? _p.TextPrimaryBrush : _p.TextSecondaryBrush;
        _label.FontWeight = selected ? FontWeights.SemiBold : FontWeights.Medium;
        _indicator.Visibility = selected ? Visibility.Visible : Visibility.Collapsed;
        UpdateBackground();
    }

    public void SetBadge(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            _badge.Visibility = Visibility.Collapsed;
            return;
        }
        _badge.Visibility = Visibility.Visible;
        _badgeLabel.Text = text;
        _badgeLabel.Foreground = _selected ? _p.AccentBrush : _p.TextTertiaryBrush;
        _badge.Background = _selected ? _p.Alpha(_p.Accent, 0.12) : _p.FieldBrush;
    }

    private void UpdateBackground()
    {
        Background = _selected
            ? _p.SelectedRowBrush
            : (_hovering ? _p.HoverBrush : Brushes.Transparent);
        if (_selected)
        {
            _badgeLabel.Foreground = _p.AccentBrush;
            _badge.Background = _p.Alpha(_p.Accent, 0.12);
        }
    }
}
