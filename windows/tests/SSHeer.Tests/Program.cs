using System.Diagnostics;
using System.Reflection;
using SSHeer.Core;

namespace SSHeer.Tests;

[AttributeUsage(AttributeTargets.Method)]
public sealed class TestAttribute : Attribute
{
}

public sealed class AssertionException : Exception
{
    public AssertionException(string message) : base(message)
    {
    }
}

public static class Assert
{
    public static void True(bool condition, string? message = null)
    {
        if (!condition) throw new AssertionException(message ?? "Expected condition to be true");
    }

    public static void False(bool condition, string? message = null)
    {
        if (condition) throw new AssertionException(message ?? "Expected condition to be false");
    }

    public static void Equal<T>(T expected, T actual, string? message = null)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
        {
            throw new AssertionException(message ?? $"Expected <{expected}>, got <{actual}>");
        }
    }

    public static void NotEqual<T>(T notExpected, T actual, string? message = null)
    {
        if (EqualityComparer<T>.Default.Equals(notExpected, actual))
        {
            throw new AssertionException(message ?? $"Did not expect <{actual}>");
        }
    }

    public static void NotNull(object? value, string? message = null)
    {
        if (value is null) throw new AssertionException(message ?? "Expected a value");
    }

    public static void Null(object? value, string? message = null)
    {
        if (value is not null) throw new AssertionException(message ?? $"Expected null, got <{value}>");
    }

    public static void Contains(string expectedSubstring, string actual, string? message = null)
    {
        if (!actual.Contains(expectedSubstring, StringComparison.Ordinal))
        {
            throw new AssertionException(message ?? $"Expected <{actual}> to contain <{expectedSubstring}>");
        }
    }

    public static void SequenceEqual<T>(IEnumerable<T> expected, IEnumerable<T> actual, string? message = null)
    {
        if (!expected.SequenceEqual(actual))
        {
            throw new AssertionException(message ?? "Sequences differ");
        }
    }

    public static TException Throws<TException>(Action action, string? message = null)
        where TException : Exception
    {
        try
        {
            action();
        }
        catch (TException error)
        {
            return error;
        }
        catch (Exception error)
        {
            throw new AssertionException(message ?? $"Expected {typeof(TException).Name}, got {error.GetType().Name}: {error.Message}");
        }
        throw new AssertionException(message ?? $"Expected {typeof(TException).Name}");
    }
}

public static class Program
{
    public static async Task<int> Main(string[] args)
    {
        L10n.Current = AppLanguage.Russian;

        if (args.Contains("--wininet-dump")) return WinInetDump();
        if (args.Contains("--wininet-roundtrip")) return WinInetRoundTrip();

        var filters = args.Where(arg => !arg.StartsWith("--", StringComparison.Ordinal)).ToArray();
        var methods = Assembly.GetExecutingAssembly()
            .GetTypes()
            .Where(type => type.IsClass)
            .SelectMany(type => type.GetMethods(BindingFlags.Public | BindingFlags.Static))
            .Where(method => method.GetCustomAttribute<TestAttribute>() != null)
            .Select(method => (Method: method, Name: $"{method.DeclaringType!.Name}.{method.Name}"))
            .Where(item => filters.Length == 0 ||
                           filters.Any(filter => item.Name.Contains(filter, StringComparison.OrdinalIgnoreCase)))
            .OrderBy(item => item.Name, StringComparer.Ordinal)
            .ToList();

        var stopwatch = Stopwatch.StartNew();
        var passed = 0;
        var failed = 0;
        var failures = new List<string>();

        foreach (var (method, name) in methods)
        {
            try
            {
                var result = method.Invoke(null, null);
                if (result is Task task)
                {
                    await task.ConfigureAwait(false);
                }
                passed++;
                Console.WriteLine($"PASS  {name}");
            }
            catch (Exception error)
            {
                var actual = error is TargetInvocationException { InnerException: not null } wrapped
                    ? wrapped.InnerException!
                    : error;
                failed++;
                Console.WriteLine($"FAIL  {name}");
                Console.WriteLine($"      {actual.GetType().Name}: {actual.Message}");
                failures.Add($"{name}: {actual.GetType().Name}: {actual.Message}");
            }
        }

        stopwatch.Stop();
        Console.WriteLine();
        Console.WriteLine($"{methods.Count} tests: {passed} passed, {failed} failed in {stopwatch.Elapsed.TotalSeconds:0.0}s");
        foreach (var failure in failures)
        {
            Console.WriteLine($"  FAILED {failure}");
        }
        return failed == 0 ? 0 : 1;
    }

    private static void PrintState(string label, WindowsProxyState state)
    {
        Console.WriteLine($"{label}: flags=0x{state.Flags:X} proxy='{state.ProxyServer}' bypass='{state.Bypass}' pac='{state.AutoConfigUrl}'");
    }

    private static int WinInetDump()
    {
        try
        {
            PrintState("current", new WinInetProxyBackend().Read());
            return 0;
        }
        catch (Exception error)
        {
            Console.WriteLine($"ERROR: {error}");
            return 1;
        }
    }

    private static int WinInetRoundTrip()
    {
        var directory = Path.Combine(Path.GetTempPath(), "ssheer-wininet-check-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var backend = new WinInetProxyBackend();
            var manager = new SystemProxyManager(Path.Combine(directory, "proxy-backup.json"), backend);
            var before = backend.Read();
            PrintState("before", before);
            try
            {
                manager.Apply(45999);
                PrintState("applied", backend.Read());
                manager.RestoreFromBackup();
                var after = backend.Read();
                PrintState("after", after);
                var exact = after.EquivalentTo(before);
                Console.WriteLine(exact ? "RESTORED_EXACT=true" : "RESTORED_EXACT=false");
                return exact ? 0 : 1;
            }
            catch (Exception error)
            {
                Console.WriteLine($"ERROR: {error}");
                try
                {
                    backend.Write(before);
                    manager.RestoreFromBackup();
                }
                catch
                {
                }
                return 2;
            }
        }
        finally
        {
            try { Directory.Delete(directory, recursive: true); } catch { }
        }
    }
}
