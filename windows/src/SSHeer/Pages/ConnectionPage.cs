using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using SSHeer.Core;

namespace SSHeer.Pages;

public sealed class ConnectionPage : PageBase
{
    private readonly FormField _hostField;
    private readonly FormField _portField;
    private readonly FormField _userField;
    private readonly FormField _keyField;
    private readonly ContentControl _statusPillHost = new();
    private readonly Border _guideBanner;
    private readonly ContentControl _summaryHost = new();
    private readonly ContentControl _actionHost = new();
    private readonly TextBlock _lockedLabel;
    private readonly ActionButton _guideButton;
    private readonly ActionButton _chooseButton;
    private readonly ActionButton _autoButton;
    private bool _syncing;

    public ConnectionPage(AppModel model, Palette palette) : base(model, palette)
    {
        _guideButton = Ui.Button("Инструкция по SSH", ButtonKind.Secondary, P, Model.RequestSshGuide, Icons.Apps);
        var right = new StackPanel { Orientation = Orientation.Horizontal };
        right.Children.Add(_guideButton);
        _statusPillHost.Margin = new Thickness(8, 0, 0, 0);
        _statusPillHost.Content = StatusViews.Pill(Model.State, P);
        right.Children.Add(_statusPillHost);

        _guideBanner = Ui.Banner(
            Icons.Key,
            L10n.S(
                "Впервые настраиваете SSH-доступ? Откройте пошаговую инструкцию: создание ключа на этом ПК, добавление его на сервер и проверка входа.",
                "New to SSH? Open the step-by-step guide: create a key on this PC, add it to the server and verify the login."),
            StateTone.Info, P,
            L10n.S("Открыть инструкцию", "Open guide"),
            Model.RequestSshGuide);

        _hostField = new FormField(P, L10n.T("203.0.113.10 или server.example.com"), Model.Settings.Host,
            monospaced: true);
        _portField = new FormField(P, "22", Model.PortText, monospaced: true);
        _userField = new FormField(P, L10n.T("имя пользователя на сервере"), Model.Settings.Username,
            monospaced: true);
        _keyField = new FormField(P,
            L10n.S("Авто: ssh-agent, %USERPROFILE%\\.ssh\\id_rsa, id_ed25519…",
                "Auto: ssh-agent, %USERPROFILE%\\.ssh\\id_rsa, id_ed25519…"),
            Model.Settings.KeyPath, monospaced: true);

        _hostField.Box.TextChanged += (_, _) =>
        {
            if (_syncing) return;
            Model.SetHost(_hostField.Text);
            UpdateDerived();
        };
        _portField.Box.TextChanged += (_, _) =>
        {
            if (_syncing) return;
            Model.SetPortText(_portField.Box.Text);
            if (_portField.Box.Text != Model.PortText)
            {
                _syncing = true;
                var caret = Math.Min(_portField.Box.CaretIndex, Model.PortText.Length);
                _portField.Text = Model.PortText;
                _portField.Box.CaretIndex = caret;
                _syncing = false;
            }
            _portField.SetError(Model.Settings.Port is < 1 or > 65535 && Model.PortText.Length > 0);
        };
        _userField.Box.TextChanged += (_, _) =>
        {
            if (_syncing) return;
            Model.SetUsername(_userField.Text);
            UpdateDerived();
        };
        _keyField.Box.TextChanged += (_, _) =>
        {
            if (_syncing) return;
            Model.SetKeyPath(_keyField.Text);
            UpdateDerived();
        };

        _chooseButton = Ui.Button("Выбрать…", ButtonKind.Secondary, P, ChooseKey);
        _autoButton = Ui.Button("Авто", ButtonKind.Ghost, P, () =>
        {
            Model.SetKeyPath("");
            _keyField.Text = "";
            UpdateDerived();
        });

        _lockedLabel = Ui.Text(L10n.T("Заблокировано на время сеанса"), 10.4, FontWeights.Medium,
            P.TextTertiaryBrush);

        var serverCard = BuildServerCard();
        var keyHelpCard = BuildKeyHelpCard();
        keyHelpCard.Margin = new Thickness(18, 0, 0, 0);

        var columns = new Grid();
        columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(318) });
        Grid.SetColumn(serverCard, 0);
        columns.Children.Add(serverCard);
        Grid.SetColumn(keyHelpCard, 1);
        columns.Children.Add(keyHelpCard);

        _summaryHost.Margin = new Thickness(0, 20, 0, 0);

        var content = new StackPanel();
        content.Children.Add(PageHeader("Подключение", "Сервер, логин и ключ для SSH-тоннеля", right));
        _guideBanner.Margin = new Thickness(0, 20, 0, 0);
        content.Children.Add(_guideBanner);
        columns.Margin = new Thickness(0, 20, 0, 0);
        content.Children.Add(columns);
        content.Children.Add(_summaryHost);

        Content = PageScroll(content);
        UpdateDerived();
        Refresh();
    }

    private Border BuildServerCard()
    {
        var stack = new StackPanel();
        var header = new Grid();
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var section = Ui.SectionLabel("SSH-сервер", Icons.Server, P);
        Grid.SetColumn(section, 0);
        header.Children.Add(section);
        var lockIcon = Ui.Icon(Icons.Lock, 10, P.TextTertiaryBrush);
        lockIcon.Margin = new Thickness(0, 0, 5, 0);
        var locked = new StackPanel { Orientation = Orientation.Horizontal };
        locked.Children.Add(lockIcon);
        locked.Children.Add(_lockedLabel);
        Grid.SetColumn(locked, 1);
        header.Children.Add(locked);
        stack.Children.Add(header);

        var fields = new StackPanel();
        var addressRow = new Grid();
        addressRow.Margin = new Thickness(0, 13, 0, 0);
        addressRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        addressRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(92) });

        var hostStack = new StackPanel();
        hostStack.Children.Add(FieldLabelBlock("Адрес сервера или IP"));
        _hostField.Root.Margin = new Thickness(0, 6, 0, 0);
        hostStack.Children.Add(_hostField.Root);
        Grid.SetColumn(hostStack, 0);
        addressRow.Children.Add(hostStack);

        var portStack = new StackPanel { Margin = new Thickness(12, 0, 0, 0) };
        portStack.Children.Add(FieldLabelBlock("Порт SSH"));
        _portField.Root.Margin = new Thickness(0, 6, 0, 0);
        portStack.Children.Add(_portField.Root);
        Grid.SetColumn(portStack, 1);
        addressRow.Children.Add(portStack);
        fields.Children.Add(addressRow);

        var userStack = new StackPanel { Margin = new Thickness(0, 13, 0, 0) };
        userStack.Children.Add(FieldLabelBlock("Логин"));
        _userField.Root.Margin = new Thickness(0, 6, 0, 0);
        userStack.Children.Add(_userField.Root);
        fields.Children.Add(userStack);

        var keyStack = new StackPanel { Margin = new Thickness(0, 13, 0, 0) };
        var keyLabel = new StackPanel { Orientation = Orientation.Horizontal };
        keyLabel.Children.Add(FieldLabelBlock("Приватный ключ"));
        var keyHint = Ui.Text(
            L10n.S("оставьте пустым для ssh-agent / %USERPROFILE%\\.ssh",
                "leave empty for ssh-agent / %USERPROFILE%\\.ssh"),
            11, FontWeights.Normal, P.TextTertiaryBrush);
        keyHint.Margin = new Thickness(6, 0, 0, 0);
        keyLabel.Children.Add(keyHint);
        keyStack.Children.Add(keyLabel);

        var keyRow = new Grid { Margin = new Thickness(0, 6, 0, 0) };
        keyRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        keyRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        keyRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(_keyField.Root, 0);
        keyRow.Children.Add(_keyField.Root);
        _chooseButton.Margin = new Thickness(8, 0, 0, 0);
        _chooseButton.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(_chooseButton, 1);
        keyRow.Children.Add(_chooseButton);
        _autoButton.Margin = new Thickness(4, 0, 0, 0);
        _autoButton.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(_autoButton, 2);
        keyRow.Children.Add(_autoButton);
        keyStack.Children.Add(keyRow);

        var passwordNote = Ui.Text(
            L10n.T("Пароль не запрашивается и не хранится. Используется только вход по ключу."),
            10.8, FontWeights.Normal, P.TextTertiaryBrush, wrap: true, lineHeight: 15);
        passwordNote.Margin = new Thickness(0, 12, 0, 0);
        keyStack.Children.Add(passwordNote);
        fields.Children.Add(keyStack);
        stack.Children.Add(fields);

        var divider = Ui.Divider(P);
        divider.Margin = new Thickness(0, 16, 0, 16);
        stack.Children.Add(divider);
        stack.Children.Add(_actionHost);

        return Ui.Card(stack, P, 20);
    }

    private TextBlock FieldLabelBlock(string text)
    {
        return Ui.Text(L10n.T(text), 12, FontWeights.SemiBold, P.TextSecondaryBrush);
    }

    private Border BuildKeyHelpCard()
    {
        var stack = new StackPanel();
        stack.Children.Add(Ui.SectionLabel("Доступ по ключу", Icons.Key, P));
        var title = Ui.Text(L10n.T("Как это работает"), 15, FontWeights.SemiBold, P.TextPrimaryBrush,
            Ui.DisplayFont);
        title.Margin = new Thickness(0, 11, 0, 0);
        stack.Children.Add(title);
        stack.Children.Add(KeyStep("1", "Выберите приложения",
            "Только их трафик будет идти через тоннель. Остальные приложения останутся напрямую."));
        stack.Children.Add(KeyStep("2", L10n.S("SSH-ключ уже на этом ПК", "The SSH key is already on this PC"),
            L10n.S(
                "Оставьте поле ключа пустым: сработают ssh-agent и ключи по умолчанию из %USERPROFILE%\\.ssh. Либо укажите файл вручную.",
                "Leave the key field empty: ssh-agent and the default keys from %USERPROFILE%\\.ssh will be used. Or choose a file manually."),
            alreadyLocalizedTitle: true));
        stack.Children.Add(KeyStep("3", "Подключитесь",
            "Приложение поднимет ssh -D (SOCKS5), временно настроит системный прокси и будет следить за соединением."));

        var divider = Ui.Divider(P);
        divider.Margin = new Thickness(0, 14, 0, 14);
        stack.Children.Add(divider);

        var banner = Ui.Banner(Icons.Shield,
            L10n.S(
                "Новый ключ хоста принимается при первом подключении и сохраняется в %USERPROFILE%\\.ssh\\known_hosts. Если ключ изменится, SSH остановится.",
                "A new host key is accepted on first connect and saved to %USERPROFILE%\\.ssh\\known_hosts. If the key changes, SSH stops."),
            StateTone.Info, P);
        stack.Children.Add(banner);
        var guide = Ui.Button("Полная инструкция по настройке", ButtonKind.Secondary, P, Model.RequestSshGuide,
            Icons.Apps);
        guide.Margin = new Thickness(0, 14, 0, 0);
        guide.HorizontalAlignment = HorizontalAlignment.Left;
        stack.Children.Add(guide);
        return Ui.Card(stack, P, 20);
    }

    private Grid KeyStep(string number, string title, string text, bool alreadyLocalizedTitle = false)
    {
        var grid = new Grid { Margin = new Thickness(0, 14, 0, 0) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var badge = Ui.NumberBadge(number, P.Accent, P, 27, 10.5);
        badge.Margin = new Thickness(0, 0, 11, 0);
        badge.VerticalAlignment = VerticalAlignment.Top;
        Grid.SetColumn(badge, 0);
        grid.Children.Add(badge);

        var stack = new StackPanel();
        stack.Children.Add(Ui.Text(alreadyLocalizedTitle ? title : L10n.T(title), 12.3, FontWeights.SemiBold,
            P.TextPrimaryBrush));
        var body = Ui.Text(L10n.T(text), 11.2, FontWeights.Normal, P.TextSecondaryBrush, wrap: true,
            lineHeight: 16);
        body.Margin = new Thickness(0, 3, 0, 0);
        stack.Children.Add(body);
        Grid.SetColumn(stack, 1);
        grid.Children.Add(stack);
        return grid;
    }

    private void ChooseKey()
    {
        var dialog = new OpenFileDialog
        {
            Title = L10n.S("Выберите приватный ключ SSH", "Choose an SSH private key"),
            Filter = L10n.S("Ключи SSH (*.pem; *.key; id_*)|*.pem;*.key;id_*|Все файлы (*.*)|*.*",
                "SSH keys (*.pem; *.key; id_*)|*.pem;*.key;id_*|All files (*.*)|*.*"),
            CheckFileExists = true,
            Multiselect = false,
        };
        var sshDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".ssh");
        if (Directory.Exists(sshDir)) dialog.InitialDirectory = sshDir;
        if (dialog.ShowDialog() != true) return;
        Model.SetKeyPath(dialog.FileName);
        _keyField.Text = dialog.FileName;
        UpdateDerived();
    }

    private string SummaryText()
    {
        var apps = Model.SelectedCount;
        var sites = Model.Rules.Count;
        var modeCounts = L10n.S(
            $"{Model.AppsInAllTrafficModeCount} весь трафик, {Model.AppsInSitesModeCount} по списку",
            $"{Model.AppsInAllTrafficModeCount} all traffic, {Model.AppsInSitesModeCount} listed");
        var rulesWord = L10n.RussianPlural(sites, "правило", "правила", "правил");
        return L10n.S(
            $"Профиль: {apps} прил. · {sites} {rulesWord} · {modeCounts} · защита от утечек {(Model.Settings.KillSwitch ? "вкл." : "выкл.")}",
            $"Profile: {apps} apps · {sites} rules · {modeCounts} · leak protection {(Model.Settings.KillSwitch ? "on" : "off")}");
    }

    private void UpdateDerived()
    {
        var hostEmpty = string.IsNullOrWhiteSpace(Model.Settings.Host) ||
                        string.IsNullOrWhiteSpace(Model.Settings.Username);
        _guideBanner.Visibility = hostEmpty ? Visibility.Visible : Visibility.Collapsed;

        if (Model.SelectedCount > 0 || Model.Rules.Count > 0)
        {
            _summaryHost.Content = Ui.Banner(Icons.Check, SummaryText(), StateTone.Success, P);
        }
        else
        {
            _summaryHost.Content = null;
        }

        _autoButton.Visibility = string.IsNullOrEmpty(Model.Settings.KeyPath)
            ? Visibility.Collapsed
            : Visibility.Visible;
    }

    public override void Refresh()
    {
        _statusPillHost.Content = StatusViews.Pill(Model.State, P);

        _syncing = true;
        _hostField.Text = Model.Settings.Host;
        _portField.Text = Model.PortText;
        _userField.Text = Model.Settings.Username;
        _keyField.Text = Model.Settings.KeyPath;
        _syncing = false;

        var locked = Model.ConnectionFieldsLocked;
        _hostField.SetEnabled(!locked);
        _portField.SetEnabled(!locked);
        _userField.SetEnabled(!locked);
        _keyField.SetEnabled(!locked);
        _chooseButton.SetEnabled(!locked);
        _autoButton.SetEnabled(!locked);
        _lockedLabel.Visibility = locked ? Visibility.Visible : Visibility.Collapsed;
        _portField.SetError(Model.Settings.Port is < 1 or > 65535 && Model.PortText.Length > 0);

        _actionHost.Content = BuildActionRow();
        UpdateDerived();
    }

    private UIElement BuildActionRow()
    {
        switch (Model.State.Kind)
        {
            case ConnectionKind.Disconnected:
            {
                var panel = new StackPanel { Orientation = Orientation.Horizontal };
                panel.Children.Add(Ui.Button("Подключить", ButtonKind.Primary, P, Model.Connect, Icons.Bolt));
                var apps = Ui.Button("Приложения", ButtonKind.Secondary, P, () => Model.Navigate(AppPage.Apps));
                apps.Margin = new Thickness(9, 0, 0, 0);
                panel.Children.Add(apps);
                var sites = Ui.Button("Сайты", ButtonKind.Secondary, P, () => Model.Navigate(AppPage.Sites));
                sites.Margin = new Thickness(9, 0, 0, 0);
                panel.Children.Add(sites);
                return panel;
            }
            case ConnectionKind.Offline:
            {
                var stack = new StackPanel();
                if (!string.IsNullOrEmpty(Model.LastError))
                {
                    var message = Ui.Text(Model.LastError, 11.3, FontWeights.Normal, P.TextSecondaryBrush,
                        wrap: true, lineHeight: 16);
                    message.Margin = new Thickness(0, 0, 0, 10);
                    message.MaxHeight = 54;
                    message.TextTrimming = TextTrimming.CharacterEllipsis;
                    stack.Children.Add(message);
                }
                var row = new Grid();
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var buttons = new StackPanel { Orientation = Orientation.Horizontal };
                buttons.Children.Add(Ui.Button("Повторить", ButtonKind.Primary, P, Model.RetryNow, Icons.Refresh));
                var disconnect = Ui.Button("Отключить", ButtonKind.Outline, P, Model.Disconnect, Icons.Stop);
                disconnect.Margin = new Thickness(9, 0, 0, 0);
                buttons.Children.Add(disconnect);
                Grid.SetColumn(buttons, 0);
                row.Children.Add(buttons);
                var hint = Ui.Text(L10n.T("Поля можно изменить перед повтором"), 10.3, FontWeights.Normal,
                    P.TextTertiaryBrush);
                hint.VerticalAlignment = VerticalAlignment.Center;
                Grid.SetColumn(hint, 2);
                row.Children.Add(hint);
                stack.Children.Add(row);
                return stack;
            }
            default:
            {
                var row = new Grid();
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var disconnect = Ui.Button("Отключить", ButtonKind.Outline, P, Model.Disconnect, Icons.Stop);
                Grid.SetColumn(disconnect, 0);
                row.Children.Add(disconnect);
                var hint = Ui.Text(
                    Model.State.Kind == ConnectionKind.Connected
                        ? L10n.T("Чтобы изменить сервер, сначала отключите тоннель.")
                        : L10n.T("Параметры станут доступны после остановки тоннеля."),
                    10.3, FontWeights.Normal, P.TextTertiaryBrush, wrap: true);
                hint.VerticalAlignment = VerticalAlignment.Center;
                hint.Margin = new Thickness(12, 0, 0, 0);
                Grid.SetColumn(hint, 2);
                row.Children.Add(hint);
                return row;
            }
        }
    }
}
