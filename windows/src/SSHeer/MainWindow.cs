using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using SSHeer.Core;
using SSHeer.Dialogs;
using SSHeer.Pages;

namespace SSHeer;

public sealed class MainWindow : Window
{
    private readonly AppModel _model;
    private readonly DispatcherTimer _themeTimer;
    private Palette _palette;
    private bool _isDark;
    private SidebarControl _sidebar = null!;
    private ContentControl _pageHost = null!;
    private PageBase? _page;
    private AppPage _shownPage;
    private bool _refreshQueued;
    private bool _statsQueued;
    private bool _noticeOpen;

    public MainWindow(AppModel model)
    {
        _model = model;
        _palette = ThemeManager.PaletteFor(model.Settings.Theme);
        _isDark = ThemeManager.IsDark(model.Settings.Theme);
        _shownPage = model.Page;

        Title = "SSHeer";
        var workArea = SystemParameters.WorkArea;
        Width = Math.Min(1220, workArea.Width - 40);
        Height = Math.Min(800, workArea.Height - 40);
        MinWidth = Math.Min(1080, workArea.Width);
        MinHeight = Math.Min(680, workArea.Height);
        Width = Math.Max(Width, MinWidth);
        Height = Math.Max(Height, MinHeight);
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = _palette.BackgroundBrush;
        FontFamily = Ui.BodyFont;
        UseLayoutRounding = true;
        SnapsToDevicePixels = true;
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
        try
        {
            Icon = new BitmapImage(new Uri("pack://application:,,,/Assets/app.ico", UriKind.Absolute));
        }
        catch
        {
        }

        _model.Changed += OnModelChanged;
        _model.StatsChanged += OnStatsChanged;
        _model.LayoutChanged += OnLayoutChanged;
        _model.NoticeRaised += OnNoticeRaised;
        _model.SSHGuideRequested += OnGuideRequested;

        Loaded += OnLoaded;
        Closing += OnClosing;
        SourceInitialized += (_, _) =>
        {
            WindowIcon.Apply(this);
            UpdateTitleBar();
        };

        _themeTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _themeTimer.Tick += (_, _) => CheckSystemTheme();
        _themeTimer.Start();

        RebuildUi();
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        WindowIcon.Apply(this);
        _model.Bootstrap();
    }

    private void OnClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        _themeTimer.Stop();
        _model.ShutdownNow();
    }

    private void UpdateTitleBar()
    {
        if (new System.Windows.Interop.WindowInteropHelper(this).Handle != IntPtr.Zero)
        {
            ThemeManager.ApplyTitleBarDark(this, _isDark);
        }
    }

    private void CheckSystemTheme()
    {
        if (_model.Settings.Theme != ThemePreference.System) return;
        var dark = ThemeManager.SystemIsDark();
        if (dark == _isDark) return;
        RebuildUi();
    }

    private void RebuildUi()
    {
        _palette = ThemeManager.PaletteFor(_model.Settings.Theme);
        _isDark = ThemeManager.IsDark(_model.Settings.Theme);
        ScrollBarTheme.Apply(_palette);
        Background = _palette.BackgroundBrush;
        Foreground = _palette.TextPrimaryBrush;

        _shownPage = _model.Page;
        _page = CreatePage(_shownPage);
        _pageHost = new ContentControl
        {
            Content = _page,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Stretch,
        };
        _sidebar = new SidebarControl(_model, _palette);

        var content = new Grid();
        content.Children.Add(new Border { Background = _palette.BackgroundBrush });
        content.Children.Add(new Border { Background = RadialGlow(_palette, _palette.Accent, 0.13, topRight: true), IsHitTestVisible = false });
        content.Children.Add(new Border { Background = RadialGlow(_palette, _palette.AccentSecond, 0.07, topRight: false), IsHitTestVisible = false });
        content.Children.Add(_pageHost);

        var root = new Grid();
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(236) });
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Grid.SetColumn(_sidebar, 0);
        root.Children.Add(_sidebar);
        Grid.SetColumn(content, 1);
        root.Children.Add(content);

        Content = root;
        UpdateTitleBar();
    }

    private static RadialGradientBrush RadialGlow(Palette palette, Color color, double opacity, bool topRight)
    {
        var brush = new RadialGradientBrush
        {
            Center = topRight ? new Point(1, 0) : new Point(0, 1),
            GradientOrigin = topRight ? new Point(1, 0) : new Point(0, 1),
            RadiusX = topRight ? 0.8 : 0.65,
            RadiusY = topRight ? 0.9 : 0.8,
        };
        brush.GradientStops.Add(new GradientStop(palette.AlphaColor(color, opacity), 0));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(0, color.R, color.G, color.B), 1));
        brush.Freeze();
        return brush;
    }

    private PageBase CreatePage(AppPage page) => page switch
    {
        AppPage.Overview => new OverviewPage(_model, _palette),
        AppPage.Connection => new ConnectionPage(_model, _palette),
        AppPage.Apps => new AppsPage(_model, _palette),
        AppPage.Sites => new SitesPage(_model, _palette),
        AppPage.Logs => new LogsPage(_model, _palette),
        _ => new SettingsPage(_model, _palette),
    };

    private void OnModelChanged()
    {
        if (_refreshQueued) return;
        _refreshQueued = true;
        Dispatcher.BeginInvoke(new Action(RefreshShell), DispatcherPriority.Background);
    }

    private void RefreshShell()
    {
        _refreshQueued = false;
        if (_page == null) return;
        if (_model.Page != _shownPage)
        {
            _shownPage = _model.Page;
            _page = CreatePage(_shownPage);
            _pageHost.Content = _page;
        }
        _sidebar.Refresh();
        _page.Refresh();
    }

    private void OnStatsChanged()
    {
        if (_statsQueued) return;
        _statsQueued = true;
        Dispatcher.BeginInvoke(new Action(() =>
        {
            _statsQueued = false;
            _page?.RefreshStats();
        }), DispatcherPriority.Background);
    }

    private void OnLayoutChanged()
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(new Action(OnLayoutChanged));
            return;
        }
        RebuildUi();
    }

    private void OnNoticeRaised(Notice notice)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(new Action(() => OnNoticeRaised(notice)));
            return;
        }
        if (_noticeOpen) return;
        _noticeOpen = true;
        try
        {
            var dialog = new NoticeDialog(notice, _palette) { Owner = this };
            var result = dialog.ShowDialog();
            if (result == true && notice.GoTo != null)
            {
                _model.Navigate(notice.GoTo.Value);
            }
        }
        finally
        {
            _noticeOpen = false;
        }
    }

    private void OnGuideRequested()
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(new Action(OnGuideRequested));
            return;
        }
        var guide = new SSHGuideWindow(_palette) { Owner = this };
        guide.ShowDialog();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        var modifiers = Keyboard.Modifiers;
        if ((modifiers & (ModifierKeys.Control | ModifierKeys.Shift)) ==
            (ModifierKeys.Control | ModifierKeys.Shift))
        {
            switch (e.Key)
            {
                case Key.A:
                    _model.Navigate(AppPage.Apps);
                    e.Handled = true;
                    return;
                case Key.S:
                    _model.Navigate(AppPage.Sites);
                    e.Handled = true;
                    return;
                case Key.L:
                    _model.Navigate(AppPage.Logs);
                    e.Handled = true;
                    return;
                case Key.T:
                    switch (_model.State.Kind)
                    {
                        case ConnectionKind.Disconnected:
                            _model.Connect();
                            break;
                        case ConnectionKind.Offline:
                            _model.RetryNow();
                            break;
                        default:
                            _model.Disconnect();
                            break;
                    }
                    e.Handled = true;
                    return;
            }
        }
        base.OnKeyDown(e);
    }
}
