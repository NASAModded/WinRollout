using System.Text.Json;
using WinRollout.Models;

namespace WinRollout.Services;

public sealed record SavedBackupSummary(
    string FilePath,
    string FileName,
    DateTime CreatedLocal,
    string BuildString,
    string DisplayVersion,
    int OverrideCount)
{
    public string Title => $"Backup · {CreatedLocal:MMM d, yyyy HH:mm:ss}";
    public string Subtitle => $"Windows 11 {DisplayVersion} (Build {BuildString}) · {OverrideCount:N0} overrides";
}

/// <summary>
/// Manages one-click in-app feature override snapshots stored under %LOCALAPPDATA%\WinRollout\Backups.
/// </summary>
public static class InAppBackupService
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public static string BackupsDirectory =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "WinRollout",
            "Backups");

    public static SavedBackupSummary CreateQuickBackup(RolloutScanReport report)
    {
        Directory.CreateDirectory(BackupsDirectory);

        var nowUtc = DateTime.UtcNow;
        var fileName = $"backup-{report.BuildInfo.FullBuildString}-{nowUtc:yyyyMMdd-HHmmss}.json";
        var fullPath = Path.Combine(BackupsDirectory, fileName);

        string json = RolloutScannerService.ExportBackupJson(report);
        File.WriteAllText(fullPath, json);

        var snapshot = JsonSerializer.Deserialize<FeatureBackupSnapshot>(json, JsonOptions);
        int count = snapshot?.Overrides.Count ?? 0;

        return new SavedBackupSummary(
            fullPath,
            fileName,
            nowUtc.ToLocalTime(),
            report.BuildInfo.FullBuildString,
            report.BuildInfo.DisplayVersion,
            count);
    }

    public static List<SavedBackupSummary> ListBackups()
    {
        var results = new List<SavedBackupSummary>();
        if (!Directory.Exists(BackupsDirectory))
            return results;

        foreach (var file in Directory.EnumerateFiles(BackupsDirectory, "*.json"))
        {
            try
            {
                string json = File.ReadAllText(file);
                var snapshot = JsonSerializer.Deserialize<FeatureBackupSnapshot>(json, JsonOptions);
                if (snapshot is null)
                    continue;

                results.Add(new SavedBackupSummary(
                    file,
                    Path.GetFileName(file),
                    snapshot.CreatedUtc.ToLocalTime(),
                    string.IsNullOrWhiteSpace(snapshot.BuildString) ? "Unknown" : snapshot.BuildString,
                    string.IsNullOrWhiteSpace(snapshot.DisplayVersion) ? "Windows 11" : snapshot.DisplayVersion,
                    snapshot.Overrides.Count));
            }
            catch
            {
                // Skip unreadable/corrupted files
            }
        }

        return results.OrderByDescending(b => b.CreatedLocal).ToList();
    }

    public static bool DeleteBackup(string filePath)
    {
        try
        {
            if (File.Exists(filePath))
                File.Delete(filePath);
            return true;
        }
        catch
        {
            return false;
        }
    }
}
