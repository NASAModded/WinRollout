using WinRollout.Models;

namespace WinRollout.Services;

/// <summary>
/// Curated, build-version-aware catalog of Windows 11 Controlled Feature Rollout (CFR) features.
/// Each entry has tight MinBuild/MaxBuild bounds so older releases (e.g. 23H2) never clutter newer builds (e.g. 26H2).
/// </summary>
public static class KnownFeatureCatalog
{
    public static IReadOnlyList<KnownRolloutDefinition> All { get; } =
    [
        // =====================================================================
        // WINDOWS 11 25H2 / 26H2 (Builds 26200+ / 26300+) — CURRENT ROLLOUTS
        // =====================================================================
        new KnownRolloutDefinition
        {
            Id = "native-winui-search-menu",
            Name = "New Native WinUI Windows Search Menu",
            Description = "Enables the rebuilt, web-free native WinUI taskbar Search menu with faster single-list results and inline quick settings controls.",
            Category = "Start & Taskbar",
            MinBuild = 26200,
            FeatureIds = [58381341, 61161304],
            RequiresReboot = true,
            BuildLabel = "25H2 / 26H2"
        },
        new KnownRolloutDefinition
        {
            Id = "modern-winui-run-dialog",
            Name = "Modern WinUI Run Dialog (Win + R)",
            Description = "Replaces the classic Win32 Run box with the new Fluent WinUI Run dialog featuring modern search suggestions.",
            Category = "Shell & Lock Screen",
            MinBuild = 26200,
            FeatureIds = [57156807, 57259990, 58381341, 58527096],
            RequiresReboot = true,
            BuildLabel = "25H2 / 26H2"
        },
        new KnownRolloutDefinition
        {
            Id = "explorer-indexed-search-this-pc",
            Name = "Faster Indexed Search in File Explorer (This PC)",
            Description = "Uses the Windows Search indexer directly when searching from This PC for near-instant File Explorer search results.",
            Category = "File Explorer",
            MinBuild = 26200,
            FeatureIds = [61188158],
            RequiresExplorerRestart = true,
            BuildLabel = "25H2 / 26H2"
        },
        new KnownRolloutDefinition
        {
            Id = "taskbar-positioning-settings",
            Name = "Taskbar Positioning Options (Top, Left, Right, Bottom)",
            Description = "Unlocks native taskbar placement controls in Settings so you can dock the taskbar to any edge of the screen.",
            Category = "Start & Taskbar",
            MinBuild = 26300,
            FeatureIds = [59213768],
            RequiresExplorerRestart = true,
            BuildLabel = "26H2"
        },
        new KnownRolloutDefinition
        {
            Id = "taskbar-smaller-buttons",
            Name = "Smaller Taskbar Buttons Setting",
            Description = "Adds the compact/smaller taskbar button sizing option under Taskbar behaviors in Settings.",
            Category = "Start & Taskbar",
            MinBuild = 26300,
            FeatureIds = [61090762],
            RequiresExplorerRestart = true,
            BuildLabel = "26H2"
        },
        new KnownRolloutDefinition
        {
            Id = "taskbar-thumbnail-animation",
            Name = "New Taskbar Thumbnail Preview Animation",
            Description = "Enables the refreshed smooth hover thumbnail preview animation on the Windows 11 taskbar.",
            Category = "Start & Taskbar",
            MinBuild = 26300,
            FeatureIds = [60511437],
            RequiresExplorerRestart = true,
            BuildLabel = "26H2"
        },
        new KnownRolloutDefinition
        {
            Id = "start-menu-resizing-customization",
            Name = "Start Menu Resizing & Customization Settings",
            Description = "Enables additional Start menu layout sizing and customization options introduced in 26H2.",
            Category = "Start & Taskbar",
            MinBuild = 26300,
            FeatureIds = [61754985, 61225604, 61596616, 61596617, 61596618, 61596619],
            RequiresExplorerRestart = true,
            BuildLabel = "26H2"
        },
        new KnownRolloutDefinition
        {
            Id = "new-quick-settings-flyout",
            Name = "Redesigned Quick Settings Flyout",
            Description = "Enables the updated 26H2 Quick Settings control center flyout on the taskbar.",
            Category = "Start & Taskbar",
            MinBuild = 26300,
            FeatureIds = [59956305],
            RequiresExplorerRestart = true,
            BuildLabel = "26H2"
        },
        new KnownRolloutDefinition
        {
            Id = "quick-settings-dark-mode-toggle",
            Name = "Quick Settings Dark Mode Toggle",
            Description = "Adds a one-click Light/Dark mode toggle tile directly inside the Quick Settings flyout.",
            Category = "Start & Taskbar",
            MinBuild = 26300,
            FeatureIds = [59149945],
            RequiresExplorerRestart = true,
            BuildLabel = "26H2"
        },
        new KnownRolloutDefinition
        {
            Id = "explorer-new-context-menu-26h2",
            Name = "Refreshed File Explorer Context Menu (26H2)",
            Description = "Enables the streamlined 26H2 File Explorer right-click context menu improvements.",
            Category = "File Explorer",
            MinBuild = 26300,
            FeatureIds = [60813048],
            RequiresExplorerRestart = true,
            BuildLabel = "26H2"
        },
        new KnownRolloutDefinition
        {
            Id = "explorer-middle-click-support",
            Name = "File Explorer Middle-Click Tab Support",
            Description = "Improves middle-click actions for opening folders and items in new tabs across File Explorer.",
            Category = "File Explorer",
            MinBuild = 26300,
            FeatureIds = [61465695, 61465915],
            RequiresExplorerRestart = true,
            BuildLabel = "26H2"
        },
        new KnownRolloutDefinition
        {
            Id = "explorer-dark-mode-folder-options",
            Name = "Dark Mode Folder Options & Dialog White-Flash Fix",
            Description = "Applies dark mode to Folder Options and fixes white flashes when opening dark-mode Open/Save dialogs.",
            Category = "File Explorer",
            MinBuild = 26300,
            FeatureIds = [59203365, 61372722],
            RequiresExplorerRestart = true,
            BuildLabel = "26H2"
        },
        new KnownRolloutDefinition
        {
            Id = "taskmgr-dark-mode-run-dialog",
            Name = "Dark Mode Task Manager 'Create New Task' Dialog",
            Description = "Applies native Windows 11 dark theme styling to Task Manager's Create new task dialog.",
            Category = "Shell & Lock Screen",
            MinBuild = 26300,
            FeatureIds = [62261462],
            BuildLabel = "26H2"
        },
        new KnownRolloutDefinition
        {
            Id = "low-latency-profile-files-apps",
            Name = "Low Latency Profile for Files & App Launches",
            Description = "Enables Windows 11 26H2 low-latency scheduling profiles for faster file operations and application startup.",
            Category = "Settings & System",
            MinBuild = 26300,
            FeatureIds = [62816659, 60716524, 61391826],
            RequiresReboot = true,
            BuildLabel = "26H2"
        },
        new KnownRolloutDefinition
        {
            Id = "search-web-results-toggle-settings",
            Name = "Web Results Toggle in Windows Search Settings",
            Description = "Adds native Settings controls to turn web results in Windows Search on or off cleanly.",
            Category = "Settings & System",
            MinBuild = 26300,
            FeatureIds = [61267302, 61344081, 61482515, 61532758, 61760679],
            RequiresReboot = true,
            BuildLabel = "26H2"
        },
        new KnownRolloutDefinition
        {
            Id = "modern-boot-signin-animation",
            Name = "Modern Boot-Style Sign-In & Restart Animation",
            Description = "Uses the refreshed modern animation on sign-in, shutdown, and restart screens.",
            Category = "Shell & Lock Screen",
            MinBuild = 26300,
            FeatureIds = [59728252],
            RequiresReboot = true,
            BuildLabel = "26H2"
        },
        new KnownRolloutDefinition
        {
            Id = "new-autoplay-dialog",
            Name = "Modern AutoPlay Dialog",
            Description = "Replaces the legacy removable-media AutoPlay prompt with a modern Fluent dialog.",
            Category = "Shell & Lock Screen",
            MinBuild = 26300,
            FeatureIds = [62141177],
            RequiresExplorerRestart = true,
            BuildLabel = "26H2"
        },
        new KnownRolloutDefinition
        {
            Id = "new-temp-files-settings-page",
            Name = "Redesigned Temporary Files Settings Page",
            Description = "Enables the refreshed Storage > Temporary files cleanup experience in Settings.",
            Category = "Settings & System",
            MinBuild = 26300,
            FeatureIds = [61456288],
            BuildLabel = "26H2"
        },
        new KnownRolloutDefinition
        {
            Id = "windows-update-available-section",
            Name = "Available Updates Section & Longer Pause Controls",
            Description = "Adds the dedicated Available Updates section and extended update pause calendar in Windows Update settings.",
            Category = "Settings & System",
            MinBuild = 26300,
            FeatureIds = [60897831, 61410885],
            BuildLabel = "26H2"
        },
        new KnownRolloutDefinition
        {
            Id = "accessibility-pointer-indicator",
            Name = "Pointer Indicator & Screen Tint Accessibility Settings",
            Description = "Adds the new crosshair Pointer Indicator and Screen Tint options under Accessibility settings.",
            Category = "Settings & System",
            MinBuild = 26200,
            FeatureIds = [27829265, 60662124],
            BuildLabel = "25H2 / 26H2"
        },
        new KnownRolloutDefinition
        {
            Id = "wsl-settings-integration",
            Name = "WSL Option in Windows Settings",
            Description = "Exposes Windows Subsystem for Linux management directly inside the Windows Settings app.",
            Category = "Settings & System",
            MinBuild = 26300,
            FeatureIds = [58182453],
            BuildLabel = "26H2"
        },
        new KnownRolloutDefinition
        {
            Id = "26h2-feature-bundle",
            Name = "Windows 11 26H2 Feature Bundle (Oct–Dec 2026)",
            Description = "Main feature bundle flags that gate multiple 26H2 gradual rollout experiences across Search, Shell, and Settings.",
            Category = "Rollout Core",
            MinBuild = 26200,
            FeatureIds = [61161304, 61161283],
            RequiresReboot = true,
            BuildLabel = "25H2 / 26H2"
        },

        // =====================================================================
        // WINDOWS 11 24H2 (Build 26100 only — already GA in 25H2 / 26H2)
        // =====================================================================
        new KnownRolloutDefinition
        {
            Id = "start-all-apps-categories-24h2",
            Name = "Redesigned Start Menu (Category & Grid View)",
            Description = "Enables the scrollable single-page Start menu with automatic app categories and grid layout.",
            Category = "Start & Taskbar",
            MinBuild = 26100,
            MaxBuild = 26199,
            FeatureIds = [47205210, 48433719],
            RequiresExplorerRestart = true,
            BuildLabel = "24H2"
        },
        new KnownRolloutDefinition
        {
            Id = "taskbar-battery-percentage-24h2",
            Name = "Taskbar Battery Percentage & Colored Icons",
            Description = "Shows modern colored battery status indicators and optional percentage directly on the taskbar.",
            Category = "Start & Taskbar",
            MinBuild = 26100,
            MaxBuild = 26199,
            FeatureIds = [48822452, 48433719],
            RequiresExplorerRestart = true,
            BuildLabel = "24H2"
        },
        new KnownRolloutDefinition
        {
            Id = "explorer-drag-tray-24h2",
            Name = "Drag Tray Quick Share Overlay",
            Description = "Shows a floating share tray at the top of the screen when dragging a local file from File Explorer.",
            Category = "File Explorer",
            MinBuild = 26100,
            MaxBuild = 26199,
            FeatureIds = [45624564, 53397005],
            RequiresExplorerRestart = true,
            BuildLabel = "24H2"
        },
        new KnownRolloutDefinition
        {
            Id = "settings-system-about-cards-24h2",
            Name = "Settings > System > About Top Hardware Cards",
            Description = "Displays quick-glance cards for GPU, RAM, storage, and processor at the top of System > About.",
            Category = "Settings & System",
            MinBuild = 26100,
            MaxBuild = 26199,
            FeatureIds = [54237951, 54237969],
            BuildLabel = "24H2"
        },
        new KnownRolloutDefinition
        {
            Id = "quick-machine-recovery-24h2",
            Name = "Quick Machine Recovery (WinRE Auto-Remediation)",
            Description = "Exposes Quick Machine Recovery settings under System > Recovery for automated boot issue fixes.",
            Category = "Settings & System",
            MinBuild = 26100,
            MaxBuild = 26199,
            FeatureIds = [55532018, 48433719],
            RequiresReboot = true,
            BuildLabel = "24H2"
        },

        // =====================================================================
        // WINDOWS 11 22H2 / 23H2 (Builds 22621–22631 only — hidden on 24H2+)
        // =====================================================================
        new KnownRolloutDefinition
        {
            Id = "settings-home-cards-23h2",
            Name = "Settings Home Page Interactive Cards",
            Description = "Enables the dynamic Windows 11 Settings Home page with device specs, cloud storage, and quick actions.",
            Category = "Settings & System",
            MinBuild = 22621,
            MaxBuild = 25999,
            FeatureIds = [42058345, 44574508],
            BuildLabel = "22H2 / 23H2"
        },
        new KnownRolloutDefinition
        {
            Id = "start-phone-link-companion-23h2",
            Name = "Start Menu Phone Link Companion Sidebar",
            Description = "Displays your linked Android or iPhone battery, messages, calls, and photos alongside Start.",
            Category = "Start & Taskbar",
            MinBuild = 22621,
            MaxBuild = 25999,
            FeatureIds = [48697323, 48433719],
            RequiresExplorerRestart = true,
            BuildLabel = "23H2"
        },
        new KnownRolloutDefinition
        {
            Id = "snap-layouts-suggestions-23h2",
            Name = "Smart Snap Layout Suggestions",
            Description = "Shows intelligent multi-app window pairing suggestions when hovering over a window's maximize button.",
            Category = "Shell & Lock Screen",
            MinBuild = 22621,
            MaxBuild = 25999,
            FeatureIds = [44960506, 46984166],
            RequiresExplorerRestart = true,
            BuildLabel = "23H2"
        }
    ];

    public static IReadOnlyList<KnownRolloutDefinition> ForBuild(int buildNumber) =>
        All.Where(f => buildNumber >= f.MinBuild && buildNumber <= f.MaxBuild).ToList();

    public static Dictionary<uint, KnownRolloutDefinition> BuildFeatureIdLookup()
    {
        var map = new Dictionary<uint, KnownRolloutDefinition>();
        foreach (var def in All)
        {
            foreach (var id in def.FeatureIds)
            {
                map.TryAdd(id, def);
            }
        }
        return map;
    }
}
