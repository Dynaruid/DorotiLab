using System.Buffers.Binary;
using Doroti.Ui;

namespace Doroti.Host.Web;

/// <summary>Bounded WOFF1 to SFNT normalization, independent of native decoder support.</summary>
public static class BrowserFontData
{
    public const int MaximumBytes = WoffFontData.MaximumBytes;
    /// <summary>Probe the actual browser Skia build rather than infer support from a native host.</summary>
    public static bool CanUseWoff2Directly(byte[] bytes)
    {
        if (!OperatingSystem.IsBrowser() || !bytes.AsSpan().StartsWith("wOF2"u8)) return false;
        if (bytes.Length < 48 || bytes.Length > MaximumBytes
            || BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(8)) != bytes.Length
            || BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(16)) is < 12 or > MaximumBytes)
            throw new InvalidDataException("Invalid WOFF2 length/output size.");
        using var data = SkiaSharp.SKData.CreateCopy(bytes);
        using var face = SkiaSharp.SKTypeface.FromData(data);
        return face is { GlyphCount: > 0 };
    }

    public static byte[] Normalize(byte[] data)
    {
        if (data.Length < 12 || data.Length > MaximumBytes) throw new InvalidDataException("Font length is invalid (12 bytes to 30 MB required).");
        if (CanUseWoff2Directly(data)) return data;
        if (data.AsSpan().StartsWith("wOFF"u8)) return WoffFontData.Decode(data);
        if (!(data.AsSpan().StartsWith("OTTO"u8) || data.AsSpan().StartsWith("true"u8)
            || data.AsSpan().StartsWith("ttcf"u8) || BinaryPrimitives.ReadUInt32BigEndian(data) == 0x00010000))
            throw new InvalidDataException("Unrecognized font signature (possibly an HTML fallback response).");
        return data;
    }
}
