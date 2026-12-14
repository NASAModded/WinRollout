using System.Text.Json;
using WinRollout.Native;

namespace WinRollout.Services;

public sealed class UserEnabledFeatureRecord
{
    public uint FeatureId { get; set; }
    public uint AppliedState { get; set; }
    public uint Priority { get; set; }
    public uint Variant { get; set; }
    public string Source { get; set; } = "WinRollout";
    public DateTime UpdatedUtc { get; set; } = DateTime.UtcNow;

    // Snapshot of Windows CFR metadata at the moment the user enabled the feature,
    // so we can detect when Windows Update / CFR officially rolls it out later.
    public string? BaselineFlightId { get; set; }
    public long? BaselineImpressionTime { get; set; }
    public string? BaselineBuildString { get; set; }
}

public sealed record GraduatedFeatureNotice(
    uint FeatureId,
    string DisplayName,
    string Reason,
    bool RedundantOverrideCleaned,
    bool NeedsElevatedCleanup);

/// <summary>
/// Persists a local ledger of every feature enabled or modified by the user through WinRollout
/// so they are always visible separately in the "My Enabled Features" menu—and automatically
/// detects when Microsoft officially rolls them out so they can graduate back to Windows Default.
/// </summary>
public static class UserEnabledFeatureStore
{
    private static readonly object SyncLock = new();
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public static string StorePath =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "WinRollout",
            "my-enabled-features.json");

    public static Dictionary<uint, UserEnabledFeatureRecord> LoadAll()
    {
        lock (SyncLock)
        {
            return LoadAllInternal();
        }
    }

    public static void RecordUpdates(
        IEnumerable<RtlFeatureConfigurationUpdate> updates,
        string source,
        IReadOnlyDictionary<uint, RegistryOverrideEntry>? currentCfrById = null,
        string? currentBuildString = null)
    {
        lock (SyncLock)
        {
            var map = LoadAllInternal();
            var now = DateTime.UtcNow;

            foreach (var u in updates)
            {
                if (u.Operation.HasFlag(RtlFeatureConfigurationOperation.ResetState))
                {
                    map.Remove(u.FeatureId);
                }
                else
                {
                    RegistryOverrideEntry? cfr = null;
                    currentCfrById?.TryGetValue(u.FeatureId, out cfr);

                    map[u.FeatureId] = new UserEnabledFeatureRecord
                    {
                        FeatureId = u.FeatureId,
                        AppliedState = (uint)u.EnabledState,
                        Priority = (uint)u.Priority,
                        Variant = u.Variant,
                        Source = source,
                        UpdatedUtc = now,
                        BaselineFlightId = cfr?.FlightId,
                        BaselineImpressionTime = cfr?.ImpressionTime,
                        BaselineBuildString = currentBuildString
                    };
                }
            }

            SaveInternal(map);
        }
    }

    public static void RemoveFeatures(IEnumerable<uint> featureIds)
    {
        lock (SyncLock)
        {
            var map = LoadAllInternal();
            bool changed = false;
            foreach (var id in featureIds)
                changed |= map.Remove(id);

            if (changed)
                SaveInternal(map);
        }
    }

    private static Dictionary<uint, UserEnabledFeatureRecord> LoadAllInternal()
    {
        try
        {
            if (!File.Exists(StorePath))
                return new Dictionary<uint, UserEnabledFeatureRecord>();

            var json = File.ReadAllText(StorePath);
            var list = JsonSerializer.Deserialize<List<UserEnabledFeatureRecord>>(json, JsonOptions);
            return list?.ToDictionary(x => x.FeatureId) ?? new Dictionary<uint, UserEnabledFeatureRecord>();
        }
        catch
        {
            return new Dictionary<uint, UserEnabledFeatureRecord>();
        }
    }

    private static void SaveInternal(Dictionary<uint, UserEnabledFeatureRecord> map)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(StorePath)!);
            var ordered = map.Values.OrderByDescending(x => x.UpdatedUtc).ToList();
            File.WriteAllText(StorePath, JsonSerializer.Serialize(ordered, JsonOptions));
        }
        catch
        {
            // Never crash UI on local ledger write failure
        }
    }
}
