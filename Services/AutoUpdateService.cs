using System.Diagnostics;
using System.Net.Http.Headers;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace WinRollout.Services;

public sealed record UpdateCheckResult(
    bool Succeeded,
    bool UpdateAvailable,
    Version CurrentVersion,
    Version? LatestVersion,
    string? TagName,
    string? ReleaseName,
    string? ReleaseNotes,
    string? ReleaseUrl,
    string? AssetName,
    string? DownloadUrl,
    long AssetSizeBytes,
    string Message);

/// <summary>
/// Checks GitHub Releases for NASAModded/WinRollout, downloads the latest Windows installer,
/// and launches a seamless self-update that closes and relaunches WinRollout automatically.
/// </summary>
public static class AutoUpdateService
{
    public const string RepoOwner = "NASAModded";
    public const string RepoName = "WinRollout";
    public const string RepoUrl = $"https://github.com/{RepoOwner}/{RepoName}";
    private const string LatestReleaseApiUrl = $"https://api.github.com/repos/{RepoOwner}/{RepoName}/releases/latest";

    private static readonly HttpClient Http = CreateHttpClient();

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("WinRollout", CurrentVersionText));
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        return client;
    }

    public static Version CurrentVersion
    {
        get
        {
            var v = Assembly.GetExecutingAssembly().GetName().Version;
            return v is null ? new Version(1, 0, 0) : new Version(v.Major, v.Minor, Math.Max(0, v.Build));
        }
    }

    public static string CurrentVersionText => $"{CurrentVersion.Major}.{CurrentVersion.Minor}.{CurrentVersion.Build}";

    public static string UpdatesDirectory =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "WinRollout",
            "Updates");

    public static async Task<UpdateCheckResult> CheckForUpdatesAsync(CancellationToken ct = default)
    {
        var current = CurrentVersion;

        try
        {
            using var response = await Http.GetAsync(LatestReleaseApiUrl, ct);

            if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
            {
                return new UpdateCheckResult(
                    Succeeded: true,
                    UpdateAvailable: false,
                    CurrentVersion: current,
                    LatestVersion: current,
                    TagName: $"v{CurrentVersionText}",
                    ReleaseName: null,
                    ReleaseNotes: null,
                    ReleaseUrl: $"{RepoUrl}/releases",
                    AssetName: null,
                    DownloadUrl: null,
                    AssetSizeBytes: 0,
                    Message: $"You are running v{CurrentVersionText}. No GitHub release has been published yet.");
            }

            response.EnsureSuccessStatusCode();
            await using var stream = await response.Content.ReadAsStreamAsync(ct);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
            var root = doc.RootElement;

            string tagName = root.TryGetProperty("tag_name", out var tagEl) ? tagEl.GetString() ?? "" : "";
            string releaseName = root.TryGetProperty("name", out var nameEl) ? nameEl.GetString() ?? tagName : tagName;
            string releaseNotes = root.TryGetProperty("body", out var bodyEl) ? bodyEl.GetString() ?? "" : "";
            string releaseUrl = root.TryGetProperty("html_url", out var urlEl) ? urlEl.GetString() ?? $"{RepoUrl}/releases" : $"{RepoUrl}/releases";

            if (!TryParseTagVersion(tagName, out var latest))
            {
                return new UpdateCheckResult(
                    false, false, current, null, tagName, releaseName, releaseNotes, releaseUrl,
                    null, null, 0, $"Could not parse release version '{tagName}'.");
            }

            string? assetName = null;
            string? downloadUrl = null;
            long assetSize = 0;

            if (root.TryGetProperty("assets", out var assetsEl) && assetsEl.ValueKind == JsonValueKind.Array)
            {
                string preferredArch = RuntimeInformation.ProcessArchitecture == Architecture.Arm64 ? "arm64" : "x64";

                JsonElement? bestExe = null;
                JsonElement? fallbackExe = null;

                foreach (var asset in assetsEl.EnumerateArray())
                {
                    string name = asset.TryGetProperty("name", out var an) ? an.GetString() ?? "" : "";
                    if (!name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                        continue;

                    if (name.Contains("setup", StringComparison.OrdinalIgnoreCase) &&
                        name.Contains(preferredArch, StringComparison.OrdinalIgnoreCase))
                    {
                        bestExe = asset;
                        break;
                    }

                    if (fallbackExe is null && name.Contains("setup", StringComparison.OrdinalIgnoreCase))
                        fallbackExe = asset;
                    else fallbackExe ??= asset;
                }

                var chosen = bestExe ?? fallbackExe;
                if (chosen is JsonElement c)
                {
                    assetName = c.TryGetProperty("name", out var an) ? an.GetString() : null;
                    downloadUrl = c.TryGetProperty("browser_download_url", out var dl) ? dl.GetString() : null;
                    assetSize = c.TryGetProperty("size", out var sz) && sz.TryGetInt64(out var s) ? s : 0;
                }
            }

            bool available = latest > current;
            string msg = available
                ? $"WinRollout v{latest.Major}.{latest.Minor}.{latest.Build} is available (you have v{CurrentVersionText})."
                : $"WinRollout is up to date (v{CurrentVersionText}).";

            return new UpdateCheckResult(
                Succeeded: true,
                UpdateAvailable: available,
                CurrentVersion: current,
                LatestVersion: latest,
                TagName: tagName,
                ReleaseName: releaseName,
                ReleaseNotes: releaseNotes,
                ReleaseUrl: releaseUrl,
                AssetName: assetName,
                DownloadUrl: downloadUrl,
                AssetSizeBytes: assetSize,
                Message: msg);
        }
        catch (Exception ex)
        {
            return new UpdateCheckResult(
                Succeeded: false,
                UpdateAvailable: false,
                CurrentVersion: current,
                LatestVersion: null,
                TagName: null,
                ReleaseName: null,
                ReleaseNotes: null,
                ReleaseUrl: $"{RepoUrl}/releases",
                AssetName: null,
                DownloadUrl: null,
                AssetSizeBytes: 0,
                Message: $"Update check failed: {ex.Message}");
        }
    }

    public static async Task<string> DownloadInstallerAsync(
        UpdateCheckResult update,
        IProgress<double>? progress = null,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(update.DownloadUrl) || string.IsNullOrWhiteSpace(update.AssetName))
            throw new InvalidOperationException("This GitHub release does not contain a Windows installer (.exe) asset.");

        Directory.CreateDirectory(UpdatesDirectory);

        // Clean older cached installers
        foreach (var old in Directory.EnumerateFiles(UpdatesDirectory, "*.exe"))
        {
            try { File.Delete(old); } catch { }
        }

        string destPath = Path.Combine(UpdatesDirectory, update.AssetName);

        using var downloadClient = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        downloadClient.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("WinRollout", CurrentVersionText));

        using var response = await downloadClient.GetAsync(update.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, ct);
        response.EnsureSuccessStatusCode();

        long totalBytes = response.Content.Headers.ContentLength ?? update.AssetSizeBytes;
        await using var input = await response.Content.ReadAsStreamAsync(ct);
        await using var output = new FileStream(destPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true);

        byte[] buffer = new byte[81920];
        long downloaded = 0;
        int read;
        while ((read = await input.ReadAsync(buffer, ct)) > 0)
        {
            await output.WriteAsync(buffer.AsMemory(0, read), ct);
            downloaded += read;
            if (totalBytes > 0)
                progress?.Report(Math.Clamp((double)downloaded / totalBytes * 100.0, 0.0, 100.0));
        }

        progress?.Report(100.0);
        return destPath;
    }

    public static void LaunchInstallerAndUpdate(string installerPath)
    {
        // Inno Setup silent in-place upgrade flags:
        // /SILENT shows progress bar without wizard clicks, closes running WinRollout, and relaunches it after install.
        Process.Start(new ProcessStartInfo
        {
            FileName = installerPath,
            Arguments = "/SILENT /CLOSEAPPLICATIONS /RESTARTAPPLICATIONS",
            UseShellExecute = true
        });
    }

    private static bool TryParseTagVersion(string tag, out Version version)
    {
        version = new Version(0, 0, 0);
        if (string.IsNullOrWhiteSpace(tag))
            return false;

        string cleaned = tag.Trim().TrimStart('v', 'V');
        int dash = cleaned.IndexOf('-');
        if (dash >= 0)
            cleaned = cleaned[..dash];

        if (!Version.TryParse(cleaned, out var parsed) || parsed is null)
            return false;

        version = new Version(parsed.Major, parsed.Minor, Math.Max(0, parsed.Build));
        return true;
    }
}
