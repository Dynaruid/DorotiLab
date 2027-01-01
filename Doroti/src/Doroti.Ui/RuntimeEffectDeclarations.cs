using System.Text.RegularExpressions;

namespace Doroti.Ui;

/// <summary>One float uniform of a runtime effect, as its source declares it.</summary>
internal sealed record RuntimeEffectUniform(string Name, string Type, int FloatCount, int ArrayLength)
{
    /// <summary>Floats the uniform takes from <see cref="FragmentShader.setFloat"/>.</summary>
    public int TotalFloats => checked(FloatCount * ArrayLength);

    /// <summary>The type as a descriptor spells it: <c>half</c> is <c>float</c>, an array carries its length.</summary>
    public string DescriptorType => ArrayLength == 1 ? Type : $"{Type}[{ArrayLength}]";
}

/// <summary>
/// The declarations of a runtime effect source. The loader that checks a packaged
/// program and the renderer that binds its floats read them here, so they cannot
/// disagree about which declarations count.
/// </summary>
internal static partial class RuntimeEffectDeclarations
{
    public static IReadOnlyList<RuntimeEffectUniform> ReadUniforms(string source) =>
        UniformRegex()
            .Matches(source)
            .Select(match =>
            {
                var type = match.Groups["type"].Value.Replace("half", "float", StringComparison.Ordinal);
                return new RuntimeEffectUniform(
                    match.Groups["name"].Value,
                    type,
                    FloatCount(type),
                    match.Groups["array"].Success ? int.Parse(match.Groups["array"].Value) : 1
                );
            })
            .ToArray();

    public static IReadOnlyList<string> ReadChildren(string source) =>
        ChildRegex().Matches(source).Select(match => match.Groups["name"].Value).ToArray();

    private static int FloatCount(string type) =>
        type switch
        {
            "float" => 1,
            "float2" => 2,
            "float3" => 3,
            "float4" => 4,
            "float2x2" => 4,
            "float3x3" => 9,
            "float4x4" => 16,
            _ => throw new NotSupportedException(
                $"Doroti runtime effects do not support uniform type '{type}'."
            ),
        };

    [GeneratedRegex(
        @"(?m)^\s*(?:layout\s*\([^)]*\)\s*)?uniform\s+(?<type>(?:float|half)(?:[234](?:x[234])?)?)\s+(?<name>[A-Za-z_]\w*)\s*(?:\[\s*(?<array>\d+)\s*\])?\s*;"
    )]
    private static partial Regex UniformRegex();

    [GeneratedRegex(@"(?m)^\s*uniform\s+shader\s+(?<name>[A-Za-z_]\w*)\s*;")]
    private static partial Regex ChildRegex();
}

/// <summary>
/// The uniforms and children a program was registered or generated with. The source is
/// held to it when the program is loaded, and the effect Skia compiles from that source
/// is held to it again before the first draw.
/// </summary>
internal sealed class FragmentProgramAbi
{
    public FragmentProgramAbi(
        IReadOnlyList<FrameworkShaderUniform> uniforms,
        IReadOnlyList<FrameworkShaderSampler> samplers
    )
    {
        ArgumentNullException.ThrowIfNull(uniforms);
        ArgumentNullException.ThrowIfNull(samplers);
        Uniforms = Array.AsReadOnly(uniforms.ToArray());
        Children = Array.AsReadOnly(
            samplers.OrderBy(sampler => sampler.Index).Select(sampler => sampler.Name).ToArray()
        );
        if (samplers.Select(sampler => sampler.Index).Order().SequenceEqual(Enumerable.Range(0, samplers.Count)) is false)
            throw new ArgumentException("Sampler indices must count up from 0.", nameof(samplers));
    }

    public IReadOnlyList<FrameworkShaderUniform> Uniforms { get; }

    public IReadOnlyList<string> Children { get; }

    /// <summary>Compares the declarations in a source with this ABI: names, order, types and child count.</summary>
    public void VerifySource(string source, string programName)
    {
        var uniforms = RuntimeEffectDeclarations
            .ReadUniforms(source)
            .Select(uniform => new FrameworkShaderUniform(uniform.Name, uniform.DescriptorType));
        if (!Uniforms.SequenceEqual(uniforms) || !Children.SequenceEqual(RuntimeEffectDeclarations.ReadChildren(source)))
            throw new InvalidDataException(
                $"Fragment program '{programName}' declares other uniforms or children than its registration: "
                    + $"expected [{Describe()}]."
            );
    }

    /// <summary>
    /// Compares what Skia compiled with this ABI. A declaration the text reader takes
    /// differently from the compiler would otherwise bind floats to the wrong uniform.
    /// </summary>
    public void VerifyCompiled(
        IReadOnlyList<string> compiledUniforms,
        IReadOnlyList<string> compiledChildren,
        string programName
    )
    {
        if (
            !Uniforms.Select(uniform => uniform.Name).SequenceEqual(compiledUniforms, StringComparer.Ordinal)
            || !Children.SequenceEqual(compiledChildren, StringComparer.Ordinal)
        )
            throw new InvalidDataException(
                $"Fragment program '{programName}' compiled to uniforms [{string.Join(", ", compiledUniforms)}] and children "
                    + $"[{string.Join(", ", compiledChildren)}], but is registered as [{Describe()}]."
            );
    }

    private string Describe() =>
        string.Join(", ", Uniforms.Select(uniform => $"{uniform.Type} {uniform.Name}").Concat(Children.Select(child => $"shader {child}")));
}
