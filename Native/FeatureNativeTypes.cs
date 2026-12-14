using System.Runtime.InteropServices;

namespace WinRollout.Native;

public enum RtlFeatureConfigurationType : uint
{
    Boot = 0,
    Runtime = 1
}

public enum RtlFeatureEnabledState : uint
{
    Default = 0,
    Disabled = 1,
    Enabled = 2
}

public enum RtlFeatureConfigurationPriority : uint
{
    ImageDefault = 0,
    Ekb = 1,
    Safeguard = 2,
    ImageDefaultEditionOverride = 3,
    Service = 4,
    ServiceDynamic = 5,
    Dynamic = 6,
    User = 8,
    Security = 9,
    UserPolicy = 10,
    Test = 12,
    ImageOverride = 15
}

[Flags]
public enum RtlFeatureVariantPayloadKind : uint
{
    None = 0,
    Resident = 1,
    External = 2
}

[Flags]
public enum RtlFeatureConfigurationOperation : uint
{
    None = 0,
    FeatureState = 1,
    VariantState = 2,
    ResetState = 4
}

public enum RtlFeatureEnabledStateOptions : uint
{
    None = 0,
    WexpConfig = 1
}

[StructLayout(LayoutKind.Sequential)]
public struct RtlFeatureConfiguration
{
    public uint FeatureId;
    public uint CompactState;
    public uint VariantPayload;

    public RtlFeatureConfigurationPriority Priority
    {
        readonly get => (RtlFeatureConfigurationPriority)(CompactState & 0xFu);
        set => CompactState = (CompactState & 0xFFFFFFF0u) | ((uint)value & 0xFu);
    }

    public RtlFeatureEnabledState EnabledState
    {
        readonly get => (RtlFeatureEnabledState)((CompactState & 0x30u) >> 4);
        set => CompactState = (CompactState & 0xFFFFFFCFu) | (((uint)value & 0x3u) << 4);
    }

    public bool IsWexpConfiguration
    {
        readonly get => ((CompactState & 0x40u) >> 6) != 0;
        set => CompactState = value ? (CompactState | 0x40u) : (CompactState & ~0x40u);
    }

    public bool HasSubscriptions
    {
        readonly get => ((CompactState & 0x80u) >> 7) != 0;
        set => CompactState = value ? (CompactState | 0x80u) : (CompactState & ~0x80u);
    }

    public uint Variant
    {
        readonly get => (CompactState & 0x3F00u) >> 8;
        set => CompactState = (CompactState & 0xFFFFC0FFu) | ((value & 0x3Fu) << 8);
    }

    public RtlFeatureVariantPayloadKind VariantPayloadKind
    {
        readonly get => (RtlFeatureVariantPayloadKind)((CompactState & 0xC000u) >> 14);
        set => CompactState = (CompactState & 0xFFFF3FFFu) | (((uint)value & 0x3u) << 14);
    }
}

[StructLayout(LayoutKind.Sequential)]
public struct RtlFeatureConfigurationUpdate
{
    public uint FeatureId;
    public RtlFeatureConfigurationPriority Priority;
    public RtlFeatureEnabledState EnabledState;
    public RtlFeatureEnabledStateOptions EnabledStateOptions;
    public uint Variant;
    public RtlFeatureVariantPayloadKind VariantPayloadKind;
    public uint VariantPayload;
    public RtlFeatureConfigurationOperation Operation;
}
