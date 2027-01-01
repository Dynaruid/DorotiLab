using Doroti.Skia.Rendering.Generated;
using Doroti.Ui;

namespace Doroti.Skia.Rendering;

/// <summary>
/// Explicit resource descriptors owned by this package; no automatic assembly discovery.
/// Each program is generated from its WGSL source when the package is built; the hashes,
/// uniforms and children come from that build. The owner, the licence and the targets
/// are stated here.
/// </summary>
public static class RenderingShaderAssets
{
    private const string License = "BSD-3-Clause";

    // Implementation targets, not a claim of device validation.
    private static readonly string[] Targets = ["android", "windows", "ios", "macos", "maccatalyst", "linux", "web"];

    public static void Register()
    {
        var owner = typeof(RenderingShaderAssets).Assembly;
        FrameworkShaderManifest.Register(owner,
        [
            VariableBlurShader.Describe(owner, "Doroti/src/Doroti.Skia.Rendering/Shaders/variable_blur.wgsl", License, Targets),
            KawaseBlurShader.Describe(owner, "Doroti/src/Doroti.Skia.Rendering/Shaders/kawase_blur.wgsl", License, Targets),
            VariableBlurStageShader.Describe(owner, "Doroti/src/Doroti.Skia.Rendering/Shaders/variable_blur_stage.wgsl", License, Targets),
        ]);
    }
}
