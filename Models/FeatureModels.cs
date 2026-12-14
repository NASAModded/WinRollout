using System.ComponentModel;
using System.Runtime.CompilerServices;
using WinRollout.Native;

namespace WinRollout.Models;

public sealed class KnownRolloutDefinition
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string Description { get; init; }
    public required string Category { get; init; }
    public required int MinBuild { get; init; }
    public int MaxBuild { get; init; } = int.MaxValue;
    public required uint[] FeatureIds { get; init; }
    public uint Variant { get; init; }
    public bool RequiresExplorerRestart { get; init; }
    public bool RequiresReboot { get; init; }
    public string BuildLabel { get; init; } = "Windows 11";
}

public sealed class KnownRolloutViewModel : INotifyPropertyChanged
{
    public KnownRolloutDefinition Definition { get; }

    private RtlFeatureEnabledState _effectiveState;
    private RtlFeatureConfigurationPriority? _effectivePriority;
    private bool _isPresentInKernel;
    private bool _isPresentInCfr;
    private string? _flightId;
    private int _enabledCount;

    public KnownRolloutViewModel(KnownRolloutDefinition definition)
    {
        Definition = definition;
    }

    public string Name => Definition.Name;
    public string Description => Definition.Description;
    public string Category => Definition.Category;
    public string BuildLabel => Definition.BuildLabel;
    public string FeatureIdsText => string.Join(", ", Definition.FeatureIds);
    public bool RequiresExplorerRestart => Definition.RequiresExplorerRestart;
    public bool RequiresReboot => Definition.RequiresReboot;

    public string ApplyHint => Definition.RequiresReboot
        ? "Reboot recommended"
        : Definition.RequiresExplorerRestart
            ? "Restart Explorer to see immediately"
            : "Applies immediately";

    public RtlFeatureEnabledState EffectiveState
    {
        get => _effectiveState;
        set
        {
            if (_effectiveState != value)
            {
                _effectiveState = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(IsEnabled));
                OnPropertyChanged(nameof(CanEnable));
                OnPropertyChanged(nameof(StatusBadgeText));
            }
        }
    }

    public RtlFeatureConfigurationPriority? EffectivePriority
    {
        get => _effectivePriority;
        set
        {
            if (_effectivePriority != value)
            {
                _effectivePriority = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(PriorityText));
            }
        }
    }

    public bool IsPresentInKernel
    {
        get => _isPresentInKernel;
        set { if (_isPresentInKernel != value) { _isPresentInKernel = value; OnPropertyChanged(); OnPropertyChanged(nameof(StatusBadgeText)); } }
    }

    public bool IsPresentInCfr
    {
        get => _isPresentInCfr;
        set { if (_isPresentInCfr != value) { _isPresentInCfr = value; OnPropertyChanged(); OnPropertyChanged(nameof(StatusBadgeText)); } }
    }

    public string? FlightId
    {
        get => _flightId;
        set { if (_flightId != value) { _flightId = value; OnPropertyChanged(); OnPropertyChanged(nameof(FlightBadgeText)); } }
    }

    public int EnabledCount
    {
        get => _enabledCount;
        set { if (_enabledCount != value) { _enabledCount = value; OnPropertyChanged(); OnPropertyChanged(nameof(StatusBadgeText)); } }
    }

    public bool IsEnabled => EffectiveState == RtlFeatureEnabledState.Enabled;
    public bool CanEnable => !IsEnabled;

    public string PriorityText => EffectivePriority.HasValue
        ? $"{EffectivePriority.Value} ({(uint)EffectivePriority.Value})"
        : "Not overridden";

    public string FlightBadgeText => string.IsNullOrWhiteSpace(FlightId) ? string.Empty : FlightId;

    public string StatusBadgeText
    {
        get
        {
            if (EffectiveState == RtlFeatureEnabledState.Enabled)
            {
                return Definition.FeatureIds.Length > 1 && EnabledCount < Definition.FeatureIds.Length
                    ? $"Partial ({EnabledCount}/{Definition.FeatureIds.Length})"
                    : "Enabled";
            }
            if (EffectiveState == RtlFeatureEnabledState.Disabled && IsPresentInCfr)
                return "Held Back (CFR)";
            if (EffectiveState == RtlFeatureEnabledState.Disabled)
                return "Disabled";
            return "Default (Build)";
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public sealed class LiveFeatureItem
{
    public uint FeatureId { get; init; }
    public string? KnownName { get; init; }
    public string? DocumentedSymbolName { get; init; }
    public string? KnownCategory { get; init; }
    public RtlFeatureEnabledState RuntimeState { get; init; }
    public RtlFeatureConfigurationPriority? RuntimePriority { get; init; }
    public RtlFeatureEnabledState? BootState { get; init; }
    public RtlFeatureConfigurationPriority? BootPriority { get; init; }
    public uint Variant { get; init; }
    public bool IsWexp { get; init; }
    public bool HasCfrEntry { get; init; }
    public RtlFeatureEnabledState? CfrState { get; init; }
    public string? FlightId { get; init; }
    public bool HasUserOverride { get; init; }
    public bool EnabledByUser { get; init; }
    public string? UserOriginLabel { get; init; }
    public RtlFeatureConfigurationPriority? TrackedPriority { get; init; }

    public bool HasDocumentedName => !string.IsNullOrWhiteSpace(KnownName) || !string.IsNullOrWhiteSpace(DocumentedSymbolName);

    public string DisplayTitle => !string.IsNullOrWhiteSpace(KnownName)
        ? $"{KnownName} ({FeatureId})"
        : !string.IsNullOrWhiteSpace(DocumentedSymbolName)
            ? $"{DocumentedSymbolName} ({FeatureId})"
            : $"Undocumented Feature ({FeatureId})";

    public string SymbolSubtitle => !string.IsNullOrWhiteSpace(DocumentedSymbolName)
        ? DocumentedSymbolName
        : "Not yet documented in public symbols";

    public RtlFeatureEnabledState EffectiveState =>
        RuntimePriority.HasValue ? RuntimeState : (BootState ?? RtlFeatureEnabledState.Default);

    public RtlFeatureConfigurationPriority EffectivePriority =>
        RuntimePriority ?? BootPriority ?? RtlFeatureConfigurationPriority.ImageDefault;

    public bool IsHeldBackCfr =>
        HasCfrEntry && CfrState == RtlFeatureEnabledState.Disabled && EffectiveState != RtlFeatureEnabledState.Enabled;

    public bool IsEnabled => EffectiveState == RtlFeatureEnabledState.Enabled;
    public bool CanEnable => !IsEnabled;

    public string StateLabel => EffectiveState switch
    {
        RtlFeatureEnabledState.Enabled => "Enabled",
        RtlFeatureEnabledState.Disabled => HasCfrEntry ? "Held Back (CFR)" : "Disabled",
        _ => "Default"
    };

    public string PriorityLabel => $"{EffectivePriority} ({(uint)EffectivePriority})";
    public string FlightLabel => string.IsNullOrWhiteSpace(FlightId) ? "—" : FlightId;
    public string VariantLabel => Variant == 0 ? "Default" : $"Variant {Variant}";
    public string OriginBadgeText => string.IsNullOrWhiteSpace(UserOriginLabel) ? PriorityLabel : UserOriginLabel;
}

public sealed class FeatureBackupItem
{
    public uint FeatureId { get; set; }
    public uint Priority { get; set; }
    public uint EnabledState { get; set; }
    public uint EnabledStateOptions { get; set; }
    public uint Variant { get; set; }
    public uint VariantPayloadKind { get; set; }
    public uint VariantPayload { get; set; }
    public string? FlightId { get; set; }
}

public sealed class FeatureBackupSnapshot
{
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    public string BuildString { get; set; } = string.Empty;
    public string DisplayVersion { get; set; } = string.Empty;
    public List<FeatureBackupItem> Overrides { get; set; } = [];
}
