using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;

namespace NextIT.Middleware.Web.Localization;

/// <summary>
/// English / Arabic texts for NextIT Bridge.
///
/// The texts are kept in two files you can edit with any text editor (Visual Studio shows them under the Web project):
///   src/Middleware/NextIT.Middleware.Web/Resources/i18n/en.json   (English wording, optional overrides)
///   src/Middleware/NextIT.Middleware.Web/Resources/i18n/ar.json   (Arabic, shown right-to-left)
/// Each line is  "English text": "translation". A text missing from the file is shown in English.
/// {0}, {1} in a text are filled in by the code. Saved changes show on the next page load (no restart).
/// Settings → Languages shows where the files are on this server and which texts still need Arabic.
/// </summary>
public static class Texts
{
    public const string English = "en";
    public const string Arabic = "ar";
    public const string CookieName = "NextIT.Bridge.Lang";
    public static readonly string[] Languages = [English, Arabic];

    private static string _folder = Path.Combine(AppContext.BaseDirectory, "Resources", "i18n");
    private static readonly ConcurrentDictionary<string, (DateTime Stamp, Dictionary<string, string> Map)> Cache = new();

    // Texts changed in Settings → Languages (table SYS_UiTexts); they win over the files.
    private static volatile IReadOnlyDictionary<string, (string? En, string? Ar)> _overrides =
        new Dictionary<string, (string? En, string? Ar)>();

    /// <summary>Folder that holds en.json and ar.json (set at startup to the Web project's content folder).</summary>
    public static string Folder => _folder;

    public static void Configure(string contentRoot)
    {
        var dev = Path.Combine(contentRoot, "Resources", "i18n");
        _folder = Directory.Exists(dev) ? dev : Path.Combine(AppContext.BaseDirectory, "Resources", "i18n");
    }

    public static string FileOf(string lang) => Path.Combine(_folder, lang + ".json");

    /// <summary>The language of the current request: "ar" or "en".</summary>
    public static string Current => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == Arabic ? Arabic : English;

    public static bool IsRtl => Current == Arabic;

    /// <summary>The text in the current language.</summary>
    public static string T(string key)
    {
        if (string.IsNullOrEmpty(key)) return key;
        var lang = Current;
        if (_overrides.TryGetValue(key, out var o))
        {
            var v = lang == Arabic ? o.Ar : o.En;
            if (!string.IsNullOrWhiteSpace(v)) return v;
        }
        var map = Load(lang);
        if (map.TryGetValue(key, out var s) && !string.IsNullOrEmpty(s)) return s;
        // Arabic text missing: fall back to the English wording (database, then en.json, then the key).
        if (lang == Arabic)
        {
            if (!string.IsNullOrWhiteSpace(o.En)) return o.En!;
            if (Load(English).TryGetValue(key, out var en) && !string.IsNullOrEmpty(en)) return en;
        }
        return key;
    }

    /// <summary>The text in the current language with {0}, {1} … filled in.</summary>
    public static string T(string key, params object?[] args)
    {
        var s = T(key);
        try { return string.Format(CultureInfo.CurrentCulture, s, args); }
        catch (FormatException) { return string.Format(CultureInfo.CurrentCulture, key, args); }
    }

    /// <summary>The text made safe inside a JavaScript string in quotes, e.g. onsubmit="return confirm('@Js("Delete?")')".</summary>
    public static string Js(string key, params object?[] args) =>
        System.Text.Encodings.Web.JavaScriptEncoder.Default.Encode(args.Length == 0 ? T(key) : T(key, args));

    /// <summary>Replaces the texts changed in Settings → Languages (loaded from SYS_UiTexts).</summary>
    public static void SetOverrides(IReadOnlyDictionary<string, (string? En, string? Ar)> overrides) => _overrides = overrides;

    /// <summary>The texts changed in Settings → Languages.</summary>
    public static IReadOnlyDictionary<string, (string? En, string? Ar)> Overrides => _overrides;

    /// <summary>
    /// Data typed in by users in both languages (device name, user name, shift name …): the Arabic value
    /// when the page is in Arabic and one was entered, otherwise the English value.
    /// </summary>
    public static string Pick(string? english, string? arabic) =>
        IsRtl && !string.IsNullOrWhiteSpace(arabic) ? arabic! : english ?? "";

    /// <summary>All texts of one language file (for Settings → Languages).</summary>
    public static IReadOnlyDictionary<string, string> All(string lang) => Load(lang);

    private static Dictionary<string, string> Load(string lang)
    {
        var file = FileOf(lang);
        DateTime stamp;
        try { stamp = File.Exists(file) ? File.GetLastWriteTimeUtc(file) : DateTime.MinValue; }
        catch (IOException) { stamp = DateTime.MinValue; }
        if (Cache.TryGetValue(lang, out var hit) && hit.Stamp == stamp) return hit.Map;
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        if (stamp != DateTime.MinValue)
        {
            try
            {
                using var stream = File.OpenRead(file);
                var parsed = JsonSerializer.Deserialize<Dictionary<string, string>>(stream);
                if (parsed != null) foreach (var (k, v) in parsed) if (!k.StartsWith('_')) map[k] = v;
            }
            catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
            {
                // A file being saved or with a typo: keep the last good copy, or show English.
                if (hit.Map != null) return hit.Map;
            }
        }
        Cache[lang] = (stamp, map);
        return map;
    }
}
