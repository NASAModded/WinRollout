using System.Buffers.Binary;
using System.Numerics;

namespace WinRollout.Native;

/// <summary>
/// Implements the exact feature ID obfuscation used by Windows' Feature Management
/// boot override registry store (HKLM\SYSTEM\CurrentControlSet\Control\FeatureManagement\Overrides).
/// </summary>
public static class FeatureIdObfuscation
{
    public static uint Obfuscate(uint featureId)
    {
        uint swapped = BinaryPrimitives.ReverseEndianness(featureId ^ 0x74161A4Eu);
        // RotateRight by -1 == RotateLeft by 1
        return BitOperations.RotateLeft(swapped ^ 0x8FB23D4Fu, 1) ^ 0x833EA8FFu;
    }

    public static uint Deobfuscate(uint obfuscatedId)
    {
        uint rotated = BitOperations.RotateRight(obfuscatedId ^ 0x833EA8FFu, 1) ^ 0x8FB23D4Fu;
        return BinaryPrimitives.ReverseEndianness(rotated) ^ 0x74161A4Eu;
    }
}
