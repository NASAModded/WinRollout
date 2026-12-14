using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace WinRollout.Models;

public sealed record WindowsBuildInfo(
    string FriendlyOsName,
    string DisplayVersion,
    int BuildNumber,
    int Ubr,
    string BuildLabEx,
    string InsiderChannel,
    string Architecture,
    bool SupportsFeatureManagement)
{
    public string FullBuildString => $"{BuildNumber}.{Ubr}";
    public string SummaryLine => $"{FriendlyOsName} {DisplayVersion} (Build {FullBuildString}) · {InsiderChannel} · {Architecture}";

    public static WindowsBuildInfo Detect()
    {
        string productName = "Windows";
        string displayVersion = string.Empty;
        int buildNumber = Environment.OSVersion.Version.Build;
        int ubr = 0;
        string buildLabEx = string.Empty;

        try
        {
            using var cv = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion", writable: false);
            if (cv is not null)
            {
                productName = cv.GetValue("ProductName") as string ?? productName;
                displayVersion = cv.GetValue("DisplayVersion") as string
                    ?? cv.GetValue("ReleaseId") as string
                    ?? string.Empty;

                if (int.TryParse(cv.GetValue("CurrentBuildNumber") as string ?? cv.GetValue("CurrentBuild") as string, out int parsedBuild))
                    buildNumber = parsedBuild;

                if (cv.GetValue("UBR") is int parsedUbr)
                    ubr = parsedUbr;

                buildLabEx = cv.GetValue("BuildLabEx") as string ?? string.Empty;
            }
        }
        catch
        {
            // Fall back to Environment.OSVersion values
        }

        // Windows 11 still reports "Windows 10 ..." in CurrentVersion\ProductName
        if (buildNumber >= 22000 && productName.StartsWith("Windows 10", StringComparison.OrdinalIgnoreCase))
            productName = "Windows 11" + productName["Windows 10".Length..];

        string channel = DetectInsiderChannel();
        string arch = RuntimeInformation.OSArchitecture.ToString();
        bool supportsFm = buildNumber >= 19041; // Windows 10 2004+ / Windows 11

        return new WindowsBuildInfo(
            productName,
            string.IsNullOrWhiteSpace(displayVersion) ? "Unknown" : displayVersion,
            buildNumber,
            ubr,
            buildLabEx,
            channel,
            arch,
            supportsFm);
    }

    private static string DetectInsiderChannel()
    {
        try
        {
            using var sh = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\WindowsSelfHost\Applicability", writable: false);
            if (sh is null)
                return "Retail (GA)";

            int enablePreview = sh.GetValue("EnablePreviewBuilds") is int ep ? ep : 0;
            if (enablePreview == 0)
                return "Retail (GA)";

            string? branch = sh.GetValue("BranchName") as string;
            string? ring = sh.GetValue("Ring") as string;

            if (!string.IsNullOrWhiteSpace(branch))
            {
                if (branch.Contains("canary", StringComparison.OrdinalIgnoreCase)) return "Insider Canary";
                if (branch.Contains("dev", StringComparison.OrdinalIgnoreCase)) return "Insider Dev";
                if (branch.Contains("beta", StringComparison.OrdinalIgnoreCase)) return "Insider Beta";
                if (branch.Contains("release", StringComparison.OrdinalIgnoreCase)) return "Release Preview";
                return $"Insider ({branch})";
            }

            if (!string.IsNullOrWhiteSpace(ring))
                return $"Insider ({ring})";

            return "Windows Insider";
        }
        catch
        {
            return "Retail (GA)";
        }
    }
}
