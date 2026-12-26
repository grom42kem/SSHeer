using System.Diagnostics;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using SSHeer.Core;

namespace SSHeer.Pages;

public sealed class SettingsPage : PageBase
{
    private readonly ToggleSwitch _autoReconnectToggle;
    private readonly ToggleSwitch _showSystemToggle;
    private readonly ContentControl _proxyCardHost = new();
    private string _proxySignature = "";

    public SettingsPage(AppModel model, Palette palette) : base(model, palette)
    {
        var appearance = BuildAppearanceCard();

        _autoReconnectToggle = new ToggleSwitch(palette, model.Settings.AutoReconnect, palette.Accent,
            on => model.SetAutoReconnect(on));
        _showSystemToggle = new ToggleSwitch(palette, model.Settings.ShowSystemApps, palette.Accent,
            on => model.SetShowSystemApps(on));
        var behavior = BuildBehaviorCard();

        _proxyCardHost.VerticalAlignment = VerticalAlignment.Top;
        _proxyCardHost.Margin = new Thickness(18, 0, 0, 0);

        var row1 = new Grid();
        row1.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row1.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(318) });
        Grid.SetColumn(behavior, 0);
        row1.Children.Add(behavior);
        Grid.SetColumn(_proxyCardHost, 1);
        row1.Children.Add(_proxyCardHost);

        var limitations = BuildLimitationsCard();
        var about = BuildAboutCard();
        about.Margin = new Thickness(18, 0, 0, 0);
        var row2 = new Grid();
        row2.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row2.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(318) });
        Grid.SetColumn(limitations, 0);
        row2.Children.Add(limitations);
        Grid.SetColumn(about, 1);
        row2.Children.Add(about);

        var content = new StackPanel();
        content.Children.Add(PageHeader("Настройки",
            "Оформление, поведение и состояние системного прокси"));
        appearance.Margin = new Thickness(0, 20, 0, 0);
        content.Children.Add(appearance);
        row1.Margin = new Thickness(0, 20, 0, 0);
        content.Children.Add(row1);
        row2.Margin = new Thickness(0, 20, 0, 0);
        content.Children.Add(row2);

        Content = PageScroll(content);
        Refresh();
    }

    private Border BuildAppearanceCard()
    {
        var stack = new StackPanel();
        var header = new Grid();
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var section = Ui.SectionLabel("Оформление", Icons.Edit, P);
        Grid.SetColumn(section, 0);
        header.Children.Add(section);
        var note = Ui.Text(L10n.T("Тема применяется сразу"), 10.4, FontWeights.Normal, P.TextTertiaryBrush);
        Grid.SetColumn(note, 1);
        header.Children.Add(note);
        stack.Children.Add(header);

        var choices = new Grid { Margin = new Thickness(0, 13, 0, 0) };
        var themes = new[] { ThemePreference.System, ThemePreference.Light, ThemePreference.Dark };
        for (var i = 0; i < themes.Length; i++)
        {
            var theme = themes[i];
            choices.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var choice = BuildThemeChoice(theme, Model.Settings.Theme == theme);
            if (i > 0) choice.Margin = new Thickness(10, 0, 0, 0);
            Grid.SetColumn(choice, i);
            choices.Children.Add(choice);
        }
        stack.Children.Add(choices);

        var divider = Ui.Divider(P);
        divider.Margin = new Thickness(0, 13, 0, 13);
        stack.Children.Add(divider);

        var languageRow = new Grid();
        languageRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        languageRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var languageTexts = new StackPanel();
        languageTexts.Children.Add(Ui.Text(L10n.S("Язык интерфейса", "Interface language"), 12.7,
            FontWeights.SemiBold, P.TextPrimaryBrush));
        var languageHint = Ui.Text(
            L10n.S(
                "По умолчанию — язык системы Windows. Для неподдерживаемых языков используется английский.",
                "Defaults to the Windows system language. Unsupported languages fall back to English."),
            11.2, FontWeights.Normal, P.TextSecondaryBrush, wrap: true, lineHeight: 16);
        languageHint.Margin = new Thickness(0, 3, 0, 0);
        languageTexts.Children.Add(languageHint);
        Grid.SetColumn(languageTexts, 0);
        languageRow.Children.Add(languageTexts);

        var languageButtons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(10, 0, 0, 0),
        };
        foreach (var preference in new[] { LanguagePreference.System, LanguagePreference.English, LanguagePreference.Russian })
        {
            var label = preference switch
            {
                LanguagePreference.English => "English",
                LanguagePreference.Russian => "Русский",
                _ => L10n.T("Системный"),
            };
            languageButtons.Children.Add(BuildLanguageChip(preference, label));
        }
        Grid.SetColumn(languageButtons, 1);
        languageRow.Children.Add(languageButtons);
        stack.Children.Add(languageRow);

        return Ui.Card(stack, P, 18);
    }

    private Border BuildThemeChoice(ThemePreference theme, bool selected)
    {
        var preview = new Border
        {
            Height = 58,
            CornerRadius = new CornerRadius(8),
            Background = P.FieldBrush,
            ClipToBounds = true,
        };
        if (theme == ThemePreference.System)
        {
            var split = new Grid();
            split.ColumnDefinitions.Add(new ColumnDefinition());
            split.ColumnDefinitions.Add(new ColumnDefinition());
            var light = BuildSwatch(Palette.ForScheme(false));
            var dark = BuildSwatch(Palette.ForScheme(true));
            Grid.SetColumn(light, 0);
            Grid.SetColumn(dark, 1);
            split.Children.Add(light);
            split.Children.Add(dark);
            preview.Child = split;
        }
        else
        {
            preview.Child = BuildSwatch(Palette.ForScheme(theme == ThemePreference.Dark));
        }

        var icon = theme switch
        {
            ThemePreference.Light => Icons.Sun,
            ThemePreference.Dark => Icons.Moon,
            _ => Icons.Monitor,
        };
        var info = new Grid();
        info.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        info.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        info.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var iconBlock = Ui.Icon(icon, 12, selected ? P.AccentBrush : P.TextSecondaryBrush);
        iconBlock.Margin = new Thickness(0, 0, 7, 0);
        Grid.SetColumn(iconBlock, 0);
        info.Children.Add(iconBlock);
        var texts = new StackPanel();
        texts.Children.Add(Ui.Text(AppModel.ThemeTitle(theme), 12.2, FontWeights.SemiBold, P.TextPrimaryBrush));
        texts.Children.Add(Ui.Text(AppModel.ThemeSubtitle(theme), 10.1, FontWeights.Normal, P.TextTertiaryBrush));
        Grid.SetColumn(texts, 1);
        info.Children.Add(texts);
        if (selected)
        {
            var check = Ui.Icon(Icons.Check, 12, P.AccentBrush);
            Grid.SetColumn(check, 2);
            info.Children.Add(check);
        }
        else
        {
            var circle = new Border
            {
                Width = 14,
                Height = 14,
                CornerRadius = new CornerRadius(7),
                BorderBrush = P.BorderStrongBrush,
                BorderThickness = new Thickness(1),
                VerticalAlignment = VerticalAlignment.Center,
            };
            Grid.SetColumn(circle, 2);
            info.Children.Add(circle);
        }
        info.Margin = new Thickness(0, 9, 0, 0);

        var stack = new StackPanel();
        stack.Children.Add(preview);
        stack.Children.Add(info);
        var choice = new Border
        {
            Child = stack,
            Padding = new Thickness(10),
            Background = selected ? P.Alpha(P.AccentSoft, 0.72) : P.FieldBrush,
            BorderBrush = selected ? P.Alpha(P.Accent, 0.55) : P.BorderBrush,
            BorderThickness = new Thickness(selected ? 1.5 : 1),
            CornerRadius = new CornerRadius(13),
            Cursor = System.Windows.Input.Cursors.Hand,
        };
        choice.MouseLeftButtonUp += (_, args) =>
        {
            args.Handled = true;
            Model.SetTheme(theme);
        };
        return choice;
    }

    private Grid BuildSwatch(Palette palette)
    {
        var grid = new Grid { Background = palette.BackgroundBrush, Margin = new Thickness(0) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var sidebar = new Border { Background = palette.SidebarBrush, Margin = new Thickness(4, 5, 0, 5), CornerRadius = new CornerRadius(3) };
        Grid.SetColumn(sidebar, 0);
        grid.Children.Add(sidebar);
        var lines = new StackPanel { Margin = new Thickness(7, 9, 0, 0) };
        lines.Children.Add(new Border { Width = 25, Height = 4, CornerRadius = new CornerRadius(2), Background = palette.Alpha(palette.Accent, 0.7), HorizontalAlignment = HorizontalAlignment.Left });
        var line1 = new Border { Width = 38, Height = 3, CornerRadius = new CornerRadius(1.5), Background = palette.Alpha(palette.TextTertiary, 0.4), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 5, 0, 0) };
        lines.Children.Add(line1);
        var line2 = new Border { Width = 30, Height = 3, CornerRadius = new CornerRadius(1.5), Background = palette.Alpha(palette.TextTertiary, 0.25), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 4, 0, 0) };
        lines.Children.Add(line2);
        Grid.SetColumn(lines, 1);
        grid.Children.Add(lines);
        var dot = new System.Windows.Shapes.Ellipse
        {
            Width = 7,
            Height = 7,
            Fill = palette.Alpha(palette.Success, 0.85),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 10, 8, 0),
        };
        Grid.SetColumnSpan(dot, 2);
        grid.Children.Add(dot);
        return grid;
    }

    private Border BuildLanguageChip(LanguagePreference preference, string label)
    {
        var selected = Model.Settings.Language == preference;
        var chip = new Border
        {
            Child = Ui.Text(label, 11.2, FontWeights.SemiBold,
                selected ? P.AccentBrush : P.TextSecondaryBrush),
            Padding = new Thickness(10, 6, 10, 6),
            Background = selected ? P.AccentSoftBrush : P.FieldBrush,
            BorderBrush = selected ? P.Alpha(P.Accent, 0.38) : P.BorderBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Margin = new Thickness(6, 0, 0, 0),
            Cursor = System.Windows.Input.Cursors.Hand,
        };
        chip.MouseLeftButtonUp += (_, args) =>
        {
            args.Handled = true;
            Model.SetLanguage(preference);
        };
        return chip;
    }

    private Border BuildBehaviorCard()
    {
        var stack = new StackPanel();
        stack.Children.Add(Ui.SectionLabel("Поведение", Icons.Sync, P));
        stack.Children.Add(BuildToggleRow(
            Icons.Sync,
            "Автопереподключение",
            L10n.T("Повторять SSH-соединение при обрыве. Пауза растёт от 1 до 30 секунд; системный прокси и защита от утечек всё это время остаются активными."),
            _autoReconnectToggle));
        var divider = Ui.Divider(P);
        divider.Margin = new Thickness(0, 14, 0, 14);
        stack.Children.Add(divider);
        stack.Children.Add(BuildToggleRow(
            Icons.Monitor,
            "Показывать системные приложения",
            L10n.S(
                "Добавлять системные утилиты Windows: curl, PowerShell, командную строку, WSL и другие.",
                "Include Windows system tools: curl, PowerShell, Command Prompt, WSL and more."),
            _showSystemToggle));
        var divider2 = Ui.Divider(P);
        divider2.Margin = new Thickness(0, 14, 0, 14);
        stack.Children.Add(divider2);

        var info = new Grid();
        info.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        info.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var infoIcon = Ui.Icon(Icons.Info, 12, P.TextTertiaryBrush);
        infoIcon.VerticalAlignment = VerticalAlignment.Top;
        infoIcon.Margin = new Thickness(0, 1, 9, 0);
        Grid.SetColumn(infoIcon, 0);
        info.Children.Add(infoIcon);
        var infoText = Ui.Text(
            L10n.S(
                $"Параметры сервера, список приложений и сайтов сохраняются локально в {Model.DataDirectory}.",
                $"Server settings, the app list and the site list are stored locally in {Model.DataDirectory}."),
            10.6, FontWeights.Normal, P.TextTertiaryBrush, wrap: true, lineHeight: 15);
        Grid.SetColumn(infoText, 1);
        info.Children.Add(infoText);
        stack.Children.Add(info);
        return Ui.Card(stack, P, 20);
    }

    private Grid BuildToggleRow(string icon, string title, string subtitle, ToggleSwitch toggle)
    {
        var grid = new Grid { Margin = new Thickness(0, 14, 0, 0) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var tile = Ui.IconTile(icon, P.Accent, P, 30, 13, 9);
        tile.VerticalAlignment = VerticalAlignment.Top;
        tile.Margin = new Thickness(0, 0, 12, 0);
        Grid.SetColumn(tile, 0);
        grid.Children.Add(tile);

        var texts = new StackPanel();
        texts.Children.Add(Ui.Text(L10n.T(title), 13, FontWeights.SemiBold, P.TextPrimaryBrush));
        var body = Ui.Text(subtitle, 11.7, FontWeights.Normal, P.TextSecondaryBrush, wrap: true, lineHeight: 16);
        body.Margin = new Thickness(0, 3, 0, 0);
        texts.Children.Add(body);
        Grid.SetColumn(texts, 1);
        grid.Children.Add(texts);

        toggle.VerticalAlignment = VerticalAlignment.Top;
        toggle.Margin = new Thickness(8, 0, 0, 0);
        Grid.SetColumn(toggle, 2);
        grid.Children.Add(toggle);
        return grid;
    }

    private Border BuildProxyCardContent()
    {
        var active = Model.SystemProxyActive;
        var stack = new StackPanel();
        stack.Children.Add(Ui.SectionLabel("Системный прокси", Icons.Network, P));

        var status = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
        status.Children.Add(Ui.Dot(active ? P.Success : P.TextTertiary));
        var statusText = Ui.Text(active ? L10n.T("Перенаправлен в приложение") : L10n.T("Не изменён"),
            13, FontWeights.SemiBold, P.TextPrimaryBrush, Ui.DisplayFont);
        statusText.Margin = new Thickness(8, 0, 0, 0);
        status.Children.Add(statusText);
        stack.Children.Add(status);

        if (active)
        {
            stack.Children.Add(InfoRow(L10n.T("Служба"), Model.ActiveServiceName ?? "—"));
            stack.Children.Add(InfoRow("HTTP · HTTPS · SOCKS5",
                Model.ProxyPort is ushort port ? $"127.0.0.1:{port}" : "—"));
        }
        else
        {
            var description = Ui.Text(
                L10n.S(
                    "При подключении HTTP-, HTTPS- и SOCKS-прокси Windows временно указывают на локальный маршрутизатор. Прежние значения сохраняются в резервной копии и возвращаются после отключения.",
                    "On connect, the Windows HTTP, HTTPS and SOCKS proxies temporarily point to the local router. Previous values are saved in a backup and restored after disconnect."),
                11.2, FontWeights.Normal, P.TextSecondaryBrush, wrap: true, lineHeight: 17);
            description.Margin = new Thickness(0, 10, 0, 0);
            stack.Children.Add(description);
        }

        if (Model.HasPendingProxyBackup && Model.State.Kind == ConnectionKind.Disconnected)
        {
            var warning = Ui.Banner(
                Icons.Warning,
                L10n.T("Системный прокси всё ещё может указывать на SSHeer. Верните сохранённые настройки."),
                StateTone.Warning, P);
            warning.Margin = new Thickness(0, 10, 0, 0);
            stack.Children.Add(warning);
            var restore = Ui.Button("Восстановить системный прокси", ButtonKind.Secondary, P,
                Model.RestoreSystemProxyFromSettings, Icons.Refresh);
            restore.Margin = new Thickness(0, 10, 0, 0);
            restore.HorizontalAlignment = HorizontalAlignment.Left;
            stack.Children.Add(restore);
        }
        else if (Model.State.Kind != ConnectionKind.Disconnected)
        {
            var note = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
            note.Children.Add(Ui.Icon(Icons.Check, 11, P.TextTertiaryBrush));
            var noteText = Ui.Text(L10n.T("Настройки вернутся автоматически после отключения"), 10.5,
                FontWeights.Normal, P.TextTertiaryBrush, wrap: true);
            noteText.Margin = new Thickness(5, 0, 0, 0);
            note.Children.Add(noteText);
            stack.Children.Add(note);
        }

        return Ui.Card(stack, P, 18);
    }

    private UIElement InfoRow(string label, string value)
    {
        var grid = new Grid { Margin = new Thickness(0, 0, 0, 5) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var labelBlock = Ui.Text(label, 10.2, FontWeights.Normal, P.TextTertiaryBrush);
        var valueBlock = Ui.Mono(value, 10.3, FontWeights.Medium, P.TextSecondaryBrush);
        valueBlock.HorizontalAlignment = HorizontalAlignment.Right;
        valueBlock.TextTrimming = TextTrimming.CharacterEllipsis;
        Grid.SetColumn(labelBlock, 0);
        Grid.SetColumn(valueBlock, 1);
        grid.Children.Add(labelBlock);
        grid.Children.Add(valueBlock);
        return grid;
    }

    private Border BuildLimitationsCard()
    {
        var stack = new StackPanel();
        stack.Children.Add(Ui.SectionLabel("Как это работает", Icons.Network, P));
        stack.Children.Add(LimitRow(Icons.Check, P.Success,
            L10n.T("Перенаправляет TCP-соединения выбранных приложений через SSH SOCKS5: HTTP, HTTPS CONNECT и SOCKS5.")));
        stack.Children.Add(LimitRow(Icons.Check, P.Success,
            L10n.T("Решения принимаются по хосту запроса и владельцу соединения. Список сайтов, режим и выбор приложений меняются на лету.")));
        stack.Children.Add(LimitRow(Icons.Check, P.Success,
            L10n.T("Для тоннельных запросов имя сайта разрешает SSH-сервер — локального DNS-запроса для них нет.")));
        var divider = Ui.Divider(P);
        divider.Margin = new Thickness(0, 12, 0, 12);
        stack.Children.Add(divider);
        stack.Children.Add(LimitRow(Icons.Warning, P.Warning,
            L10n.S(
                "Нужен системный прокси Windows (WinINet). Приложения с собственным сетевым стеком, UDP и QUIC не перехватываются.",
                "Requires the Windows system proxy (WinINet). Applications with their own network stack, as well as UDP and QUIC, are not intercepted.")));
        stack.Children.Add(LimitRow(Icons.Warning, P.Warning,
            L10n.T("Это не TUN/VPN уровня ядра: ICMP и трафик в обход системного прокси остаются вне тоннеля.")));
        stack.Children.Add(LimitRow(Icons.Key, P.Accent,
            L10n.S(
                "Пароль SSH не запрашивается. Ключи, ssh-agent и known_hosts остаются в %USERPROFILE%\\.ssh; приложение вызывает системный OpenSSH (ssh.exe).",
                "No SSH password is requested. Keys, ssh-agent and known_hosts stay in %USERPROFILE%\\.ssh; the app runs the system OpenSSH client (ssh.exe).")));
        return Ui.Card(stack, P, 20);
    }

    private Grid LimitRow(string icon, Color tint, string text)
    {
        var grid = new Grid { Margin = new Thickness(0, 8, 0, 0) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var iconBlock = Ui.Icon(icon, 11.5, new SolidColorBrush(tint));
        iconBlock.VerticalAlignment = VerticalAlignment.Top;
        iconBlock.Margin = new Thickness(0, 2, 9, 0);
        Grid.SetColumn(iconBlock, 0);
        grid.Children.Add(iconBlock);
        var block = Ui.Text(text, 11.4, FontWeights.Normal, P.TextSecondaryBrush, wrap: true, lineHeight: 16);
        Grid.SetColumn(block, 1);
        grid.Children.Add(block);
        return grid;
    }

    private Border BuildAboutCard()
    {
        var stack = new StackPanel();
        var top = new StackPanel { Orientation = Orientation.Horizontal };
        top.Children.Add(Ui.LogoMark(P, 44));
        var names = new StackPanel { Margin = new Thickness(11, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        names.Children.Add(Ui.Text("SSHeer", 16, FontWeights.Bold, P.TextPrimaryBrush, Ui.DisplayFont));
        var version = Assembly.GetExecutingAssembly().GetName().Version;
        var versionText = version != null
            ? $"{version.Major}.{version.Minor}.{version.Build} ({version.Revision})"
            : "1.0.0 (1)";
        var versionBlock = Ui.Mono(L10n.S($"Версия {versionText}", $"Version {versionText}"), 10.5,
            FontWeights.Normal, P.TextTertiaryBrush);
        versionBlock.Margin = new Thickness(0, 2, 0, 0);
        names.Children.Add(versionBlock);
        top.Children.Add(names);
        stack.Children.Add(top);

        var description = Ui.Text(
            L10n.S("Нативный клиент SSH-тоннеля для Windows. Ваши ключи и сервер остаются под вашим контролем.",
                "A native SSH tunnel client for Windows. Your keys and server stay under your control."),
            11.4, FontWeights.Normal, P.TextSecondaryBrush, wrap: true, lineHeight: 16);
        description.Margin = new Thickness(0, 12, 0, 0);
        stack.Children.Add(description);

        var open = Ui.Button("Открыть папку профиля", ButtonKind.Secondary, P, OpenProfileFolder, Icons.Folder);
        open.Margin = new Thickness(0, 12, 0, 0);
        open.HorizontalAlignment = HorizontalAlignment.Left;
        stack.Children.Add(open);

        var note = Ui.Text(L10n.S("Логи и настройки не покидают этот ПК.",
            "Logs and settings never leave this PC."), 10.3, FontWeights.Normal, P.TextTertiaryBrush);
        note.Margin = new Thickness(0, 10, 0, 0);
        stack.Children.Add(note);
        return Ui.Card(stack, P, 18);
    }

    private void OpenProfileFolder()
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = $"\"{Model.DataDirectory}\"",
                UseShellExecute = true,
            });
        }
        catch
        {
        }
    }

    public override void Refresh()
    {
        _autoReconnectToggle.SetOn(Model.Settings.AutoReconnect, false);
        _showSystemToggle.SetOn(Model.Settings.ShowSystemApps, false);
        var signature = string.Join("|", Model.SystemProxyActive, Model.ActiveServiceName, Model.ProxyPort,
            Model.HasPendingProxyBackup, Model.State.Kind);
        if (signature != _proxySignature)
        {
            _proxySignature = signature;
            _proxyCardHost.Content = BuildProxyCardContent();
        }
    }
}
