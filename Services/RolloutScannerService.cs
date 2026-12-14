using System.Text.Json;
using WinRollout.Models;
using WinRollout.Native;

namespace WinRollout.Services;

public sealed class RolloutScanReport
{
    public required WindowsBuildInfo BuildInfo { get; init; }
    public required ulong ChangeStamp { get; init; }
    public required bool IsElevated { get; init; }
    public required bool? ContinuousInnovationOptIn { get; init; }
    public required int TotalRuntimeFeatures { get; init; }
    public required int TotalBootFeatures { get; init; }
    public required int TotalRegistryOverrides { get; init; }
    public required int CfrTotalCount { get; init; }
    public required int CfrEnabledCount { get; init; }
    public required int CfrHeldBackCount { get; init; }
    public required int UserOverrideCount { get; init; }
    public required int DocumentedMatchCount { get; init; }
    public required int DictionaryTotalCount { get; init; }
    public required List<KnownRolloutViewModel> KnownRollouts { get; init; }
    public required List<LiveFeatureItem> MyEnabledFeatures { get; init; }
    public required List<GraduatedFeatureNotice> GraduatedFeatures { get; init; }
    public required List<(uint FeatureId, RtlFeatureConfigurationPriority Priority)> RedundantOverridesToClean { get; init; }
    public required Dictionary<uint, RegistryOverrideEntry> CfrRegistryLookup { get; init; }
    public required List<LiveFeatureItem> CfrFeatures { get; init; }
    public required List<LiveFeatureItem> AllFeatures { get; init; }
    public required List<RegistryOverrideEntry> RawRegistryOverrides { get; init; }
}

public static class RolloutScannerService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    public static RolloutScanReport ScanSystem()
    {
        var buildInfo = WindowsBuildInfo.Detect();
        bool isElevated = WindowsFeatureEngine.IsElevated();
        bool? ciOptIn = WindowsFeatureEngine.GetContinuousInnovationOptIn();

        var runtimeConfigs = WindowsFeatureEngine.QueryAllFeatureConfigurations(
            RtlFeatureConfigurationType.Runtime, out ulong changeStamp);
        var bootConfigs = WindowsFeatureEngine.QueryAllFeatureConfigurations(
            RtlFeatureConfigurationType.Boot, out _);
        var registryOverrides = WindowsFeatureEngine.ReadRegistryOverrides();
        var userLedger = UserEnabledFeatureStore.LoadAll();

        var regById = registryOverrides
            .GroupBy(r => r.FeatureId)
            .ToDictionary(g => g.Key, g => g.ToList());

        var knownLookup = KnownFeatureCatalog.BuildFeatureIdLookup();
        var buildRolloutDefs = KnownFeatureCatalog.ForBuild(buildInfo.BuildNumber);
        int dictionaryTotal = FeatureDictionaryService.DocumentedCount;

        // Merge all unique Feature IDs from Runtime, Boot, Registry, User Ledger, and Build Catalog
        var allIds = new HashSet<uint>();
        foreach (var cfg in runtimeConfigs) allIds.Add(cfg.FeatureId);
        foreach (var cfg in bootConfigs) allIds.Add(cfg.FeatureId);
        foreach (var id in regById.Keys) allIds.Add(id);
        foreach (var id in userLedger.Keys) allIds.Add(id);
        foreach (var def in buildRolloutDefs)
        {
            foreach (var fid in def.FeatureIds)
                allIds.Add(fid);
        }

        // Resolve the authoritative effective Runtime and Boot state for every Feature ID via
        // RtlQueryFeatureConfiguration (the exact API Windows itself calls). RtlQueryAllFeatureConfigurations
        // can return raw/stale base table entries or multiple priorities per ID.
        var runtimeById = new Dictionary<uint, RtlFeatureConfiguration>(allIds.Count);
        var bootById = new Dictionary<uint, RtlFeatureConfiguration>(allIds.Count);

        // Keep highest-priority QueryAll entry as fallback only when single-ID query returns NOT_FOUND
        foreach (var cfg in runtimeConfigs)
        {
            if (!runtimeById.TryGetValue(cfg.FeatureId, out var existing) || (uint)cfg.Priority >= (uint)existing.Priority)
                runtimeById[cfg.FeatureId] = cfg;
        }
        foreach (var cfg in bootConfigs)
        {
            if (!bootById.TryGetValue(cfg.FeatureId, out var existing) || (uint)cfg.Priority >= (uint)existing.Priority)
                bootById[cfg.FeatureId] = cfg;
        }

        foreach (var id in allIds)
        {
            if (WindowsFeatureEngine.TryQueryFeatureConfiguration(id, RtlFeatureConfigurationType.Runtime, out var resolvedRt))
                runtimeById[id] = resolvedRt;
            if (WindowsFeatureEngine.TryQueryFeatureConfiguration(id, RtlFeatureConfigurationType.Boot, out var resolvedBt))
                bootById[id] = resolvedBt;
        }

        var allFeatures = new List<LiveFeatureItem>(allIds.Count);
        var cfrFeatures = new List<LiveFeatureItem>();
        var myEnabledFeatures = new List<LiveFeatureItem>();
        var graduatedFeatures = new List<GraduatedFeatureNotice>();
        var graduatedIdsToRemoveFromLedger = new List<uint>();
        var redundantOverridesToClean = new List<(uint FeatureId, RtlFeatureConfigurationPriority Priority)>();
        var cfrRegistryLookup = new Dictionary<uint, RegistryOverrideEntry>();

        int cfrEnabled = 0;
        int cfrHeldBack = 0;
        int userOverrideCount = 0;
        int documentedMatches = 0;

        foreach (var id in allIds.OrderBy(x => x))
        {
            bool hasRuntime = runtimeById.TryGetValue(id, out var rt);
            bool hasBoot = bootById.TryGetValue(id, out var bt);
            regById.TryGetValue(id, out var regList);
            bool inUserLedger = userLedger.TryGetValue(id, out var ledgerRec);

            // Catalog IDs that return STATUS_NOT_FOUND in both Runtime and Boot stores and have
            // no registry override or user ledger entry do not exist on this build—do not emit fake rows.
            if (!hasRuntime && !hasBoot && (regList is null || regList.Count == 0) && !inUserLedger)
                continue;

            var cfrEntry = regList?.FirstOrDefault(r => r.Priority == RtlFeatureConfigurationPriority.Service);
            if (cfrEntry is not null)
                cfrRegistryLookup[id] = cfrEntry;

            var userEntry = regList?.FirstOrDefault(r =>
                r.Priority == RtlFeatureConfigurationPriority.User ||
                r.Priority == RtlFeatureConfigurationPriority.UserPolicy ||
                r.Priority == RtlFeatureConfigurationPriority.Test);

            bool hasCfr = cfrEntry is not null || (hasRuntime && rt.Priority == RtlFeatureConfigurationPriority.Service);
            bool hasUserOverride = userEntry is not null ||
                (hasRuntime && (rt.Priority == RtlFeatureConfigurationPriority.User ||
                                rt.Priority == RtlFeatureConfigurationPriority.UserPolicy ||
                                rt.Priority == RtlFeatureConfigurationPriority.Test));

            knownLookup.TryGetValue(id, out var knownDef);
            bool hasDictName = FeatureDictionaryService.TryGetNames(id, out string dictReadable, out string dictRaw);

            string? resolvedName = knownDef?.Name ?? (hasDictName ? dictReadable : null);
            string? symbolName = hasDictName ? dictRaw : null;

            if (!string.IsNullOrWhiteSpace(resolvedName) || !string.IsNullOrWhiteSpace(symbolName))
                documentedMatches++;

            // Check whether Microsoft has officially rolled out / graduated this feature to default
            bool wasTrackedByUser = inUserLedger || hasUserOverride;
            bool graduatedToDefault = false;
            if (wasTrackedByUser &&
                TryDetectMicrosoftGraduation(
                    ledgerRec,
                    userEntry,
                    cfrEntry,
                    regList,
                    hasRuntime ? rt : null,
                    out string graduationReason))
            {
                graduatedToDefault = true;

                if (inUserLedger)
                    graduatedIdsToRemoveFromLedger.Add(id);

                bool cleaned = false;
                bool needsElevatedCleanup = false;
                if (userEntry is not null)
                {
                    if (isElevated)
                    {
                        var resetRes = WindowsFeatureEngine.ResetSingleFeature(id, userEntry.Priority);
                        cleaned = resetRes.Succeeded;
                        if (cleaned)
                            hasUserOverride = false;
                    }
                    else
                    {
                        needsElevatedCleanup = true;
                        redundantOverridesToClean.Add((id, userEntry.Priority));
                    }
                }

                string displayName = !string.IsNullOrWhiteSpace(resolvedName)
                    ? $"{resolvedName} ({id})"
                    : $"Feature {id}";

                graduatedFeatures.Add(new GraduatedFeatureNotice(
                    id,
                    displayName,
                    graduationReason,
                    cleaned,
                    needsElevatedCleanup));
            }

            if (hasUserOverride && !graduatedToDefault)
                userOverrideCount++;

            bool enabledByUser = !graduatedToDefault && (inUserLedger || hasUserOverride);
            string? originLabel = null;
            RtlFeatureConfigurationPriority? trackedPriority = null;

            if (enabledByUser)
            {
                if (inUserLedger && ledgerRec is not null)
                {
                    trackedPriority = (RtlFeatureConfigurationPriority)ledgerRec.Priority;
                    var localTime = ledgerRec.UpdatedUtc.ToLocalTime();
                    originLabel = $"Enabled via WinRollout ({ledgerRec.Source}) · {localTime:MMM d, HH:mm}";
                }
                else if (hasUserOverride)
                {
                    trackedPriority = userEntry?.Priority ?? rt.Priority;
                    originLabel = $"Detected {trackedPriority} Override (Priority {(uint)trackedPriority})";
                }
            }

            var item = new LiveFeatureItem
            {
                FeatureId = id,
                KnownName = resolvedName,
                DocumentedSymbolName = symbolName,
                KnownCategory = knownDef?.Category,
                RuntimeState = hasRuntime ? rt.EnabledState : RtlFeatureEnabledState.Default,
                RuntimePriority = hasRuntime ? rt.Priority : null,
                BootState = hasBoot ? bt.EnabledState : null,
                BootPriority = hasBoot ? bt.Priority : null,
                Variant = hasRuntime ? rt.Variant : (cfrEntry?.Variant ?? ledgerRec?.Variant ?? 0),
                IsWexp = hasRuntime ? rt.IsWexpConfiguration : (cfrEntry?.EnabledStateOptions == RtlFeatureEnabledStateOptions.WexpConfig),
                HasCfrEntry = hasCfr,
                CfrState = cfrEntry?.EnabledState ?? (hasRuntime && rt.Priority == RtlFeatureConfigurationPriority.Service ? rt.EnabledState : null),
                FlightId = cfrEntry?.FlightId,
                HasUserOverride = hasUserOverride,
                EnabledByUser = enabledByUser,
                UserOriginLabel = originLabel,
                TrackedPriority = trackedPriority
            };

            allFeatures.Add(item);

            if (enabledByUser)
                myEnabledFeatures.Add(item);

            if (hasCfr)
            {
                cfrFeatures.Add(item);
                if (item.IsEnabled)
                    cfrEnabled++;
                else if (item.IsHeldBackCfr)
                    cfrHeldBack++;
            }
        }

        // Build-matched curated rollouts with authoritative, foolproof live state resolution
        var knownRollouts = new List<KnownRolloutViewModel>();
        foreach (var def in buildRolloutDefs)
        {
            var vm = new KnownRolloutViewModel(def);
            var presentIds = new List<uint>(def.FeatureIds.Length);
            var actionableIds = new List<uint>(def.FeatureIds.Length);

            int enabledCount = 0;
            int disabledCount = 0;
            int cfrHeldBackCount = 0;
            int osLockedDisabledCount = 0;
            int pendingRebootEnableCount = 0;
            bool anyInCfr = false;
            string? flight = null;
            RtlFeatureConfigurationPriority? blockingPriority = null;
            RtlFeatureConfigurationPriority? highestPriority = null;

            foreach (var fid in def.FeatureIds)
            {
                bool hasRt = runtimeById.TryGetValue(fid, out var rtCfg);
                bool hasBt = bootById.TryGetValue(fid, out var btCfg);
                bool hasReg = regById.TryGetValue(fid, out var entries) && entries.Count > 0;

                // Ignore IDs that do not exist in this build's kernel store or registry overrides (STATUS_NOT_FOUND)
                if (!hasRt && !hasBt && !hasReg)
                    continue;

                presentIds.Add(fid);

                // Authoritative effective state: prefer Runtime kernel store, fall back to Boot store, then highest registry entry
                RtlFeatureEnabledState effState;
                RtlFeatureConfigurationPriority effPrio;
                if (hasRt)
                {
                    effState = rtCfg.EnabledState;
                    effPrio = rtCfg.Priority;
                }
                else if (hasBt)
                {
                    effState = btCfg.EnabledState;
                    effPrio = btCfg.Priority;
                }
                else
                {
                    var topReg = entries!.OrderByDescending(e => (uint)e.Priority).First();
                    effState = topReg.EnabledState;
                    effPrio = topReg.Priority;
                }

                if (highestPriority is null || (uint)effPrio >= (uint)highestPriority.Value)
                    highestPriority = effPrio;

                bool idHasCfr = effPrio == RtlFeatureConfigurationPriority.Service;
                bool idHeldBackByCfr = effPrio == RtlFeatureConfigurationPriority.Service &&
                                       effState == RtlFeatureEnabledState.Disabled;
                if (hasReg)
                {
                    var svc = entries!.FirstOrDefault(e => e.Priority == RtlFeatureConfigurationPriority.Service);
                    if (svc is not null)
                    {
                        idHasCfr = true;
                        flight ??= svc.FlightId;
                        if (svc.EnabledState == RtlFeatureEnabledState.Disabled)
                            idHeldBackByCfr = true;
                    }
                }
                if (idHasCfr)
                    anyInCfr = true;

                bool isOsLockedDisabled =
                    effState == RtlFeatureEnabledState.Disabled &&
                    (effPrio == RtlFeatureConfigurationPriority.Security ||
                     effPrio == RtlFeatureConfigurationPriority.ImageOverride);

                if (effState == RtlFeatureEnabledState.Enabled)
                {
                    enabledCount++;
                }
                else if (hasBt && btCfg.EnabledState == RtlFeatureEnabledState.Enabled)
                {
                    pendingRebootEnableCount++;
                    if (blockingPriority is null || (uint)btCfg.Priority >= (uint)blockingPriority.Value)
                        blockingPriority = btCfg.Priority;
                }
                else
                {
                    if (effState == RtlFeatureEnabledState.Disabled)
                    {
                        disabledCount++;
                        if (isOsLockedDisabled)
                            osLockedDisabledCount++;
                        else if (idHeldBackByCfr)
                            cfrHeldBackCount++;
                    }

                    if (!isOsLockedDisabled)
                        actionableIds.Add(fid);

                    if (blockingPriority is null || (uint)effPrio >= (uint)blockingPriority.Value)
                        blockingPriority = effPrio;
                }
            }

            // Skip rollouts that do not exist in this build's feature store at all (retired/graduated or absent)
            if (presentIds.Count == 0)
                continue;

            bool allPresentEnabled = enabledCount == presentIds.Count;
            bool allRemainingPendingReboot = !allPresentEnabled && (enabledCount + pendingRebootEnableCount == presentIds.Count);
            bool allRemainingLockedByOs = !allPresentEnabled && !allRemainingPendingReboot && actionableIds.Count == 0 && osLockedDisabledCount > 0;

            // Hide features that are already fully enabled on this build, or locked disabled by OS Security(9)/ImageOverride(15)
            if (allPresentEnabled || allRemainingLockedByOs)
                continue;

            vm.PresentCount = presentIds.Count;
            vm.EnabledCount = enabledCount;
            vm.DisabledCount = disabledCount;
            vm.PresentFeatureIds = [.. presentIds];
            vm.ActionableFeatureIds = [.. actionableIds];
            vm.IsPresentInKernel = true;
            vm.IsPresentInCfr = anyInCfr;
            vm.IsHeldBackCfr = cfrHeldBackCount > 0;
            vm.IsPendingReboot = allRemainingPendingReboot;
            vm.IsLockedByOs = false;
            vm.FlightId = flight;
            vm.EffectivePriority = blockingPriority ?? highestPriority;
            vm.EffectiveState = disabledCount > 0
                ? RtlFeatureEnabledState.Disabled
                : RtlFeatureEnabledState.Default;

            knownRollouts.Add(vm);
        }

        if (graduatedIdsToRemoveFromLedger.Count > 0)
            UserEnabledFeatureStore.RemoveFeatures(graduatedIdsToRemoveFromLedger);

        // Sort available build-matched rollouts: held-back CFR features FIRST
        knownRollouts = knownRollouts
            .OrderByDescending(r => r.IsHeldBackCfr)
            .ThenByDescending(r => r.IsPresentInCfr)
            .ThenBy(r => r.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        // Put held-back & documented CFR features first for easy reading
        cfrFeatures = cfrFeatures
            .OrderByDescending(f => f.IsHeldBackCfr)
            .ThenBy(f => f.IsEnabled)
            .ThenByDescending(f => f.HasDocumentedName)
            .ThenBy(f => f.DisplayTitle, StringComparer.OrdinalIgnoreCase)
            .ToList();

        // Sort user-enabled features with most-recently enabled / named first
        myEnabledFeatures = myEnabledFeatures
            .OrderByDescending(f => f.IsEnabled)
            .ThenByDescending(f => f.HasDocumentedName)
            .ThenBy(f => f.DisplayTitle, StringComparer.OrdinalIgnoreCase)
            .ToList();

        // Sort all features so unenabled documented features appear first
        allFeatures = allFeatures
            .OrderBy(f => f.IsEnabled)
            .ThenByDescending(f => f.HasDocumentedName)
            .ThenBy(f => f.DisplayTitle, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return new RolloutScanReport
        {
            BuildInfo = buildInfo,
            ChangeStamp = changeStamp,
            IsElevated = isElevated,
            ContinuousInnovationOptIn = ciOptIn,
            TotalRuntimeFeatures = runtimeConfigs.Length,
            TotalBootFeatures = bootConfigs.Length,
            TotalRegistryOverrides = registryOverrides.Count,
            CfrTotalCount = cfrFeatures.Count,
            CfrEnabledCount = cfrEnabled,
            CfrHeldBackCount = cfrHeldBack,
            UserOverrideCount = userOverrideCount,
            DocumentedMatchCount = documentedMatches,
            DictionaryTotalCount = dictionaryTotal,
            KnownRollouts = knownRollouts,
            MyEnabledFeatures = myEnabledFeatures,
            GraduatedFeatures = graduatedFeatures,
            RedundantOverridesToClean = redundantOverridesToClean,
            CfrRegistryLookup = cfrRegistryLookup,
            CfrFeatures = cfrFeatures,
            AllFeatures = allFeatures,
            RawRegistryOverrides = registryOverrides
        };
    }

    /// <summary>
    /// Detects whether Microsoft has officially shipped or rolled out a feature that the user
    /// previously enabled, so it can graduate out of "My Enabled Features" back to Windows Default.
    /// </summary>
    private static bool TryDetectMicrosoftGraduation(
        UserEnabledFeatureRecord? ledgerRec,
        RegistryOverrideEntry? userEntry,
        RegistryOverrideEntry? cfrEntry,
        List<RegistryOverrideEntry>? allRegEntries,
        RtlFeatureConfiguration? resolvedRuntime,
        out string reason)
    {
        reason = string.Empty;

        // Only graduate features the user wanted enabled (not explicit user disables)
        bool userEnabledIntent = ledgerRec is not null
            ? ledgerRec.AppliedState == (uint)RtlFeatureEnabledState.Enabled
            : userEntry?.EnabledState == RtlFeatureEnabledState.Enabled;

        if (!userEnabledIntent)
            return false;

        // Signal 1A: Authoritative kernel Runtime state reports it Enabled in an immutable OS priority
        // (ImageDefault=0, EKB=1, EditionOverride=3, Security=9, ImageOverride=15)
        if (resolvedRuntime is RtlFeatureConfiguration rt &&
            WindowsFeatureEngine.ImmutablePriorities.Contains(rt.Priority) &&
            rt.EnabledState == RtlFeatureEnabledState.Enabled)
        {
            reason = $"Shipped as Windows default ({rt.Priority})";
            return true;
        }

        // Signal 1B: Microsoft enabled it natively in an immutable OS priority in the Boot registry store
        if (allRegEntries is not null)
        {
            var nativeDefault = allRegEntries.FirstOrDefault(e =>
                WindowsFeatureEngine.ImmutablePriorities.Contains(e.Priority) &&
                e.EnabledState == RtlFeatureEnabledState.Enabled);

            if (nativeDefault is not null)
            {
                reason = $"Shipped as Windows default ({nativeDefault.Priority})";
                return true;
            }
        }

        // Signal 2: User enabled at Priority 8/10/12 (User/Policy/Test), and Microsoft's own
        // Priority 4 (Service / CFR) store now has it Enabled
        bool wasNonServiceOverride = (ledgerRec is not null && ledgerRec.Priority != (uint)RtlFeatureConfigurationPriority.Service)
            || (ledgerRec is null && userEntry is not null);

        if (wasNonServiceOverride && cfrEntry is not null && cfrEntry.EnabledState == RtlFeatureEnabledState.Enabled)
        {
            reason = !string.IsNullOrWhiteSpace(cfrEntry.FlightId)
                ? $"Rolled out by Microsoft CFR ({cfrEntry.FlightId})"
                : "Rolled out by Microsoft Servicing (Priority 4)";
            return true;
        }

        // Signal 3: User enabled at Priority 4 (Service), and Windows Update / CFR subsequently
        // updated Priority 4 with a newer ImpressionTime or attached a new official FlightId
        if (ledgerRec is not null &&
            ledgerRec.Priority == (uint)RtlFeatureConfigurationPriority.Service &&
            cfrEntry is not null &&
            cfrEntry.EnabledState == RtlFeatureEnabledState.Enabled)
        {
            long userUpdatedFileTime = ledgerRec.UpdatedUtc.ToFileTimeUtc();

            bool hasNewerImpression = cfrEntry.ImpressionTime.HasValue &&
                cfrEntry.ImpressionTime.Value > userUpdatedFileTime &&
                cfrEntry.ImpressionTime.Value != ledgerRec.BaselineImpressionTime;

            bool hasNewFlightId = !string.IsNullOrWhiteSpace(cfrEntry.FlightId) &&
                !string.Equals(cfrEntry.FlightId, ledgerRec.BaselineFlightId, StringComparison.OrdinalIgnoreCase);

            if (hasNewerImpression || hasNewFlightId)
            {
                reason = !string.IsNullOrWhiteSpace(cfrEntry.FlightId)
                    ? $"Officially rolled out by Microsoft CFR ({cfrEntry.FlightId})"
                    : "Officially rolled out by Microsoft Update";
                return true;
            }
        }

        return false;
    }

    public static FeatureApplyResult CleanupRedundantGraduatedOverrides(RolloutScanReport report)
    {
        if (report.RedundantOverridesToClean.Count == 0)
            return new FeatureApplyResult(true, 0, false, "No redundant user overrides need cleanup.");

        var updates = report.RedundantOverridesToClean.Select(x => new RtlFeatureConfigurationUpdate
        {
            FeatureId = x.FeatureId,
            Priority = x.Priority,
            Operation = RtlFeatureConfigurationOperation.ResetState
        }).ToList();

        return WindowsFeatureEngine.ApplyUpdates(updates, applyRuntime: true, persistBoot: true);
    }

    /// <summary>
    /// Converts any existing User/Policy/Test (Priority 8/10/12) overrides down to Service (Priority 4)
    /// so Microsoft Windows Update / CFR can freely override, update, or disable them anytime.
    /// </summary>
    public static FeatureApplyResult ConvertUserOverridesToServicePriority(RolloutScanReport report)
    {
        var highPriorityOverrides = report.RawRegistryOverrides
            .Where(r => r.Priority is RtlFeatureConfigurationPriority.User
                     or RtlFeatureConfigurationPriority.UserPolicy
                     or RtlFeatureConfigurationPriority.Test)
            .ToList();

        if (highPriorityOverrides.Count == 0)
            return new FeatureApplyResult(true, 0, false, "All features are already at Microsoft-overridable priority.");

        var resetUpdates = highPriorityOverrides.Select(r => new RtlFeatureConfigurationUpdate
        {
            FeatureId = r.FeatureId,
            Priority = r.Priority,
            Operation = RtlFeatureConfigurationOperation.ResetState
        }).ToList();

        var serviceUpdates = highPriorityOverrides
            .GroupBy(r => r.FeatureId)
            .Select(g => g.OrderByDescending(x => (uint)x.Priority).First())
            .Select(r => new RtlFeatureConfigurationUpdate
            {
                FeatureId = r.FeatureId,
                Priority = RtlFeatureConfigurationPriority.Service,
                EnabledState = r.EnabledState,
                EnabledStateOptions = r.EnabledStateOptions,
                Variant = r.Variant,
                VariantPayloadKind = r.VariantPayloadKind,
                VariantPayload = r.VariantPayload,
                Operation = r.Variant > 0
                    ? RtlFeatureConfigurationOperation.FeatureState | RtlFeatureConfigurationOperation.VariantState
                    : RtlFeatureConfigurationOperation.FeatureState
            }).ToList();

        var resetRes = WindowsFeatureEngine.ApplyUpdates(resetUpdates, applyRuntime: true, persistBoot: true);
        if (!resetRes.Succeeded)
            return resetRes;

        var applyRes = WindowsFeatureEngine.ApplyUpdates(serviceUpdates, applyRuntime: true, persistBoot: true);
        if (applyRes.Succeeded)
        {
            UserEnabledFeatureStore.RecordUpdates(
                serviceUpdates,
                "Microsoft-Overridable (Service)",
                report.CfrRegistryLookup,
                report.BuildInfo.FullBuildString);
        }

        return new FeatureApplyResult(
            applyRes.Succeeded,
            applyRes.RuntimeNtStatus,
            applyRes.BootStoreUpdated,
            applyRes.Succeeded
                ? $"Moved {serviceUpdates.Count} user {(serviceUpdates.Count == 1 ? "override" : "overrides")} to Service (4) priority so Microsoft can override them anytime."
                : applyRes.Message);
    }

    public static FeatureApplyResult EnableAllHeldBackCfr(
        RolloutScanReport report,
        RtlFeatureConfigurationPriority targetPriority = RtlFeatureConfigurationPriority.Service)
    {
        var heldBack = report.CfrFeatures.Where(f => f.IsHeldBackCfr).ToList();
        if (heldBack.Count == 0)
            return new FeatureApplyResult(true, 0, false, "All detected Controlled Feature Rollout entries are already enabled.");

        var updates = heldBack.Select(f => new RtlFeatureConfigurationUpdate
        {
            FeatureId = f.FeatureId,
            Priority = targetPriority,
            EnabledState = RtlFeatureEnabledState.Enabled,
            EnabledStateOptions = RtlFeatureEnabledStateOptions.WexpConfig,
            Variant = f.Variant,
            VariantPayloadKind = RtlFeatureVariantPayloadKind.None,
            VariantPayload = 0,
            Operation = RtlFeatureConfigurationOperation.FeatureState
        }).ToList();

        var result = WindowsFeatureEngine.ApplyUpdates(updates, applyRuntime: true, persistBoot: true);
        if (result.Succeeded)
            UserEnabledFeatureStore.RecordUpdates(updates, "Batch Unlock", report.CfrRegistryLookup, report.BuildInfo.FullBuildString);

        return result;
    }

    public static FeatureApplyResult ResetAllMyEnabledFeatures(RolloutScanReport report)
    {
        if (report.MyEnabledFeatures.Count == 0)
            return new FeatureApplyResult(true, 0, false, "You don't have any self-enabled features to reset.");

        var updates = report.MyEnabledFeatures.Select(f => new RtlFeatureConfigurationUpdate
        {
            FeatureId = f.FeatureId,
            Priority = f.TrackedPriority ?? RtlFeatureConfigurationPriority.User,
            Operation = RtlFeatureConfigurationOperation.ResetState
        }).ToList();

        var result = WindowsFeatureEngine.ApplyUpdates(updates, applyRuntime: true, persistBoot: true);
        if (result.Succeeded)
            UserEnabledFeatureStore.RemoveFeatures(report.MyEnabledFeatures.Select(f => f.FeatureId));

        return result;
    }

    public static string ExportBackupJson(RolloutScanReport report)
    {
        var mutableOverrides = report.RawRegistryOverrides
            .Where(o => !WindowsFeatureEngine.ImmutablePriorities.Contains(o.Priority))
            .Select(o => new FeatureBackupItem
            {
                FeatureId = o.FeatureId,
                Priority = (uint)o.Priority,
                EnabledState = (uint)o.EnabledState,
                EnabledStateOptions = (uint)o.EnabledStateOptions,
                Variant = o.Variant,
                VariantPayloadKind = (uint)o.VariantPayloadKind,
                VariantPayload = o.VariantPayload,
                FlightId = o.FlightId
            })
            .ToList();

        var snapshot = new FeatureBackupSnapshot
        {
            CreatedUtc = DateTime.UtcNow,
            BuildString = report.BuildInfo.FullBuildString,
            DisplayVersion = report.BuildInfo.DisplayVersion,
            Overrides = mutableOverrides
        };

        return JsonSerializer.Serialize(snapshot, JsonOptions);
    }

    public static FeatureApplyResult ImportBackupJson(string json)
    {
        FeatureBackupSnapshot? snapshot;
        try
        {
            snapshot = JsonSerializer.Deserialize<FeatureBackupSnapshot>(json, JsonOptions);
        }
        catch (Exception ex)
        {
            return new FeatureApplyResult(false, -1, false, $"Invalid backup JSON: {ex.Message}");
        }

        if (snapshot is null || snapshot.Overrides.Count == 0)
            return new FeatureApplyResult(false, -1, false, "Backup file contains no feature overrides.");

        var updates = snapshot.Overrides
            .Where(o => !WindowsFeatureEngine.ImmutablePriorities.Contains((RtlFeatureConfigurationPriority)o.Priority))
            .Select(o => new RtlFeatureConfigurationUpdate
            {
                FeatureId = o.FeatureId,
                Priority = (RtlFeatureConfigurationPriority)o.Priority,
                EnabledState = (RtlFeatureEnabledState)o.EnabledState,
                EnabledStateOptions = (RtlFeatureEnabledStateOptions)o.EnabledStateOptions,
                Variant = o.Variant,
                VariantPayloadKind = (RtlFeatureVariantPayloadKind)o.VariantPayloadKind,
                VariantPayload = o.VariantPayload,
                Operation = o.Variant > 0
                    ? RtlFeatureConfigurationOperation.FeatureState | RtlFeatureConfigurationOperation.VariantState
                    : RtlFeatureConfigurationOperation.FeatureState
            })
            .ToList();

        var result = WindowsFeatureEngine.ApplyUpdates(updates, applyRuntime: true, persistBoot: true);
        if (result.Succeeded)
            UserEnabledFeatureStore.RecordUpdates(updates, "Backup Restore");

        return result;
    }
}
