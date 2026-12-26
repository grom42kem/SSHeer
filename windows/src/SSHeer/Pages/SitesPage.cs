using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using SSHeer.Core;

namespace SSHeer.Pages;

public sealed class SitesPage : PageBase
{
    private readonly FormField _domainField;
    private readonly TextBlock _errorText;
    private readonly StackPanel _errorRow;
    private readonly ActionButton _addButton;
    private readonly ContentControl _livePillHost = new();
    private readonly ContentControl _countPillHost = new();
    private readonly ContentControl _modeBannerHost = new();
    private readonly ContentControl _rulesHost = new();
    private readonly ActionButton _clearButton;
    private readonly ContentControl _killBannerHost = new();
    private int _builtSitesModeCount = -1;
    private string? _rulesSignature;
    private bool? _builtKillSwitch;

    public SitesPage(AppModel model, Palette palette) : base(model, palette)
    {
        _domainField = new FormField(P, L10n.T("example.com или *.example.com"), "", monospaced: true);
        _domainField.Box.KeyDown += (_, args) =>
        {
            if (args.Key == Key.Enter)
            {
                args.Handled = true;
                AddDomain();
            }
        };
        _domainField.Box.TextChanged += (_, _) =>
        {
            Model.ClearDomainInputError();
            UpdateError();
        };

        _errorText = Ui.Text("", 11.3, FontWeights.Medium, P.DangerBrush, wrap: true, lineHeight: 15);
        var errorIcon = Ui.Icon(Icons.Warning, 11, P.DangerBrush);
        errorIcon.Margin = new Thickness(0, 1, 5, 0);
        errorIcon.VerticalAlignment = VerticalAlignment.Top;
        _errorRow = new StackPanel { Orientation = Orientation.Horizontal };
        _errorRow.Children.Add(errorIcon);
        _errorRow.Children.Add(_errorText);
        _errorRow.Visibility = Visibility.Collapsed;

        _addButton = Ui.Button("Добавить", ButtonKind.Primary, P, AddDomain, Icons.Add);

        var addCard = BuildAddRuleCard();

        _clearButton = Ui.Button("Очистить список", ButtonKind.Ghost, P, Model.ClearDomains);

        var rulesCard = BuildRulesCard();
        var left = new StackPanel();
        left.Children.Add(addCard);
        rulesCard.Margin = new Thickness(0, 18, 0, 0);
        left.Children.Add(rulesCard);

        var syntaxCard = BuildSyntaxCard();
        var right = new StackPanel();
        right.Children.Add(syntaxCard);
        _killBannerHost.Margin = new Thickness(0, 18, 0, 0);
        right.Children.Add(_killBannerHost);

        right.Width = 300;
        var columns = new Grid();
        columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(318) });
        Grid.SetColumn(left, 0);
        columns.Children.Add(left);
        right.Margin = new Thickness(18, 0, 0, 0);
        right.Width = double.NaN;
        Grid.SetColumn(right, 1);
        columns.Children.Add(right);

        var rightHeader = new StackPanel { Orientation = Orientation.Horizontal };
        _livePillHost.Margin = new Thickness(0, 0, 7, 0);
        rightHeader.Children.Add(_livePillHost);
        _countPillHost.Content = CountPill();
        rightHeader.Children.Add(_countPillHost);

        var content = new StackPanel();
        content.Children.Add(PageHeader(
            "Сайты",
            "Домены и адреса для приложений в режиме «Только сайты»",
            rightHeader));
        _modeBannerHost.Margin = new Thickness(0, 20, 0, 0);
        content.Children.Add(_modeBannerHost);
        columns.Margin = new Thickness(0, 20, 0, 0);
        content.Children.Add(columns);

        Content = PageScroll(content);
        Refresh();
    }

    private Border BuildAddRuleCard()
    {
        var stack = new StackPanel();
        stack.Children.Add(Ui.SectionLabel("Добавить правило", Icons.Add, P));

        var row = new Grid { Margin = new Thickness(0, 13, 0, 0) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(_domainField.Root, 0);
        row.Children.Add(_domainField.Root);
        _addButton.Margin = new Thickness(9, 0, 0, 0);
        _addButton.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(_addButton, 1);
        row.Children.Add(_addButton);
        stack.Children.Add(row);

        _errorRow.Margin = new Thickness(0, 8, 0, 0);
        stack.Children.Add(_errorRow);

        var note = Ui.Text(
            L10n.T("Введите один домен или IP-адрес и нажмите Return. Список сохраняется автоматически; при активном сеансе правило применяется к новым соединениям без переподключения."),
            10.8, FontWeights.Normal, P.TextTertiaryBrush, wrap: true, lineHeight: 15);
        note.Margin = new Thickness(0, 10, 0, 0);
        stack.Children.Add(note);

        var example = Ui.Button("Подставить пример", ButtonKind.Ghost, P, InsertExample, Icons.Edit);
        example.Margin = new Thickness(0, 8, 0, 0);
        example.HorizontalAlignment = HorizontalAlignment.Left;
        stack.Children.Add(example);

        return Ui.Card(stack, P, 20);
    }

    private Border BuildRulesCard()
    {
        var stack = new StackPanel();
        var header = new Grid();
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var label = Ui.SectionLabel("Список сайтов", Icons.List, P);
        Grid.SetColumn(label, 0);
        header.Children.Add(label);
        _clearButton.HorizontalAlignment = HorizontalAlignment.Right;
        Grid.SetColumn(_clearButton, 1);
        header.Children.Add(_clearButton);
        stack.Children.Add(header);
        _rulesHost.Margin = new Thickness(0, 10, 0, 0);
        stack.Children.Add(_rulesHost);

        return new Border
        {
            Child = stack,
            Padding = new Thickness(0),
        };
    }

    private Border BuildSyntaxCard()
    {
        var stack = new StackPanel();
        stack.Children.Add(Ui.SectionLabel("Синтаксис", Icons.Globe, P));
        stack.Children.Add(SyntaxRow("example.com", "этот сайт и www.example.com"));
        stack.Children.Add(SyntaxRow("*.google.com", "все поддомены; сам google.com — отдельно"));
        stack.Children.Add(SyntaxRow("203.0.113.7", "точный IPv4- или IPv6-адрес"));
        stack.Children.Add(SyntaxRow("10.0.0.0/8", "подсеть IPv4 или IPv6"));
        var divider = Ui.Divider(P);
        divider.Margin = new Thickness(0, 12, 0, 12);
        stack.Children.Add(divider);
        var note = Ui.Text(
            L10n.T("Регистр букв и точка в конце не важны. Точный домен также покрывает вариант с www. Символ * можно использовать только как «*.домен»."),
            10.4, FontWeights.Normal, P.TextTertiaryBrush, wrap: true, lineHeight: 15);
        stack.Children.Add(note);
        return Ui.Card(stack, P, 18);
    }

    private StackPanel SyntaxRow(string pattern, string explanation)
    {
        var stack = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
        stack.Children.Add(Ui.Mono(pattern, 11.7, FontWeights.SemiBold, P.AccentBrush));
        var text = Ui.Text(L10n.T(explanation), 10.6, FontWeights.Normal, P.TextSecondaryBrush, wrap: true,
            lineHeight: 15);
        text.Margin = new Thickness(0, 2, 0, 0);
        stack.Children.Add(text);
        return stack;
    }

    private Border CountPill()
    {
        var count = Model.Rules.Count;
        var russian = $"{count} {L10n.RussianPlural(count, "правило", "правила", "правил")}";
        return Ui.Pill(L10n.S(russian, count == 1 ? "1 rule" : $"{count} rules"),
            Icons.List, P.AccentBrush, P);
    }

    private void InsertExample()
    {
        var examples = new[] { "*.google.com", "example.com", "10.0.0.0/8" };
        _domainField.Text = examples[Random.Shared.Next(examples.Length)];
        _domainField.Box.CaretIndex = _domainField.Box.Text.Length;
        _domainField.Box.Focus();
    }

    private void AddDomain()
    {
        var trimmed = _domainField.Box.Text.Trim();
        if (trimmed.Length == 0)
        {
            Model.SetDomainInputError(L10n.S("Введите домен, например example.com.",
                "Enter a domain, for example example.com."));
            return;
        }
        if (Model.AddDomain(trimmed))
        {
            _domainField.Text = "";
        }
    }

    private void UpdateError()
    {
        var error = Model.DomainInputError;
        _errorRow.Visibility = string.IsNullOrEmpty(error) ? Visibility.Collapsed : Visibility.Visible;
        _errorText.Text = error ?? "";
    }

    public override void Refresh()
    {
        _countPillHost.Content = CountPill();
        var live = Model.State.Kind == ConnectionKind.Connected && Model.AppsInSitesModeCount > 0;
        _livePillHost.Content = live
            ? Ui.Pill(L10n.S("На лету", "Live"), Icons.Bolt, P.SuccessBrush, P)
            : null;

        if (_builtSitesModeCount != Model.AppsInSitesModeCount)
        {
            _builtSitesModeCount = Model.AppsInSitesModeCount;
            _modeBannerHost.Content = Model.AppsInSitesModeCount > 0
                ? Ui.Banner(Icons.Bolt,
                    L10n.S(
                        $"Список применяется к приложениям в режиме «Только сайты» ({Model.AppsInSitesModeCount}): совпавшие сайты идут через тоннель, остальные — напрямую. Изменения списка применяются сразу, без переподключения.",
                        $"The list applies to apps in “Listed sites” mode ({Model.AppsInSitesModeCount}): matching sites go through the tunnel, the rest go direct. List changes apply immediately, without reconnecting."),
                    StateTone.Success, P)
                : Ui.Banner(Icons.Connection,
                    L10n.T("Список сохранён, но пока не применяется: ни одному приложению не выбран режим «Только сайты». Настройте режим для приложения в разделе «Приложения»."),
                    StateTone.Warning, P,
                    L10n.T("Настроить приложения"),
                    () => Model.Navigate(AppPage.Apps));
        }

        var signature = string.Join("\n", Model.Rules.Select(rule => rule.Pattern));
        if (signature != _rulesSignature)
        {
            _rulesSignature = signature;
            RebuildRules();
        }

        if (_builtKillSwitch != Model.Settings.KillSwitch)
        {
            _builtKillSwitch = Model.Settings.KillSwitch;
            var on = Model.Settings.KillSwitch;
            _killBannerHost.Content = Ui.Banner(
                Icons.Shield,
                on
                    ? L10n.T("Защита от утечек включена. Если тоннель недоступен, сайты из списка блокируются для приложений в режиме «Только сайты», а трафик приложений в режиме «Весь трафик» блокируется целиком. Несовпавшие сайты идут напрямую.")
                    : L10n.T("Защита от утечек выключена. Если тоннель недоступен, сайты из списка временно идут напрямую, как и остальной трафик."),
                on ? StateTone.Info : StateTone.Warning, P);
        }

        UpdateError();
    }

    private void RebuildRules()
    {
        var rules = Model.Rules;
        _clearButton.Visibility = rules.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        _clearButton.SetEnabled(rules.Count > 0);
        if (rules.Count == 0)
        {
            var empty = Ui.EmptyState(
                Icons.Globe,
                "Список сайтов пуст",
                "Добавьте домен или IP-адрес выше. В режиме «Список сайтов» только эти адреса пойдут через тоннель, остальные — напрямую.",
                P);
            _rulesHost.Content = Ui.Card(empty, P, 12);
            return;
        }

        var rows = new StackPanel { Margin = new Thickness(0, 4, 0, 4) };
        for (var i = 0; i < rules.Count; i++)
        {
            rows.Children.Add(BuildRuleRow(rules[i]));
            if (i < rules.Count - 1)
            {
                var divider = Ui.Divider(P, 0.75);
                divider.Margin = new Thickness(43, 0, 8, 0);
                rows.Children.Add(divider);
            }
        }
        _rulesHost.Content = Ui.Card(rows, P, 8, 16);
    }

    private Border BuildRuleRow(DomainRule rule)
    {
        var (icon, kindTitle, tint) = rule.RuleKind switch
        {
            DomainRule.Kind.Wildcard => (Icons.Globe, "ПОДДОМЕНЫ", P.AccentSecond),
            DomainRule.Kind.Ip => (Icons.Network, "IP", P.Success),
            DomainRule.Kind.Cidr => (Icons.Network, "ПОДСЕТЬ", P.Warning),
            _ => (Icons.Globe, "ТОЧНЫЙ", P.Accent),
        };
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var iconTile = Ui.IconTile(icon, tint, P, 28, 11, 8);
        iconTile.Margin = new Thickness(8, 0, 10, 0);
        Grid.SetColumn(iconTile, 0);
        grid.Children.Add(iconTile);

        var pattern = Ui.Mono(rule.Pattern, 12.8, FontWeights.Medium, P.TextPrimaryBrush);
        pattern.VerticalAlignment = VerticalAlignment.Center;
        pattern.TextTrimming = TextTrimming.CharacterEllipsis;
        Grid.SetColumn(pattern, 1);
        grid.Children.Add(pattern);

        var tag = Ui.Tag(kindTitle, P.Alpha(tint, 1), P);
        tag.Margin = new Thickness(8, 0, 6, 0);
        Grid.SetColumn(tag, 2);
        grid.Children.Add(tag);

        var deleteButton = Ui.Button("", ButtonKind.Icon, P, () => Model.RemoveDomain(rule.Pattern), Icons.Delete,
            tooltip: L10n.S($"Удалить правило {rule.Pattern}", $"Remove rule {rule.Pattern}"));
        deleteButton.SetIcon(Icons.Delete);
        Grid.SetColumn(deleteButton, 3);
        grid.Children.Add(deleteButton);

        var row = new Border
        {
            Child = grid,
            Padding = new Thickness(0, 8, 0, 8),
            Background = Brushes.Transparent,
            CornerRadius = new CornerRadius(10),
        };
        row.MouseEnter += (_, _) => row.Background = P.Alpha(P.Hover, 0.55);
        row.MouseLeave += (_, _) => row.Background = Brushes.Transparent;
        return row;
    }
}
