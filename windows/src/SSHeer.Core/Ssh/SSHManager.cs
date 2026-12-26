using System.Diagnostics;
using System.Text;

namespace SSHeer.Core;

public sealed class SSHeerConfig
{
    public string Host { get; }
    public int Port { get; }
    public string Username { get; }
    public string? KeyPath { get; }

    public SSHeerConfig(string host, int port, string username, string? keyPath)
    {
        Host = host;
        Port = port;
        Username = username;
        KeyPath = keyPath;
    }

    public SSHeerConfig Validated()
    {
        var trimmedHost = Host.Trim();
        var trimmedUser = Username.Trim();
        if (trimmedHost.Length == 0)
        {
            throw new SSHConfigException("Укажите IP-адрес или имя сервера.");
        }
        if (trimmedHost.StartsWith('-') || trimmedHost.Contains('@') ||
            trimmedHost.Any(char.IsWhiteSpace) ||
            !trimmedHost.All(c => IsHostCharacter(c)))
        {
            throw new SSHConfigException("Некорректный адрес сервера. Укажите IP-адрес или доменное имя без логина и пробелов.");
        }
        if (trimmedUser.Length == 0 || trimmedUser.StartsWith('-') ||
            !trimmedUser.All(c => IsUserCharacter(c)))
        {
            throw new SSHConfigException("Некорректный логин. Используйте буквы, цифры, точку, дефис и подчёркивание.");
        }
        if (Port < 1 || Port > 65535)
        {
            throw new SSHConfigException("Порт должен быть в диапазоне 1–65535.");
        }

        string? normalizedKey = null;
        var rawKey = KeyPath?.Trim();
        if (!string.IsNullOrEmpty(rawKey))
        {
            var expanded = ExpandKeyPath(rawKey);
            string fullPath;
            try
            {
                fullPath = Path.GetFullPath(expanded);
            }
            catch
            {
                throw new SSHConfigException(L10n.S(
                    $"Файл ключа не найден: {expanded}",
                    $"Key file not found: {expanded}"));
            }
            if (!File.Exists(fullPath) || Directory.Exists(fullPath))
            {
                throw new SSHConfigException(L10n.S(
                    $"Файл ключа не найден: {fullPath}",
                    $"Key file not found: {fullPath}"));
            }
            try
            {
                using var stream = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            }
            catch (Exception error)
            {
                throw new SSHConfigException(L10n.S(
                    $"Нет доступа на чтение файла ключа: {fullPath} ({error.Message})",
                    $"No read access to the key file: {fullPath} ({error.Message})"));
            }
            normalizedKey = fullPath;
        }

        return new SSHeerConfig(trimmedHost, Port, trimmedUser, normalizedKey);
    }

    private static bool IsHostCharacter(char c)
    {
        return (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') ||
               c is '.' or '-' or ':' or '_' or '[' or ']' or '%';
    }

    private static bool IsUserCharacter(char c)
    {
        return (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') ||
               c is '.' or '-' or '_';
    }

    public static string ExpandKeyPath(string raw)
    {
        var expanded = Environment.ExpandEnvironmentVariables(raw);
        if (expanded == "~")
        {
            expanded = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        }
        else if (expanded.StartsWith("~/", StringComparison.Ordinal) ||
                 expanded.StartsWith("~\\", StringComparison.Ordinal))
        {
            var rest = expanded[2..]
                .Replace('/', Path.DirectorySeparatorChar)
                .Replace('\\', Path.DirectorySeparatorChar);
            expanded = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), rest);
        }
        return expanded;
    }
}

public sealed class SSHConfigException : Exception
{
    public SSHConfigException(string message) : base(L10n.T(message))
    {
    }
}

public sealed record SSHExitInfo(int ExitCode, string Message, bool IsFatal, string RawTail);

public abstract record SSHManagerEvent(Guid AttemptID);

public sealed record SSHLogEvent(Guid AttemptID, string Line) : SSHManagerEvent(AttemptID);

public sealed record SSHReadyEvent(Guid AttemptID, ushort Port) : SSHManagerEvent(AttemptID);

public sealed record SSHEndedEvent(Guid AttemptID, SSHExitInfo Info, bool WasReady) : SSHManagerEvent(AttemptID);

/// <summary>Owns a single ssh -D child process and reports readiness and exit details.
/// Reconnect policy lives in the application model.</summary>
public sealed class SSHManager
{
    public Action<SSHManagerEvent>? OnEvent { get; set; }

    private readonly object _gate = new();
    private Attempt? _active;

    private sealed class Attempt
    {
        public Guid Id { get; }
        public ushort Port { get; }
        public Process Process { get; }
        public CancellationTokenSource Cancellation { get; } = new();
        public object TailLock { get; } = new();
        public string RawTail { get; private set; } = "";
        public volatile bool SawAuthenticated;
        public volatile bool WasReady;

        public Attempt(Guid id, ushort port, Process process)
        {
            Id = id;
            Port = port;
            Process = process;
        }

        public void AppendTail(string line)
        {
            lock (TailLock)
            {
                RawTail += line + "\n";
                if (RawTail.Length > 16_384)
                {
                    RawTail = RawTail[^16_384..];
                }
            }
        }

        public string TailSnapshot()
        {
            lock (TailLock)
            {
                return RawTail;
            }
        }
    }

    public SSHManager()
    {
    }

    /// <summary>Starts a connection attempt with a caller-provided identifier. The
    /// attempt is prepared synchronously; output, readiness and exit are reported
    /// asynchronously through <see cref="OnEvent"/>.</summary>
    public void Connect(SSHeerConfig config, Guid attemptID)
    {
        lock (_gate)
        {
            if (_active != null) CancelActiveLocked(_active, wait: false);
        }

        SSHeerConfig validated;
        try
        {
            validated = config.Validated();
        }
        catch (Exception error)
        {
            EmitEnded(attemptID, 255, error.Message, fatal: true, rawTail: "", wasReady: false);
            return;
        }

        ushort localPort;
        try
        {
            var listener = SocketTools.MakeLoopbackListener();
            localPort = listener.Port;
            listener.Socket.Dispose();
        }
        catch (Exception error)
        {
            EmitEnded(attemptID, 255,
                L10n.S(
                    $"Не удалось выделить локальный порт для SOCKS5: {error.Message}",
                    $"Could not allocate a local port for SOCKS5: {error.Message}"),
                fatal: true, rawTail: "", wasReady: false);
            return;
        }

        var sshPath = SshExecutable.Value;
        if (sshPath == null)
        {
            EmitEnded(attemptID, 255,
                L10n.S(
                    "OpenSSH не найден. Установите компонент «Клиент OpenSSH» в параметрах Windows или добавьте ssh.exe в PATH.",
                    "OpenSSH was not found. Install the “OpenSSH Client” optional feature in Windows settings or add ssh.exe to PATH."),
                fatal: true, rawTail: "", wasReady: false);
            return;
        }

        var startInfo = new ProcessStartInfo
        {
            FileName = sshPath,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
            CreateNoWindow = true,
            WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            StandardOutputEncoding = new UTF8Encoding(false),
            StandardErrorEncoding = new UTF8Encoding(false),
        };
        foreach (var argument in Arguments(validated, localPort))
        {
            startInfo.ArgumentList.Add(argument);
        }
        startInfo.Environment["LC_ALL"] = "C";
        startInfo.Environment["LANG"] = "C";

        Process process;
        try
        {
            process = new Process { StartInfo = startInfo, EnableRaisingEvents = true };
            if (!process.Start())
            {
                throw new InvalidOperationException("ssh did not start.");
            }
            try
            {
                process.StandardInput.Close();
            }
            catch
            {
            }
        }
        catch (Exception error)
        {
            EmitEnded(attemptID, 255,
                L10n.S(
                    $"Не удалось запустить ssh: {error.Message}",
                    $"Could not launch ssh: {error.Message}"),
                fatal: true, rawTail: "", wasReady: false);
            return;
        }

        var attempt = new Attempt(attemptID, localPort, process);
        lock (_gate)
        {
            _active = attempt;
        }

        var stdoutTask = Task.Run(() => ReadLines(attempt, process.StandardOutput));
        var stderrTask = Task.Run(() => ReadLines(attempt, process.StandardError));
        _ = Task.Run(() => RunAttemptAsync(attempt, stdoutTask, stderrTask));
    }

    private static readonly Lazy<string?> SshExecutable = new(FindSshExecutable, isThreadSafe: true);

    private static string? FindSshExecutable()
    {
        var candidates = new List<string>();
        var system32 = Environment.SystemDirectory;
        if (!string.IsNullOrEmpty(system32))
        {
            candidates.Add(Path.Combine(system32, "OpenSSH", "ssh.exe"));
            candidates.Add(Path.Combine(system32, "ssh.exe"));
        }
        var path = Environment.GetEnvironmentVariable("PATH") ?? "";
        foreach (var directory in path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            try
            {
                candidates.Add(Path.Combine(directory.Trim().Trim('"'), "ssh.exe"));
            }
            catch
            {
            }
        }
        var gitSsh = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Git", "usr", "bin", "ssh.exe");
        candidates.Add(gitSsh);
        foreach (var candidate in candidates)
        {
            try
            {
                if (File.Exists(candidate)) return Path.GetFullPath(candidate);
            }
            catch
            {
            }
        }
        return null;
    }

    internal static IReadOnlyList<string> Arguments(SSHeerConfig config, ushort localPort)
    {
        var arguments = new List<string>
        {
            "-N", "-T",
            "-o", "BatchMode=yes",
            "-o", "PasswordAuthentication=no",
            // "KbdInteractiveAuthentication" is not understood by older Windows
            // OpenSSH builds (it was named ChallengeResponseAuthentication). It
            // is redundant here: BatchMode, PasswordAuthentication=no and
            // PreferredAuthentications=publickey already prevent interactive auth.
            "-o", "PubkeyAuthentication=yes",
            "-o", "PreferredAuthentications=publickey",
            "-o", "NumberOfPasswordPrompts=0",
            "-o", "ConnectTimeout=10",
            "-o", "ServerAliveInterval=10",
            "-o", "ServerAliveCountMax=3",
            "-o", "TCPKeepAlive=yes",
            "-o", "ExitOnForwardFailure=yes",
            "-o", "StrictHostKeyChecking=accept-new",
            "-o", "ForwardAgent=no",
            "-o", "ForwardX11=no",
            "-o", "ControlMaster=no",
            "-o", "ControlPath=none",
            "-o", "PermitLocalCommand=no",
            "-o", "LogLevel=VERBOSE",
        };
        if (!string.IsNullOrEmpty(config.KeyPath))
        {
            arguments.Add("-i");
            arguments.Add(config.KeyPath);
            arguments.Add("-o");
            arguments.Add("IdentitiesOnly=yes");
        }
        arguments.Add("-D");
        arguments.Add($"127.0.0.1:{localPort}");
        arguments.Add("-p");
        arguments.Add(config.Port.ToString());
        arguments.Add("-l");
        arguments.Add(config.Username);
        arguments.Add(config.Host);
        return arguments;
    }

    public static string CommandDescription(SSHeerConfig config, ushort? localPort = null)
    {
        var destination = $"{config.Username}@{config.Host}:{config.Port}";
        return localPort is ushort port
            ? $"ssh -N -D 127.0.0.1:{port} {destination}"
            : $"ssh {destination}";
    }

    private void ReadLines(Attempt attempt, StreamReader reader)
    {
        try
        {
            while (reader.ReadLine() is { } line)
            {
                attempt.AppendTail(line);
                if (string.IsNullOrWhiteSpace(line)) continue;
                if (line.Contains("Authenticated to", StringComparison.Ordinal) ||
                    line.Contains("Authenticated using", StringComparison.Ordinal))
                {
                    attempt.SawAuthenticated = true;
                }
                var clipped = line.Length > 4096 ? line[..4096] : line;
                OnEvent?.Invoke(new SSHLogEvent(attempt.Id, clipped));
            }
        }
        catch
        {
            // The process ended or its pipes were closed.
        }
    }

    private async Task RunAttemptAsync(Attempt attempt, Task stdoutTask, Task stderrTask)
    {
        var probeTask = ProbeReadinessAsync(attempt);
        try
        {
            await attempt.Process.WaitForExitAsync().ConfigureAwait(false);
        }
        catch
        {
        }
        try
        {
            await Task.WhenAll(stdoutTask, stderrTask).ConfigureAwait(false);
        }
        catch
        {
        }
        try
        {
            await probeTask.ConfigureAwait(false);
        }
        catch
        {
        }

        int exitCode;
        try
        {
            exitCode = attempt.Process.ExitCode;
        }
        catch
        {
            exitCode = 255;
        }

        bool wasActive;
        lock (_gate)
        {
            wasActive = ReferenceEquals(_active, attempt);
            if (wasActive) _active = null;
        }
        if (wasActive)
        {
            var info = Explain(attempt.TailSnapshot(), exitCode, attempt.WasReady);
            OnEvent?.Invoke(new SSHEndedEvent(attempt.Id, info, attempt.WasReady));
        }

        attempt.Cancellation.Dispose();
        attempt.Process.Dispose();
    }

    private async Task ProbeReadinessAsync(Attempt attempt)
    {
        var token = attempt.Cancellation.Token;
        try
        {
            await Task.Delay(150, token).ConfigureAwait(false);
            DateTime? portOpenSince = null;
            while (!token.IsCancellationRequested && !attempt.WasReady)
            {
                bool running;
                try
                {
                    running = !attempt.Process.HasExited;
                }
                catch
                {
                    running = false;
                }
                if (!running) break;

                var reachable = await SocketTools.ProbeLoopbackAsync(attempt.Port, TimeSpan.FromSeconds(0.2))
                    .ConfigureAwait(false);
                if (reachable)
                {
                    portOpenSince ??= DateTime.UtcNow;
                    var waited = DateTime.UtcNow - portOpenSince.Value;
                    if (attempt.SawAuthenticated || waited >= TimeSpan.FromSeconds(1.25))
                    {
                        attempt.WasReady = true;
                        OnEvent?.Invoke(new SSHReadyEvent(attempt.Id, attempt.Port));
                        break;
                    }
                }
                await Task.Delay(150, token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch
        {
        }
    }

    /// <summary>Asynchronous shutdown used by the UI. Its events are suppressed.</summary>
    public void Disconnect()
    {
        Attempt? attempt;
        lock (_gate)
        {
            attempt = _active;
            if (attempt == null) return;
            _active = null;
        }
        CancelAttempt(attempt, wait: false);
    }

    /// <summary>Blocks (briefly) so application termination always reaps ssh.</summary>
    public void TerminateForShutdown()
    {
        Attempt? attempt;
        lock (_gate)
        {
            attempt = _active;
            if (attempt == null) return;
            _active = null;
        }
        CancelAttempt(attempt, wait: true);
    }

    private void CancelActiveLocked(Attempt attempt, bool wait)
    {
        if (ReferenceEquals(_active, attempt)) _active = null;
        CancelAttempt(attempt, wait);
    }

    private static void CancelAttempt(Attempt attempt, bool wait)
    {
        try
        {
            attempt.Cancellation.Cancel();
        }
        catch
        {
        }

        try
        {
            if (!attempt.Process.HasExited)
            {
                attempt.Process.Kill(entireProcessTree: true);
            }
        }
        catch
        {
        }

        if (wait)
        {
            try
            {
                attempt.Process.WaitForExit(1500);
                if (!attempt.Process.HasExited)
                {
                    attempt.Process.Kill(entireProcessTree: true);
                    attempt.Process.WaitForExit(500);
                }
            }
            catch
            {
            }
        }
    }

    private void EmitEnded(Guid id, int exitCode, string message, bool fatal, string rawTail, bool wasReady)
    {
        OnEvent?.Invoke(new SSHEndedEvent(id, new SSHExitInfo(exitCode, message, fatal, rawTail), wasReady));
    }

    public static SSHExitInfo Explain(string raw, int exitCode, bool wasReady)
    {
        var lower = raw.ToLowerInvariant();
        var tail = raw.Length > 8000 ? raw[^8000..] : raw;

        SSHExitInfo Result(string message, bool fatal) =>
            new(exitCode, L10n.T(message), fatal, tail);

        if (lower.Contains("permission denied (publickey") ||
            lower.Contains("permission denied, please try again"))
        {
            return Result("Сервер отклонил ключ. Проверьте логин и добавьте открытый ключ в authorized_keys на сервере.", fatal: true);
        }
        if (lower.Contains("host key verification failed") ||
            lower.Contains("remote host identification has changed"))
        {
            return new SSHExitInfo(
                exitCode,
                L10n.S(
                    "Ключ хоста не совпадает с %USERPROFILE%\\.ssh\\known_hosts. Подключение остановлено для безопасности.",
                    "The host key does not match %USERPROFILE%\\.ssh\\known_hosts. The connection was stopped for security."),
                true,
                tail);
        }
        if (lower.Contains("unprotected private key file") ||
            lower.Contains("bad permissions") ||
            (lower.Contains("permissions for") && lower.Contains("are too open")))
        {
            return new SSHExitInfo(
                exitCode,
                L10n.S(
                    "У файла ключа слишком открытые права. Выполните в PowerShell: icacls \"путь к ключу\" /inheritance:r /grant:r \"$($env:USERNAME):R\".",
                    "The key file permissions are too open. In PowerShell run: icacls \"path to key\" /inheritance:r /grant:r \"$($env:USERNAME):R\"."),
                true,
                tail);
        }
        if (lower.Contains("load key") && lower.Contains("no such file"))
        {
            return Result("Файл ключа не найден. Проверьте путь в разделе «Подключение».", fatal: true);
        }
        if (lower.Contains("invalid format") || lower.Contains("error in libcrypto") ||
            lower.Contains("not a valid"))
        {
            return Result("SSH не смог прочитать закрытый ключ. Проверьте формат файла.", fatal: true);
        }
        if (lower.Contains("connection refused"))
        {
            return Result("Сервер отклонил подключение. Проверьте адрес и порт SSH.", fatal: false);
        }
        if (lower.Contains("operation timed out") || lower.Contains("connection timed out") ||
            lower.Contains("connect to host") && lower.Contains("timed out"))
        {
            return Result("Сервер не отвечает. Проверьте адрес, порт и доступность сети.", fatal: false);
        }
        if (lower.Contains("could not resolve hostname"))
        {
            return Result("Не удалось найти сервер по имени. Проверьте адрес и DNS.", fatal: false);
        }
        if (lower.Contains("no route to host") || lower.Contains("network is unreachable"))
        {
            return Result("Нет сетевого маршрута до сервера.", fatal: false);
        }
        if (lower.Contains("timed out, server not responding") || lower.Contains("client_loop"))
        {
            return Result("Соединение с сервером потеряно.", fatal: false);
        }

        var lastLine = raw
            .Split(new[] { '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.Trim())
            .LastOrDefault() ?? "";
        if (wasReady)
        {
            var normalizedLast = lastLine.ToLowerInvariant();
            if (normalizedLast.StartsWith("transferred:", StringComparison.Ordinal) ||
                normalizedLast.StartsWith("bytes per second:", StringComparison.Ordinal))
            {
                return Result("SSH-соединение закрыто.", fatal: false);
            }
            if (lastLine.Length == 0)
            {
                return new SSHExitInfo(
                    exitCode,
                    L10n.S($"SSH-соединение закрыто. Код выхода {exitCode}.",
                        $"SSH connection closed. Exit code {exitCode}."),
                    false,
                    tail);
            }
            return new SSHExitInfo(
                exitCode,
                L10n.S($"SSH-соединение закрыто. {lastLine}", $"SSH connection closed. {lastLine}"),
                false,
                tail);
        }
        if (lastLine.Length == 0)
        {
            return new SSHExitInfo(
                exitCode,
                L10n.S($"SSH завершился с кодом {exitCode}.", $"SSH exited with code {exitCode}."),
                false,
                tail);
        }
        return new SSHExitInfo(exitCode, lastLine, false, tail);
    }
}
