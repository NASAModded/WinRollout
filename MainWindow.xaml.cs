using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Graphics;
using Windows.Storage.Pickers;
using WinRollout.Models;
using WinRollout.Native;
using WinRollout.Services;
using WinRT.Interop;

namespace WinRollout;

public sealed partial class MainWindow : Window
{
    private RolloutScanReport? _report;
    private UpdateCheckResult? _pendingUpdate;
    private WinRolloutSettings _settings = new();
    private bool _suppressToggleEvents;
    private string? _lastGraduatedKey;
    private RtlFeatureConfigurationPriority _selectedPriority = RtlFeatureConfigurationPriority.Service;

    public MainWindow()
    {
        InitializeComponent();

        SystemBackdrop = new MicaBackdrop();
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);

        ConfigureWindowSize(1160, 760);
        UpdateElevationBadge();

        _settings = AppSettingsService.Load();
        _suppressToggleEvents = true;
        AllowMicrosoftOverrideToggle.IsOn = _settings.AllowMicrosoftOverride;
        _selectedPriority = _settings.AllowMicrosoftOverride
            ? RtlFeatureConfigurationPriority.Service
            : RtlFeatureConfigurationPriority.User;
        PriorityModeCombo.SelectedIndex = _settings.AllowMicrosoftOverride ? 0 : 1;
        _suppressToggleEvents = false;

        AppVersionStatusText.Text = $"WinRollout v{AutoUpdateService.CurrentVersionText} · GitHub Auto-Update enabled ({AutoUpdateService.RepoOwner}/{AutoUpdateService.RepoName})";

        _ = RefreshScanAsync();
        _ = CheckForUpdatesAsync(silentIfUpToDate: true);
    }

    private void ConfigureWindowSize(int width, int height)
    {
        try
        {
            var hwnd = WindowNative.GetWindowHandle(this);
            var windowId = Win32Interop.GetWindowIdFromWindow(hwnd);
            var appWindow = AppWindow.GetFromWindowId(windowId);
            appWindow.Resize(new SizeInt32(width, height));
        }
        catch
        {
            // Ignore resize failures on restricted displays
        }
    }

    private void UpdateElevationBadge()
    {
        bool isAdmin = WindowsFeatureEngine.IsElevated();
        if (isAdmin)
        {
            ElevationBadgeText.Text = "Administrator";
            ElevationBadge.Background = new SolidColorBrush(ColorHelper.FromArgb(40, 16, 124, 16));
            ElevateTitleBarButton.Visibility = Visibility.Collapsed;
        }
        else
        {
            ElevationBadgeText.Text = "Read-Only (Standard User)";
            ElevationBadge.Background = new SolidColorBrush(ColorHelper.FromArgb(40, 196, 120, 0));
            ElevateTitleBarButton.Visibility = Visibility.Visible;
        }
    }

    private async Task RefreshScanAsync()
    {
        try
        {
            var report = await Task.Run(RolloutScannerService.ScanSystem);
            _report = report;
            BindReportToUi(report);
        }
        catch (Exception ex)
        {
            ShowStatus(InfoBarSeverity.Error, "Scan failed", ex.Message);
        }
    }

    private void BindReportToUi(RolloutScanReport report)
    {
        var b = report.BuildInfo;
        TitleBarBuildText.Text = $"{b.FriendlyOsName} {b.DisplayVersion} ({b.FullBuildString})";
        OverviewOsTitle.Text = $"{b.FriendlyOsName} {b.DisplayVersion}";
        OverviewBuildDetails.Text = $"Build {b.FullBuildString} · {b.InsiderChannel} · {b.Architecture}";
        OverviewChangeStamp.Text = report.ChangeStamp.ToString("N0");
        OverviewBuildLab.Text = string.IsNullOrWhiteSpace(b.BuildLabEx)
            ? "Kernel Feature Management API active"
            : $"BuildLabEx: {b.BuildLabEx}";

        StatCfrTotal.Text = report.CfrTotalCount.ToString("N0");
        StatCfrEnabled.Text = report.CfrEnabledCount.ToString("N0");
        StatCfrHeldBack.Text = report.CfrHeldBackCount.ToString("N0");
        StatKernelTotal.Text = report.TotalRuntimeFeatures.ToString("N0");
        StatUserOverrides.Text = $"{report.MyEnabledFeatures.Count:N0} enabled by you · {report.TotalRegistryOverrides:N0} boot entries";
        DictionaryStatusText.Text = $"Documented feature dictionary: {report.DictionaryTotalCount:N0} known IDs loaded ({report.DocumentedMatchCount:N0} of {report.AllFeatures.Count:N0} features on this PC matched to names).";

        NavMineBadge.Value = report.MyEnabledFeatures.Count;
        NavMineBadge.Visibility = report.MyEnabledFeatures.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        MineSummaryText.Text = $"{report.MyEnabledFeatures.Count:N0} {(report.MyEnabledFeatures.Count == 1 ? "feature" : "features")} enabled by you or overridden at User/Policy/Test priority. Officially rolled-out features graduate back to Windows Default automatically.";
        ResetAllMineButton.IsEnabled = report.MyEnabledFeatures.Count > 0;

        if (report.GraduatedFeatures.Count > 0)
        {
            GraduatedBanner.Visibility = Visibility.Visible;
            GraduatedBannerTitle.Text = report.GraduatedFeatures.Count == 1
                ? "1 feature graduated to Windows Default"
                : $"{report.GraduatedFeatures.Count} features graduated to Windows Default";

            var preview = string.Join(", ", report.GraduatedFeatures.Take(3).Select(g => $"{g.DisplayName} ({g.Reason})"));
            if (report.GraduatedFeatures.Count > 3)
                preview += $" +{report.GraduatedFeatures.Count - 3} more";

            int pendingCleanup = report.RedundantOverridesToClean.Count;
            GraduatedBannerText.Text = pendingCleanup > 0
                ? $"Microsoft has officially rolled out: {preview}. Removed from My Enabled Features. {pendingCleanup} redundant user {(pendingCleanup == 1 ? "override" : "overrides")} can be cleaned up with Admin rights."
                : $"Microsoft has officially rolled out: {preview}. Removed from My Enabled Features and now treated as Windows Default.";

            CleanupGraduatedButton.Visibility = pendingCleanup > 0 ? Visibility.Visible : Visibility.Collapsed;

            string gradKey = string.Join(",", report.GraduatedFeatures.Select(g => g.FeatureId).OrderBy(x => x));
            if (!string.Equals(_lastGraduatedKey, gradKey, StringComparison.Ordinal))
            {
                _lastGraduatedKey = gradKey;
                ShowStatus(
                    InfoBarSeverity.Informational,
                    GraduatedBannerTitle.Text,
                    GraduatedBannerText.Text);
            }
        }
        else
        {
            GraduatedBanner.Visibility = Visibility.Collapsed;
            CleanupGraduatedButton.Visibility = Visibility.Collapsed;
            _lastGraduatedKey = null;
        }

        EnableAllCfrButton.Content = report.CfrHeldBackCount > 0
            ? $"Enable All {report.CfrHeldBackCount} Held-Back CFR Features"
            : "All Detected CFR Features Enabled";
        EnableAllCfrButton.IsEnabled = report.CfrHeldBackCount > 0;

        KnownSubtitleText.Text = $"{report.KnownRollouts.Count} available rollout {(report.KnownRollouts.Count == 1 ? "feature" : "features")} not yet enabled on {b.FriendlyOsName} {b.DisplayVersion} (Build {b.BuildNumber}).";
        CfrSummaryText.Text = $"{report.CfrTotalCount:N0} Priority 4 (Service) CFR flags detected ({report.CfrEnabledCount:N0} enabled, {report.CfrHeldBackCount:N0} held back).";

        _suppressToggleEvents = true;
        ContinuousInnovationToggle.IsOn = report.ContinuousInnovationOptIn == true;
        _suppressToggleEvents = false;

        ApplyMineFilter();
        ApplyKnownFilter();
        ApplyCfrFilter();
        ApplyAllFilter();
        RefreshInAppBackupsList();
    }

    private void OnNavSelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (args.SelectedItemContainer?.Tag is not string tag)
            return;

        OverviewPanel.Visibility = tag == "overview" ? Visibility.Visible : Visibility.Collapsed;
        MinePanel.Visibility = tag == "mine" ? Visibility.Visible : Visibility.Collapsed;
        KnownPanel.Visibility = tag == "known" ? Visibility.Visible : Visibility.Collapsed;
        CfrPanel.Visibility = tag == "cfr" ? Visibility.Visible : Visibility.Collapsed;
        AllPanel.Visibility = tag == "all" ? Visibility.Visible : Visibility.Collapsed;
        BackupPanel.Visibility = tag == "backup" ? Visibility.Visible : Visibility.Collapsed;
    }

    private async void OnAllowMicrosoftOverrideToggled(object sender, RoutedEventArgs e)
    {
        if (_suppressToggleEvents)
            return;

        bool allow = AllowMicrosoftOverrideToggle.IsOn;
        _settings.AllowMicrosoftOverride = allow;
        AppSettingsService.Save(_settings);

        _suppressToggleEvents = true;
        _selectedPriority = allow
            ? RtlFeatureConfigurationPriority.Service
            : RtlFeatureConfigurationPriority.User;
        PriorityModeCombo.SelectedIndex = allow ? 0 : 1;
        _suppressToggleEvents = false;

        if (allow)
        {
            if (_report is not null && _report.RawRegistryOverrides.Any(r =>
                    r.Priority is RtlFeatureConfigurationPriority.User
                               or RtlFeatureConfigurationPriority.UserPolicy
                               or RtlFeatureConfigurationPriority.Test))
            {
                if (!EnsureElevatedOrPrompt())
                    return;

                var reportSnapshot = _report;
                var result = await Task.Run(() => RolloutScannerService.ConvertUserOverridesToServicePriority(reportSnapshot));
                ShowStatus(result.Succeeded ? InfoBarSeverity.Success : InfoBarSeverity.Error,
                    result.Succeeded ? "Microsoft override allowed" : "Could not migrate user overrides",
                    result.Message);
                await RefreshScanAsync();
            }
            else
            {
                ShowStatus(InfoBarSeverity.Success,
                    "Microsoft override allowed",
                    "Features will be written at Service (4) priority so Microsoft Windows Update & CFR can override or disable anything it wants.");
            }
        }
        else
        {
            ShowStatus(InfoBarSeverity.Informational,
                "Sticky User (8) priority enabled",
                "Newly enabled features will use User (8) priority so normal Microsoft CFR updates won't overwrite them (emergency Security/ImageOverride kill-switches still apply).");
        }
    }

    private void OnPriorityModeChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressToggleEvents)
            return;

        if (PriorityModeCombo?.SelectedItem is ComboBoxItem item &&
            item.Tag is string tag &&
            uint.TryParse(tag, out uint prio))
        {
            _selectedPriority = (RtlFeatureConfigurationPriority)prio;
            bool allow = _selectedPriority == RtlFeatureConfigurationPriority.Service;
            _settings.AllowMicrosoftOverride = allow;
            AppSettingsService.Save(_settings);

            if (AllowMicrosoftOverrideToggle is not null)
            {
                _suppressToggleEvents = true;
                AllowMicrosoftOverrideToggle.IsOn = allow;
                _suppressToggleEvents = false;
            }
        }
    }

    private async void OnRefreshClicked(object sender, RoutedEventArgs e)
    {
        await RefreshScanAsync();
        ShowStatus(InfoBarSeverity.Informational, "System rescanned", "Live kernel Runtime and Boot feature stores refreshed.");
    }

    private void OnElevateClicked(object sender, RoutedEventArgs e)
    {
        if (WindowsFeatureEngine.RelaunchElevated())
        {
            Application.Current.Exit();
        }
        else
        {
            ShowStatus(InfoBarSeverity.Warning, "Elevation cancelled", "Administrator permission is required to write feature configurations.");
        }
    }

    private void OnRestartExplorerClicked(object sender, RoutedEventArgs e)
    {
        bool ok = WindowsFeatureEngine.RestartExplorer();
        ShowStatus(
            ok ? InfoBarSeverity.Success : InfoBarSeverity.Error,
            ok ? "Explorer restarted" : "Could not restart Explorer",
            ok ? "Taskbar, Start menu, and File Explorer reloaded with active feature states." : "Try restarting Windows Explorer manually from Task Manager.");
    }

    private void OnJumpToHeldBackClicked(object sender, RoutedEventArgs e)
    {
        CfrStateFilterCombo.SelectedIndex = 0; // Held Back (Ready to Enable)
        NavView.SelectedItem = NavCfr;
        ApplyCfrFilter();
    }

    private void OnJumpToKnownClicked(object sender, RoutedEventArgs e)
    {
        NavView.SelectedItem = NavKnown;
    }

    private async void OnUpdateDictionaryClicked(object sender, RoutedEventArgs e)
    {
        UpdateDictionaryButton.IsEnabled = false;
        UpdateDictionaryButton.Content = "Updating...";
        try
        {
            var (ok, _, message) = await FeatureDictionaryService.RefreshFromOnlineAsync();
            ShowStatus(ok ? InfoBarSeverity.Success : InfoBarSeverity.Warning,
                ok ? "Feature dictionary updated" : "Dictionary update failed",
                message);
            if (ok)
                await RefreshScanAsync();
        }
        finally
        {
            UpdateDictionaryButton.IsEnabled = true;
            UpdateDictionaryButton.Content = "Update Online Names";
        }
    }

    // --- My Enabled Features ---
    private void OnMineFilterChanged(object sender, object e) => ApplyMineFilter();

    private void ApplyMineFilter()
    {
        if (_report is null || MineListView is null)
            return;

        string query = MineSearchBox?.Text?.Trim() ?? string.Empty;
        int filterIdx = MineFilterCombo?.SelectedIndex ?? 0;

        IEnumerable<LiveFeatureItem> items = _report.MyEnabledFeatures;
        items = filterIdx switch
        {
            1 => items.Where(x => x.IsEnabled),
            2 => items.Where(x => x.EffectiveState == RtlFeatureEnabledState.Disabled),
            _ => items
        };

        if (!string.IsNullOrWhiteSpace(query))
        {
            items = items.Where(x =>
                x.FeatureId.ToString().Contains(query, StringComparison.OrdinalIgnoreCase) ||
                (x.KnownName?.Contains(query, StringComparison.OrdinalIgnoreCase) ?? false) ||
                (x.DocumentedSymbolName?.Contains(query, StringComparison.OrdinalIgnoreCase) ?? false) ||
                (x.UserOriginLabel?.Contains(query, StringComparison.OrdinalIgnoreCase) ?? false));
        }

        var list = items.ToList();
        MineListView.ItemsSource = list;
        MineEmptyState.Visibility = _report.MyEnabledFeatures.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        MineListView.Visibility = _report.MyEnabledFeatures.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    private async void OnCleanupGraduatedClicked(object sender, RoutedEventArgs e)
    {
        if (_report is null || _report.RedundantOverridesToClean.Count == 0)
            return;

        if (!EnsureElevatedOrPrompt())
            return;

        var reportSnapshot = _report;
        var result = await Task.Run(() => RolloutScannerService.CleanupRedundantGraduatedOverrides(reportSnapshot));
        ShowStatus(result.Succeeded ? InfoBarSeverity.Success : InfoBarSeverity.Error,
            result.Succeeded ? "Redundant overrides cleaned" : "Cleanup failed",
            result.Message);

        await RefreshScanAsync();
    }

    private async void OnMineResetClicked(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: LiveFeatureItem item })
            return;

        if (!EnsureElevatedOrPrompt())
            return;

        var prio = item.TrackedPriority ?? _selectedPriority;
        var result = await Task.Run(() => WindowsFeatureEngine.ResetSingleFeature(item.FeatureId, prio));
        if (result.Succeeded)
            UserEnabledFeatureStore.RemoveFeatures([item.FeatureId]);

        ShowStatus(result.Succeeded ? InfoBarSeverity.Success : InfoBarSeverity.Error,
            result.Succeeded ? $"Reset {item.DisplayTitle}" : $"Failed to reset Feature {item.FeatureId}",
            result.Message);

        await RefreshScanAsync();
    }

    private async void OnResetAllMineClicked(object sender, RoutedEventArgs e)
    {
        if (_report is null || _report.MyEnabledFeatures.Count == 0)
            return;

        if (!EnsureElevatedOrPrompt())
            return;

        var dialog = new ContentDialog
        {
            Title = $"Reset all {_report.MyEnabledFeatures.Count} self-enabled features?",
            Content = "This will revert every feature listed in 'My Enabled Features' back to Windows' default state in both Runtime and Boot stores.",
            PrimaryButtonText = "Reset All",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = Content.XamlRoot
        };

        if (await dialog.ShowAsync() != ContentDialogResult.Primary)
            return;

        var snapshot = _report;
        var result = await Task.Run(() => RolloutScannerService.ResetAllMyEnabledFeatures(snapshot));
        ShowStatus(result.Succeeded ? InfoBarSeverity.Success : InfoBarSeverity.Error,
            result.Succeeded ? "Reset complete" : "Reset failed",
            result.Message);

        await RefreshScanAsync();
    }

    private async void OnContinuousInnovationToggled(object sender, RoutedEventArgs e)
    {
        if (_suppressToggleEvents)
            return;

        bool desired = ContinuousInnovationToggle.IsOn;
        if (!EnsureElevatedOrPrompt())
        {
            _suppressToggleEvents = true;
            ContinuousInnovationToggle.IsOn = !desired;
            _suppressToggleEvents = false;
            return;
        }

        var (ok, message) = await Task.Run(() => WindowsFeatureEngine.SetContinuousInnovationOptIn(desired));
        if (!ok)
        {
            _suppressToggleEvents = true;
            ContinuousInnovationToggle.IsOn = !desired;
            _suppressToggleEvents = false;
        }

        ShowStatus(ok ? InfoBarSeverity.Success : InfoBarSeverity.Error, ok ? "Windows Update updated" : "Update failed", message);
    }

    private async void OnEnableAllHeldBackClicked(object sender, RoutedEventArgs e)
    {
        if (_report is null)
            return;

        if (!EnsureElevatedOrPrompt())
            return;

        int heldBackCount = _report.CfrHeldBackCount;
        if (heldBackCount == 0)
        {
            ShowStatus(InfoBarSeverity.Informational, "Already up to date", "No held-back CFR features were detected on this build.");
            return;
        }

        var dialog = new ContentDialog
        {
            Title = $"Enable {heldBackCount} Held-Back CFR Features?",
            Content = $"This will enable all {heldBackCount} Controlled Feature Rollout entries currently held back by Windows on Build {_report.BuildInfo.FullBuildString}, writing to both live Runtime and persistent Boot stores at Priority {_selectedPriority} ({(uint)_selectedPriority}).\n\nTip: You can export a backup first from the Backup & Restore tab.",
            PrimaryButtonText = "Enable All Now",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = Content.XamlRoot
        };

        if (await dialog.ShowAsync() != ContentDialogResult.Primary)
            return;

        var reportSnapshot = _report;
        var prio = _selectedPriority;
        var result = await Task.Run(() => RolloutScannerService.EnableAllHeldBackCfr(reportSnapshot, prio));
        ShowStatus(result.Succeeded ? InfoBarSeverity.Success : InfoBarSeverity.Error,
            result.Succeeded ? "Gradual rollouts unlocked" : "Apply failed",
            result.Message);

        await RefreshScanAsync();
    }

    // --- Known Rollouts Actions ---
    private void OnKnownFilterChanged(object sender, object e) => ApplyKnownFilter();

    private void ApplyKnownFilter()
    {
        if (_report is null || KnownListView is null)
            return;

        string query = KnownSearchBox?.Text?.Trim() ?? string.Empty;
        string? category = (KnownCategoryCombo?.SelectedItem as ComboBoxItem)?.Content as string;

        IEnumerable<KnownRolloutViewModel> items = _report.KnownRollouts.Where(x => !x.IsEnabled);

        if (!string.IsNullOrWhiteSpace(category) && category != "All Categories")
            items = items.Where(x => string.Equals(x.Category, category, StringComparison.OrdinalIgnoreCase));

        if (!string.IsNullOrWhiteSpace(query))
        {
            items = items.Where(x =>
                x.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                x.Description.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                x.FeatureIdsText.Contains(query, StringComparison.OrdinalIgnoreCase));
        }

        KnownListView.ItemsSource = items.ToList();
        KnownEmptyState.Visibility = _report.KnownRollouts.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        KnownListView.Visibility = _report.KnownRollouts.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    private async void OnKnownEnableClicked(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: KnownRolloutViewModel vm })
            await ApplyKnownRolloutAsync(vm, RtlFeatureEnabledState.Enabled, reset: false);
    }

    private async void OnKnownDisableClicked(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: KnownRolloutViewModel vm })
            await ApplyKnownRolloutAsync(vm, RtlFeatureEnabledState.Disabled, reset: false);
    }

    private async void OnKnownResetClicked(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: KnownRolloutViewModel vm })
            await ApplyKnownRolloutAsync(vm, RtlFeatureEnabledState.Default, reset: true);
    }

    private async Task ApplyKnownRolloutAsync(KnownRolloutViewModel vm, RtlFeatureEnabledState state, bool reset)
    {
        if (!EnsureElevatedOrPrompt())
            return;

        var prio = _selectedPriority;
        uint[] targetIds = !reset && state == RtlFeatureEnabledState.Enabled && vm.ActionableFeatureIds.Length > 0
            ? vm.ActionableFeatureIds
            : vm.PresentFeatureIds.Length > 0
                ? vm.PresentFeatureIds
                : vm.Definition.FeatureIds;

        var updates = targetIds.Select(id => new RtlFeatureConfigurationUpdate
        {
            FeatureId = id,
            Priority = prio,
            EnabledState = state,
            EnabledStateOptions = RtlFeatureEnabledStateOptions.WexpConfig,
            Variant = vm.Definition.Variant,
            VariantPayloadKind = RtlFeatureVariantPayloadKind.None,
            VariantPayload = 0,
            Operation = reset
                ? RtlFeatureConfigurationOperation.ResetState
                : vm.Definition.Variant > 0
                    ? RtlFeatureConfigurationOperation.FeatureState | RtlFeatureConfigurationOperation.VariantState
                    : RtlFeatureConfigurationOperation.FeatureState
        }).ToList();

        var result = await Task.Run(() => WindowsFeatureEngine.ApplyUpdates(updates, applyRuntime: true, persistBoot: true));
        if (result.Succeeded)
            UserEnabledFeatureStore.RecordUpdates(updates, "Build Rollouts", _report?.CfrRegistryLookup, _report?.BuildInfo.FullBuildString);

        string hint = result.Succeeded ? $" ({vm.ApplyHint})" : string.Empty;

        ShowStatus(result.Succeeded ? InfoBarSeverity.Success : InfoBarSeverity.Error,
            result.Succeeded ? vm.Name : $"Failed to update {vm.Name}",
            result.Message + hint);

        await RefreshScanAsync();
    }

    // --- Live CFR & Kernel Feature Actions ---
    private void OnCfrFilterChanged(object sender, object e) => ApplyCfrFilter();

    private void ApplyCfrFilter()
    {
        if (_report is null || CfrListView is null)
            return;

        string query = CfrSearchBox?.Text?.Trim() ?? string.Empty;
        int filterIdx = CfrStateFilterCombo?.SelectedIndex ?? 0;

        IEnumerable<LiveFeatureItem> items = _report.CfrFeatures;

        items = filterIdx switch
        {
            0 => items.Where(x => x.IsHeldBackCfr),
            2 => items.Where(x => x.IsEnabled),
            3 => items.Where(x => x.HasDocumentedName),
            _ => items
        };

        if (!string.IsNullOrWhiteSpace(query))
        {
            items = items.Where(x =>
                x.FeatureId.ToString().Contains(query, StringComparison.OrdinalIgnoreCase) ||
                (x.FlightId?.Contains(query, StringComparison.OrdinalIgnoreCase) ?? false) ||
                (x.KnownName?.Contains(query, StringComparison.OrdinalIgnoreCase) ?? false) ||
                (x.DocumentedSymbolName?.Contains(query, StringComparison.OrdinalIgnoreCase) ?? false));
        }

        CfrListView.ItemsSource = items.ToList();
    }

    private void OnAllFilterChanged(object sender, object e) => ApplyAllFilter();

    private void ApplyAllFilter()
    {
        if (_report is null || AllListView is null)
            return;

        string query = AllSearchBox?.Text?.Trim() ?? string.Empty;
        int filterIdx = AllFilterCombo?.SelectedIndex ?? 0;

        IEnumerable<LiveFeatureItem> items = _report.AllFeatures;

        items = filterIdx switch
        {
            0 => items.Where(x => !x.IsEnabled),
            2 => items.Where(x => x.IsEnabled),
            3 => items.Where(x => x.HasUserOverride),
            _ => items
        };

        if (!string.IsNullOrWhiteSpace(query))
        {
            items = items.Where(x =>
                x.FeatureId.ToString().Contains(query, StringComparison.OrdinalIgnoreCase) ||
                (x.FlightId?.Contains(query, StringComparison.OrdinalIgnoreCase) ?? false) ||
                (x.KnownName?.Contains(query, StringComparison.OrdinalIgnoreCase) ?? false) ||
                (x.DocumentedSymbolName?.Contains(query, StringComparison.OrdinalIgnoreCase) ?? false));
        }

        var list = items.ToList();
        AllCountText.Text = $"{list.Count:N0} features";
        AllListView.ItemsSource = list;
    }

    private async void OnLiveEnableClicked(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: LiveFeatureItem item })
            await ApplySingleLiveItemAsync(item, RtlFeatureEnabledState.Enabled, reset: false);
    }

    private async void OnLiveDisableClicked(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: LiveFeatureItem item })
            await ApplySingleLiveItemAsync(item, RtlFeatureEnabledState.Disabled, reset: false);
    }

    private async void OnLiveResetClicked(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: LiveFeatureItem item })
            await ApplySingleLiveItemAsync(item, RtlFeatureEnabledState.Default, reset: true);
    }

    private async Task ApplySingleLiveItemAsync(LiveFeatureItem item, RtlFeatureEnabledState state, bool reset)
    {
        if (!EnsureElevatedOrPrompt())
            return;

        var prio = _selectedPriority;
        var update = new RtlFeatureConfigurationUpdate
        {
            FeatureId = item.FeatureId,
            Priority = prio,
            EnabledState = state,
            EnabledStateOptions = RtlFeatureEnabledStateOptions.WexpConfig,
            Variant = item.Variant,
            VariantPayloadKind = RtlFeatureVariantPayloadKind.None,
            VariantPayload = 0,
            Operation = reset
                ? RtlFeatureConfigurationOperation.ResetState
                : item.Variant > 0
                    ? RtlFeatureConfigurationOperation.FeatureState | RtlFeatureConfigurationOperation.VariantState
                    : RtlFeatureConfigurationOperation.FeatureState
        };

        var result = await Task.Run(() => WindowsFeatureEngine.ApplyUpdates([update], applyRuntime: true, persistBoot: true));
        if (result.Succeeded)
        {
            string source = CfrPanel.Visibility == Visibility.Visible
                ? "Live CFR Store"
                : MinePanel.Visibility == Visibility.Visible
                    ? "My Enabled Features"
                    : "Kernel Inspector";
            UserEnabledFeatureStore.RecordUpdates([update], source, _report?.CfrRegistryLookup, _report?.BuildInfo.FullBuildString);
        }

        ShowStatus(result.Succeeded ? InfoBarSeverity.Success : InfoBarSeverity.Error,
            result.Succeeded ? $"{item.DisplayTitle} updated" : $"Feature {item.FeatureId} failed",
            result.Message);

        await RefreshScanAsync();
    }

    // --- Custom Feature IDs ---
    private async void OnCustomEnableClicked(object sender, RoutedEventArgs e) =>
        await ApplyCustomIdsAsync(RtlFeatureEnabledState.Enabled, reset: false);

    private async void OnCustomDisableClicked(object sender, RoutedEventArgs e) =>
        await ApplyCustomIdsAsync(RtlFeatureEnabledState.Disabled, reset: false);

    private async void OnCustomResetClicked(object sender, RoutedEventArgs e) =>
        await ApplyCustomIdsAsync(RtlFeatureEnabledState.Default, reset: true);

    private async Task ApplyCustomIdsAsync(RtlFeatureEnabledState state, bool reset)
    {
        if (!EnsureElevatedOrPrompt())
            return;

        var raw = CustomIdsBox.Text ?? string.Empty;
        var tokens = raw.Split([',', ';', ' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
        var ids = new List<uint>();

        foreach (var tok in tokens)
        {
            if (uint.TryParse(tok.Trim(), out uint id))
                ids.Add(id);
            else
            {
                ShowStatus(InfoBarSeverity.Warning, "Invalid Feature ID", $"'{tok}' is not a valid unsigned 32-bit Feature ID.");
                return;
            }
        }

        if (ids.Count == 0)
        {
            ShowStatus(InfoBarSeverity.Warning, "No Feature IDs entered", "Enter one or more numeric Feature IDs separated by commas or spaces.");
            return;
        }

        uint variant = uint.TryParse(CustomVariantBox.Text?.Trim(), out uint v) ? v : 0;
        var prio = _selectedPriority;

        var updates = ids.Select(id => new RtlFeatureConfigurationUpdate
        {
            FeatureId = id,
            Priority = prio,
            EnabledState = state,
            EnabledStateOptions = RtlFeatureEnabledStateOptions.WexpConfig,
            Variant = variant,
            VariantPayloadKind = RtlFeatureVariantPayloadKind.None,
            VariantPayload = 0,
            Operation = reset
                ? RtlFeatureConfigurationOperation.ResetState
                : variant > 0
                    ? RtlFeatureConfigurationOperation.FeatureState | RtlFeatureConfigurationOperation.VariantState
                    : RtlFeatureConfigurationOperation.FeatureState
        }).ToList();

        var result = await Task.Run(() => WindowsFeatureEngine.ApplyUpdates(updates, applyRuntime: true, persistBoot: true));
        if (result.Succeeded)
            UserEnabledFeatureStore.RecordUpdates(updates, "Custom ID", _report?.CfrRegistryLookup, _report?.BuildInfo.FullBuildString);

        ShowStatus(result.Succeeded ? InfoBarSeverity.Success : InfoBarSeverity.Error,
            result.Succeeded ? "Custom Feature IDs applied" : "Apply failed",
            result.Message);

        await RefreshScanAsync();
    }

    // --- Backup & Restore ---
    private void RefreshInAppBackupsList()
    {
        if (BackupsListView is null)
            return;

        var list = InAppBackupService.ListBackups();
        BackupsListView.ItemsSource = list;
        BackupCountText.Text = list.Count == 1
            ? "1 Saved In-App Backup"
            : $"{list.Count} Saved In-App Backups";
        BackupEmptyState.Visibility = list.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        BackupsListView.Visibility = list.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    private async void OnQuickBackupClicked(object sender, RoutedEventArgs e)
    {
        if (_report is null)
            return;

        try
        {
            var reportSnapshot = _report;
            var summary = await Task.Run(() => InAppBackupService.CreateQuickBackup(reportSnapshot));
            RefreshInAppBackupsList();
            ShowStatus(
                InfoBarSeverity.Success,
                "In-app backup saved",
                $"Saved {summary.OverrideCount:N0} overrides for Build {summary.BuildString}. You can restore it anytime from Backup & Restore.");
        }
        catch (Exception ex)
        {
            ShowStatus(InfoBarSeverity.Error, "Backup failed", ex.Message);
        }
    }

    private async void OnRestoreInAppBackupClicked(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: SavedBackupSummary summary })
            return;

        if (!EnsureElevatedOrPrompt())
            return;

        var dialog = new ContentDialog
        {
            Title = "Restore In-App Backup?",
            Content = $"This will restore {summary.OverrideCount:N0} feature overrides from {summary.Title} (Build {summary.BuildString}) to both Runtime and Boot stores.",
            PrimaryButtonText = "Restore Now",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = Content.XamlRoot
        };

        if (await dialog.ShowAsync() != ContentDialogResult.Primary)
            return;

        try
        {
            string json = await File.ReadAllTextAsync(summary.FilePath);
            var result = await Task.Run(() => RolloutScannerService.ImportBackupJson(json));
            ShowStatus(result.Succeeded ? InfoBarSeverity.Success : InfoBarSeverity.Error,
                result.Succeeded ? "Backup restored" : "Restore failed",
                result.Message);

            await RefreshScanAsync();
        }
        catch (Exception ex)
        {
            ShowStatus(InfoBarSeverity.Error, "Restore failed", ex.Message);
        }
    }

    private void OnDeleteInAppBackupClicked(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: SavedBackupSummary summary })
            return;

        bool deleted = InAppBackupService.DeleteBackup(summary.FilePath);
        RefreshInAppBackupsList();
        ShowStatus(
            deleted ? InfoBarSeverity.Informational : InfoBarSeverity.Error,
            deleted ? "Backup deleted" : "Could not delete backup",
            deleted ? $"Removed {summary.Title}." : "The backup file could not be removed.");
    }

    private async void OnExportBackupClicked(object sender, RoutedEventArgs e)
    {
        if (_report is null)
            return;

        var picker = new FileSavePicker
        {
            SuggestedStartLocation = PickerLocationId.DocumentsLibrary,
            SuggestedFileName = $"WinRollout-Backup-{_report.BuildInfo.FullBuildString}-{DateTime.Now:yyyyMMdd-HHmm}"
        };
        picker.FileTypeChoices.Add("JSON Backup", [".json"]);
        InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(this));

        var file = await picker.PickSaveFileAsync();
        if (file is null)
            return;

        try
        {
            string json = RolloutScannerService.ExportBackupJson(_report);
            await File.WriteAllTextAsync(file.Path, json);
            ShowStatus(InfoBarSeverity.Success, "Backup saved", $"Saved override snapshot to {file.Path}");
        }
        catch (Exception ex)
        {
            ShowStatus(InfoBarSeverity.Error, "Export failed", ex.Message);
        }
    }

    private async void OnImportBackupClicked(object sender, RoutedEventArgs e)
    {
        if (!EnsureElevatedOrPrompt())
            return;

        var picker = new FileOpenPicker
        {
            SuggestedStartLocation = PickerLocationId.DocumentsLibrary
        };
        picker.FileTypeFilter.Add(".json");
        InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(this));

        var file = await picker.PickSingleFileAsync();
        if (file is null)
            return;

        try
        {
            string json = await File.ReadAllTextAsync(file.Path);
            var result = await Task.Run(() => RolloutScannerService.ImportBackupJson(json));
            ShowStatus(result.Succeeded ? InfoBarSeverity.Success : InfoBarSeverity.Error,
                result.Succeeded ? "Backup restored" : "Restore failed",
                result.Message);

            await RefreshScanAsync();
        }
        catch (Exception ex)
        {
            ShowStatus(InfoBarSeverity.Error, "Restore failed", ex.Message);
        }
    }

    // --- GitHub Auto-Update ---
    private async void OnCheckUpdatesClicked(object sender, RoutedEventArgs e) =>
        await CheckForUpdatesAsync(silentIfUpToDate: false);

    private async Task CheckForUpdatesAsync(bool silentIfUpToDate)
    {
        if (CheckUpdatesButton is not null)
        {
            CheckUpdatesButton.IsEnabled = false;
            CheckUpdatesButton.Content = "Checking...";
        }

        try
        {
            var result = await AutoUpdateService.CheckForUpdatesAsync();
            if (result.Succeeded && result.UpdateAvailable)
            {
                _pendingUpdate = result;
                UpdateAvailableCard.Visibility = Visibility.Visible;
                UpdateAvailableTitle.Text = $"WinRollout {result.TagName} Available";
                UpdateAvailableSubtitle.Text = !string.IsNullOrWhiteSpace(result.DownloadUrl)
                    ? $"{result.Message} Click 'Download & Install Update' to upgrade automatically."
                    : $"{result.Message} Click 'Release Notes' to download from GitHub.";
                InstallUpdateButton.IsEnabled = !string.IsNullOrWhiteSpace(result.DownloadUrl);
                AppVersionStatusText.Text = $"WinRollout v{AutoUpdateService.CurrentVersionText} · Update {result.TagName} ready!";

                ShowStatus(InfoBarSeverity.Informational, $"Update {result.TagName} available", result.Message);
            }
            else
            {
                UpdateAvailableCard.Visibility = Visibility.Collapsed;
                if (result.Succeeded)
                    AppVersionStatusText.Text = $"WinRollout v{AutoUpdateService.CurrentVersionText} · Up to date ({AutoUpdateService.RepoOwner}/{AutoUpdateService.RepoName})";

                if (!silentIfUpToDate)
                {
                    ShowStatus(
                        result.Succeeded ? InfoBarSeverity.Success : InfoBarSeverity.Warning,
                        result.Succeeded ? "Up to date" : "Update check failed",
                        result.Message);
                }
            }
        }
        finally
        {
            if (CheckUpdatesButton is not null)
            {
                CheckUpdatesButton.IsEnabled = true;
                CheckUpdatesButton.Content = "Check for Updates";
            }
        }
    }

    private async void OnInstallUpdateClicked(object sender, RoutedEventArgs e)
    {
        if (_pendingUpdate is null || string.IsNullOrWhiteSpace(_pendingUpdate.DownloadUrl))
            return;

        InstallUpdateButton.IsEnabled = false;
        InstallUpdateButton.Content = "Downloading...";
        UpdateDownloadProgress.Value = 0;
        UpdateDownloadProgress.Visibility = Visibility.Visible;

        try
        {
            var progress = new Progress<double>(pct =>
            {
                UpdateDownloadProgress.Value = pct;
                InstallUpdateButton.Content = $"Downloading {pct:0}%...";
            });

            string installerPath = await AutoUpdateService.DownloadInstallerAsync(_pendingUpdate, progress);

            InstallUpdateButton.Content = "Launching Installer...";
            AutoUpdateService.LaunchInstallerAndUpdate(installerPath);
            Application.Current.Exit();
        }
        catch (Exception ex)
        {
            ShowStatus(InfoBarSeverity.Error, "Update download failed", ex.Message);
            InstallUpdateButton.IsEnabled = true;
            InstallUpdateButton.Content = "Download & Install Update";
            UpdateDownloadProgress.Visibility = Visibility.Collapsed;
        }
    }

    private void OnOpenReleasePageClicked(object sender, RoutedEventArgs e)
    {
        string url = _pendingUpdate?.ReleaseUrl ?? $"{AutoUpdateService.RepoUrl}/releases";
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = url,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            ShowStatus(InfoBarSeverity.Error, "Could not open browser", ex.Message);
        }
    }

    private bool EnsureElevatedOrPrompt()
    {
        if (WindowsFeatureEngine.IsElevated())
            return true;

        ShowStatus(
            InfoBarSeverity.Warning,
            "Administrator privileges required",
            "Click 'Restart as Admin' in the top-right title bar to apply changes to Windows' live Runtime and Boot feature stores.");
        return false;
    }

    private void ShowStatus(InfoBarSeverity severity, string title, string message)
    {
        StatusInfoBar.Severity = severity;
        StatusInfoBar.Title = title;
        StatusInfoBar.Message = message;
        StatusInfoBar.IsOpen = true;
    }
}
