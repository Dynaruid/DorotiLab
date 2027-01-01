using Doroti.Framework.Widgets.Generated;
using Doroti.Ui;

namespace Doroti.Framework.Widgets;

/// <summary>
/// Explicit resource descriptors owned by this package; no automatic assembly discovery.
/// The program is generated from its WGSL source when the package is built; the hashes,
/// uniforms and children come from that build. The Flutter reference it was ported from,
/// the licence and the targets are stated here.
/// </summary>
public static class WidgetsShaderAssets
{
    public static void Register()
    {
        var owner = typeof(WidgetsShaderAssets).Assembly;
        FrameworkShaderManifest.Register(owner,
        [
            StretchEffectShader.Describe(
                owner,
                sourcePath: "Doroti/src/Doroti.Framework.Widgets/Shaders/stretch_effect.wgsl",
                license: "BSD-3-Clause",
                targetSupport: ["android", "windows", "maccatalyst", "web"],
                flutterAssetKey: "shaders/stretch_effect.frag",
                flutterSourcePath: "packages/flutter/lib/src/widgets/shaders/stretch_effect.frag",
                flutterSourceSha256: "704a646ce01cebbc525fc4801c7fef3d4fc5c7ed36e3270c73b44ad5d8f0b204"
            ),
        ]);
    }
}
