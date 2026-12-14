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
    private bool _isHeldBackCfr;
    private bool _isPendingReboot;
    private bool _isLockedByOs;
    private string? _flightId;
    private int _enabledCount;
    private int _presentCount;
    private int _disabledCount;
    private uint[] _presentFeatureIds = [];
    private uint[] _actionableFeatureIds = [];

    public KnownRolloutViewModel(KnownRolloutDefinition definition)
    {
        Definition = definition;
    }

    public string Name => Definition.Name;
    public string Description => Definition.Description;
    public string Category => Definition.Category;
    public string BuildLabel => Definition.BuildLabel;
    public string FeatureIdsText => PresentFeatureIds.Length > 0
        ? string.Join(", ", PresentFeatureIds)
        : string.Join(", ", Definition.FeatureIds);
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

    public bool IsHeldBackCfr
    {
        get => _isHeldBackCfr;
        set { if (_isHeldBackCfr != value) { _isHeldBackCfr = value; OnPropertyChanged(); OnPropertyChanged(nameof(StatusBadgeText)); } }
    }

    public bool IsPendingReboot
    {
        get => _isPendingReboot;
        set
        {
            if (_isPendingReboot != value)
            {
                _isPendingReboot = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(CanEnable));
                OnPropertyChanged(nameof(StatusBadgeText));
            }
        }
    }

    public bool IsLockedByOs
    {
        get => _isLockedByOs;
        set
        {
            if (_isLockedByOs != value)
            {
                _isLockedByOs = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(CanEnable));
                OnPropertyChanged(nameof(StatusBadgeText));
            }
        }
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

    public int PresentCount
    {
        get => _presentCount;
        set { if (_presentCount != value) { _presentCount = value; OnPropertyChanged(); OnPropertyChanged(nameof(StatusBadgeText)); } }
    }

    public int DisabledCount
    {
        get => _disabledCount;
        set { if (_disabledCount != value) { _disabledCount = value; OnPropertyChanged(); OnPropertyChanged(nameof(StatusBadgeText)); } }
    }

    public uint[] PresentFeatureIds
    {
        get => _presentFeatureIds;
        set { _presentFeatureIds = value; OnPropertyChanged(); OnPropertyChanged(nameof(FeatureIdsText)); }
    }

    public uint[] ActionableFeatureIds
    {
        get => _actionableFeatureIds;
        set { _actionableFeatureIds = value; OnPropertyChanged(); OnPropertyChanged(nameof(CanEnable)); }
    }

    public bool IsEnabled => EffectiveState == RtlFeatureEnabledState.Enabled;
    public bool CanEnable => !IsEnabled && !IsPendingReboot && !IsLockedByOs && ActionableFeatureIds.Length > 0;

    public string PriorityText => EffectivePriority.HasValue
        ? $"{EffectivePriority.Value} ({(uint)EffectivePriority.Value})"
        : "Not overridden";

    public string FlightBadgeText => string.IsNullOrWhiteSpace(FlightId) ? string.Empty : FlightId;

    public string StatusBadgeText
    {
        get
        {
            int total = PresentCount > 0 ? PresentCount : Definition.FeatureIds.Length;
            if (IsEnabled)
                return "Enabled";
            if (IsPendingReboot)
                return "Pending Reboot";
            if (IsLockedByOs)
                return EffectivePriority.HasValue ? $"Locked by OS ({EffectivePriority.Value})" : "Locked by OS";
            if (EnabledCount > 0 && EnabledCount < total)
            {
                if (IsHeldBackCfr)
                    return $"Partial ({EnabledCount}/{total}) · Held Back (CFR)";
                if (DisabledCount > 0)
                    return $"Partial ({EnabledCount}/{total}) · {DisabledCount} Disabled";
                return $"Partial ({EnabledCount}/{total})";
            }
            if (IsHeldBackCfr)
                return "Held Back (CFR)";
            if (EffectiveState == RtlFeatureEnabledState.Disabled || DisabledCount > 0)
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

    public bool IsLockedByOs =>
        EffectiveState == RtlFeatureEnabledState.Disabled &&
        (EffectivePriority == RtlFeatureConfigurationPriority.Security ||
         EffectivePriority == RtlFeatureConfigurationPriority.ImageOverride);

    public bool IsPendingReboot =>
        !IsEnabled && BootState == RtlFeatureEnabledState.Enabled;

    public bool IsHeldBackCfr =>
        HasCfrEntry && CfrState == RtlFeatureEnabledState.Disabled && EffectiveState != RtlFeatureEnabledState.Enabled && !IsLockedByOs;

    public bool IsEnabled => EffectiveState == RtlFeatureEnabledState.Enabled;
    public bool CanEnable => !IsEnabled && !IsPendingReboot && !IsLockedByOs;

    public string StateLabel => EffectiveState switch
    {
        RtlFeatureEnabledState.Enabled => "Enabled",
        _ when IsPendingReboot => "Pending Reboot (Enabled)",
        RtlFeatureEnabledState.Disabled when IsLockedByOs => $"Locked Disabled ({EffectivePriority})",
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
