using System;
using System.Collections.Generic;
using System.Text.Json;
using Godot;

namespace Rosinante.Core;

/// <summary>
/// Runtime localization (PLAN §13). The table is a plain JSON file so it exports
/// without relying on Godot's CSV importer, and language can switch instantly.
/// </summary>
public static class Loc
{
    private const string Path = "res://localization/strings.json";

    private static readonly Dictionary<string, Dictionary<string, string>> Tables = new();
    private static string _language = "en";

    public static string Language => _language;

    public static void Load()
    {
        if (Tables.Count > 0) return;

        try
        {
            string text = FileAccess.GetFileAsString(Path);
            using var document = JsonDocument.Parse(text);

            foreach (var languageEntry in document.RootElement.EnumerateObject())
            {
                var table = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (var entry in languageEntry.Value.EnumerateObject())
                    table[entry.Name] = entry.Value.GetString() ?? "";

                Tables[languageEntry.Name] = table;
            }
        }
        catch (Exception exception)
        {
            GD.PushError($"Loc: could not load '{Path}': {exception.Message}");
        }
    }

    /// <summary><paramref name="setting"/> is "system", "en" or "ru".</summary>
    public static void SetLanguage(string setting)
    {
        Load();

        string resolved = setting;
        if (setting == "system")
        {
            string locale = OS.GetLocaleLanguage();
            resolved = Tables.ContainsKey(locale) ? locale : "en";
        }

        if (!Tables.ContainsKey(resolved)) resolved = "en";
        _language = resolved;
    }

    public static string T(string key, params object[] args)
    {
        Load();

        string? value = null;
        if (Tables.TryGetValue(_language, out var table)) table.TryGetValue(key, out value);
        if (value is null && Tables.TryGetValue("en", out var fallback)) fallback.TryGetValue(key, out value);

        if (value is null) return key;

        return args.Length == 0 ? value : string.Format(value, args);
    }

    /// <summary>Keys for a language, used by the parity test.</summary>
    public static IReadOnlyCollection<string> Keys(string language)
    {
        Load();
        return Tables.TryGetValue(language, out var table)
            ? table.Keys
            : Array.Empty<string>();
    }

    public static IReadOnlyCollection<string> Languages
    {
        get
        {
            Load();
            return Tables.Keys;
        }
    }

    public static bool TryGet(string language, string key, out string value)
    {
        Load();
        value = "";
        return Tables.TryGetValue(language, out var table) && table.TryGetValue(key, out value!);
    }
}
