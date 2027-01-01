using Doroti.Material.Generated;
using Doroti.Ui;

namespace Doroti.Material;

/// <summary>
/// Explicit resource descriptors owned by this package; no automatic assembly discovery.
/// The program is generated from its WGSL source when the package is built; the hashes
/// and uniforms come from that build. The Flutter reference it was ported from, the
/// licence and the targets are stated here.
/// </summary>
public static class MaterialShaderAssets
{
    public static void Register()
    {
        var owner = typeof(MaterialShaderAssets).Assembly;
        FrameworkShaderManifest.Register(owner,
        [
            InkSparkleShader.Describe(
                owner,
                sourcePath: "packages/Doroti.Material/assets/shaders/ink_sparkle.wgsl",
                license: "BSD-3-Clause",
                targetSupport: ["android", "windows", "maccatalyst", "web"],
                flutterAssetKey: "shaders/ink_sparkle.frag",
                flutterSourcePath: "packages/flutter/lib/src/material/shaders/ink_sparkle.frag",
                flutterSourceSha256: "ed126d87b7df031187485bc37345a84aac211ee5efdeeb488ba28f6b0b817592"
            ),
        ]);
    }
}
