using System.Collections.Concurrent;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using Doroti.Runtime;

namespace Doroti.Ui;

public sealed record FrameworkShaderUniform(string Name, string Type);

public sealed record FrameworkShaderSampler(string Name, int Index);

/// <summary>
/// How a build made the packaged program of a descriptor from its WGSL source.
/// <paramref name="PackagedSha256"/> and <paramref name="PackagedLength"/> describe the
/// embedded bytes the loader reads; <paramref name="DefinitionSha256"/> is the effect
/// definition the compiler was given; <paramref name="Usage"/> is <c>paint</c> or
/// <c>image-filter</c>.
/// </summary>
public sealed record FrameworkShaderGeneration(
    string Compiler,
    string DefinitionSha256,
    string PackagedSha256,
    int PackagedLength,
    string Usage
);

/// <summary>
/// A packaged framework shader. Two versions of the descriptor exist and are told
/// apart by <see cref="Generation"/>:
/// <list type="bullet">
/// <item>v1, no generation: <see cref="AdaptedSourcePath"/> is a program written by hand
/// and <see cref="AdaptedSourceSha256"/> is the hash of the packaged bytes.</item>
/// <item>v2, with a generation: <see cref="AdaptedSourcePath"/> is the WGSL source,
/// <see cref="AdaptedSourceSha256"/> is the hash of what the compiler read from it and
/// its common files, and the packaged bytes have their own hash in the generation.</item>
/// </list>
/// </summary>
public sealed record FrameworkShaderAsset(
    string Id,
    string? FlutterAssetKey,
    string? FlutterSourcePath,
    string? FlutterSourceSha256,
    string AdaptedSourcePath,
    string AdaptedSourceSha256,
    string OwningAssembly,
    string EmbeddedResourceName,
    IReadOnlyList<FrameworkShaderUniform> Uniforms,
    IReadOnlyList<FrameworkShaderSampler> Samplers,
    string License,
    IReadOnlyList<string> TargetSupport,
    FrameworkShaderGeneration? Generation = null
)
{
    /// <summary>The hash the loader holds the embedded bytes to, in either version.</summary>
    public string PackagedSha256 => Generation?.PackagedSha256 ?? AdaptedSourceSha256;

    /// <summary>The descriptor version this asset is written in.</summary>
    public string SchemaVersion =>
        Generation is null ? FrameworkShaderManifest.HandWrittenSchemaVersion : FrameworkShaderManifest.SchemaVersion;
}

/// <summary>
/// Explicit shader descriptor registry shared by package owners and GPU hosts.
/// Optional source pins describe the Flutter reference; Doroti-original shaders have
/// no Flutter reference. The packaged hash protects the Doroti artifact that is
/// actually loaded at runtime; a generated descriptor also records the WGSL source
/// and definition it was made from.
/// </summary>
public static class FrameworkShaderManifest
{
    /// <summary>Descriptors generated from WGSL, with separate source and packaged hashes.</summary>
    public const string SchemaVersion = "doroti.framework-shader-manifest/v2";

    /// <summary>Descriptors of programs written by hand, whose one hash is the packaged bytes.</summary>
    public const string HandWrittenSchemaVersion = "doroti.framework-shader-manifest/v1";

    private static readonly object Gate = new();
    private static readonly Dictionary<string, FrameworkShaderAsset> Registered = new(StringComparer.Ordinal);

    public static IReadOnlyList<FrameworkShaderAsset> Assets
    {
        get { lock (Gate) return Array.AsReadOnly(Registered.Values.OrderBy(asset => asset.Id, StringComparer.Ordinal).ToArray()); }
    }

    /// <summary>Atomically register frozen descriptors with their actual embedded-resource assembly.</summary>
    public static void Register(Assembly owner, IEnumerable<FrameworkShaderAsset> descriptors)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(descriptors);
        var ownerName = owner.GetName().Name;
        var frozen = descriptors.Select(asset =>
        {
            ArgumentNullException.ThrowIfNull(asset);
            ArgumentException.ThrowIfNullOrWhiteSpace(asset.Id);
            if (!string.Equals(asset.OwningAssembly, ownerName, StringComparison.Ordinal))
                throw new InvalidOperationException($"Shader '{asset.Id}' has a different resource owner.");
            if (!IsSha256(asset.AdaptedSourceSha256))
                throw new ArgumentException($"Shader '{asset.Id}' has an invalid SHA256.");
            if (asset.Generation is { } generation)
            {
                if (!IsSha256(generation.PackagedSha256) || !IsSha256(generation.DefinitionSha256))
                    throw new ArgumentException($"Shader '{asset.Id}' has an invalid generated SHA256.");
                if (generation.PackagedLength <= 0)
                    throw new ArgumentException($"Shader '{asset.Id}' has no packaged length.");
                if (generation.Usage is not ("paint" or "image-filter"))
                    throw new ArgumentException($"Shader '{asset.Id}' has an unknown usage '{generation.Usage}'.");
                ArgumentException.ThrowIfNullOrWhiteSpace(generation.Compiler);
            }
            ArgumentException.ThrowIfNullOrWhiteSpace(asset.EmbeddedResourceName);
            // Rejects sampler indices that do not count up from 0 before anything is registered.
            _ = new FragmentProgramAbi(asset.Uniforms, asset.Samplers);
            return asset with
            {
                Uniforms = Array.AsReadOnly(asset.Uniforms.ToArray()),
                Samplers = Array.AsReadOnly(asset.Samplers.ToArray()),
                TargetSupport = Array.AsReadOnly(asset.TargetSupport.ToArray()),
            };
        }).ToArray();
        var batch = new Dictionary<string, FrameworkShaderAsset>(StringComparer.Ordinal);
        foreach (var asset in frozen)
        {
            if (batch.TryGetValue(asset.Id, out var previous) && !Equivalent(previous, asset))
                throw new InvalidOperationException($"Conflicting shader descriptor '{asset.Id}'.");
            batch[asset.Id] = asset;
        }
        lock (Gate)
        {
            foreach (var asset in batch.Values)
                if (Registered.TryGetValue(asset.Id, out var previous) && !Equivalent(previous, asset))
                    throw new InvalidOperationException($"Shader '{asset.Id}' was registered with another owner, hash or ABI.");
            FrameworkShaderLoader.RegisterResourceOwner(owner);
            foreach (var asset in batch.Values) Registered.TryAdd(asset.Id, asset);
        }
    }

    private static bool IsSha256(string value) =>
        value is { Length: 64 } && value.All(character => char.IsAsciiHexDigit(character) && !char.IsAsciiLetterUpper(character));

    private static bool Equivalent(FrameworkShaderAsset left, FrameworkShaderAsset right) =>
        left with { Uniforms = right.Uniforms, Samplers = right.Samplers, TargetSupport = right.TargetSupport } == right &&
        left.Uniforms.SequenceEqual(right.Uniforms) && left.Samplers.SequenceEqual(right.Samplers) &&
        left.TargetSupport.SequenceEqual(right.TargetSupport);

    public static FrameworkShaderAsset Get(string id)
    {
        lock (Gate) return Registered.TryGetValue(id, out var asset) ? asset :
            throw new KeyNotFoundException($"Shader '{id}' has no explicit owner registration.");
    }
}

public sealed record FrameworkShaderDiagnostic(
    string Code,
    string AssetId,
    string Message,
    Exception? Error = null
);

/// <summary>
/// Shared loader for embedded framework runtime-effect assets, with synchronous
/// renderer access and the existing asynchronous framework API.
/// It verifies the packaged bytes and ABI before exposing a FragmentProgram. A failed
/// load is reported through diagnostics and never converted into a transparent effect.
/// </summary>
public static partial class FrameworkShaderLoader
{
    private static readonly ConcurrentDictionary<string, Assembly> ResourceOwners = new(
        StringComparer.Ordinal
    );

    /// <summary>Register an embedded-resource owner using typeof(Owner).Assembly before loading its shaders.</summary>
    public static void RegisterResourceOwner(Assembly assembly)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        var name =
            assembly.GetName().Name
            ?? throw new ArgumentException(
                "A resource owner must have an assembly name.",
                nameof(assembly)
            );
        if (!ReferenceEquals(ResourceOwners.GetOrAdd(name, assembly), assembly))
        {
            throw new InvalidOperationException(
                $"Shader resource owner '{name}' is already registered by another assembly."
            );
        }
    }

    private static readonly ConcurrentDictionary<string, Lazy<Task<FragmentProgram>>> ProgramCache =
        new(StringComparer.Ordinal);
    private static readonly ConcurrentQueue<FrameworkShaderDiagnostic> DiagnosticLog = [];

    public static event Action<FrameworkShaderDiagnostic>? Diagnostic;

    public static IReadOnlyList<FrameworkShaderDiagnostic> Diagnostics => DiagnosticLog.ToArray();

    public static Future<FragmentProgram> LoadProgram(string assetId) =>
        Future<FragmentProgram>.fromTask(GetProgramTask(assetId));

    // Embedded assembly bytes are loaded synchronously, so this cached task is
    // already completed (or faulted). Never route external I/O through this path.
    internal static FragmentProgram LoadEmbeddedProgram(string assetId) =>
        GetProgramTask(assetId).GetAwaiter().GetResult();

    private static Task<FragmentProgram> GetProgramTask(string assetId) =>
        ProgramCache
            .GetOrAdd(
                assetId,
                static id => new Lazy<Task<FragmentProgram>>(
                    () => CreateProgramTask(FrameworkShaderManifest.Get(id)),
                    LazyThreadSafetyMode.ExecutionAndPublication
                )
            )
            .Value;

    /// <summary>Starts an asset load and observes both completion and failure.</summary>
    public static void BeginLoad(
        string assetId,
        Action<FragmentProgram> onReady,
        Action<Exception>? onError = null
    )
    {
        ArgumentNullException.ThrowIfNull(onReady);
        _ = ObserveLoadAsync(assetId, onReady, onError);
    }

    internal static void ClearForValidation() => ProgramCache.Clear();

    private static async Task ObserveLoadAsync(
        string assetId,
        Action<FragmentProgram> onReady,
        Action<Exception>? onError
    )
    {
        try
        {
            onReady(await LoadProgram(assetId).asTask().ConfigureAwait(false));
        }
        catch (Exception error)
        {
            Publish(
                new FrameworkShaderDiagnostic(
                    "DOROTI_SHADER_ASSET_LOAD_FAILED",
                    assetId,
                    $"Framework shader asset '{assetId}' could not be loaded or its ABI verified.",
                    error
                )
            );
            if (onError is not null)
            {
                try
                {
                    onError(error);
                }
                catch (Exception callbackError)
                {
                    Publish(
                        new FrameworkShaderDiagnostic(
                            "DOROTI_SHADER_ASSET_ERROR_CALLBACK_FAILED",
                            assetId,
                            "The framework shader error callback failed while reporting the original load error.",
                            callbackError
                        )
                    );
                }
            }
        }
    }

    private static Task<FragmentProgram> CreateProgramTask(FrameworkShaderAsset asset)
    {
        try
        {
            return Task.FromResult(LoadPackagedProgram(asset));
        }
        catch (Exception error)
        {
            // Preserve faulted-task behavior for LoadProgram/BeginLoad callers.
            return Task.FromException<FragmentProgram>(error);
        }
    }

    private static FragmentProgram LoadPackagedProgram(FrameworkShaderAsset asset)
    {
        var assembly = ResolveAssembly(asset.OwningAssembly);
        using var stream =
            assembly.GetManifestResourceStream(asset.EmbeddedResourceName)
            ?? throw new InvalidDataException(
                $"Framework shader '{asset.Id}' is missing embedded resource '{asset.EmbeddedResourceName}'."
            );
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        var bytes = buffer.ToArray();
        // Either version of the descriptor names the hash of these bytes; a generated
        // one keeps the hash of its WGSL source apart from it.
        if (asset.Generation is { } generation && generation.PackagedLength != bytes.Length)
        {
            throw new InvalidDataException(
                $"Framework shader '{asset.Id}' packaged length mismatch: expected {generation.PackagedLength}, got {bytes.Length}."
            );
        }

        var packagedHash = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        if (!string.Equals(packagedHash, asset.PackagedSha256, StringComparison.Ordinal))
        {
            throw new InvalidDataException(
                $"Framework shader '{asset.Id}' packaged hash mismatch: expected {asset.PackagedSha256}, got {packagedHash}."
            );
        }

        var source = Encoding.UTF8.GetString(bytes);
        if (string.IsNullOrWhiteSpace(source))
        {
            throw new InvalidDataException($"Framework shader '{asset.Id}' is empty.");
        }

        try
        {
            // The same declarations the renderer binds floats by, held to the descriptor;
            // the renderer holds the effect Skia compiles to it once more.
            return FragmentProgram.fromRegisteredSource(
                source,
                asset.FlutterAssetKey ?? asset.Id,
                new FragmentProgramAbi(asset.Uniforms, asset.Samplers)
            );
        }
        catch (Exception error) when (error is InvalidDataException or NotSupportedException)
        {
            throw new InvalidDataException(
                $"Framework shader '{asset.Id}' uniform/sampler ABI drifted from the manifest.",
                error
            );
        }
    }

    private static Assembly ResolveAssembly(string name) =>
        ResourceOwners.TryGetValue(name, out var assembly)
            ? assembly
            : throw new InvalidOperationException(
                $"Shader resource owner '{name}' is not registered. Call FrameworkShaderLoader.RegisterResourceOwner(typeof(Owner).Assembly) before loading it."
            );

    private static void Publish(FrameworkShaderDiagnostic diagnostic)
    {
        DiagnosticLog.Enqueue(diagnostic);
        try
        {
            Diagnostic?.Invoke(diagnostic);
        }
        catch
        {
            // Diagnostics must not hide the original asset failure.
        }
    }
}
