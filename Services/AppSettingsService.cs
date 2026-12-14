using System.Text.Json;

namespace WinRollout.Services;

public sealed class WinRolloutSettings
{
    /// <summary>
    /// When true, WinRollout writes changes at Service (4) priority so Microsoft Windows Update / CFR
    /// can freely override, update, or disable any feature at any time.
    /// When false, WinRollout writes at User (8) priority so normal CFR rollouts do not overwrite user choices.
    /// </summary>
    public bool AllowMicrosoftOverride { get; set; } = true;
}

public static class AppSettingsService
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public static string SettingsPath =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "WinRollout",
            "settings.json");

    public static WinRolloutSettings Load()
    {
        try
        {
            if (!File.Exists(SettingsPath))
                return new WinRolloutSettings();

            string json = File.ReadAllText(SettingsPath);
            return JsonSerializer.Deserialize<WinRolloutSettings>(json, JsonOptions) ?? new WinRolloutSettings();
        }
        catch
        {
            return new WinRolloutSettings();
        }
    }

    public static void Save(WinRolloutSettings settings)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
            File.WriteAllText(SettingsPath, JsonSerializer.Serialize(settings, JsonOptions));
        }
        catch
        {
            // Never crash UI on settings persistence error
        }
    }
}
