using System.Text;
using System.Text.Json;

namespace SSHeer.Core;

public enum ThemePreference
{
    System,
    Light,
    Dark,
}

public sealed class AppSettings
{
    public int SchemaVersion { get; set; } = 2;
    public string Host { get; set; } = "";
    public int Port { get; set; } = 22;
    public string Username { get; set; } = "";
    public string KeyPath { get; set; } = "";
    public List<SelectedApp> SelectedApps { get; set; } = new();
    public List<string> DomainPatterns { get; set; } = new();
    public RoutingMode RoutingMode { get; set; } = RoutingMode.All;
    public bool KillSwitch { get; set; } = true;
    public bool AutoReconnect { get; set; } = true;
    public ThemePreference Theme { get; set; } = ThemePreference.System;
    public bool ShowSystemApps { get; set; } = false;
    public LanguagePreference Language { get; set; } = LanguagePreference.System;
}

/// <summary>Profile directory (%APPDATA%\SSHeer) and tolerant config loading/saving.</summary>
public static class AppProfile
{
    public static string DataDirectory
    {
        get
        {
            var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            var current = Path.Combine(appData, "SSHeer");
            var legacy = Path.Combine(appData, "SSHTunnel");
            if (!Directory.Exists(current) && Directory.Exists(legacy))
            {
                try
                {
                    Directory.Move(legacy, current);
                }
                catch
                {
                    return legacy;
                }
            }
            try
            {
                Directory.CreateDirectory(current);
            }
            catch
            {
                // The caller reports write failures when saving.
            }
            return current;
        }
    }

    public static string ConfigPath => Path.Combine(DataDirectory, "config.json");
    public static string ProxyBackupPath => Path.Combine(DataDirectory, "proxy-backup.json");
}

public static class AppSettingsStore
{
    public static AppSettings Load(string path)
    {
        if (!File.Exists(path)) return new AppSettings();
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(path));
            if (document.RootElement.ValueKind != JsonValueKind.Object) return new AppSettings();
            return Parse(document.RootElement);
        }
        catch
        {
            return new AppSettings();
        }
    }

    private static AppSettings Parse(JsonElement root)
    {
        var settings = new AppSettings();
        settings.SchemaVersion = GetInt(root, "schemaVersion") ?? 1;
        settings.Host = GetString(root, "host") ?? "";
        settings.Port = GetInt(root, "port") ?? 22;
        settings.Username = GetString(root, "username") ?? "";
        settings.KeyPath = GetString(root, "keyPath") ?? "";
        settings.DomainPatterns = GetStringArray(root, "domainPatterns");
        settings.RoutingMode = ParseRoutingMode(GetString(root, "routingMode")) ?? RoutingMode.All;
        settings.KillSwitch = GetBool(root, "killSwitch") ?? true;
        settings.AutoReconnect = GetBool(root, "autoReconnect") ?? true;
        settings.Theme = ParseTheme(GetString(root, "theme")) ?? ThemePreference.System;
        settings.ShowSystemApps = GetBool(root, "showSystemApps") ?? false;
        settings.Language = ParseLanguage(GetString(root, "language")) ?? LanguagePreference.System;

        if (root.TryGetProperty("selectedApps", out var apps) && apps.ValueKind == JsonValueKind.Array)
        {
            foreach (var element in apps.EnumerateArray())
            {
                if (element.ValueKind != JsonValueKind.Object) continue;
                var path = GetString(element, "path");
                var name = GetString(element, "name");
                if (string.IsNullOrEmpty(path)) continue;
                settings.SelectedApps.Add(new SelectedApp(
                    path,
                    name ?? Path.GetFileNameWithoutExtension(path),
                    GetString(element, "bundleID") ?? "",
                    ParseRoutingMode(GetString(element, "routingMode")) ?? RoutingMode.All));
            }
        }

        if (settings.SchemaVersion < 2)
        {
            // Before per-app routing existed, one global routing mode applied to
            // every selected application. Preserve that choice on migration.
            foreach (var app in settings.SelectedApps)
            {
                app.RoutingMode = settings.RoutingMode;
            }
            settings.SchemaVersion = 2;
        }
        return settings;
    }

    private static string? GetString(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out var value)) return null;
        return value.ValueKind switch
        {
            JsonValueKind.String => value.GetString(),
            JsonValueKind.Number => value.GetRawText(),
            JsonValueKind.True => "true",
            JsonValueKind.False => "false",
            _ => null,
        };
    }

    private static bool? GetBool(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out var value)) return null;
        return value.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            JsonValueKind.String when bool.TryParse(value.GetString(), out var parsed) => parsed,
            _ => null,
        };
    }

    private static int? GetInt(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out var value)) return null;
        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number)) return number;
        if (value.ValueKind == JsonValueKind.String && int.TryParse(value.GetString(), out var parsed)) return parsed;
        return null;
    }

    private static List<string> GetStringArray(JsonElement element, string name)
    {
        var result = new List<string>();
        if (!element.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.Array) return result;
        foreach (var item in value.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.String)
            {
                var text = item.GetString();
                if (text != null) result.Add(text);
            }
        }
        return result;
    }

    public static RoutingMode? ParseRoutingMode(string? value)
    {
        return value?.Trim().ToLowerInvariant() switch
        {
            "all" => RoutingMode.All,
            "sites" => RoutingMode.Sites,
            _ => null,
        };
    }

    public static ThemePreference? ParseTheme(string? value)
    {
        return value?.Trim().ToLowerInvariant() switch
        {
            "system" => ThemePreference.System,
            "light" => ThemePreference.Light,
            "dark" => ThemePreference.Dark,
            _ => null,
        };
    }

    public static LanguagePreference? ParseLanguage(string? value)
    {
        return value?.Trim().ToLowerInvariant() switch
        {
            "system" => LanguagePreference.System,
            "english" => LanguagePreference.English,
            "russian" => LanguagePreference.Russian,
            _ => null,
        };
    }

    public static string RoutingModeValue(RoutingMode mode) => mode == RoutingMode.Sites ? "sites" : "all";

    public static string ThemeValue(ThemePreference theme) => theme switch
    {
        ThemePreference.Light => "light",
        ThemePreference.Dark => "dark",
        _ => "system",
    };

    public static string LanguageValue(LanguagePreference language) => language switch
    {
        LanguagePreference.English => "english",
        LanguagePreference.Russian => "russian",
        _ => "system",
    };

    /// <summary>Writes the profile with sorted, pretty-printed keys (same shape as the macOS app).</summary>
    public static void Save(string path, AppSettings settings)
    {
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);

        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }))
        {
            writer.WriteStartObject();
            writer.WriteBoolean("autoReconnect", settings.AutoReconnect);
            writer.WriteStartArray("domainPatterns");
            foreach (var pattern in settings.DomainPatterns) writer.WriteStringValue(pattern);
            writer.WriteEndArray();
            writer.WriteString("host", settings.Host);
            writer.WriteString("keyPath", settings.KeyPath);
            writer.WriteBoolean("killSwitch", settings.KillSwitch);
            writer.WriteString("language", LanguageValue(settings.Language));
            writer.WriteNumber("port", settings.Port);
            writer.WriteString("routingMode", RoutingModeValue(settings.RoutingMode));
            writer.WriteNumber("schemaVersion", 2);
            writer.WriteStartArray("selectedApps");
            foreach (var app in settings.SelectedApps)
            {
                writer.WriteStartObject();
                writer.WriteString("bundleID", app.BundleID);
                writer.WriteString("name", app.Name);
                writer.WriteString("path", app.Path);
                writer.WriteString("routingMode", RoutingModeValue(app.RoutingMode));
                writer.WriteEndObject();
            }
            writer.WriteEndArray();
            writer.WriteBoolean("showSystemApps", settings.ShowSystemApps);
            writer.WriteString("theme", ThemeValue(settings.Theme));
            writer.WriteString("username", settings.Username);
            writer.WriteEndObject();
        }

        var bytes = stream.ToArray();
        var temporary = path + ".tmp";
        File.WriteAllBytes(temporary, bytes);
        File.Move(temporary, path, overwrite: true);
    }
}
