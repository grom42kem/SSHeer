using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using SSHeer.Core;

namespace SSHeer.Pages;

public sealed class OverviewPage : PageBase
{
    private readonly ContentControl _statusPillHost = new();
    private readonly Grid _heroRow = new();
    private readonly Border _heroCard;
    private readonly Grid _heroLayer = new();
    private readonly TextBlock _allCountText;
    private readonly TextBlock _sitesCountText;
    private readonly TextBlock _routingHint;
    private readonly ToggleSwitch _killToggle;
    private readonly TextBlock _killCaption;
    private readonly Border _killStrip;
    private readonly Border _killIconTile;
    private readonly TextBlock[] _statValues = new TextBlock[5];
    private readonly ContentControl _activityHost = new();
    private readonly ContentControl _proxyHost = new();
    private readonly ActionButton _logButton;
    private string _stateSignature = "";
    private string _activitySignature = "";
    private string _proxySignature = "";

    public OverviewPage(AppModel model, Palette palette) : base(model, palette)
    {
        _heroCard = new Border
        {
            Background = palette.CardBrush,
            BorderBrush = palette.Alpha(palette.Accent, 0.11),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(19),
            Effect = Ui.Shadow(palette, 18, 8),
            VerticalAlignment = VerticalAlignment.Stretch,
            Child = _heroLayer,
        };
        _heroLayer.ClipToBounds = false;

        _heroRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        _heroRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(318) });
        Grid.SetColumn(_heroCard, 0);
        _heroRow.Children.Add(_heroCard);

        _killToggle = new ToggleSwitch(palette, model.Settings.KillSwitch, palette.Success, on => model.SetKillSwitch(on));
        _killCaption = Ui.Text("", 11.2, FontWeights.SemiBold, palette.SuccessBrush, Ui.DisplayFont);
        _killCaption.VerticalAlignment = VerticalAlignment.Center;
        _killIconTile = new Border
        {
            Width = 34,
            Height = 34,
            CornerRadius = new CornerRadius(10),
            VerticalAlignment = VerticalAlignment.Center,
            Child = Ui.Icon(Icons.Shield, 15, palette.SuccessBrush),
        };
        _killStrip = BuildKillSwitchStrip();

        var (statsGrid, statValues) = BuildStatsRow();
        for (var i = 0; i < statValues.Length; i++) _statValues[i] = statValues[i];

        var (recentCard, logButton) = BuildRecentCard();
        _logButton = logButton;
        _proxyHost.VerticalAlignment = VerticalAlignment.Top;
        _proxyHost.Margin = new Thickness(18, 0, 0, 0);
        Grid.SetColumn(_proxyHost, 1);

        var lowerRow = new Grid();
        lowerRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        lowerRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(318) });
        Grid.SetColumn(recentCard, 0);
        lowerRow.Children.Add(recentCard);
        lowerRow.Children.Add(_proxyHost);

        var routingCard = BuildRoutingSummary(out _allCountText, out _sitesCountText, out _routingHint);
        routingCard.VerticalAlignment = VerticalAlignment.Stretch;
        routingCard.Margin = new Thickness(18, 0, 0, 0);
        Grid.SetColumn(routingCard, 1);
        _heroRow.Children.Add(routingCard);

        var content = new StackPanel();
        content.Children.Add(PageHeader(
            "Обзор",
            "Личный SSH-шлюз для трафика выбранных приложений",
            _statusPillHost));
        content.Children.Add(_heroRow);
        content.Children.Add(_killStrip);
        content.Children.Add(statsGrid);
        content.Children.Add(lowerRow);
        Spacing(content);

        Content = PageScroll(content);
        Refresh();
    }

    private static void Spacing(StackPanel panel, double gap = 20)
    {
        for (var i = 1; i < panel.Children.Count; i++)
        {
            if (panel.Children[i] is FrameworkElement child)
            {
                child.Margin = new Thickness(child.Margin.Left, child.Margin.Top + gap, child.Margin.Right,
                    child.Margin.Bottom);
            }
        }
    }

    private Border BuildKillSwitchStrip()
    {
        _killIconTile.Margin = new Thickness(0, 0, 12, 0);
        var texts = new StackPanel();
        texts.Children.Add(Ui.Text(L10n.T("Защита от утечек"), 13, FontWeights.SemiBold, P.TextPrimaryBrush));
        var description = Ui.Text(
            L10n.T("Если SSH-тоннель недоступен, блокируется только тот трафик, который должен был идти через него: весь трафик приложений в режиме «Весь трафик» и только сайты из списка для остальных."),
            11.2, FontWeights.Normal, P.TextSecondaryBrush, wrap: true, lineHeight: 16);
        description.Margin = new Thickness(0, 2, 0, 0);
        texts.Children.Add(description);

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(_killIconTile, 0);
        grid.Children.Add(_killIconTile);
        Grid.SetColumn(texts, 1);
        grid.Children.Add(texts);
        _killCaption.Margin = new Thickness(10, 0, 9, 0);
        Grid.SetColumn(_killCaption, 2);
        grid.Children.Add(_killCaption);
        Grid.SetColumn(_killToggle, 3);
        grid.Children.Add(_killToggle);

        return new Border
        {
            Child = grid,
            Padding = new Thickness(16, 11, 16, 11),
            Background = P.CardBrush,
            BorderBrush = P.SuccessBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(15),
            Effect = Ui.Shadow(P, 12, 5),
        };
    }

    private (Grid Grid, TextBlock[] Values) BuildStatsRow()
    {
        var grid = new Grid();
        var values = new TextBlock[5];
        var tiles = new[]
        {
            ("Приложений", "выбрано для тоннеля", Icons.Apps, P.Accent),
            ("Правил сайтов", "в списке сайтов", Icons.Globe, P.AccentSecond),
            ("Входящий", "через тоннель", Icons.Download, P.AccentSecond),
            ("Исходящий", "через тоннель", Icons.Upload, P.Success),
            ("Заблокировано", "защитой от утечек", Icons.Blocked, P.Warning),
        };
        for (var i = 0; i < tiles.Length; i++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var (title, detail, icon, tint) = tiles[i];
            var valueText = Ui.Text("0", 26, FontWeights.Bold, P.TextPrimaryBrush, Ui.DisplayFont);
            valueText.Margin = new Thickness(0, 2, 0, 0);
            values[i] = valueText;

            var stack = new StackPanel();
            var iconRow = new StackPanel { Orientation = Orientation.Horizontal };
            iconRow.Children.Add(Ui.IconTile(icon, tint, P, 26, 11.5, 8));
            stack.Children.Add(iconRow);
            stack.Children.Add(valueText);
            var titleBlock = Ui.Text(L10n.S(title, EnglishStatTitle(title)), 12, FontWeights.SemiBold,
                P.TextPrimaryBrush);
            titleBlock.Margin = new Thickness(0, 5, 0, 0);
            stack.Children.Add(titleBlock);
            var detailBlock = Ui.Text(L10n.S(detail, EnglishStatDetail(detail)), 10.4, FontWeights.Normal,
                P.TextTertiaryBrush);
            detailBlock.Margin = new Thickness(0, 2, 0, 0);
            detailBlock.TextTrimming = TextTrimming.CharacterEllipsis;
            stack.Children.Add(detailBlock);

            var tile = Ui.Card(stack, P, 14);
            if (i > 0) tile.Margin = new Thickness(12, 0, 0, 0);
            Grid.SetColumn(tile, i);
            grid.Children.Add(tile);
        }
        return (grid, values);
    }

    private static string EnglishStatTitle(string title) => title switch
    {
        "Приложений" => "Applications",
        "Правил сайтов" => "Site rules",
        "Входящий" => "Inbound",
        "Исходящий" => "Outbound",
        _ => "Blocked",
    };

    private static string EnglishStatDetail(string detail) => detail switch
    {
        "выбрано для тоннеля" => "selected for tunnel",
        "в списке сайтов" => "in the site list",
        "через тоннель" => "via tunnel",
        "защитой от утечек" => "by leak protection",
        _ => detail,
    };

    private Border BuildRoutingSummary(out TextBlock allCount, out TextBlock sitesCount, out TextBlock hint)
    {
        var stack = new StackPanel();
        stack.Children.Add(Ui.SectionLabel("Режимы приложений", Icons.Apps, P));
        var title = Ui.Text(L10n.T("У каждого приложения свой маршрут"), 14.3, FontWeights.SemiBold,
            P.TextPrimaryBrush, Ui.DisplayFont, wrap: true);
        title.Margin = new Thickness(0, 11, 0, 0);
        stack.Children.Add(title);

        allCount = Ui.Text("0", 24, FontWeights.Bold, P.TextPrimaryBrush, Ui.DisplayFont);
        sitesCount = Ui.Text("0", 24, FontWeights.Bold, P.TextPrimaryBrush, Ui.DisplayFont);
        var tiles = new Grid();
        tiles.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        tiles.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var leftTile = BuildModeTile("Весь трафик", Icons.Bolt, allCount, P.Accent);
        leftTile.Margin = new Thickness(0, 8, 0, 0);
        var rightTile = BuildModeTile("Только сайты", Icons.List, sitesCount, P.AccentSecond);
        rightTile.Margin = new Thickness(8, 8, 0, 0);
        Grid.SetColumn(leftTile, 0);
        Grid.SetColumn(rightTile, 1);
        tiles.Children.Add(leftTile);
        tiles.Children.Add(rightTile);
        stack.Children.Add(tiles);

        hint = Ui.Text("", 10.4, FontWeights.Normal, P.TextSecondaryBrush, wrap: true, lineHeight: 15);
        hint.Margin = new Thickness(0, 11, 0, 0);
        stack.Children.Add(hint);

        var button = Ui.Button("Настроить приложения", ButtonKind.Ghost, P,
            () => Model.Navigate(AppPage.Apps), Icons.Edit);
        button.Margin = new Thickness(0, 8, 0, 0);
        button.HorizontalAlignment = HorizontalAlignment.Left;
        stack.Children.Add(button);

        return Ui.Card(stack, P, 18);
    }

    private Border BuildModeTile(string title, string icon, TextBlock valueText, Color tint)
    {
        var caption = new StackPanel { Orientation = Orientation.Horizontal };
        caption.Children.Add(Ui.Icon(icon, 10.5, new SolidColorBrush(tint)));
        var label = Ui.Text(L10n.T(title), 10.5, FontWeights.SemiBold, P.TextSecondaryBrush);
        label.Margin = new Thickness(5, 0, 0, 0);
        caption.Children.Add(label);
        var stack = new StackPanel();
        stack.Children.Add(caption);
        valueText.Margin = new Thickness(0, 5, 0, 0);
        stack.Children.Add(valueText);
        return new Border
        {
            Child = stack,
            Padding = new Thickness(10, 9, 10, 9),
            Background = P.Alpha(tint, 0.07),
            BorderBrush = P.Alpha(tint, 0.16),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
        };
    }

    private (Border Card, ActionButton LogButton) BuildRecentCard()
    {
        var header = new Grid();
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var label = Ui.SectionLabel("Последние запросы", Icons.History, P);
        Grid.SetColumn(label, 0);
        header.Children.Add(label);
        var logButton = Ui.Button("Журнал", ButtonKind.Ghost, P, () => Model.Navigate(AppPage.Logs));
        logButton.HorizontalAlignment = HorizontalAlignment.Right;
        Grid.SetColumn(logButton, 1);
        header.Children.Add(logButton);

        var stack = new StackPanel();
        stack.Children.Add(header);
        _activityHost.Margin = new Thickness(0, 12, 0, 0);
        stack.Children.Add(_activityHost);
        return (Ui.Card(stack, P, 18), logButton);
    }

    private StackPanel BuildProxyContent()
    {
        var active = Model.SystemProxyActive;
        var stack = new StackPanel();
        stack.Children.Add(Ui.SectionLabel("Системный прокси", Icons.Network, P));

        var statusRow = Ui.H(8,
            Ui.Dot(active ? P.Success : P.TextTertiary),
            Ui.Text(active ? L10n.T("Активен") : L10n.T("Не изменён"), 13, FontWeights.SemiBold,
                P.TextPrimaryBrush, Ui.DisplayFont));
        statusRow.Margin = new Thickness(0, 12, 0, 0);
        stack.Children.Add(statusRow);

        if (active)
        {
            var info = new StackPanel();
            info.Children.Add(InfoLine(L10n.T("Служба"), Model.ActiveServiceName ?? "—"));
            info.Children.Add(InfoLine("HTTP / HTTPS / SOCKS5",
                Model.ProxyPort is ushort port ? $"127.0.0.1:{port}" : "—"));
            info.Children.Add(InfoLine(L10n.S("Запросов через тоннель", "Tunnel requests"),
                Model.Stats.Tunnel.ToString()));
            info.Margin = new Thickness(0, 8, 0, 0);
            stack.Children.Add(info);
        }

        var description = Ui.Text(
            active
                ? L10n.T("Выбранные приложения идут через тоннель. Остальные приложения получают прямой маршрут. При отключении прежние настройки вернутся.")
                : L10n.S(
                    "При подключении HTTP, HTTPS и SOCKS-прокси Windows временно указывают на локальный маршрутизатор. Прежние настройки сохраняются и возвращаются после отключения.",
                    "On connect, the Windows HTTP, HTTPS and SOCKS proxies temporarily point to the local router. Previous settings are saved and restored after disconnect."),
            11, FontWeights.Normal, P.TextSecondaryBrush, wrap: true, lineHeight: 16);
        description.Margin = new Thickness(0, 12, 0, 0);
        stack.Children.Add(description);

        if (Model.UnattributedCount > 0)
        {
            var warningText = Ui.Text(
                L10n.S(
                    $"{Model.UnattributedCount} соединений не удалось связать с приложением — они идут напрямую. Перезапустите выбранное приложение после подключения.",
                    $"{Model.UnattributedCount} connections could not be associated with an application — they go direct. Restart the selected application after connecting."),
                10.2, FontWeights.Normal, P.TextSecondaryBrush, wrap: true, lineHeight: 15);
            var warningGrid = new Grid();
            warningGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            warningGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var warningIcon = Ui.Icon(Icons.Info, 12, P.WarningBrush);
            warningIcon.Margin = new Thickness(0, 1, 7, 0);
            warningIcon.VerticalAlignment = VerticalAlignment.Top;
            Grid.SetColumn(warningIcon, 0);
            warningGrid.Children.Add(warningIcon);
            Grid.SetColumn(warningText, 1);
            warningGrid.Children.Add(warningText);
            var warning = new Border
            {
                Child = warningGrid,
                Padding = new Thickness(9),
                Background = P.Alpha(P.Warning, 0.08),
                CornerRadius = new CornerRadius(9),
                Margin = new Thickness(0, 10, 0, 0),
            };
            stack.Children.Add(warning);
        }

        var footer = new Grid { Margin = new Thickness(0, 12, 0, 0) };
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var footerIcon = Ui.Icon(Icons.Info, 11, P.TextTertiaryBrush);
        footerIcon.VerticalAlignment = VerticalAlignment.Top;
        footerIcon.Margin = new Thickness(0, 1, 6, 0);
        Grid.SetColumn(footerIcon, 0);
        footer.Children.Add(footerIcon);
        var footerText = Ui.Text(
            L10n.S(
                "Учитывается трафик, который использует системный прокси Windows. UDP и QUIC не перехватываются.",
                "Only traffic that uses the Windows system proxy is covered. UDP and QUIC are not intercepted."),
            10.2, FontWeights.Normal, P.TextTertiaryBrush, wrap: true, lineHeight: 15);
        Grid.SetColumn(footerText, 1);
        footer.Children.Add(footerText);
        stack.Children.Add(footer);

        return stack;
    }

    private UIElement InfoLine(string label, string value)
    {
        var grid = new Grid { Margin = new Thickness(0, 0, 0, 5) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var labelBlock = Ui.Text(label, 10.3, FontWeights.Normal, P.TextTertiaryBrush);
        var valueBlock = Ui.Mono(value, 10.4, FontWeights.Medium, P.TextSecondaryBrush);
        valueBlock.HorizontalAlignment = HorizontalAlignment.Right;
        valueBlock.TextTrimming = TextTrimming.CharacterEllipsis;
        valueBlock.TextAlignment = TextAlignment.Right;
        Grid.SetColumn(labelBlock, 0);
        Grid.SetColumn(valueBlock, 1);
        grid.Children.Add(labelBlock);
        grid.Children.Add(valueBlock);
        return grid;
    }

    public override void Refresh()
    {
        _statusPillHost.Content = StatusViews.Pill(Model.State, P);

        var stateSignature = string.Join("|",
            Model.State.Kind,
            Model.State.Attempt,
            Model.State.Message,
            Model.LastConnectedAt?.Ticks,
            Model.Settings.Host,
            Model.Settings.Username,
            Model.Settings.Port,
            Model.ProxyPort,
            Model.Settings.KillSwitch,
            Model.Settings.AutoReconnect);
        if (stateSignature != _stateSignature)
        {
            _stateSignature = stateSignature;
            RebuildHero();
        }

        _allCountText.Text = Model.AppsInAllTrafficModeCount.ToString();
        _sitesCountText.Text = Model.AppsInSitesModeCount.ToString();
        _routingHint.Text = Model.AppsInSitesModeCount > 0
            ? L10n.T("Список сайтов применяется к приложениям в режиме «Только сайты». Остальные идут по своему режиму.")
            : L10n.T("Список сайтов пока не используется: ни одному приложению не выбран режим «Только сайты».");

        var killOn = Model.Settings.KillSwitch;
        var killTint = killOn ? P.Success : P.TextTertiary;
        _killToggle.SetOn(killOn, false);
        _killCaption.Text = killOn ? L10n.S("Включена", "On") : L10n.S("Выключена", "Off");
        _killCaption.Foreground = new SolidColorBrush(killTint);
        _killIconTile.Background = P.Alpha(killTint, 0.11);
        _killIconTile.Child = Ui.Icon(Icons.Shield, 15, new SolidColorBrush(killTint));
        _killStrip.BorderBrush = killOn ? P.Alpha(P.Success, 0.25) : P.BorderBrush;

        UpdateStats();

        var activitySignature = Model.Activities.Count == 0
            ? "0"
            : $"{Model.Activities.Count}:{Model.Activities[0].Id}";
        if (activitySignature != _activitySignature)
        {
            _activitySignature = activitySignature;
            RebuildActivities();
        }

        var proxySignature = string.Join("|",
            Model.SystemProxyActive, Model.ActiveServiceName, Model.ProxyPort, Model.Stats.Tunnel,
            Model.UnattributedCount);
        if (proxySignature != _proxySignature)
        {
            _proxySignature = proxySignature;
            _proxyHost.Content = Ui.Card(BuildProxyContent(), P, 18);
        }
    }

    public override void RefreshStats()
    {
        UpdateStats();
    }

    private void UpdateStats()
    {
        _statValues[0].Text = Model.SelectedCount.ToString();
        _statValues[1].Text = Model.Rules.Count.ToString();
        _statValues[2].Text = L10n.Bytes(Model.Stats.BytesIn);
        _statValues[3].Text = L10n.Bytes(Model.Stats.BytesOut);
        _statValues[4].Text = Model.Stats.Blocked.ToString();
    }

    private void RebuildHero()
    {
        var state = Model.State;
        var tint = P.ToneColor(state.Tone);
        _heroCard.BorderBrush = P.Alpha(tint, state.IsSessionActive ? 0.3 : 0.11);
        _heroCard.Background = P.CardBrush;
        _heroRow.MinHeight = state.Kind == ConnectionKind.Offline ? 380 : 272;

        _heroLayer.Children.Clear();
        var overlayGradient = new LinearGradientBrush
        {
            StartPoint = new Point(1, 0),
            EndPoint = new Point(0.3, 0.65),
        };
        overlayGradient.GradientStops.Add(new GradientStop(
            Color.FromArgb(43, tint.R, tint.G, tint.B), 0));
        overlayGradient.GradientStops.Add(new GradientStop(
            Color.FromArgb(8, tint.R, tint.G, tint.B), 0.36));
        overlayGradient.GradientStops.Add(new GradientStop(
            Color.FromArgb(0, tint.R, tint.G, tint.B), 0.72));
        var overlay = new Border
        {
            Background = overlayGradient,
            CornerRadius = new CornerRadius(19),
            IsHitTestVisible = false,
        };
        _heroLayer.Children.Add(overlay);
        _heroLayer.Children.Add(BuildHeroContent());
    }

    private StackPanel BuildHeroContent()
    {
        var state = Model.State;
        var tint = P.ToneColor(state.Tone);
        var content = new StackPanel { Margin = new Thickness(21) };

        var top = new Grid();
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var orb = StatusViews.Orb(state, P, 50);
        orb.Margin = new Thickness(0, -8, 2, -8);
        Grid.SetColumn(orb, 0);
        top.Children.Add(orb);

        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        texts.Children.Add(Ui.Text(state.Title, 23, FontWeights.Bold, P.TextPrimaryBrush, Ui.DisplayFont));
        var subtitle = Ui.Text(state.Subtitle, 12.3, FontWeights.Normal, P.TextSecondaryBrush, wrap: true,
            lineHeight: 17);
        subtitle.Margin = new Thickness(0, 4, 0, 0);
        texts.Children.Add(subtitle);
        Grid.SetColumn(texts, 1);
        top.Children.Add(texts);

        if (state.Kind == ConnectionKind.Connected && Model.LastConnectedAt is DateTime connectedAt)
        {
            var since = L10n.S($"с {connectedAt:HH:mm}", $"since {connectedAt:HH:mm}");
            var label = Ui.Mono(since, 10.5, FontWeights.Medium, P.TextTertiaryBrush);
            label.VerticalAlignment = VerticalAlignment.Top;
            label.Margin = new Thickness(8, 4, 0, 0);
            Grid.SetColumn(label, 2);
            top.Children.Add(label);
        }
        content.Children.Add(top);

        if (state.Kind == ConnectionKind.Offline)
        {
            var offline = BuildOfflineBox(state.Message);
            offline.Margin = new Thickness(0, 14, 0, 0);
            content.Children.Add(offline);
        }

        var infoRow = new Grid { Margin = new Thickness(0, 14, 0, 0) };
        infoRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        infoRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var hasEndpoint = !string.IsNullOrWhiteSpace(Model.Settings.Host) &&
                          !string.IsNullOrWhiteSpace(Model.Settings.Username);
        var endpointText = hasEndpoint
            ? $"{Model.Settings.Username}@{Model.Settings.Host}:{Model.Settings.Port}"
            : L10n.T("Сервер не настроен");
        var endpointBox = HeroInfoBox(Icons.Server, L10n.S("SSH-СЕРВЕР", "SSH SERVER"), endpointText, tint);
        var proxyBox = HeroInfoBox(
            Icons.Connection,
            L10n.T("ЛОКАЛЬНЫЙ SOCKS5"),
            Model.ProxyPort is ushort port ? $"127.0.0.1:{port}" : L10n.T("Не запущен"),
            tint);
        proxyBox.Margin = new Thickness(9, 0, 0, 0);
        Grid.SetColumn(endpointBox, 0);
        Grid.SetColumn(proxyBox, 1);
        infoRow.Children.Add(endpointBox);
        infoRow.Children.Add(proxyBox);
        content.Children.Add(infoRow);

        var actions = BuildHeroActions(hasEndpoint);
        actions.Margin = new Thickness(0, 16, 0, 0);
        content.Children.Add(actions);
        return content;
    }

    private Border BuildOfflineBox(string message)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var icon = Ui.Icon(Icons.Warning, 13, P.DangerBrush);
        icon.FontWeight = FontWeights.Bold;
        icon.VerticalAlignment = VerticalAlignment.Top;
        icon.Margin = new Thickness(0, 2, 10, 0);
        Grid.SetColumn(icon, 0);
        grid.Children.Add(icon);

        var stack = new StackPanel();
        stack.Children.Add(Ui.Text(L10n.T("SSH-соединение не установлено"), 12.3, FontWeights.SemiBold,
            P.TextPrimaryBrush));
        var messageBlock = Ui.Text(message, 11.7, FontWeights.Normal, P.TextSecondaryBrush, wrap: true,
            lineHeight: 17);
        messageBlock.Margin = new Thickness(0, 3, 0, 0);
        stack.Children.Add(messageBlock);
        var killNote = Ui.Text(
            Model.Settings.KillSwitch
                ? L10n.T("Защита от утечек активна: трафик, который должен идти через тоннель, заблокирован.")
                : L10n.T("Защита от утечек выключена: трафик идёт напрямую."),
            10.8, FontWeights.Medium, P.TextTertiaryBrush, wrap: true, lineHeight: 15);
        killNote.Margin = new Thickness(0, 5, 0, 0);
        stack.Children.Add(killNote);
        Grid.SetColumn(stack, 1);
        grid.Children.Add(stack);

        return new Border
        {
            Child = grid,
            Padding = new Thickness(11),
            Background = P.Alpha(P.Danger, 0.08),
            BorderBrush = P.Alpha(P.Danger, 0.18),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(11),
        };
    }

    private Border HeroInfoBox(string icon, string label, string value, Color tint)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var tile = Ui.IconTile(icon, tint, P, 25, 11.5, 7);
        tile.Margin = new Thickness(0, 0, 9, 0);
        Grid.SetColumn(tile, 0);
        grid.Children.Add(tile);

        var stack = new StackPanel();
        stack.Children.Add(Ui.Text(label, 8.8, FontWeights.Bold, P.TextTertiaryBrush));
        var valueBlock = Ui.Mono(value, 10.8, FontWeights.Medium, P.TextPrimaryBrush);
        valueBlock.TextTrimming = TextTrimming.CharacterEllipsis;
        valueBlock.Margin = new Thickness(0, 2, 0, 0);
        stack.Children.Add(valueBlock);
        Grid.SetColumn(stack, 1);
        grid.Children.Add(stack);

        return new Border
        {
            Child = grid,
            Padding = new Thickness(9, 8, 9, 8),
            Background = P.Alpha(P.Field, 0.72),
            BorderBrush = P.Alpha(P.Border, 0.8),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
        };
    }

    private Grid BuildHeroActions(bool hasEndpoint)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var left = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        FrameworkElement? trailing = null;

        void AddLeft(FrameworkElement element, bool first = false)
        {
            if (!first) element.Margin = new Thickness(9, 0, 0, 0);
            left.Children.Add(element);
        }

        switch (Model.State.Kind)
        {
            case ConnectionKind.Disconnected:
                if (hasEndpoint)
                {
                    AddLeft(Ui.Button("Подключить", ButtonKind.Primary, P, Model.Connect, Icons.Bolt), first: true);
                    AddLeft(Ui.Button("Изменить", ButtonKind.Secondary, P, () => Model.Navigate(AppPage.Connection)));
                    if (!Model.Settings.AutoReconnect)
                    {
                        trailing = Ui.H(5,
                            Ui.Icon(Icons.Warning, 10.5, P.TextTertiaryBrush),
                            Ui.Text(L10n.T("Автоподключение выкл."), 10.2, FontWeights.Normal,
                                P.TextTertiaryBrush));
                    }
                }
                else
                {
                    AddLeft(Ui.Button("Настроить подключение", ButtonKind.Primary, P,
                        () => Model.Navigate(AppPage.Connection), Icons.ArrowRight), first: true);
                    var hint = Ui.Text(
                        L10n.S("Укажите IP и логин — ключ уже на этом ПК",
                            "Enter an IP and login — the key is already on this PC"),
                        11, FontWeights.Normal, P.TextTertiaryBrush,
                        Ui.BodyFont, wrap: true);
                    hint.Margin = new Thickness(10, 0, 0, 0);
                    hint.VerticalAlignment = VerticalAlignment.Center;
                    left.Children.Add(hint);
                }
                break;
            case ConnectionKind.Connecting:
            case ConnectionKind.Reconnecting:
                AddLeft(Ui.Text(L10n.T("Устанавливаем SSH-соединение…"), 11.7, FontWeights.Medium,
                    P.TextSecondaryBrush), first: true);
                trailing = Ui.Button("Отключить", ButtonKind.Outline, P, Model.Disconnect, Icons.Stop);
                break;
            case ConnectionKind.Connected:
                AddLeft(Ui.Button("Отключить", ButtonKind.Outline, P, Model.Disconnect, Icons.Stop), first: true);
                var connected = Ui.H(6,
                    Ui.Icon(Icons.Shield, 11, P.TextSecondaryBrush),
                    Ui.Text(L10n.T("Трафик выбранных приложений идёт через SSH"), 10.8, FontWeights.Medium,
                        P.TextSecondaryBrush));
                connected.VerticalAlignment = VerticalAlignment.Center;
                connected.Margin = new Thickness(10, 0, 0, 0);
                left.Children.Add(connected);
                break;
            case ConnectionKind.Offline:
                AddLeft(Ui.Button("Повторить", ButtonKind.Primary, P, Model.RetryNow, Icons.Refresh), first: true);
                AddLeft(Ui.Button("Отключить", ButtonKind.Outline, P, Model.Disconnect, Icons.Stop));
                break;
        }

        Grid.SetColumn(left, 0);
        grid.Children.Add(left);
        if (trailing != null)
        {
            trailing.VerticalAlignment = VerticalAlignment.Center;
            trailing.Margin = new Thickness(10, 0, 0, 0);
            Grid.SetColumn(trailing, 2);
            grid.Children.Add(trailing);
        }
        return grid;
    }

    private void RebuildActivities()
    {
        _logButton.Visibility = Model.Activities.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (Model.Activities.Count == 0)
        {
            _activityHost.Content = Ui.EmptyState(
                Icons.Radar,
                "Пока тихо",
                "Подключитесь и откройте сайт в выбранном приложении — здесь появятся решения маршрутизатора.",
                P);
            return;
        }

        var list = new StackPanel();
        foreach (var item in Model.Activities.Take(5))
        {
            list.Children.Add(BuildActivityRow(item));
        }
        _activityHost.Content = list;
    }

    private Border BuildActivityRow(ActivityItem item)
    {
        var tint = item.Action switch
        {
            RouteAction.Tunnel => P.Success,
            RouteAction.Direct => P.TextSecondary,
            RouteAction.Blocked => P.Warning,
            null => P.Danger,
            _ => P.TextSecondary,
        };
        var icon = item.Action switch
        {
            RouteAction.Tunnel => Icons.Upload,
            RouteAction.Direct => Icons.ArrowRight,
            RouteAction.Blocked => Icons.Blocked,
            null => Icons.Warning,
            _ => Icons.ArrowRight,
        };

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var tile = Ui.IconTile(icon, tint, P, 25, 10.5, 7);
        tile.Margin = new Thickness(0, 0, 10, 0);
        Grid.SetColumn(tile, 0);
        grid.Children.Add(tile);

        var middle = new StackPanel();
        var host = Ui.Mono($"{item.Host}:{item.Port}", 11.8, FontWeights.SemiBold, P.TextPrimaryBrush);
        host.TextTrimming = TextTrimming.CharacterEllipsis;
        middle.Children.Add(host);
        var detail = Ui.Text($"{item.AppName ?? "—"} · {item.Transport.Title()} · {item.Detail}", 10.3,
            FontWeights.Normal, P.TextSecondaryBrush);
        detail.TextTrimming = TextTrimming.CharacterEllipsis;
        detail.Margin = new Thickness(0, 2, 0, 0);
        middle.Children.Add(detail);
        Grid.SetColumn(middle, 1);
        grid.Children.Add(middle);

        var right = new StackPanel { MinWidth = 82 };
        var headline = Ui.Text(item.Headline, 10.7, FontWeights.SemiBold, new SolidColorBrush(tint));
        headline.HorizontalAlignment = HorizontalAlignment.Right;
        right.Children.Add(headline);
        var time = Ui.Mono(item.Date.ToString("HH:mm:ss"), 9.6, FontWeights.Normal, P.TextTertiaryBrush);
        time.HorizontalAlignment = HorizontalAlignment.Right;
        time.Margin = new Thickness(0, 2, 0, 0);
        right.Children.Add(time);
        Grid.SetColumn(right, 2);
        grid.Children.Add(right);

        return new Border
        {
            Child = grid,
            Padding = new Thickness(2, 7, 2, 7),
        };
    }
}
