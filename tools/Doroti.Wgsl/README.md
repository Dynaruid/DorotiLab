# Doroti WGSL compiler

Build-time compiler for Doroti GPU effects. It translates WGSL fragment shaders
into backend-specific variants and generates C# parameter serializers.

The tool pins Rust 1.95.0, Naga 30.0.2 and Cargo.lock. Applications use the
generated assets without loading Rust or creating a second wgpu device.

From the repository root:

```powershell
python Doroti/eng/run-with-timeout.py --timeout 1200 cargo build --locked --manifest-path tools/Doroti.Wgsl/Cargo.toml
```

Create a minimal example under a disposable directory:

```powershell
New-Item -ItemType Directory -Force temp/testing/wgsl-example | Out-Null
'@fragment fn fs_main(@location(0) uv: vec2<f32>) -> @location(0) vec4<f32> { return vec4<f32>(uv, 0., 1.); }' | Set-Content -Encoding utf8 temp/testing/wgsl-example/example.wgsl
'{"schema":1,"assetId":"Example","entryPoint":"fs_main","requiredBackends":["vulkan-fragment","webgpu-fragment","webgl2-fragment","metal-fragment"]}' | Set-Content -Encoding utf8 temp/testing/wgsl-example/example.effect.json
python Doroti/eng/run-with-timeout.py --timeout 1200 cargo run --locked --manifest-path tools/Doroti.Wgsl/Cargo.toml -- compile temp/testing/wgsl-example/example.wgsl temp/testing/wgsl-example/example.effect.json temp/testing/wgsl-example/output
```

Inspect the generated manifest, variants and serializers. Rust is required for this compiler build;
ordinary apps without `DorotiGpuEffect` inputs do not require it.

CLI: `validate|reflect|compile|generate source.wgsl definition.effect.json output-directory`.
`validate` checks WGSL, entry point and ABI. The other commands emit reflection
and selected language variants; `compile` and `generate` also write C# serializers.
Errors are returned with a nonzero exit status and `DOROTIWGSL001`; Naga parse and
validation errors include source positions. Definition/ABI errors currently do
not have individual diagnostic codes or source spans.

Definition schema 1 has `assetId`, `entryPoint` and `requiredBackends`.
Two optional fields describe the input texture. `inputFilter` accepts `"nearest"`
(the default) or `"linear"`. `inputMipLevels` accepts integers from 1 (the default,
base level only) through 12, including level zero. The runtime caps the chain at
the available levels for the capture dimensions. For example, use
`"inputFilter": "linear", "inputMipLevels": 4` for linear filtering with levels 0–3.

The current
ABI requires a fragment function with one `@location(0) vec2<f32>` UV parameter
and `@location(0) vec4<f32>` output. Engine bindings are sampled texture 0/0,
sampler 0/1 and optional 32-byte frame uniform 0/2. User uniforms use 1/0.
Other bindings and compute stages are rejected explicitly.

Profiles: `vulkan-fragment` (SPIR-V), `webgpu-fragment` (WGSL),
`webgl2-fragment` (GLSL ES 3.00 plus combined-sampler metadata),
`metal-fragment` (MSL with explicit texture/sampler/buffer indices).
Metal output is source, not a metallib. The tool emits engine vertex variants,
translated entry names and WebGL2 block/field mapping. Hosts select the variant
for their existing renderer; translation success is not device execution proof.

Reflection contains source/definition/variant hashes, bindings and scalar field
offsets. Generated `Doroti.Generated.<AssetId>Parameters` properties flatten
vectors/matrices/arrays by index. Each property reads and writes its scalar at its
Naga offset, little-endian, in one byte array that `Snapshot()` copies. Padding
remains zero. Only the properties an app uses are compiled at run time, so a large
array in the uniform costs nothing there.

Generated `Doroti.Generated.Effects.<AssetId>` embeds every declared variant in
the application assembly. Integration uses a source-tree compiler; compiler RID
distribution, NuGet consumption, a full graph schema, manifest ABI validation at
load, and atomic output publication are not available.

The SDK uses an existing compiler via `DorotiWgslTool`; its repository default
is this directory's `target/debug/doroti-wgsl[.exe]`. It never invokes Cargo or
downloads compiler dependencies while building an application.
