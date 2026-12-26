using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;
using SSHeer.Core;

namespace SSHeer.Pages;

public sealed class AppsPage : PageBase
{
    private readonly SearchField _search;
    private readonly ContentControl _selectedPillHost = new();
    private readonly Border _warningBanner;
    private readonly ScrollViewer _listScroll;
    private readonly StackPanel _listPanel = new();
    private readonly TextBlock _foundText;
    private string _query = "";
    private int _builtVersion = -1;
    private bool _builtShowSystemApps;
    private string _builtQuery = "";

    public AppsPage(AppModel model, Palette palette) : base(model, palette)
    {
        _selectedPillHost.Content = SelectedPill();

        var infoBanner = Ui.Banner(
            Icons.Info,
            L10n.S(
                "Приложение использует системный HTTP/HTTPS/SOCKS-прокси Windows (WinINet). Для каждого выбранного приложения выберите режим: весь трафик или только сайты из списка. Невыбранные приложения идут напрямую. Программы, игнорирующие системный прокси (а также UDP/QUIC), не перенаправляются; уже открытое приложение может потребовать перезапуска после подключения.",
                "Applications use the Windows system HTTP/HTTPS/SOCKS proxy (WinINet). For each selected application, choose a mode: all traffic or listed sites only. Unselected applications go direct. Programs that ignore the system proxy (as well as UDP/QUIC) cannot be redirected; an app that was already open may need a restart after connecting."),
            StateTone.Info, P);

        _search = new SearchField(P,
            L10n.S("Поиск по названию, пути или ID", "Search by name, path or ID"));
        _search.Root.Width = 300;
        _search.Box.TextChanged += (_, _) =>
        {
            var next = _search.Box.Text;
            if (next == _query) return;
            _query = next;
            RebuildList(resetScroll: true);
        };

        _foundText = Ui.Text("", 11, FontWeights.Normal, P.TextSecondaryBrush);
        _foundText.VerticalAlignment = VerticalAlignment.Center;
        _foundText.HorizontalAlignment = HorizontalAlignment.Right;

        var refreshButton = Ui.Button("Обновить", ButtonKind.Secondary, P, () => Model.RefreshInstalledApps(),
            Icons.Refresh, tooltip: L10n.T("Обновить список приложений"));
        var addButton = Ui.Button(L10n.S("Добавить .exe…", "Add .exe…"), ButtonKind.Secondary, P, AddExecutable,
            Icons.Add, tooltip: L10n.S("Выбрать исполняемый файл вручную",
                "Choose an executable file manually"));
        addButton.Margin = new Thickness(10, 0, 0, 0);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        buttons.Children.Add(refreshButton);
        buttons.Children.Add(addButton);

        var searchRow = new Grid();
        searchRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        searchRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        searchRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(_search.Root, 0);
        searchRow.Children.Add(_search.Root);
        _foundText.Margin = new Thickness(10, 0, 10, 0);
        Grid.SetColumn(_foundText, 1);
        searchRow.Children.Add(_foundText);
        Grid.SetColumn(buttons, 2);
        searchRow.Children.Add(buttons);

        _warningBanner = Ui.Banner(
            Icons.Warning,
            L10n.T("Пока ничего не выбрано. Включите переключатель напротив нужного приложения. Тоннель применяется только к отмеченным программам."),
            StateTone.Warning, P);

        var top = new StackPanel { Margin = new Thickness(30, 28, 30, 0) };
        top.Children.Add(PageHeader(
            "Приложения",
            "Выберите программы, трафик которых должен идти через SSH-тоннель",
            _selectedPillHost));
        infoBanner.Margin = new Thickness(0, 20, 0, 0);
        top.Children.Add(infoBanner);
        searchRow.Margin = new Thickness(0, 14, 0, 0);
        top.Children.Add(searchRow);
        _warningBanner.Margin = new Thickness(0, 12, 0, 0);
        top.Children.Add(_warningBanner);

        _listScroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = _listPanel,
            Margin = new Thickness(30, 10, 30, 0),
            CanContentScroll = false,
        };
        _listPanel.Margin = new Thickness(0, 0, 0, 26);

        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        Grid.SetRow(top, 0);
        root.Children.Add(top);
        Grid.SetRow(_listScroll, 1);
        root.Children.Add(_listScroll);
        Content = root;

        Refresh();
    }

    private static string SelectedPillText(int count) =>
        L10n.S($"Выбрано {count}", $"Selected {count}");

    private Border SelectedPill() =>
        Ui.Pill(SelectedPillText(Model.SelectedCount), Icons.Check, P.AccentBrush, P);

    public override void Refresh()
    {
        _selectedPillHost.Content = SelectedPill();
        _warningBanner.Visibility = Model.SelectedCount == 0 ? Visibility.Visible : Visibility.Collapsed;
        var needsRebuild = Model.AppsVersion != _builtVersion ||
                           _builtShowSystemApps != Model.Settings.ShowSystemApps ||
                           _builtQuery != _query;
        if (!needsRebuild) return;
        RebuildList(resetScroll: false);
    }

    private List<InstalledApp> FilteredApps()
    {
        var needle = _query.Trim();
        IEnumerable<InstalledApp> apps = Model.AvailableApps;
        if (needle.Length > 0)
        {
            apps = apps.Where(app =>
                app.Name.Contains(needle, StringComparison.CurrentCultureIgnoreCase) ||
                app.BundleID.Contains(needle, StringComparison.OrdinalIgnoreCase) ||
                app.Path.Contains(needle, StringComparison.OrdinalIgnoreCase));
        }
        return apps
            .OrderByDescending(app => Model.IsSelected(app))
            .ThenBy(app => app.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(app => app.Path, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private void RebuildList(bool resetScroll)
    {
        var offset = resetScroll ? 0 : _listScroll.VerticalOffset;
        _builtVersion = Model.AppsVersion;
        _builtShowSystemApps = Model.Settings.ShowSystemApps;
        _builtQuery = _query;

        var apps = FilteredApps();
        _listPanel.Children.Clear();
        if (apps.Count == 0)
        {
            var empty = Ui.EmptyState(
                Icons.Search,
                _query.Length == 0 ? "Приложения не найдены" : "Ничего не найдено",
                _query.Length == 0
                    ? L10n.T("Нажмите кнопку обновления или включите показ системных приложений в настройках.")
                    : L10n.T("Попробуйте другое название или очистите поиск."),
                P);
            _listPanel.Children.Add(Ui.Card(empty, P, 12));
        }
        else
        {
            foreach (var app in apps)
            {
                _listPanel.Children.Add(BuildAppRow(app));
            }
        }

        _listPanel.Children.Add(BuildFooter());

        if (_query.Trim().Length > 0)
        {
            _foundText.Text = L10n.S($"Найдено: {apps.Count}", $"Found: {apps.Count}");
            _foundText.Visibility = Visibility.Visible;
        }
        else
        {
            _foundText.Text = "";
            _foundText.Visibility = Visibility.Collapsed;
        }

        Dispatcher.BeginInvoke(new Action(() =>
        {
            _listScroll.ScrollToVerticalOffset(resetScroll ? 0 : offset);
        }), System.Windows.Threading.DispatcherPriority.Background);
    }

    private TextBlock BuildFooter()
    {
        var extra = Model.Settings.ShowSystemApps
            ? L10n.S(" и системные утилиты Windows", " and Windows system tools")
            : "";
        var text = Ui.Text(
            L10n.S(
                $"Список сканируется из меню «Пуск» и зарегистрированных приложений{extra}. Приложение определяется по владельцу TCP-соединения; для служебных процессов учитывается цепочка родителей. Для других программ используйте «Добавить .exe…».",
                $"The list is scanned from the Start Menu and registered applications{extra}. An application is identified by the owner of the TCP connection; helper processes are resolved through their parent chain. Use “Add .exe…” for any other program."),
            10.4, FontWeights.Normal, P.TextTertiaryBrush, wrap: true, lineHeight: 15);
        text.Margin = new Thickness(0, 6, 0, 0);
        return text;
    }

    private Border BuildAppRow(InstalledApp app)
    {
        var selectedModel = Model.SelectedAppFor(app);
        var selected = selectedModel != null;
        var row = new Border
        {
            CornerRadius = new CornerRadius(13),
            Padding = new Thickness(12, selected ? 9 : 8, 12, selected ? 9 : 8),
            Background = selected ? P.Alpha(P.SelectedRow, 0.72) : P.Alpha(P.Card, 0.8),
            BorderBrush = selected ? P.Alpha(P.Accent, 0.3) : P.BorderBrush,
            BorderThickness = new Thickness(1),
            Margin = new Thickness(0, 0, 0, 6),
        };
        row.MouseEnter += (_, _) =>
        {
            if (!selected) row.Background = P.Alpha(P.Hover, 0.7);
        };
        row.MouseLeave += (_, _) =>
        {
            if (!selected) row.Background = P.Alpha(P.Card, 0.8);
        };

        var content = new StackPanel();
        var top = new Grid();
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var icon = IconCache.AppIcon(app.Path, P, 34);
        icon.Margin = new Thickness(0, 0, 12, 0);
        Grid.SetColumn(icon, 0);
        top.Children.Add(icon);

        var texts = new StackPanel();
        var nameRow = new Grid();
        nameRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        nameRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var name = Ui.Text(app.Name, 13.2, FontWeights.SemiBold, P.TextPrimaryBrush);
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        Grid.SetColumn(name, 0);
        nameRow.Children.Add(name);
        if (selected)
        {
            var tag = Ui.Tag("ЧЕРЕЗ ТОННЕЛЬ", P.AccentBrush, P);
            tag.Margin = new Thickness(7, 0, 0, 0);
            Grid.SetColumn(tag, 1);
            nameRow.Children.Add(tag);
        }
        texts.Children.Add(nameRow);

        var id = Ui.Mono(string.IsNullOrEmpty(app.BundleID) ? app.Path : app.BundleID, 10.1,
            FontWeights.Normal, P.TextTertiaryBrush);
        id.TextTrimming = TextTrimming.CharacterEllipsis;
        id.Margin = new Thickness(0, 3, 0, 0);
        texts.Children.Add(id);
        Grid.SetColumn(texts, 1);
        top.Children.Add(texts);

        var toggle = new ToggleSwitch(P, selected, P.Accent, on => Model.ToggleApp(app));
        toggle.Margin = new Thickness(10, 0, 0, 0);
        toggle.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(toggle, 2);
        top.Children.Add(toggle);
        content.Children.Add(top);

        if (selectedModel != null)
        {
            var routeRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(46, 8, 0, 0),
            };
            var label = Ui.Text(L10n.T("Маршрут:"), 10.4, FontWeights.SemiBold, P.TextTertiaryBrush);
            label.Width = 58;
            label.VerticalAlignment = VerticalAlignment.Center;
            routeRow.Children.Add(label);
            routeRow.Children.Add(ModeChip(
                "Весь трафик", Icons.Bolt, selectedModel.RoutingMode == RoutingMode.All, P.Accent,
                () => Model.SetAppMode(app.Path, RoutingMode.All)));
            routeRow.Children.Add(ModeChip(
                "Только сайты", Icons.List, selectedModel.RoutingMode == RoutingMode.Sites, P.AccentSecond,
                () => Model.SetAppMode(app.Path, RoutingMode.Sites)));
            content.Children.Add(routeRow);
        }

        row.Child = content;
        return row;
    }

    private Border ModeChip(string title, string icon, bool selected, Color tint, Action onClick)
    {
        var tintBrush = new SolidColorBrush(tint);
        var foreground = selected ? tintBrush : P.TextSecondaryBrush;
        var content = new StackPanel { Orientation = Orientation.Horizontal };
        content.Children.Add(Ui.Icon(selected ? Icons.Check : icon, 10.5, foreground));
        var label = Ui.Text(L10n.T(title), 10.8, FontWeights.SemiBold, foreground);
        label.Margin = new Thickness(5, 0, 0, 0);
        content.Children.Add(label);
        var chip = new Border
        {
            Child = content,
            Padding = new Thickness(9, 5, 9, 5),
            Background = selected ? P.Alpha(tint, 0.13) : P.Alpha(P.Field, 0.65),
            BorderBrush = selected ? P.Alpha(tint, 0.42) : P.BorderBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Margin = new Thickness(0, 0, 7, 0),
            Cursor = Cursors.Hand,
        };
        chip.MouseLeftButtonUp += (_, args) =>
        {
            args.Handled = true;
            onClick();
        };
        return chip;
    }

    private void AddExecutable()
    {
        var dialog = new OpenFileDialog
        {
            Title = L10n.S("Выберите приложение", "Choose an application"),
            Filter = L10n.S("Программы (*.exe)|*.exe", "Programs (*.exe)|*.exe"),
            CheckFileExists = true,
            Multiselect = false,
        };
        if (dialog.ShowDialog() != true) return;
        Model.AddExecutable(dialog.FileName);
    }
}
