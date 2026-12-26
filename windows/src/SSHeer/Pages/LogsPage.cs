using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using SSHeer.Core;

namespace SSHeer.Pages;

public sealed class LogsPage : PageBase
{
    private enum LogFilter
    {
        All,
        Ssh,
        Routing,
        System,
    }

    private readonly Dictionary<LogFilter, (Border Chip, TextBlock Icon, TextBlock Label)> _chips = new();
    private readonly ContentControl _listHost = new();
    private readonly ScrollViewer _listScroll;
    private readonly StackPanel _logListPanel = new();
    private readonly Border _logsCard;
    private readonly TextBlock _countLabel;
    private readonly ActionButton _clearButton;
    private readonly List<LogEntry> _displayedEntries = new();
    private LogEntry? _lastEntry;
    private LogFilter? _lastFilter;

    public LogsPage(AppModel model, Palette palette) : base(model, palette)
    {
        _clearButton = Ui.Button("Очистить", ButtonKind.Secondary, P, Model.ClearLogs, Icons.Delete);
        _clearButton.SetEnabled(false);

        var filters = new[]
        {
            (Filter: LogFilter.All, Icon: Icons.TextLines, Title: "Все"),
            (Filter: LogFilter.Ssh, Icon: Icons.Key, Title: "SSH"),
            (Filter: LogFilter.Routing, Icon: Icons.Connection, Title: "Маршруты"),
            (Filter: LogFilter.System, Icon: Icons.Settings, Title: "Система"),
        };
        var chipRow = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var item in filters)
        {
            var (chip, icon, label) = BuildChip(item.Filter, item.Icon, item.Title);
            chip.Margin = new Thickness(chipRow.Children.Count == 0 ? 0 : 2, 0, 0, 0);
            chipRow.Children.Add(chip);
            _chips[item.Filter] = (chip, icon, label);
        }
        var filterBar = new Border
        {
            Child = chipRow,
            Background = P.FieldBrush,
            BorderBrush = P.BorderBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(3),
            VerticalAlignment = VerticalAlignment.Center,
        };
        _countLabel = Ui.Mono("", 10.8, FontWeights.Medium, P.TextTertiaryBrush);
        _countLabel.VerticalAlignment = VerticalAlignment.Center;

        var filterRow = new Grid();
        filterRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        filterRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        filterRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(filterBar, 0);
        filterRow.Children.Add(filterBar);
        Grid.SetColumn(_countLabel, 2);
        filterRow.Children.Add(_countLabel);

        _logsCard = new Border
        {
            Child = _logListPanel,
            Background = P.CardBrush,
            BorderBrush = P.BorderBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(16),
            Effect = Ui.Shadow(P, 14, 6),
        };
        if (Model.Logs.Count == 0)
        {
            _listHost.Content = Ui.Card(Ui.EmptyState(
                Icons.TextLines,
                "Журнал пуст",
                "Здесь появятся сообщения SSH, изменения системного прокси и решения маршрутизатора.",
                P), P, 10);
        }
        else
        {
            _listHost.Content = _logsCard;
        }

        var top = new StackPanel { Margin = new Thickness(30, 28, 30, 0) };
        top.Children.Add(PageHeader(
            "Журнал",
            "SSH, системный прокси и решения маршрутизатора",
            _clearButton));
        filterRow.Margin = new Thickness(0, 16, 0, 12);
        top.Children.Add(filterRow);

        _listScroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Margin = new Thickness(30, 0, 30, 24),
            Content = _listHost,
            CanContentScroll = false,
        };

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

    private (Border Chip, TextBlock Icon, TextBlock Label) BuildChip(LogFilter filter, string iconGlyph, string title)
    {
        var icon = Ui.Icon(iconGlyph, 9.5, P.TextSecondaryBrush);
        var label = Ui.Text(L10n.T(title), 11.5, FontWeights.SemiBold, P.TextSecondaryBrush);
        label.Margin = new Thickness(5, 0, 0, 0);
        var content = new StackPanel { Orientation = Orientation.Horizontal };
        content.Children.Add(icon);
        content.Children.Add(label);
        var chip = new Border
        {
            Child = content,
            Padding = new Thickness(10, 5, 10, 5),
            CornerRadius = new CornerRadius(7),
            BorderThickness = new Thickness(1),
            Background = Brushes.Transparent,
            BorderBrush = Brushes.Transparent,
            Cursor = System.Windows.Input.Cursors.Hand,
        };
        chip.MouseLeftButtonUp += (_, args) =>
        {
            args.Handled = true;
            _filter = filter;
            _lastFilter = null;
            Refresh();
        };
        return (chip, icon, label);
    }

    private LogFilter _filter = LogFilter.All;

    private bool Matches(LogEntry entry)
    {
        return _filter switch
        {
            LogFilter.All => true,
            LogFilter.Ssh => entry.Category == LogCategory.Ssh,
            LogFilter.Routing => entry.Category == LogCategory.Routing,
            _ => entry.Category == LogCategory.System,
        };
    }

    private static string CategoryTitle(LogCategory category) => category switch
    {
        LogCategory.Ssh => "SSH",
        LogCategory.Routing => L10n.T("Маршруты"),
        _ => L10n.T("Система"),
    };

    private static string CategoryIcon(LogCategory category) => category switch
    {
        LogCategory.Ssh => Icons.Key,
        LogCategory.Routing => Icons.Connection,
        _ => Icons.Settings,
    };

    private static Color CategoryColor(LogCategory category, Palette palette) => category switch
    {
        LogCategory.Ssh => palette.Accent,
        LogCategory.Routing => palette.AccentSecond,
        _ => palette.TextSecondary,
    };

    private static Color LevelColor(LogLevel level, Palette palette) => level switch
    {
        LogLevel.Success => palette.Success,
        LogLevel.Warning => palette.Warning,
        LogLevel.Error => palette.Danger,
        _ => palette.TextSecondary,
    };

    public override void Refresh()
    {
        UpdateFilterChips();
        _clearButton.SetEnabled(Model.Logs.Count > 0);

        var logs = Model.Logs;
        if (logs.Count == 0 && _displayedEntries.Count == 0)
        {
            _lastEntry = null;
            UpdateCount();
            return;
        }

        var mustRebuild = _lastFilter != _filter ||
                          logs.Count == 0 ||
                          (_lastEntry != null && !logs.Contains(_lastEntry));
        if (mustRebuild)
        {
            RebuildDisplay();
            ScrollToEnd();
            _lastFilter = _filter;
            UpdateCount();
            return;
        }

        var startIndex = _lastEntry == null ? 0 : IndexOf(logs, _lastEntry) + 1;
        var added = false;
        var currentIds = new HashSet<Guid>(logs.Select(log => log.Id));
        while (_displayedEntries.Count > 0 && !currentIds.Contains(_displayedEntries[0].Id))
        {
            _displayedEntries.RemoveAt(0);
            if (_logListPanel.Children.Count > 0) _logListPanel.Children.RemoveAt(0);
        }
        for (var i = startIndex; i < logs.Count; i++)
        {
            var entry = logs[i];
            if (!Matches(entry)) continue;
            _displayedEntries.Add(entry);
            _logListPanel.Children.Add(BuildRow(entry));
            added = true;
        }
        _lastEntry = logs.Count > 0 ? logs[^1] : null;
        _lastFilter = _filter;

        UpdateListHost();
        UpdateCount();
        if (added) ScrollToEnd();
    }

    private static int IndexOf(IReadOnlyList<LogEntry> list, LogEntry entry)
    {
        for (var i = 0; i < list.Count; i++)
        {
            if (ReferenceEquals(list[i], entry)) return i;
        }
        return -1;
    }

    private void RebuildDisplay()
    {
        _displayedEntries.Clear();
        _logListPanel.Children.Clear();
        foreach (var entry in Model.Logs)
        {
            if (!Matches(entry)) continue;
            _displayedEntries.Add(entry);
            _logListPanel.Children.Add(BuildRow(entry));
        }
        _lastEntry = Model.Logs.Count > 0 ? Model.Logs[^1] : null;
        UpdateListHost();
    }

    private void UpdateListHost()
    {
        if (_displayedEntries.Count == 0)
        {
            _listHost.Content = Ui.Card(Ui.EmptyState(
                Icons.TextLines,
                "Журнал пуст",
                "Здесь появятся сообщения SSH, изменения системного прокси и решения маршрутизатора.",
                P), P, 10);
        }
        else
        {
            _listHost.Content = _logsCard;
        }
    }

    private Border BuildRow(LogEntry entry)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var levelBar = new Border
        {
            Width = 3,
            Height = 18,
            CornerRadius = new CornerRadius(1.5),
            Background = new SolidColorBrush(LevelColor(entry.Level, P)),
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 3, 10, 0),
        };
        Grid.SetColumn(levelBar, 0);
        grid.Children.Add(levelBar);

        var time = Ui.Mono(entry.Date.ToString("HH:mm:ss"), 9.8, FontWeights.Medium, P.TextTertiaryBrush);
        time.Width = 66;
        time.VerticalAlignment = VerticalAlignment.Top;
        time.Margin = new Thickness(0, 2, 9, 0);
        Grid.SetColumn(time, 1);
        grid.Children.Add(time);

        var categoryColor = CategoryColor(entry.Category, P);
        var categoryIcon = Ui.Icon(CategoryIcon(entry.Category), 9, new SolidColorBrush(categoryColor));
        var categoryLabel = Ui.Text(CategoryTitle(entry.Category), 9.7, FontWeights.SemiBold,
            new SolidColorBrush(categoryColor));
        categoryLabel.TextTrimming = TextTrimming.CharacterEllipsis;
        categoryLabel.Margin = new Thickness(4, 0, 0, 0);
        var categoryContent = new StackPanel { Orientation = Orientation.Horizontal };
        categoryContent.Children.Add(categoryIcon);
        categoryContent.Children.Add(categoryLabel);
        var category = new Border
        {
            Child = categoryContent,
            Width = 86,
            Padding = new Thickness(8, 3.5, 8, 3.5),
            Background = P.Alpha(categoryColor, 0.09),
            CornerRadius = new CornerRadius(6),
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 0, 10, 0),
        };
        Grid.SetColumn(category, 2);
        grid.Children.Add(category);

        var message = new TextBox
        {
            Text = entry.Message,
            IsReadOnly = true,
            IsReadOnlyCaretVisible = false,
            BorderThickness = new Thickness(0),
            Background = Brushes.Transparent,
            Foreground = entry.Level == LogLevel.Error ? P.DangerBrush : P.TextPrimaryBrush,
            FontFamily = Ui.BodyFont,
            FontSize = 11.5,
            TextWrapping = TextWrapping.Wrap,
            Padding = new Thickness(0),
            IsTabStop = false,
            FocusVisualStyle = null,
            Cursor = System.Windows.Input.Cursors.IBeam,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            AcceptsReturn = true,
        };
        message.Margin = new Thickness(0, 1, 0, 0);
        Grid.SetColumn(message, 3);
        grid.Children.Add(message);

        return new Border
        {
            Child = grid,
            Padding = new Thickness(12, 8, 12, 8),
            BorderBrush = P.Alpha(P.Border, 0.6),
            BorderThickness = new Thickness(0, 0, 0, 1),
            Background = Brushes.Transparent,
        };
    }

    private void UpdateFilterChips()
    {
        foreach (var (filter, parts) in _chips)
        {
            var selected = filter == _filter;
            parts.Chip.Background = selected ? P.AccentSoftBrush : Brushes.Transparent;
            parts.Chip.BorderBrush = selected ? P.Alpha(P.Accent, 0.28) : Brushes.Transparent;
            parts.Icon.Foreground = selected ? P.AccentBrush : P.TextSecondaryBrush;
            parts.Label.Foreground = selected ? P.AccentBrush : P.TextSecondaryBrush;
        }
    }

    private void UpdateCount()
    {
        var count = _displayedEntries.Count;
        if (L10n.Current == AppLanguage.Russian)
        {
            _countLabel.Text = $"{count} {L10n.RussianPlural(count, "запись", "записи", "записей")}";
        }
        else
        {
            _countLabel.Text = count == 1 ? "1 entry" : $"{count} entries";
        }
    }

    private void ScrollToEnd()
    {
        Dispatcher.BeginInvoke(new Action(() => _listScroll.ScrollToEnd()), DispatcherPriority.Background);
    }
}
