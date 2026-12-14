using System.Diagnostics;
using System.Security.Principal;
using Microsoft.Win32;

namespace WinRollout.Native;

public sealed record RegistryOverrideEntry(
    uint FeatureId,
    uint ObfuscatedId,
    RtlFeatureConfigurationPriority Priority,
    RtlFeatureEnabledState EnabledState,
    RtlFeatureEnabledStateOptions EnabledStateOptions,
    uint Variant,
    RtlFeatureVariantPayloadKind VariantPayloadKind,
    uint VariantPayload,
    string? FlightId,
    int? RolloutState,
    int? RolloutType,
    long? ImpressionTime);

public sealed record FeatureApplyResult(
    bool Succeeded,
    int RuntimeNtStatus,
    bool BootStoreUpdated,
    string Message);

public static class WindowsFeatureEngine
{
    private const string OverridesRootPath = @"SYSTEM\CurrentControlSet\Control\FeatureManagement\Overrides";
    private const string UserPolicyOverridesPath = @"SYSTEM\CurrentControlSet\Policies\Microsoft\FeatureManagement\Overrides";
    private const string ContinuousInnovationRegPath = @"SOFTWARE\Microsoft\WindowsUpdate\UX\Settings";
    private const string ContinuousInnovationValueName = "IsContinuousInnovationOptedIn";

    public static readonly RtlFeatureConfigurationPriority[] ImmutablePriorities =
    [
        RtlFeatureConfigurationPriority.ImageDefault,
        RtlFeatureConfigurationPriority.Ekb,
        RtlFeatureConfigurationPriority.ImageDefaultEditionOverride,
        RtlFeatureConfigurationPriority.Security,
        RtlFeatureConfigurationPriority.ImageOverride
    ];

    public static bool IsElevated()
    {
        using var identity = WindowsIdentity.GetCurrent();
        var principal = new WindowsPrincipal(identity);
        return principal.IsInRole(WindowsBuiltInRole.Administrator);
    }

    public static bool RelaunchElevated()
    {
        try
        {
            var exePath = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(exePath))
                return false;

            var psi = new ProcessStartInfo
            {
                FileName = exePath,
                UseShellExecute = true,
                Verb = "runas"
            };
            Process.Start(psi);
            return true;
        }
        catch
        {
            return false;
        }
    }

    public static bool RestartExplorer()
    {
        try
        {
            foreach (var proc in Process.GetProcessesByName("explorer"))
            {
                try { proc.Kill(); } catch { }
            }
            Process.Start(new ProcessStartInfo
            {
                FileName = "explorer.exe",
                UseShellExecute = true
            });
            return true;
        }
        catch
        {
            return false;
        }
    }

    public static ulong QueryChangeStamp()
    {
        return NtdllInterop.RtlQueryFeatureConfigurationChangeStamp();
    }

    public static unsafe RtlFeatureConfiguration[] QueryAllFeatureConfigurations(
        RtlFeatureConfigurationType configurationType,
        out ulong changeStamp)
    {
        ulong stamp = 0;
        nuint count = 0;
        int status = NtdllInterop.RtlQueryAllFeatureConfigurations(configurationType, &stamp, null, ref count);

        if (count == 0)
        {
            changeStamp = stamp;
            return [];
        }

        // Small headroom in case the kernel store grows between the two calls
        int capacity = checked((int)count + 64);
        var buffer = new RtlFeatureConfiguration[capacity];
        nuint actualCount = (nuint)capacity;

        fixed (RtlFeatureConfiguration* ptr = buffer)
        {
            status = NtdllInterop.RtlQueryAllFeatureConfigurations(configurationType, &stamp, ptr, ref actualCount);
        }

        changeStamp = stamp;
        if (status != NtdllInterop.StatusSuccess && status != NtdllInterop.StatusNoMoreEntries)
            return [];

        int finalCount = Math.Min((int)actualCount, buffer.Length);
        if (finalCount < buffer.Length)
            Array.Resize(ref buffer, Math.Max(0, finalCount));

        return buffer;
    }

    public static bool TryQueryFeatureConfiguration(
        uint featureId,
        RtlFeatureConfigurationType configurationType,
        out RtlFeatureConfiguration configuration)
    {
        ulong stamp = 0;
        configuration = default;
        int status = NtdllInterop.RtlQueryFeatureConfiguration(featureId, configurationType, ref stamp, out var config);
        if (status == NtdllInterop.StatusSuccess)
        {
            configuration = config;
            return true;
        }
        return false;
    }

    public static RtlFeatureConfiguration? QueryFeatureConfiguration(
        uint featureId,
        RtlFeatureConfigurationType configurationType)
    {
        ulong stamp = 0;
        int status = NtdllInterop.RtlQueryFeatureConfiguration(featureId, configurationType, ref stamp, out var config);
        return status == NtdllInterop.StatusSuccess ? config : null;
    }

    /// <summary>
    /// Scans Windows' native persistent boot override store in HKLM\...\FeatureManagement\Overrides
    /// and deobfuscates every Feature ID along with CFR metadata (FlightId, RolloutState, etc.).
    /// </summary>
    public static List<RegistryOverrideEntry> ReadRegistryOverrides()
    {
        var results = new List<RegistryOverrideEntry>();

        using var overridesRoot = Registry.LocalMachine.OpenSubKey(OverridesRootPath, writable: false);
        if (overridesRoot is null)
            return results;

        foreach (var prioName in overridesRoot.GetSubKeyNames())
        {
            if (!uint.TryParse(prioName, out uint prioNum))
                continue;

            var priority = (RtlFeatureConfigurationPriority)prioNum;
            using var prioKey = overridesRoot.OpenSubKey(prioName, writable: false);
            if (prioKey is null)
                continue;

            foreach (var obfName in prioKey.GetSubKeyNames())
            {
                if (!uint.TryParse(obfName, out uint obfId))
                    continue;

                using var featureKey = prioKey.OpenSubKey(obfName, writable: false);
                if (featureKey is null)
                    continue;

                uint featureId = FeatureIdObfuscation.Deobfuscate(obfId);
                var enabledState = (RtlFeatureEnabledState)ReadDword(featureKey, "EnabledState", 0);
                var enabledStateOptions = (RtlFeatureEnabledStateOptions)ReadDword(featureKey, "EnabledStateOptions", 0);
                uint variant = ReadDword(featureKey, "Variant", 0);
                var payloadKind = (RtlFeatureVariantPayloadKind)ReadDword(featureKey, "VariantPayloadKind", 0);
                uint payload = ReadDword(featureKey, "VariantPayload", 0);
                string? flightId = featureKey.GetValue("FlightId") as string;
                int? rolloutState = ReadNullableInt(featureKey, "RolloutState");
                int? rolloutType = ReadNullableInt(featureKey, "RolloutType");
                long? impressionTime = ReadNullableLong(featureKey, "ImpressionTime");

                results.Add(new RegistryOverrideEntry(
                    featureId,
                    obfId,
                    priority,
                    enabledState,
                    enabledStateOptions,
                    variant,
                    payloadKind,
                    payload,
                    flightId,
                    rolloutState,
                    rolloutType,
                    impressionTime));
            }
        }

        return results;
    }

    public static bool? GetContinuousInnovationOptIn()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(ContinuousInnovationRegPath, writable: false);
            var val = key?.GetValue(ContinuousInnovationValueName);
            if (val is int i)
                return i != 0;
            return false;
        }
        catch
        {
            return null;
        }
    }

    public static (bool Success, string Message) SetContinuousInnovationOptIn(bool enabled)
    {
        if (!IsElevated())
            return (false, "Administrator privileges are required to update Windows Update Continuous Innovation settings.");

        try
        {
            using var key = Registry.LocalMachine.CreateSubKey(ContinuousInnovationRegPath, writable: true);
            key.SetValue(ContinuousInnovationValueName, enabled ? 1 : 0, RegistryValueKind.DWord);
            return (true, enabled
                ? "Enabled 'Get the latest updates as soon as they're available' (Continuous Innovation)."
                : "Disabled Continuous Innovation opt-in.");
        }
        catch (Exception ex)
        {
            return (false, $"Failed to update Continuous Innovation setting: {ex.Message}");
        }
    }

    /// <summary>
    /// Applies one or more feature configuration updates to both the live Runtime kernel store
    /// (for immediate activation) and the persistent Boot override registry store (so Windows
    /// keeps the feature enabled across reboots as if Windows Servicing/CFR enabled it itself).
    /// </summary>
    public static FeatureApplyResult ApplyUpdates(
        IReadOnlyList<RtlFeatureConfigurationUpdate> updates,
        bool applyRuntime = true,
        bool persistBoot = true)
    {
        if (updates.Count == 0)
            return new FeatureApplyResult(true, 0, false, "No updates requested.");

        if (!IsElevated())
        {
            return new FeatureApplyResult(
                false,
                NtdllInterop.StatusAccessDenied,
                false,
                "Administrator privileges are required to modify Windows Feature Management configurations.");
        }

        foreach (var u in updates)
        {
            if (ImmutablePriorities.Contains(u.Priority))
            {
                return new FeatureApplyResult(
                    false,
                    unchecked((int)0xC000000D),
                    false,
                    $"Priority {u.Priority} ({(uint)u.Priority}) is immutable in Windows. Use Service (4) or User (8).");
            }
        }

        int runtimeStatus = NtdllInterop.StatusSuccess;
        if (applyRuntime)
        {
            ulong stamp = 0;
            var array = updates.ToArray();
            runtimeStatus = NtdllInterop.RtlSetFeatureConfigurations(
                ref stamp,
                RtlFeatureConfigurationType.Runtime,
                array,
                (nuint)array.Length);
        }

        bool bootUpdated = false;
        string? bootError = null;
        if (persistBoot)
        {
            try
            {
                PersistUpdatesInBootRegistry(updates);
                bootUpdated = true;
            }
            catch (Exception ex)
            {
                bootError = ex.Message;
            }
        }

        bool runtimeOk = !applyRuntime || runtimeStatus == NtdllInterop.StatusSuccess;
        bool bootOk = !persistBoot || bootUpdated;

        if (runtimeOk && bootOk)
        {
            return new FeatureApplyResult(
                true,
                runtimeStatus,
                bootUpdated,
                $"Applied {updates.Count} feature {(updates.Count == 1 ? "change" : "changes")} to live Runtime and persistent Boot stores.");
        }

        var parts = new List<string>();
        if (!runtimeOk)
            parts.Add($"Runtime store returned NTSTATUS 0x{runtimeStatus:X8}");
        if (!bootOk)
            parts.Add($"Boot registry store failed: {bootError}");

        return new FeatureApplyResult(false, runtimeStatus, bootUpdated, string.Join("; ", parts));
    }

    public static FeatureApplyResult SetSingleFeature(
        uint featureId,
        RtlFeatureEnabledState state,
        RtlFeatureConfigurationPriority priority = RtlFeatureConfigurationPriority.Service,
        uint variant = 0,
        bool isWexp = true,
        bool applyRuntime = true,
        bool persistBoot = true)
    {
        var update = new RtlFeatureConfigurationUpdate
        {
            FeatureId = featureId,
            Priority = priority,
            EnabledState = state,
            EnabledStateOptions = isWexp
                ? RtlFeatureEnabledStateOptions.WexpConfig
                : RtlFeatureEnabledStateOptions.None,
            Variant = variant,
            VariantPayloadKind = RtlFeatureVariantPayloadKind.None,
            VariantPayload = 0,
            Operation = variant > 0
                ? RtlFeatureConfigurationOperation.FeatureState | RtlFeatureConfigurationOperation.VariantState
                : RtlFeatureConfigurationOperation.FeatureState
        };

        return ApplyUpdates([update], applyRuntime, persistBoot);
    }

    public static FeatureApplyResult ResetSingleFeature(
        uint featureId,
        RtlFeatureConfigurationPriority priority = RtlFeatureConfigurationPriority.Service,
        bool applyRuntime = true,
        bool persistBoot = true)
    {
        var update = new RtlFeatureConfigurationUpdate
        {
            FeatureId = featureId,
            Priority = priority,
            Operation = RtlFeatureConfigurationOperation.ResetState
        };

        return ApplyUpdates([update], applyRuntime, persistBoot);
    }

    private static void PersistUpdatesInBootRegistry(IReadOnlyList<RtlFeatureConfigurationUpdate> updates)
    {
        foreach (var update in updates)
        {
            uint obfId = FeatureIdObfuscation.Obfuscate(update.FeatureId);
            string obfStr = obfId.ToString();
            bool isUserPolicy = update.Priority == RtlFeatureConfigurationPriority.UserPolicy;

            if (update.Operation.HasFlag(RtlFeatureConfigurationOperation.ResetState))
            {
                if (isUserPolicy)
                {
                    using var key = Registry.LocalMachine.OpenSubKey(UserPolicyOverridesPath, writable: true);
                    key?.DeleteValue(obfStr, throwOnMissingValue: false);
                }
                else
                {
                    string prioPath = $@"{OverridesRootPath}\{(uint)update.Priority}";
                    using var prioKey = Registry.LocalMachine.OpenSubKey(prioPath, writable: true);
                    prioKey?.DeleteSubKeyTree(obfStr, throwOnMissingSubKey: false);
                }
                continue;
            }

            if (isUserPolicy)
            {
                using var key = Registry.LocalMachine.CreateSubKey(UserPolicyOverridesPath, writable: true);
                key.SetValue(obfStr, (int)update.EnabledState, RegistryValueKind.DWord);
                continue;
            }

            string featurePath = $@"{OverridesRootPath}\{(uint)update.Priority}\{obfStr}";
            using var featureKey = Registry.LocalMachine.CreateSubKey(featurePath, writable: true);

            if (update.Operation.HasFlag(RtlFeatureConfigurationOperation.FeatureState))
            {
                featureKey.SetValue("EnabledState", (int)update.EnabledState, RegistryValueKind.DWord);
                featureKey.SetValue("EnabledStateOptions", (int)update.EnabledStateOptions, RegistryValueKind.DWord);
            }

            if (update.Operation.HasFlag(RtlFeatureConfigurationOperation.VariantState))
            {
                featureKey.SetValue("Variant", (int)update.Variant, RegistryValueKind.DWord);
                featureKey.SetValue("VariantPayloadKind", (int)update.VariantPayloadKind, RegistryValueKind.DWord);
                featureKey.SetValue("VariantPayload", unchecked((int)update.VariantPayload), RegistryValueKind.DWord);
            }
        }
    }

    private static uint ReadDword(RegistryKey key, string name, uint fallback)
    {
        var val = key.GetValue(name);
        return val switch
        {
            int i => unchecked((uint)i),
            uint u => u,
            long l => unchecked((uint)l),
            _ => fallback
        };
    }

    private static int? ReadNullableInt(RegistryKey key, string name)
    {
        var val = key.GetValue(name);
        return val switch
        {
            int i => i,
            uint u => unchecked((int)u),
            _ => null
        };
    }

    private static long? ReadNullableLong(RegistryKey key, string name)
    {
        var val = key.GetValue(name);
        return val switch
        {
            long l => l,
            int i => i,
            _ => null
        };
    }
}
