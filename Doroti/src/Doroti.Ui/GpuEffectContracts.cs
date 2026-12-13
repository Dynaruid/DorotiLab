using System.Security.Cryptography;

namespace Doroti.Ui;

/// <summary>How an executor samples the captured input texture.</summary>
public enum GpuEffectInputFilter { Nearest, Linear }

/// <summary>An immutable, build-validated effect variant. Raw GPU objects are host-owned.</summary>
public sealed class GpuEffectProgram
{
    public const int MaxInputMipLevels = 12;
    private readonly Dictionary<string, GpuEffectVariant> _variants;
    public const int AbiVersion = 1;
    public string AssetId { get; }
    public string EntryPoint => _variants.Values.First().EntryPoint;
    public string Profile => _variants.Keys.First();
    public string ContentHash { get; }
    public int ParameterByteCount { get; }
    /// <summary>Minification and magnification filter of the input sampler.</summary>
    public GpuEffectInputFilter InputFilter { get; }
    /// <summary>Requested input mip levels. One keeps the single captured level.</summary>
    public int InputMipLevels { get; }
    public ReadOnlySpan<byte> Vertex => _variants.Values.First().Vertex;
    public ReadOnlySpan<byte> Fragment => _variants.Values.First().Fragment;

    public GpuEffectProgram(string assetId, string profile, string entryPoint,
        ReadOnlySpan<byte> vertex, ReadOnlySpan<byte> fragment, int parameterByteCount = 0)
        : this(assetId, parameterByteCount, new GpuEffectVariant(profile, entryPoint, vertex, fragment)) { }

    public GpuEffectProgram(string assetId, int parameterByteCount, params GpuEffectVariant[] variants)
        : this(assetId, parameterByteCount, GpuEffectInputFilter.Nearest, 1, variants) { }

    public GpuEffectProgram(string assetId, int parameterByteCount, GpuEffectInputFilter inputFilter,
        int inputMipLevels, params GpuEffectVariant[] variants)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(assetId);
        if (variants.Length == 0) throw new ArgumentException("A program requires at least one variant.");
        _variants = variants.ToDictionary(v => v.Profile, StringComparer.Ordinal);
        AssetId = assetId;
        ArgumentOutOfRangeException.ThrowIfNegative(parameterByteCount);
        ParameterByteCount = parameterByteCount;
        if (!Enum.IsDefined(inputFilter)) throw new ArgumentOutOfRangeException(nameof(inputFilter));
        if (inputMipLevels is < 1 or > MaxInputMipLevels) throw new ArgumentOutOfRangeException(nameof(inputMipLevels));
        InputFilter = inputFilter;
        InputMipLevels = inputMipLevels;
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(System.Text.Encoding.UTF8.GetBytes($"{AbiVersion}\0{parameterByteCount}\0"));
        // Default input sampling adds nothing, so earlier programs keep their cache keys.
        if (inputFilter != GpuEffectInputFilter.Nearest || inputMipLevels != 1)
            hash.AppendData(System.Text.Encoding.UTF8.GetBytes($"input\0{(int)inputFilter}\0{inputMipLevels}\0"));
        foreach (var variant in _variants.Values.OrderBy(v => v.Profile, StringComparer.Ordinal))
        {
            hash.AppendData(System.Text.Encoding.UTF8.GetBytes($"{variant.Profile}\0{variant.EntryPoint}\0{variant.BindingMetadata}\0"));
            hash.AppendData(variant.Vertex);
            hash.AppendData(variant.Fragment);
        }
        ContentHash = Convert.ToHexStringLower(hash.GetHashAndReset());
    }

    /// <summary>Levels an executor builds for a capture of this size, never more than its full chain.</summary>
    public int ResolveInputMipLevels(int width, int height) =>
        Math.Min(InputMipLevels, 1 + (int)Math.Floor(Math.Log2(Math.Max(1, Math.Max(width, height)))));

    /// <summary>Capture, output and mip bytes of one RGBA8 draw. <paramref name="separateMipTexture"/>
    /// is for executors that copy the capture into their own mipmapped texture.</summary>
    public long EstimateTextureBytes(int width, int height, bool separateMipTexture)
    {
        long level = checked((long)width * height * 4);
        if (ResolveInputMipLevels(width, height) <= 1) return level * 2;
        return level * 2 + (separateMipTexture ? level + (level + 2) / 3 : (level + 2) / 3);
    }

    public GpuEffectVariant GetVariant(string profile) => _variants.TryGetValue(profile, out var variant)
        ? variant : throw new PlatformNotSupportedException($"Effect '{AssetId}' has no '{profile}' variant.");
}

public sealed class GpuEffectVariant
{
    private readonly byte[] _vertex, _fragment;
    public string Profile { get; }
    public string EntryPoint { get; }
    public string BindingMetadata { get; }
    public ReadOnlySpan<byte> Vertex => _vertex;
    public ReadOnlySpan<byte> Fragment => _fragment;
    public GpuEffectVariant(string profile, string entryPoint, ReadOnlySpan<byte> vertex,
        ReadOnlySpan<byte> fragment, string bindingMetadata = "{}")
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(profile);
        ArgumentException.ThrowIfNullOrWhiteSpace(entryPoint);
        if (vertex.IsEmpty || fragment.IsEmpty) throw new ArgumentException("Shader variants must not be empty.");
        Profile = profile;
        EntryPoint = entryPoint;
        BindingMetadata = bindingMetadata;
        _vertex = vertex.ToArray();
        _fragment = fragment.ToArray();
    }
}

/// <summary>Generated serializers copy their explicitly laid-out uniform bytes here.</summary>
public sealed class GpuEffectParameters
{
    private readonly byte[] _bytes;
    public static GpuEffectParameters Empty { get; } = new([]);
    public ReadOnlySpan<byte> Bytes => _bytes;
    public float Time { get; }
    public float DeltaTime { get; }
    public GpuEffectParameters(ReadOnlySpan<byte> bytes, float time = 0, float deltaTime = 0)
    {
        if (!float.IsFinite(time) || !float.IsFinite(deltaTime) || time < 0 || deltaTime < 0)
            throw new ArgumentOutOfRangeException(nameof(time), "Effect timing must be finite and nonnegative.");
        _bytes = bytes.ToArray(); Time = time; DeltaTime = deltaTime;
    }
    public GpuEffectParameters WithFrameTiming(float time, float deltaTime) => new(_bytes, time, deltaTime);
}

internal sealed record SceneGpuEffectPayload(GpuEffectProgram Program,
    GpuEffectParameters Parameters, Offset Offset, Rect Bounds, bool IsBackdrop);
