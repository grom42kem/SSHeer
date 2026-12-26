using System.IO;
using System.Windows.Threading;
using SSHeer.Core;

namespace SSHeer;

public sealed class AppModel
{
    public AppSettings Settings { get; private set; }
    public AppPage Page { get; private set; } = AppPage.Overview;
    public ConnectionState State { get; private set; } = ConnectionState.Disconnected;
    public List<LogEntry> Logs { get; } = new();
    public List<ActivityItem> Activities { get; } = new();
    public SessionStats Stats { get; private set; } = new();
    public bool SystemProxyActive { get; private set; }
    public ushort? ProxyPort { get; private set; }
    public string? ActiveServiceName { get; private set; }
    public List<InstalledApp> InstalledApps { get; private set; } = new();
    public string? DomainInputError { get; set; }
    public string PortText { get; private set; }
    public int UnattributedCount { get; private set; }
    public string? LastError { get; private set; }
    public DateTime? LastConnectedAt { get; private set; }
    public bool IsRefreshingApps { get; private set; }
    public int AppsVersion { get; private set; }
    public AppLanguage EffectiveLanguage { get; private set; }
    public string DataDirectory { get; }
    public string ConfigPath { get; }
    public SystemProxyManager ProxyManager { get; }
    public SSHManager SshManager { get; } = new();

    public event Action? Changed;
    public event Action? StatsChanged;
    public event Action? LayoutChanged;
    public event Action<Notice>? NoticeRaised;
    public event Action? SSHGuideRequested;

    private readonly Dispatcher _dispatcher;
    private RoutingPolicy? _policy;
    private SourceAppResolver? _resolver;
    private LocalProxyServer? _proxyServer;
    private Guid? _currentAttemptID;
    private CancellationTokenSource? _retryCts;
    private int _retryCount;
    private DispatcherTimer? _trafficTimer;
    private bool _bootstrapped;
    private bool _isShuttingDown;

    public AppModel(Dispatcher? dispatcher = null)
    {
        _dispatcher = dispatcher ?? Dispatcher.CurrentDispatcher;
        DataDirectory = AppProfile.DataDirectory;
        ConfigPath = Path.Combine(DataDirectory, "config.json");
        ProxyManager = new SystemProxyManager(Path.Combine(DataDirectory, "proxy-backup.json"));

        Settings = AppSettingsStore.Load(ConfigPath);
        PortText = Settings.Port.ToString();
        EffectiveLanguage = ResolveLanguage(Settings.Language);
        L10n.Current = EffectiveLanguage;

        SshManager.OnEvent = OnSshManagerEvent;
        RefreshInstalledApps(notify: false);
    }

    // MARK: - Derived state

    public IReadOnlyList<DomainRule> Rules =>
        Settings.DomainPatterns.Select(DomainRule.TryCreate).Where(rule => rule != null).Select(rule => rule!).ToList();

    public int SelectedCount => Settings.SelectedApps.Count;
    public int AppsInAllTrafficModeCount => Settings.SelectedApps.Count(app => app.RoutingMode == RoutingMode.All);
    public int AppsInSitesModeCount => Settings.SelectedApps.Count(app => app.RoutingMode == RoutingMode.Sites);

    public bool ConnectionFieldsLocked =>
        State.Kind is ConnectionKind.Connecting or ConnectionKind.Connected or ConnectionKind.Reconnecting;

    public bool HasPendingProxyBackup => ProxyManager.HasPendingBackup();

    public IReadOnlyList<InstalledApp> AvailableApps
    {
        get
        {
            var result = InstalledApps.ToList();
            var known = new HashSet<string>(result.Select(app => app.Path), StringComparer.OrdinalIgnoreCase);
            foreach (var selected in Settings.SelectedApps)
            {
                if (!known.Contains(selected.Path)) result.Add(new InstalledApp(selected));
            }
            return result;
        }
    }

    public bool IsSelected(InstalledApp app) =>
        Settings.SelectedApps.Any(selected => string.Equals(selected.Path, app.Path, StringComparison.OrdinalIgnoreCase));

    public SelectedApp? SelectedAppFor(InstalledApp app) =>
        Settings.SelectedApps.FirstOrDefault(selected =>
            string.Equals(selected.Path, app.Path, StringComparison.OrdinalIgnoreCase));

    public static AppLanguage ResolveLanguage(LanguagePreference preference)
    {
        return preference switch
        {
            LanguagePreference.English => AppLanguage.English,
            LanguagePreference.Russian => AppLanguage.Russian,
            _ => SystemLanguages.SystemPreferred(),
        };
    }

    public static string ThemeTitle(ThemePreference theme) => theme switch
    {
        ThemePreference.Light => L10n.T("Светлая"),
        ThemePreference.Dark => L10n.T("Тёмная"),
        _ => L10n.T("Системная"),
    };

    public static string ThemeSubtitle(ThemePreference theme) => theme switch
    {
        ThemePreference.Light => L10n.T("Дневной режим"),
        ThemePreference.Dark => L10n.T("Ночной режим"),
        _ => L10n.T("Как в Windows"),
    };

    // MARK: - Initialization and persistence

    public void Bootstrap()
    {
        if (_bootstrapped) return;
        _bootstrapped = true;
        RefreshInstalledApps(notify: false);

        AppendLog(
            L10n.S($"SSHeer запущен. Профиль: {DataDirectory}",
                $"SSHeer started. Profile: {DataDirectory}"),
            LogCategory.System, LogLevel.Info);

        if (ProxyManager.HasPendingBackup())
        {
            try
            {
                if (ProxyManager.RestoreFromBackup())
                {
                    AppendLog(
                        L10n.T("Восстановлен системный прокси после предыдущего сеанса."),
                        LogCategory.System, LogLevel.Warning);
                }
            }
            catch (Exception error)
            {
                AppendLog(
                    L10n.S($"Не удалось автоматически восстановить системный прокси: {error.Message}",
                        $"Could not restore the system proxy automatically: {error.Message}"),
                    LogCategory.System, LogLevel.Error);
                RaiseNotice(new Notice(
                    L10n.T("Системный прокси требует восстановления"),
                    L10n.S(
                        $"Настройки прокси остались от предыдущего сеанса. Откройте «Настройки» и нажмите «Восстановить системный прокси».\n\n{error.Message}",
                        $"Proxy settings are left over from the previous session. Open Settings and press “Restore system proxy”.\n\n{error.Message}"),
                    AppPage.Settings,
                    L10n.T("Открыть настройки")));
            }
        }
        OnChanged();
    }

    public void SaveSettings()
    {
        try
        {
            AppSettingsStore.Save(ConfigPath, Settings);
        }
        catch (Exception error)
        {
            AppendLog(
                L10n.S($"Не удалось сохранить настройки: {error.Message}",
                    $"Could not save settings: {error.Message}"),
                LogCategory.System, LogLevel.Error);
            OnChanged();
        }
    }

    // MARK: - Appearance and static preferences

    public void SetTheme(ThemePreference theme)
    {
        if (Settings.Theme == theme) return;
        Settings.Theme = theme;
        SaveSettings();
        AppendLog(
            L10n.S($"Оформление: {ThemeTitle(theme).ToLowerInvariant()}.",
                $"Appearance: {AppThemeName(theme)}."),
            LogCategory.System, LogLevel.Info);
        LayoutChanged?.Invoke();
    }

    private static string AppThemeName(ThemePreference theme) => theme switch
    {
        ThemePreference.Light => "light",
        ThemePreference.Dark => "dark",
        _ => "system",
    };

    public void SetLanguage(LanguagePreference preference)
    {
        if (Settings.Language == preference) return;
        Settings.Language = preference;
        SaveSettings();
        EffectiveLanguage = ResolveLanguage(preference);
        L10n.Current = EffectiveLanguage;
        AppendLog(L10n.T("Язык интерфейса изменён."), LogCategory.System, LogLevel.Info);
        LayoutChanged?.Invoke();
    }

    public void SetAutoReconnect(bool enabled)
    {
        if (Settings.AutoReconnect == enabled) return;
        Settings.AutoReconnect = enabled;
        SaveSettings();
        if (!enabled && State.Kind == ConnectionKind.Reconnecting)
        {
            CancelRetry();
            State = ConnectionState.Offline(LastError ?? L10n.T("Автоматическое переподключение выключено."));
        }
        AppendLog(
            L10n.S($"Автопереподключение {(enabled ? "включено" : "выключено")}.",
                $"Auto-reconnect {(enabled ? "enabled" : "disabled")}."),
            LogCategory.Ssh, LogLevel.Info);
        OnChanged();
    }

    public void SetShowSystemApps(bool enabled)
    {
        if (Settings.ShowSystemApps == enabled) return;
        Settings.ShowSystemApps = enabled;
        SaveSettings();
        RefreshInstalledApps(notify: true);
    }

    public void RefreshInstalledApps(bool notify = true)
    {
        IsRefreshingApps = true;
        try
        {
            InstalledApps = AppDiscovery.Scan(Settings.ShowSystemApps);
        }
        catch
        {
            InstalledApps = new List<InstalledApp>();
        }
        finally
        {
            IsRefreshingApps = false;
        }
        AppsVersion++;
        if (notify) OnChanged();
    }

    // MARK: - Connection configuration

    public void SetHost(string value)
    {
        if (ConnectionFieldsLocked) return;
        Settings.Host = value;
        SaveSettings();
    }

    public void SetUsername(string value)
    {
        if (ConnectionFieldsLocked) return;
        Settings.Username = value;
        SaveSettings();
    }

    public void SetKeyPath(string value)
    {
        if (ConnectionFieldsLocked) return;
        Settings.KeyPath = value;
        SaveSettings();
    }

    public void SetPortText(string value)
    {
        if (ConnectionFieldsLocked) return;
        var digits = new string(value.Where(char.IsDigit).Take(5).ToArray());
        PortText = digits;
        Settings.Port = int.TryParse(digits, out var parsed) ? parsed : 0;
        SaveSettings();
    }

    private SSHeerConfig MakeSshConfig()
    {
        var key = string.IsNullOrWhiteSpace(Settings.KeyPath) ? null : Settings.KeyPath;
        return new SSHeerConfig(Settings.Host, Settings.Port, Settings.Username, key);
    }

    // MARK: - Applications

    public void ToggleApp(InstalledApp app)
    {
        var index = Settings.SelectedApps.FindIndex(selected =>
            string.Equals(selected.Path, app.Path, StringComparison.OrdinalIgnoreCase));
        if (index >= 0)
        {
            Settings.SelectedApps.RemoveAt(index);
            AppendLog(
                L10n.S($"Приложение «{app.Name}» исключено из тоннеля.",
                    $"App “{app.Name}” was removed from the tunnel."),
                LogCategory.Routing, LogLevel.Info);
        }
        else
        {
            Settings.SelectedApps.Add(new SelectedApp(app.Path, app.Name, app.BundleID, Settings.RoutingMode));
            AppendLog(
                L10n.S($"Приложение «{app.Name}» добавлено в тоннель. Выберите для него режим маршрутизации.",
                    $"App “{app.Name}” was added to the tunnel. Choose its routing mode."),
                LogCategory.Routing, LogLevel.Info);
        }
        SaveSettings();
        _resolver?.UpdateSelection(Settings.SelectedApps);
        if (State.IsSessionActive)
        {
            AppendLog(
                L10n.T("Выбор приложений применён без переподключения."),
                LogCategory.Routing, LogLevel.Info);
        }
        AppsVersion++;
        OnChanged();
    }

    public void AddExecutable(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        string fullPath;
        try
        {
            fullPath = Path.GetFullPath(Environment.ExpandEnvironmentVariables(path.Trim().Trim('"')));
        }
        catch
        {
            return;
        }
        if (!File.Exists(fullPath)) return;
        if (Settings.SelectedApps.Any(selected =>
                string.Equals(selected.Path, fullPath, StringComparison.OrdinalIgnoreCase)))
        {
            return;
        }

        var name = AppDiscovery.NameForExecutable(fullPath);
        Settings.SelectedApps.Add(new SelectedApp(fullPath, name, "", Settings.RoutingMode));
        AppendLog(
            L10n.S($"Приложение «{name}» добавлено в тоннель. Выберите для него режим маршрутизации.",
                $"App “{name}” was added to the tunnel. Choose its routing mode."),
            LogCategory.Routing, LogLevel.Info);
        SaveSettings();
        _resolver?.UpdateSelection(Settings.SelectedApps);
        if (State.IsSessionActive)
        {
            AppendLog(
                L10n.T("Выбор приложений применён без переподключения."),
                LogCategory.Routing, LogLevel.Info);
        }
        AppsVersion++;
        OnChanged();
    }

    // MARK: - Routing rules

    public void SetAppMode(string path, RoutingMode mode)
    {
        var app = Settings.SelectedApps.FirstOrDefault(selected =>
            string.Equals(selected.Path, path, StringComparison.OrdinalIgnoreCase));
        if (app == null || app.RoutingMode == mode) return;
        app.RoutingMode = mode;
        SaveSettings();
        _resolver?.UpdateSelection(Settings.SelectedApps);
        var modeName = mode == RoutingMode.All
            ? L10n.S("Весь трафик", "All traffic")
            : L10n.S("Только сайты из списка", "Listed sites only");
        AppendLog(
            L10n.S($"Режим для «{app.Name}»: «{modeName}». Применено без переподключения.",
                $"Mode for “{app.Name}”: “{modeName}”. Applied without reconnecting."),
            LogCategory.Routing, LogLevel.Info);
        AppsVersion++;
        OnChanged();
    }

    public void SetKillSwitch(bool enabled)
    {
        if (Settings.KillSwitch == enabled) return;
        Settings.KillSwitch = enabled;
        SaveSettings();
        _policy?.SetKillSwitch(enabled);
        AppendLog(
            L10n.S($"Защита от утечек при недоступном тоннеле {(enabled ? "включена" : "выключена")}.",
                $"Leak protection while the tunnel is unavailable: {(enabled ? "on" : "off")}."),
            LogCategory.Routing, LogLevel.Info);
        OnChanged();
    }

    public void ClearDomainInputError()
    {
        DomainInputError = null;
    }

    public void SetDomainInputError(string? message)
    {
        DomainInputError = message;
        OnChanged();
    }

    public bool AddDomain(string raw)
    {
        DomainInputError = null;
        var rule = DomainRule.TryCreate(raw);
        if (rule == null)
        {
            DomainInputError = L10n.T("Некорректное правило. Примеры: example.com, *.google.com, 10.0.0.0/8.");
            OnChanged();
            return false;
        }
        if (Settings.DomainPatterns.Contains(rule.Pattern, StringComparer.Ordinal))
        {
            DomainInputError = L10n.S($"Правило «{rule.Pattern}» уже есть в списке.",
                $"Rule “{rule.Pattern}” is already in the list.");
            OnChanged();
            return false;
        }
        Settings.DomainPatterns.Add(rule.Pattern);
        SaveSettings();
        _policy?.SetRules(Rules);
        if (AppsInSitesModeCount > 0)
        {
            AppendLog(
                L10n.S($"Добавлено правило {rule.Pattern} — применено без переподключения.",
                    $"Rule {rule.Pattern} added — applied without reconnecting."),
                LogCategory.Routing, LogLevel.Success);
        }
        else
        {
            AppendLog(
                L10n.S($"Правило {rule.Pattern} сохранено. Оно действует для приложений в режиме «Только сайты».",
                    $"Rule {rule.Pattern} saved. It applies to applications in “Listed sites only” mode."),
                LogCategory.Routing, LogLevel.Info);
        }
        OnChanged();
        return true;
    }

    public void RemoveDomain(string pattern)
    {
        Settings.DomainPatterns.RemoveAll(value => value == pattern);
        SaveSettings();
        _policy?.SetRules(Rules);
        AppendLog(
            L10n.S($"Правило {pattern} удалено — применено без переподключения.",
                $"Rule {pattern} removed — applied without reconnecting."),
            LogCategory.Routing, LogLevel.Info);
        OnChanged();
    }

    public void ClearDomains()
    {
        if (Settings.DomainPatterns.Count == 0) return;
        Settings.DomainPatterns.Clear();
        SaveSettings();
        _policy?.SetRules(Rules);
        AppendLog(
            L10n.T("Список сайтов очищен — применено без переподключения."),
            LogCategory.Routing, LogLevel.Info);
        OnChanged();
    }

    public void ClearDomainInput()
    {
        if (DomainInputError != null) DomainInputError = null;
    }

    // MARK: - Connection lifecycle

    public void Navigate(AppPage page)
    {
        if (Page == page) return;
        Page = page;
        OnChanged();
    }

    public void RequestSshGuide()
    {
        SSHGuideRequested?.Invoke();
    }

    public void Connect()
    {
        if (State.Kind != ConnectionKind.Disconnected) return;
        if (SystemProxyActive)
        {
            RaiseNotice(new Notice(
                L10n.S("Системный прокси ещё активен", "System proxy is still active"),
                L10n.S("Сначала восстановите системный прокси в настройках, затем подключитесь снова.",
                    "Restore the system proxy in Settings first, then connect again."),
                AppPage.Settings,
                L10n.S("Открыть настройки", "Open Settings")));
            return;
        }
        if (!ValidateConfigurationForConnect()) return;

        var newPolicy = new RoutingPolicy(Settings.KillSwitch, Rules, null);
        var newResolver = new SourceAppResolver(Settings.SelectedApps);
        LocalProxyServer server;
        try
        {
            server = new LocalProxyServer(newPolicy, newResolver, OnProxyEvent);
        }
        catch (Exception error)
        {
            AppendLog(
                L10n.S($"Не удалось запустить локальный прокси: {error.Message}",
                    $"Could not start the local proxy: {error.Message}"),
                LogCategory.System, LogLevel.Error);
            RaiseNotice(new Notice(
                L10n.S("Локальный прокси не запустился", "The local proxy did not start"),
                error.Message));
            OnChanged();
            return;
        }

        server.Start();
        try
        {
            var backup = ProxyManager.Apply(server.Port);
            _policy = newPolicy;
            _resolver = newResolver;
            _proxyServer = server;
            SystemProxyActive = true;
            ProxyPort = server.Port;
            ActiveServiceName = backup.ServiceName;
        }
        catch (Exception error)
        {
            server.Stop();
            AppendLog(
                L10n.S($"Не удалось включить системный прокси: {error.Message}",
                    $"Could not enable the system proxy: {error.Message}"),
                LogCategory.System, LogLevel.Error);
            RaiseNotice(new Notice(
                L10n.S("Не удалось включить системный прокси", "Could not enable the system proxy"),
                error.Message));
            OnChanged();
            return;
        }

        _retryCount = 0;
        CancelRetry();
        Stats = new SessionStats();
        Activities.Clear();
        UnattributedCount = 0;
        LastConnectedAt = null;
        LastError = null;

        AppendLog(
            L10n.S($"Системный прокси «{ActiveServiceName ?? "сеть"}» → 127.0.0.1:{server.Port}.",
                $"System proxy “{ActiveServiceName ?? "network"}” → 127.0.0.1:{server.Port}."),
            LogCategory.System, LogLevel.Info);
        AppendLog(
            L10n.S(
                $"Режимы приложений: {AppsInAllTrafficModeCount} — весь трафик, {AppsInSitesModeCount} — только сайты из списка; защита от утечек {(Settings.KillSwitch ? "включена" : "выключена")}.",
                $"App routing: {AppsInAllTrafficModeCount} all traffic, {AppsInSitesModeCount} listed sites only; leak protection {(Settings.KillSwitch ? "on" : "off")}."),
            LogCategory.Routing, LogLevel.Info);
        State = ConnectionState.Connecting;
        StartTrafficTimer();
        StartSshAttempt();
    }

    private bool ValidateConfigurationForConnect()
    {
        try
        {
            _ = MakeSshConfig().Validated();
        }
        catch (Exception error)
        {
            RaiseNotice(new Notice(
                L10n.S("Проверьте параметры подключения", "Check the connection settings"),
                error.Message,
                AppPage.Connection,
                L10n.S("Открыть подключение", "Open Connection")));
            return false;
        }
        if (Settings.SelectedApps.Count == 0)
        {
            RaiseNotice(new Notice(
                L10n.S("Выберите приложения", "Choose applications"),
                L10n.S(
                    "Отметьте хотя бы одно приложение, трафик которого должен идти через тоннель. Остальные приложения продолжат работать напрямую.",
                    "Select at least one application whose traffic should go through the tunnel. All other applications will keep working directly."),
                AppPage.Apps,
                L10n.S("Выбрать приложения", "Choose applications")));
            return false;
        }
        if (AppsInSitesModeCount > 0 && Rules.Count == 0)
        {
            RaiseNotice(new Notice(
                L10n.S("Добавьте сайты", "Add sites"),
                L10n.S(
                    "Для приложений в режиме «Только сайты» нужен хотя бы один домен или IP-адрес. Добавьте правило в разделе «Сайты» или переключите эти приложения на режим «Весь трафик».",
                    "Applications in “Listed sites only” mode need at least one domain or IP address. Add a rule in Sites or switch those applications to “All traffic”."),
                AppPage.Sites,
                L10n.S("Перейти к сайтам", "Open Sites")));
            return false;
        }
        return true;
    }

    private void StartSshAttempt()
    {
        if (State.Kind == ConnectionKind.Disconnected) return;
        State = ConnectionState.Connecting;

        SSHeerConfig config;
        try
        {
            config = MakeSshConfig().Validated();
        }
        catch (Exception error)
        {
            LastError = error.Message;
            State = ConnectionState.Offline(error.Message);
            AppendLog(
                L10n.S($"Проверьте параметры SSH: {error.Message}", $"Check SSH settings: {error.Message}"),
                LogCategory.Ssh, LogLevel.Error);
            OnChanged();
            return;
        }

        var attemptId = Guid.NewGuid();
        _currentAttemptID = attemptId;
        var keyDescription = config.KeyPath != null
            ? Path.GetFileName(config.KeyPath)
            : "ssh-agent / %USERPROFILE%\\.ssh";
        AppendLog(
            L10n.S($"SSH: подключение к {config.Username}@{config.Host}:{config.Port} (ключ: {keyDescription})…",
                $"SSH: connecting to {config.Username}@{config.Host}:{config.Port} (key: {keyDescription})…"),
            LogCategory.Ssh, LogLevel.Info);
        SshManager.Connect(config, attemptId);
        OnChanged();
    }

    private void ScheduleReconnect()
    {
        _retryCount++;
        var attemptNumber = _retryCount;
        var delays = new[] { 1, 2, 4, 8, 15, 30 };
        var delay = delays[Math.Min(attemptNumber - 1, delays.Length - 1)];
        State = ConnectionState.Reconnecting(attemptNumber);

        CancelRetry();
        var cts = new CancellationTokenSource();
        _retryCts = cts;
        AppendLog(
            L10n.S($"Повторное подключение через {delay} с (попытка {attemptNumber}).",
                $"Reconnecting in {delay} s (attempt {attemptNumber})."),
            LogCategory.Ssh, LogLevel.Warning);
        _ = ReconnectAfterDelayAsync(delay, cts);
    }

    private async Task ReconnectAfterDelayAsync(int delaySeconds, CancellationTokenSource cts)
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(delaySeconds), cts.Token).ConfigureAwait(false);
        }
        catch
        {
            return;
        }

        void Fire()
        {
            if (!ReferenceEquals(_retryCts, cts)) return;
            if (State.Kind != ConnectionKind.Reconnecting) return;
            _retryCts = null;
            StartSshAttempt();
        }

        try
        {
            _ = _dispatcher.BeginInvoke(new Action(Fire));
        }
        catch
        {
        }
    }

    public void RetryNow()
    {
        if (State.Kind != ConnectionKind.Offline) return;
        _retryCount = 0;
        CancelRetry();
        StartSshAttempt();
    }

    private void CancelRetry()
    {
        var cts = _retryCts;
        _retryCts = null;
        if (cts == null) return;
        try
        {
            cts.Cancel();
        }
        catch
        {
        }
    }

    public void Disconnect()
    {
        if (State.Kind == ConnectionKind.Disconnected && !SystemProxyActive && _proxyServer == null) return;

        _currentAttemptID = null;
        SshManager.Disconnect();
        CancelRetry();
        _retryCount = 0;
        _policy?.SetUpstreamPort(null);
        State = ConnectionState.Disconnected;
        LastError = null;
        Stats = new SessionStats();

        if (!SystemProxyActive)
        {
            StopLocalServices();
            OnChanged();
            return;
        }

        try
        {
            ProxyManager.RestoreFromBackup();
            SystemProxyActive = false;
            StopLocalServices();
            AppendLog(
                L10n.T("Тоннель остановлен. Системный прокси восстановлен."),
                LogCategory.System, LogLevel.Success);
        }
        catch (Exception error)
        {
            // Keep the router alive but fall back to direct so a failed restore
            // cannot leave the machine without connectivity.
            _policy?.SetUpstreamPort(null);
            _policy?.SetKillSwitch(false);
            AppendLog(
                L10n.S($"Не удалось вернуть системный прокси: {error.Message}",
                    $"Could not restore the system proxy: {error.Message}"),
                LogCategory.System, LogLevel.Error);
            RaiseNotice(new Notice(
                L10n.S("Не удалось вернуть системный прокси", "Could not restore the system proxy"),
                L10n.S(
                    $"Системный прокси всё ещё указывает на SSHeer. Нажмите «Восстановить системный прокси» в настройках или перезапустите приложение.\n\n{error.Message}",
                    $"The system proxy still points to SSHeer. Use “Restore system proxy” in Settings or restart the app.\n\n{error.Message}"),
                AppPage.Settings,
                L10n.S("Открыть настройки", "Open Settings")));
        }
        OnChanged();
    }

    public void RestoreSystemProxyFromSettings()
    {
        if (State.Kind != ConnectionKind.Disconnected)
        {
            RaiseNotice(new Notice(
                L10n.S("Сначала отключите тоннель", "Disconnect the tunnel first"),
                L10n.S("Системный прокси восстанавливается автоматически при отключении тоннеля.",
                    "The system proxy is restored automatically when the tunnel disconnects.")));
            return;
        }
        try
        {
            var restored = ProxyManager.RestoreFromBackup();
            if (restored)
            {
                StopLocalServices();
                AppendLog(
                    L10n.S("Системный прокси восстановлен вручную.",
                        "The system proxy was restored manually."),
                    LogCategory.System, LogLevel.Success);
            }
            OnChanged();
        }
        catch (Exception error)
        {
            AppendLog(
                L10n.S($"Повторное восстановление прокси не удалось: {error.Message}",
                    $"Restoring the proxy again failed: {error.Message}"),
                LogCategory.System, LogLevel.Error);
            RaiseNotice(new Notice(
                L10n.S("Системный прокси не восстановлен", "The system proxy was not restored"),
                L10n.S($"Проверьте настройки сети вручную или перезапустите приложение.\n\n{error.Message}",
                    $"Check the network settings manually or restart the app.\n\n{error.Message}")));
            OnChanged();
        }
    }

    private void StartTrafficTimer()
    {
        StopTrafficTimer();
        _trafficTimer = new DispatcherTimer(DispatcherPriority.Background, _dispatcher)
        {
            Interval = TimeSpan.FromMilliseconds(400),
        };
        _trafficTimer.Tick += (_, _) => RefreshTrafficFromServer();
        _trafficTimer.Start();
    }

    private void StopTrafficTimer()
    {
        if (_trafficTimer == null) return;
        _trafficTimer.Stop();
        _trafficTimer = null;
    }

    private void RefreshTrafficFromServer()
    {
        var server = _proxyServer;
        if (server == null) return;
        var totals = server.TrafficTotals();
        if (Stats.BytesIn == totals.Inbound && Stats.BytesOut == totals.Outbound) return;
        Stats.BytesIn = totals.Inbound;
        Stats.BytesOut = totals.Outbound;
        StatsChanged?.Invoke();
    }

    private void StopLocalServices()
    {
        StopTrafficTimer();
        _proxyServer?.Stop();
        _proxyServer = null;
        _policy = null;
        _resolver = null;
        ProxyPort = null;
        ActiveServiceName = null;
        SystemProxyActive = false;
    }

    /// <summary>Called synchronously when the main window closes.</summary>
    public void ShutdownNow()
    {
        if (_isShuttingDown) return;
        _isShuttingDown = true;
        _currentAttemptID = null;
        CancelRetry();
        StopTrafficTimer();
        SshManager.TerminateForShutdown();
        if (SystemProxyActive || ProxyManager.HasPendingBackup())
        {
            try
            {
                ProxyManager.RestoreFromBackup();
            }
            catch
            {
                // The backup remains on disk and is restored on the next launch.
            }
        }
        _proxyServer?.Stop();
        _proxyServer = null;
        _policy = null;
        _resolver = null;
        SystemProxyActive = false;
    }

    public void ClearLogs()
    {
        Logs.Clear();
        OnChanged();
    }

    // MARK: - Events

    private void OnSshManagerEvent(SSHManagerEvent sshEvent)
    {
        try
        {
            _dispatcher.BeginInvoke(new Action(() => HandleSshEvent(sshEvent)));
        }
        catch
        {
        }
    }

    private void HandleSshEvent(SSHManagerEvent sshEvent)
    {
        switch (sshEvent)
        {
            case SSHLogEvent log:
            {
                if (_currentAttemptID != log.AttemptID) return;
                var lower = log.Line.ToLowerInvariant();
                var level = lower.Contains("warning") || lower.Contains("error")
                    ? LogLevel.Warning
                    : LogLevel.Info;
                AppendLog("SSH: " + log.Line, LogCategory.Ssh, level);
                OnChanged();
                break;
            }
            case SSHReadyEvent ready:
            {
                if (_currentAttemptID != ready.AttemptID || State.Kind == ConnectionKind.Disconnected) return;
                _policy?.SetUpstreamPort(ready.Port);
                _retryCount = 0;
                State = ConnectionState.Connected;
                LastConnectedAt = DateTime.Now;
                LastError = null;
                AppendLog(
                    L10n.S(
                        $"SSH-тоннель установлен: {Settings.Username}@{Settings.Host}:{Settings.Port}. SOCKS5 → 127.0.0.1:{ready.Port}.",
                        $"SSH tunnel is up: {Settings.Username}@{Settings.Host}:{Settings.Port}. SOCKS5 → 127.0.0.1:{ready.Port}."),
                    LogCategory.Ssh, LogLevel.Success);
                OnChanged();
                break;
            }
            case SSHEndedEvent ended:
            {
                if (_currentAttemptID != ended.AttemptID || State.Kind == ConnectionKind.Disconnected) return;
                _currentAttemptID = null;
                _policy?.SetUpstreamPort(null);
                LastError = ended.Info.Message;
                AppendLog(
                    L10n.S(ended.WasReady ? "SSH-соединение потеряно: " : "SSH не подключился: ",
                        ended.WasReady ? "SSH connection lost: " : "SSH did not connect: ") + ended.Info.Message,
                    LogCategory.Ssh, LogLevel.Error);
                if (ended.Info.IsFatal || !Settings.AutoReconnect)
                {
                    State = ConnectionState.Offline(ended.Info.Message);
                    if (ended.Info.IsFatal)
                    {
                        AppendLog(
                            L10n.T("Автопереподключение не выполняется: проверьте логин, ключ или known_hosts."),
                            LogCategory.Ssh, LogLevel.Warning);
                    }
                }
                else
                {
                    ScheduleReconnect();
                }
                OnChanged();
                break;
            }
        }
    }

    private void OnProxyEvent(ProxyEvent proxyEvent)
    {
        try
        {
            _dispatcher.BeginInvoke(new Action(() => HandleProxyEvent(proxyEvent)));
        }
        catch
        {
        }
    }

    private void HandleProxyEvent(ProxyEvent proxyEvent)
    {
        switch (proxyEvent)
        {
            case ProxyRoutedEvent routed:
            {
                var app = routed.App;
                if (app == null || !app.IsSelected)
                {
                    if (app == null && Settings.SelectedApps.Count > 0)
                    {
                        UnattributedCount++;
                        OnChanged();
                    }
                    return;
                }
                switch (routed.Decision.Action)
                {
                    case RouteAction.Tunnel: Stats.Tunnel++; break;
                    case RouteAction.Direct: Stats.Direct++; break;
                    case RouteAction.Blocked: Stats.Blocked++; break;
                }
                var appName = app.SelectedName ?? app.DisplayName;
                var item = new ActivityItem(
                    DateTime.Now, routed.Host, routed.Port, routed.Decision.Action,
                    routed.Decision.OutcomeTitle(), routed.Decision.OutcomeDetail(),
                    appName, routed.Transport);
                InsertActivity(item);
                AppendLog(
                    $"{appName}: {routed.Host}:{routed.Port} → {routed.Decision.OutcomeTitle()} · {routed.Decision.OutcomeDetail()}.",
                    LogCategory.Routing,
                    routed.Decision.Action == RouteAction.Blocked ? LogLevel.Warning : LogLevel.Info);
                OnChanged();
                break;
            }
            case ProxyFailedEvent failed:
            {
                var app = failed.App;
                if (app == null || !app.IsSelected)
                {
                    if (app == null && Settings.SelectedApps.Count > 0)
                    {
                        UnattributedCount++;
                        OnChanged();
                    }
                    return;
                }
                Stats.Failed++;
                var appName = app.SelectedName ?? app.DisplayName;
                var item = new ActivityItem(
                    DateTime.Now, failed.Host, failed.Port, null,
                    L10n.S("Ошибка соединения", "Connection error"), failed.Message,
                    appName, failed.Transport);
                InsertActivity(item);
                AppendLog(
                    $"{appName}: {failed.Host}:{failed.Port} — {failed.Message}",
                    LogCategory.Routing, LogLevel.Error);
                OnChanged();
                break;
            }
        }
    }

    private void InsertActivity(ActivityItem item)
    {
        Activities.Insert(0, item);
        if (Activities.Count > 60)
        {
            Activities.RemoveRange(60, Activities.Count - 60);
        }
    }

    private void AppendLog(string message, LogCategory category, LogLevel level, DateTime? date = null)
    {
        Logs.Add(new LogEntry(date ?? DateTime.Now, category, level, message));
        if (Logs.Count > 700)
        {
            Logs.RemoveRange(0, Logs.Count - 700);
        }
    }

    private void OnChanged()
    {
        Changed?.Invoke();
    }

    private void RaiseNotice(Notice notice)
    {
        NoticeRaised?.Invoke(notice);
    }
}
