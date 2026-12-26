using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace SSHeer.Core;

public enum AppLanguage
{
    English,
    Russian,
}

/// <summary>User-selected language preference. "System" follows Windows.</summary>
public enum LanguagePreference
{
    System,
    English,
    Russian,
}

public static class SystemLanguages
{
    private const uint MUI_LANGUAGE_NAME = 0x8;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool GetUserPreferredUILanguages(
        uint dwFlags,
        out uint pulNumLanguages,
        StringBuilder? pwszLanguagesBuffer,
        ref uint pcchLanguagesBuffer);

    /// <summary>The Windows preferred-UI-language list, in priority order.</summary>
    public static IReadOnlyList<string> Preferred()
    {
        try
        {
            uint count = 0;
            uint size = 0;
            if (!GetUserPreferredUILanguages(MUI_LANGUAGE_NAME, out count, null, ref size) || size == 0)
            {
                return Fallback();
            }

            var buffer = new StringBuilder((int)size);
            if (!GetUserPreferredUILanguages(MUI_LANGUAGE_NAME, out count, buffer, ref size))
            {
                return Fallback();
            }

            var result = buffer.ToString()
                .Split('\0', StringSplitOptions.RemoveEmptyEntries)
                .ToList();
            return result.Count > 0 ? result : Fallback();
        }
        catch
        {
            return Fallback();
        }
    }

    private static IReadOnlyList<string> Fallback()
    {
        var result = new List<string>();
        var ui = CultureInfo.CurrentUICulture;
        var culture = CultureInfo.CurrentCulture;
        if (!string.IsNullOrWhiteSpace(ui.Name)) result.Add(ui.Name);
        if (!string.IsNullOrWhiteSpace(culture.Name) &&
            !string.Equals(culture.Name, ui.Name, StringComparison.OrdinalIgnoreCase))
        {
            result.Add(culture.Name);
        }
        return result;
    }

    public static AppLanguage Resolve(IEnumerable<string> preferredLanguages)
    {
        foreach (var identifier in preferredLanguages)
        {
            var lower = identifier.ToLowerInvariant();
            if (lower.StartsWith("ru", StringComparison.Ordinal)) return AppLanguage.Russian;
            if (lower.StartsWith("en", StringComparison.Ordinal)) return AppLanguage.English;
        }
        return AppLanguage.English;
    }

    public static AppLanguage SystemPreferred() => Resolve(Preferred());
}

/// <summary>
/// Localization for runtime strings. Russian is the source language. The
/// English table is the same data file as on macOS, embedded into the assembly.
/// </summary>
public static class L10n
{
    public static AppLanguage Current { get; set; } = AppLanguage.Russian;

    private static readonly Dictionary<string, string> EnglishTable = LoadEnglishTable();

    private static Dictionary<string, string> LoadEnglishTable()
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        try
        {
            var assembly = typeof(L10n).Assembly;
            using var stream = assembly.GetManifestResourceStream("SSHeer.Core.Resources.en.strings");
            if (stream == null) return result;
            using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
            var text = reader.ReadToEnd();
            var regex = new Regex(
                "^\\s*\"((?:[^\"\\\\]|\\\\.)*)\"\\s*=\\s*\"((?:[^\"\\\\]|\\\\.)*)\"\\s*;",
                RegexOptions.Multiline | RegexOptions.CultureInvariant);
            foreach (Match match in regex.Matches(text))
            {
                var key = Unescape(match.Groups[1].Value);
                var value = Unescape(match.Groups[2].Value);
                result[key] = value;
            }
        }
        catch
        {
            // Leave the table empty: Russian source text is still shown.
        }
        return result;
    }

    private static string Unescape(string value)
    {
        return value
            .Replace("\\\"", "\"")
            .Replace("\\n", "\n")
            .Replace("\\t", "\t")
            .Replace("\\\\", "\\");
    }

    /// <summary>Translates a Russian source string. Unknown keys are returned unchanged.</summary>
    public static string T(string russian)
    {
        if (Current == AppLanguage.Russian) return russian;
        return EnglishTable.TryGetValue(russian, out var english) ? english : russian;
    }

    /// <summary>Inline bilingual string for interpolated text.</summary>
    public static string S(string russian, string english) => Current == AppLanguage.Russian ? russian : english;

    public static string Bytes(ulong value)
    {
        var units = Current == AppLanguage.Russian
            ? new[] { "Б", "КБ", "МБ", "ГБ", "ТБ" }
            : new[] { "B", "KB", "MB", "GB", "TB" };
        var amount = (double)value;
        var unit = 0;
        while (amount >= 1024 && unit < units.Length - 1)
        {
            amount /= 1024;
            unit++;
        }
        if (unit == 0) return $"{value} {units[0]}";
        var format = amount >= 100 ? "0" : "0.0";
        return $"{amount.ToString(format, CultureInfo.InvariantCulture)} {units[unit]}";
    }

    /// <summary>Russian plural form: 1 запись, 2 записи, 5 записей, 21 запись.</summary>
    public static string RussianPlural(int count, string one, string few, string many)
    {
        var n = Math.Abs(count) % 100;
        if (n is >= 11 and <= 14) return many;
        return (n % 10) switch
        {
            1 => one,
            >= 2 and <= 4 => few,
            _ => many,
        };
    }

    /// <summary>Used by tests to make sure every literal T() key has a translation.</summary>
    public static bool HasEnglish(string russian) => EnglishTable.ContainsKey(russian);

    public static int EnglishCount => EnglishTable.Count;
}
