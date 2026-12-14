using System.Runtime.InteropServices;

namespace WinRollout.Native;

internal static class NtdllInterop
{
    public const int StatusSuccess = 0x00000000;
    public const int StatusBufferTooSmall = unchecked((int)0xC0000023);
    public const int StatusAccessDenied = unchecked((int)0xC0000022);
    public const int StatusNotFound = unchecked((int)0xC0000225);
    public const int StatusNoMoreEntries = unchecked((int)0x8000001A);

    [DllImport("ntdll.dll")]
    public static unsafe extern int RtlQueryAllFeatureConfigurations(
        RtlFeatureConfigurationType featureConfigurationType,
        ulong* changeStamp,
        RtlFeatureConfiguration* featureConfigurations,
        ref nuint featureConfigurationCount);

    [DllImport("ntdll.dll")]
    public static extern int RtlQueryFeatureConfiguration(
        uint featureId,
        RtlFeatureConfigurationType featureConfigurationType,
        ref ulong changeStamp,
        out RtlFeatureConfiguration featureConfiguration);

    [DllImport("ntdll.dll")]
    public static extern ulong RtlQueryFeatureConfigurationChangeStamp();

    [DllImport("ntdll.dll")]
    public static extern int RtlSetFeatureConfigurations(
        ref ulong previousChangeStamp,
        RtlFeatureConfigurationType featureConfigurationType,
        [In] RtlFeatureConfigurationUpdate[] featureConfigurations,
        nuint featureConfigurationCount);

    [DllImport("ntdll.dll", CharSet = CharSet.Unicode)]
    public static extern int RtlCreateBootStatusDataFile(string? bootStatusPath);
}
