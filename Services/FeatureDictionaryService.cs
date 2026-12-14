using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;

namespace WinRollout.Services;

/// <summary>
/// Resolves Windows Feature IDs to human-readable documented names using the bundled
/// ViVe FeatureDictionary.pfs (17,000+ documented Windows features) with optional online refresh.
/// </summary>
public static partial class FeatureDictionaryService
{
    private const string OnlineDictionaryUrl =
        "https://raw.githubusercontent.com/thebookisclosed/ViVe/master/Extra/FeatureDictionary.pfs";

    private static readonly object SyncLock = new();
    private static Dictionary<uint, string>? _rawNames;
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(20) };

    public static string LocalCachePath =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "WinRollout",
            "FeatureDictionary.pfs");

    public static string BundledPath =>
        Path.Combine(AppContext.BaseDirectory, "Data", "FeatureDictionary.pfs");

    public static int DocumentedCount
    {
        get
        {
            EnsureLoaded();
            return _rawNames!.Count;
        }
    }

    public static bool TryGetNames(uint featureId, out string readableName, out string rawSymbolName)
    {
        EnsureLoaded();
        if (_rawNames!.TryGetValue(featureId, out var raw) && !string.IsNullOrWhiteSpace(raw))
        {
            rawSymbolName = raw;
            readableName = PrettifySymbolName(raw, featureId);
            return true;
        }

        readableName = string.Empty;
        rawSymbolName = string.Empty;
        return false;
    }

    public static async Task<(bool Success, int Count, string Message)> RefreshFromOnlineAsync()
    {
        try
        {
            string content = await Http.GetStringAsync(OnlineDictionaryUrl);
            if (string.IsNullOrWhiteSpace(content) || !content.Contains(','))
                return (false, DocumentedCount, "Downloaded dictionary was empty or invalid.");

            Directory.CreateDirectory(Path.GetDirectoryName(LocalCachePath)!);
            await File.WriteAllTextAsync(LocalCachePath, content, Encoding.UTF8);

            Reload();
            return (true, DocumentedCount, $"Updated online feature dictionary ({DocumentedCount:N0} documented features loaded).");
        }
        catch (Exception ex)
        {
            return (false, DocumentedCount, $"Could not refresh online dictionary: {ex.Message}");
        }
    }

    public static void Reload()
    {
        lock (SyncLock)
        {
            _rawNames = LoadDictionary();
        }
    }

    private static void EnsureLoaded()
    {
        if (_rawNames is not null)
            return;

        lock (SyncLock)
        {
            _rawNames ??= LoadDictionary();
        }
    }

    private static Dictionary<uint, string> LoadDictionary()
    {
        var map = new Dictionary<uint, string>(18000);

        // Load bundled dictionary first
        LoadFileIntoMap(BundledPath, map);

        // Overlay newer online-cached dictionary if user refreshed it
        if (File.Exists(LocalCachePath))
            LoadFileIntoMap(LocalCachePath, map);

        return map;
    }

    private static void LoadFileIntoMap(string path, Dictionary<uint, string> map)
    {
        if (!File.Exists(path))
            return;

        foreach (var line in File.ReadLines(path))
        {
            if (string.IsNullOrWhiteSpace(line) || line.StartsWith('#'))
                continue;

            int comma = line.LastIndexOf(',');
            if (comma <= 0 || comma >= line.Length - 1)
                continue;

            ReadOnlySpan<char> idSpan = line.AsSpan(comma + 1).Trim();
            if (!uint.TryParse(idSpan, out uint featureId))
                continue;

            string name = line[..comma].Trim();
            if (name.Length > 0)
                map[featureId] = name;
        }
    }

    /// <summary>
    /// Converts raw Windows symbol names (e.g. "Servicing_SearchIconOnTabSwitch_56246293" or
    /// "DesktopSpotlightRightClickContextMenu") into clean, readable titles.
    /// </summary>
    public static string PrettifySymbolName(string rawName, uint featureId)
    {
        string cleaned = rawName.Trim();

        // Strip common internal prefixes
        if (cleaned.StartsWith("Feature_", StringComparison.OrdinalIgnoreCase))
            cleaned = cleaned["Feature_".Length..];
        if (cleaned.StartsWith("Servicing_", StringComparison.OrdinalIgnoreCase))
            cleaned = cleaned["Servicing_".Length..];

        // Strip trailing _<FeatureId> suffix if redundant
        string idSuffix = $"_{featureId}";
        if (cleaned.EndsWith(idSuffix, StringComparison.Ordinal))
            cleaned = cleaned[..^idSuffix.Length];

        // Replace underscores with spaces
        cleaned = cleaned.Replace('_', ' ');

        // Insert spaces in camelCase / PascalCase boundaries (preserving acronyms like "UI", "CFR", "AI", "HDR")
        cleaned = CamelSplitRegex().Replace(cleaned, " ");
        cleaned = MultiSpaceRegex().Replace(cleaned, " ").Trim();

        return string.IsNullOrWhiteSpace(cleaned) ? rawName : cleaned;
    }

    [GeneratedRegex(@"(?<=[a-z0-9])(?=[A-Z])|(?<=[A-Z])(?=[A-Z][a-z])")]
    private static partial Regex CamelSplitRegex();

    [GeneratedRegex(@"\s{2,}")]
    private static partial Regex MultiSpaceRegex();
}
