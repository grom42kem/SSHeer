using SSHeer.Core;

namespace SSHeer;

public enum AppPage
{
    Overview,
    Connection,
    Apps,
    Sites,
    Logs,
    Settings,
}

public enum ConnectionKind
{
    Disconnected,
    Connecting,
    Connected,
    Reconnecting,
    Offline,
}

public enum StateTone
{
    Neutral,
    Info,
    Accent,
    Success,
    Warning,
    Danger,
}

public sealed class ConnectionState : IEquatable<ConnectionState>
{
    public ConnectionKind Kind { get; }
    public int Attempt { get; }
    public string Message { get; }

    private ConnectionState(ConnectionKind kind, int attempt = 0, string message = "")
    {
        Kind = kind;
        Attempt = attempt;
        Message = message;
    }

    public static ConnectionState Disconnected { get; } = new(ConnectionKind.Disconnected);
    public static ConnectionState Connecting { get; } = new(ConnectionKind.Connecting);
    public static ConnectionState Connected { get; } = new(ConnectionKind.Connected);
    public static ConnectionState Reconnecting(int attempt) => new(ConnectionKind.Reconnecting, attempt);
    public static ConnectionState Offline(string message) => new(ConnectionKind.Offline, 0, message);

    public bool IsSessionActive => Kind != ConnectionKind.Disconnected;
    public bool IsTunnelAvailable => Kind == ConnectionKind.Connected;

    public StateTone Tone => Kind switch
    {
        ConnectionKind.Connecting => StateTone.Accent,
        ConnectionKind.Connected => StateTone.Success,
        ConnectionKind.Reconnecting => StateTone.Warning,
        ConnectionKind.Offline => StateTone.Danger,
        _ => StateTone.Neutral,
    };

    public string Title => Kind switch
    {
        ConnectionKind.Disconnected => L10n.T("Тоннель выключен"),
        ConnectionKind.Connecting => L10n.T("Подключение…"),
        ConnectionKind.Connected => L10n.T("Тоннель активен"),
        ConnectionKind.Reconnecting => L10n.T("Переподключение…"),
        _ => L10n.T("Тоннель недоступен"),
    };

    public string Subtitle => Kind switch
    {
        ConnectionKind.Disconnected => L10n.T("Трафик идёт напрямую, системный прокси не изменён"),
        ConnectionKind.Connecting => L10n.T("Устанавливаем SSH-соединение и проверяем SOCKS5"),
        ConnectionKind.Connected => L10n.T("Трафик выбранных приложений защищён"),
        ConnectionKind.Reconnecting => L10n.S(
            $"Попытка {Attempt}. Системный прокси остаётся под контролем",
            $"Attempt {Attempt}. The system proxy stays under control"),
        _ => L10n.T("SSH-соединение не установлено"),
    };

    public string ShortLabel => Kind switch
    {
        ConnectionKind.Disconnected => L10n.S("Выключен", "Off"),
        ConnectionKind.Connecting => L10n.S("Подключение", "Connecting"),
        ConnectionKind.Connected => L10n.S("Активен", "Active"),
        ConnectionKind.Reconnecting => L10n.S("Переподключение", "Reconnecting"),
        _ => L10n.S("Недоступен", "Unavailable"),
    };

    public bool Equals(ConnectionState? other) =>
        other != null && Kind == other.Kind && Attempt == other.Attempt && Message == other.Message;

    public override bool Equals(object? obj) => Equals(obj as ConnectionState);
    public override int GetHashCode() => HashCode.Combine(Kind, Attempt, Message);
    public override string ToString() => $"{Kind}:{Attempt}:{Message}";
}

public enum LogCategory
{
    Ssh,
    Routing,
    System,
}

public enum LogLevel
{
    Info,
    Success,
    Warning,
    Error,
}

public sealed class LogEntry
{
    public Guid Id { get; } = Guid.NewGuid();
    public DateTime Date { get; }
    public LogCategory Category { get; }
    public LogLevel Level { get; }
    public string Message { get; }

    public LogEntry(DateTime date, LogCategory category, LogLevel level, string message)
    {
        Date = date;
        Category = category;
        Level = level;
        Message = message;
    }
}

public sealed class ActivityItem
{
    public Guid Id { get; } = Guid.NewGuid();
    public DateTime Date { get; }
    public string Host { get; }
    public ushort Port { get; }
    public RouteAction? Action { get; }
    public string Headline { get; }
    public string Detail { get; }
    public string? AppName { get; }
    public ProxyTransport Transport { get; }

    public ActivityItem(
        DateTime date,
        string host,
        ushort port,
        RouteAction? action,
        string headline,
        string detail,
        string? appName,
        ProxyTransport transport)
    {
        Date = date;
        Host = host;
        Port = port;
        Action = action;
        Headline = headline;
        Detail = detail;
        AppName = appName;
        Transport = transport;
    }
}

public sealed class SessionStats
{
    public int Tunnel { get; set; }
    public int Direct { get; set; }
    public int Blocked { get; set; }
    public int Failed { get; set; }
    public ulong BytesIn { get; set; }
    public ulong BytesOut { get; set; }
}

public sealed class Notice
{
    public string Title { get; }
    public string Message { get; }
    public AppPage? GoTo { get; }
    public string? PrimaryLabel { get; }

    public Notice(string title, string message, AppPage? goTo = null, string? primaryLabel = null)
    {
        Title = title;
        Message = message;
        GoTo = goTo;
        PrimaryLabel = primaryLabel;
    }
}

public static class RouteDecisionText
{
    public static string OutcomeTitle(this RouteDecision decision)
    {
        return decision.Action switch
        {
            RouteAction.Blocked => L10n.T("Заблокировано"),
            RouteAction.Tunnel => L10n.T("Через тоннель"),
            _ => decision.Reason == RouteReason.NotInList
                ? L10n.T("Напрямую · вне списка")
                : L10n.T("Напрямую"),
        };
    }

    public static string OutcomeDetail(this RouteDecision decision)
    {
        return decision.Reason switch
        {
            RouteReason.AllTunnel => L10n.T("режим «Весь трафик»"),
            RouteReason.SiteTunnel => decision.MatchedRule is { Length: > 0 } rule
                ? L10n.S($"правило {rule}", $"rule {rule}")
                : L10n.T("правило списка"),
            RouteReason.AppNotSelected => L10n.T("приложение не выбрано"),
            RouteReason.NotInList => L10n.T("приложение выбрано, сайта нет в списке"),
            RouteReason.TunnelUnavailableBlock => L10n.T("тоннель недоступен · защита от утечек"),
            RouteReason.TunnelUnavailableFallback => L10n.T("тоннель недоступен · резервный прямой маршрут"),
            _ => "",
        };
    }
}

public static class ProxyTransportText
{
    public static string Title(this ProxyTransport transport) => transport switch
    {
        ProxyTransport.Http => "HTTP",
        ProxyTransport.Connect => "HTTPS CONNECT",
        _ => "SOCKS5",
    };
}
