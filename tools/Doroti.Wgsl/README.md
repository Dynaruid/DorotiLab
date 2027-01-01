# Doroti WGSL compiler

`doroti-wgsl` is the build-time compiler for every shader Doroti draws with. An
effect is written once in WGSL, beside a small JSON definition, and the build makes
what the runtime needs from it:

- a **Skia runtime effect** (SkSL text plus a C# binding), used as a paint or as an
  image filter through `FragmentProgram`;
- a **standalone GPU effect** (SPIR-V, WGSL, GLSL ES 3.00 and MSL variants plus a C#
  parameter block), run by a host's own GPU pipeline through `GpuEffectProgram`.

Nobody writes SkSL by hand, and nobody runs the compiler by hand: a project lists
its effects and `dotnet build` does the rest. Applications never load Rust and
never create a second GPU device.

## What you need installed

| You are building | You need | Where the compiler comes from |
| --- | --- | --- |
| An app from the installed SDK (`dotnet new doroti-app`) | Nothing beyond the .NET SDK | `Doroti.App.Sdk` carries it under `tools/<host>/`, with its version, SHA-256 and licences. The build checks the hash before it runs the tool. No Cargo, no download. |
| This repository | [rustup](https://rustup.rs) | The first project that has effects runs `cargo build --locked` in this directory. `rust-toolchain.toml` pins Rust 1.95.0 and `Cargo.lock` pins Naga 30.0.2. Later builds only rebuild the tool when its sources change. |
| Either, with a compiler of your own | The same compiler version | Set the MSBuild property `DorotiWgslTool` to the executable. It takes precedence; an installed SDK refuses a different version (`DOROTIWGSL108`). |

`<host>` is the machine that builds (`win-x64`, `win-arm64`, `osx-x64`, `osx-arm64`,
`linux-x64`, `linux-arm64`), never the platform the app is built for. A package made on
one machine holds that machine's compiler; binaries for the other hosts are built on
those hosts and collected with `DorotiWgslPrebuiltTools` when `Doroti.App.Sdk` is
packed. Building an app on a host the package has no compiler for stops with
`DOROTIWGSL104`.

## Which kind of effect to write

| You want | Ask for | You write | You call |
| --- | --- | --- | --- |
| A colour or gradient that fills a shape, text or mask | `skia-runtime`, `usage: "paint"` | A function `fn name(point: vec2f) -> vec4f` | `XxxShader.Load()`, then `ShaderMask`, `Paint.shader`, … |
| A filter over a widget's pixels (blur, distortion, colour change) | `skia-runtime`, `usage: "image-filter"` | The same function, reading its input through child sample functions | `ImageFilter.shader`, `BackdropFilter`, … |
| A full-screen pass on the host's own GPU pipeline, with mipmapped or linear input and a frame uniform | One or more of `vulkan-fragment`, `webgpu-fragment`, `webgl2-fragment`, `metal-fragment` | A `@fragment` entry point taking `@location(0) uv: vec2f` | `Effects.Xxx` with `XxxParameters` |
| The same kernel in both | All of the above in one definition | Both entry points; the fragment one calls the Skia function | Both bindings |

Choose Skia unless you need what only the standalone path has. A Skia effect runs
wherever Doroti draws, including CPU rasterisation. A standalone effect runs only on
hosts that implement the effect executor for the listed profile.

## A paint, start to finish

`assets/shaders/aurora.wgsl`:

```wgsl
struct Params {
    uSize: vec2f,
    uPhase: f32,
}
@group(1) @binding(0) var<uniform> params: Params;

fn aurora(position: vec2f) -> vec4f {
    let uv = position / max(params.uSize, vec2f(1.0));
    return vec4f(uv.x, 0.35 + 0.35 * sin(params.uPhase + uv.x * 6.2831853), uv.y, 1.0);
}
```

`assets/shaders/aurora.effect.json`:

```json
{
  "schema": 2,
  "assetId": "Aurora",
  "source": "aurora.wgsl",
  "requiredBackends": ["skia-runtime"],
  "skia": { "entryPoint": "aurora", "usage": "paint" }
}
```

An app built with `Doroti.App.Sdk` picks up every `*.effect.json` under
`assets/shaders/` without a project entry. The build then gives you
`Doroti.Generated.AuroraShader`:

```csharp
var program = await AuroraShader.Load();          // FragmentProgram.fromAsset("shaders/aurora.sksl", …)
var shader = program.fragmentShader();
AuroraShader.SetUSize(shader, bounds.width, bounds.height);
AuroraShader.SetUPhase(shader, phase);
```

The generated program is embedded in the app assembly together with one list,
`Doroti.Generated.ShaderAssets.json`, that registers its key, length and SHA-256.
Every runner reads that list from the app assembly, so no
`application-manifest*.json` names a generated shader. Listing one there by hand is
refused as a duplicate key.

Generated files live only in the intermediate directory
(`obj/<configuration>/<tfm>/gpu-effects/`). Edit the `.wgsl` and the definition;
never the output.

## Definitions

Schema 2 is the current form. Schema 1 (standalone GPU effects only, the source
named by the project item) is still read and its output is unchanged.

| Field | Meaning |
| --- | --- |
| `schema` | `2` |
| `assetId` | The C# name: `AuroraShader`, `Effects.Aurora`, `AuroraParameters` |
| `source` | The WGSL file, relative to the definition, written with `/` |
| `common` | Optional WGSL files placed before `source`, in order. A file shared by several effects belongs to each of them and is never compiled alone |
| `requiredBackends` | Any of `skia-runtime`, `vulkan-fragment`, `webgpu-fragment`, `webgl2-fragment`, `metal-fragment` |
| `entryPoint` | The `@fragment` function. Given exactly when a GPU profile is listed |
| `inputFilter`, `inputMipLevels` | GPU input sampling: `"nearest"` (default) or `"linear"`; 1 (default) to 12 levels. Not used by Skia, where the caller binds the input |
| `skia.entryPoint` | The `fn(point: vec2f) -> vec4f` Skia draws with. Given exactly when `skia-runtime` is listed |
| `skia.usage` | `"paint"` or `"image-filter"` |
| `skia.coordinates` | `"local"` (the only value, and the default): `point` is in the local pixels of what is drawn |
| `skia.children` | Up to 8 inputs, each `{ "name", "sample" }`: the name Skia binds the child under, and the WGSL function that samples it |
| `frameworkId` | Framework packages only: the id the program is registered under |

### Rules for a Skia effect

- **Values** come from one `var<uniform>` struct at `@group(1) @binding(0)`. Members
  are `f32`, `vec2f`…`vec4f` or square matrices. Their names become the SkSL uniform
  names and the C# setters; WGSL padding is not carried over, so the C# float
  indices follow Skia's packing, not WGSL's offsets.
- **An image filter's first member is a `vec2f`**, which the runtime fills with the
  input size.
- **A child** is a `texture_2d<f32>` at `@group(0) @binding(0)` for the first one,
  then `@binding(3)` and up in the order of `skia.children`, sharing the sampler at
  `@binding(1)`. Its sample function must be exactly a level-zero sample at the
  local point:

  ```wgsl
  fn sample_input(point: vec2f) -> vec4f {
      return textureSampleLevel(inputImage, inputSampler, point / vec2f(textureDimensions(inputImage)), 0.0);
  }
  ```

  In SkSL this becomes `inputImage.eval(point)`. Every listed child must be sampled.
- **A mixed effect has one kernel.** When GPU profiles are listed too, the
  `@fragment` entry point must call the Skia function (or a function it calls that
  reads every child), so both outputs compute the same thing.

### What the Skia output does not accept

The compiler stops with `DOROTIWGSL004` at the offending line. Nothing is
approximated.

| WGSL | Write instead |
| --- | --- |
| `%` | `x - y * floor(x / y)`, or `trunc` for WGSL's own meaning |
| `loop`, `while`, unbounded `for` | A `for` with constant `i32` limits and `++` or `--`, whose body does not assign the counter |
| `switch` | `if` / `else` |
| `discard` | Return a transparent colour |
| `select` on vectors | A scalar condition, or `mix` |
| Derivatives (`dpdx`, `fwidth`, …), bit casts, bitwise operators | Not available in runtime effects |
| An array index that is not a constant | A constant index |
| `textureSample*` outside a child sample function | Call the child's sample function |
| Names that SkSL reserves, non-ASCII names, a leading `_`, `sk_`, `gl_` or `__` | Rename |
| Integer, boolean or non-square-matrix uniform members | `f32` scalars, vectors, square matrices |

Standalone GPU effects keep their own rules: one `@location(0) vec2f` UV parameter
and a `@location(0) vec4f` output; the engine binds the sampled texture at 0/0, the
sampler at 0/1 and an optional 32-byte frame uniform at 0/2; user uniforms are 1/0.
Other bindings and compute stages are rejected.

## Diagnostics

Compiler messages use the form MSBuild and editors understand,
`file(line,column): error CODE: message [target]`, so a build error opens the
WGSL or the definition at the place.

| Code | Meaning |
| --- | --- |
| `DOROTIWGSL001` | Wrong command line |
| `DOROTIWGSL002` | WGSL does not parse or validate |
| `DOROTIWGSL003` | The definition is wrong, or does not agree with the source |
| `DOROTIWGSL004` | The effect cannot be a Skia runtime effect |
| `DOROTIWGSL005` | A GPU profile cannot be written |
| `DOROTIWGSL006` | Two effects of one project collide (asset id, resource name, or one definition with two sources) |
| `DOROTIWGSL007` | Warning: the output directory holds files the compiler did not write; they were left in place |
| `DOROTIWGSL008` | `check`: the outputs were not made from the current sources (`--no-build` after an edit) |
| `DOROTIWGSL100` | The compiler executable is missing |
| `DOROTIWGSL101` | A `DorotiGpuEffect` item has no `Definition` |
| `DOROTIWGSL102` | The compiler returned without its list of outputs |
| `DOROTIWGSL103` | A hand-written resource has the name of a generated program |
| `DOROTIWGSL104` | The installed SDK has no compiler for this build host |
| `DOROTIWGSL105` | `--no-build`, but the effects were never generated for this configuration |
| `DOROTIWGSL106` | Repository build: `cargo build --locked` failed |
| `DOROTIWGSL107` | The packaged compiler is not the binary the SDK was packed with |
| `DOROTIWGSL108` | `DorotiWgslTool` names another compiler version than the SDK needs |
| `DOROTIWGSL109`–`111` | Packing `Doroti.App.Sdk`: a host's compiler is missing, nothing is staged, or the staged compiler is older than this directory |

A failed build withdraws its list of outputs. The next build, or a
`--no-build` step after it, cannot pick up the last good program by accident.

## In a project

Applications need nothing in the project file for effects under `assets/shaders/`.
The full set of inputs, for apps and for the framework's own projects:

| MSBuild | Use |
| --- | --- |
| `DorotiEffectRoot` (property) | Directory searched for `**/*.effect.json`. Apps default to `assets/shaders` |
| `DorotiEffectDefinition` (item) | A definition outside the root |
| `DorotiGpuEffect` (item, `Definition` metadata) | A WGSL source with a schema 1 definition |
| `DorotiEffectInputRoot` (item) | A directory outside the project that sources may lie in |
| `DorotiEffectNamespace`, `DorotiEffectResourcePrefix`, `DorotiEffectKeyPrefix` | Names of the generated C#, resources and asset keys |
| `DorotiWgslTool` (property) | A compiler to use instead of the packaged or repository one |

The build runs the compiler once per project, before resources are named and
before the C# compiler. It rewrites only what changed: an untouched project
compiles nothing and writes no file; editing a `common` file regenerates the effects
that list it; removing a definition removes its outputs. `dotnet clean` deletes the
directory. A design-time build reads the last list and runs nothing. `dotnet pack`
and `dotnet publish` with `--no-build` run `check` and fail if a source changed
since the build.

Hand-written `assets/shaders/**/*.sksl` files of existing apps are still embedded
as before and still load through `FragmentProgram.fromAsset` with a manifest entry.
Set `DorotiEmbedHandWrittenShaders` to `false` to turn that off. A hand-written file
and a generated program cannot share a name (`DOROTIWGSL103`).

## Command line

MSBuild is the normal caller. For work on the compiler itself, run from this
directory so that `rust-toolchain.toml` applies:

```powershell
cargo test --locked
cargo run --locked -- compile tests/fixtures/aurora.effect.json ../../temp/testing/aurora
```

| Command | Does |
| --- | --- |
| `compile <definition> <output>` | Writes every output of one effect (`generate` is the same command). Schema 1 takes the source first: `compile <source.wgsl> <definition> <output>` |
| `reflect …` | The same without the C# files |
| `validate …` | The same checks; writes nothing |
| `build @request` | A whole project: all effects, `effects.items`, the shader asset list |
| `check @request` | Compares a project's outputs with its current sources and writes nothing |
| `inputs <definition>…` | Lists every file the definitions read |
| `--version` | `doroti-wgsl/<version>+naga/<version>` |

## Outputs

Per effect, under `<output>/<assetId>/`: `manifest.json` (hashes of the source,
definition and each output; bindings; field offsets), in a project build also
`build-state.json`, then

- Skia: `effect.sksl` and `Skia.g.cs`;
- GPU: `fragment.*` for each profile, the engine's `vertex.*`, `webgl2-bindings.json`
  and `Parameters.g.cs`. Metal output is source, not a metallib.

The engine's vertex stage is one WGSL file, [engine/fullscreen.vertex.wgsl](engine/fullscreen.vertex.wgsl).
All four targets are written from it, WebGL2 included: Naga's GLSL writer negates Y
for OpenGL's clip space and names the varying as the fragment stage does.

`XxxParameters` properties read and write each scalar at its Naga offset,
little-endian, in one byte array that `Snapshot()` copies; padding stays zero.

Translation success is not proof that a device runs the effect. Hosts select the
variant for their renderer, and each backend is verified on that backend.

## Licences

The compiler's Skia writer is ported from UrivfLab (BSD-3-Clause); the notice is in
[src/sksl.rs](src/sksl.rs). UrivfLab is not a build dependency.
`THIRD-PARTY-NOTICES.txt` lists every crate linked into the binary and is packed
beside it. After changing `Cargo.lock`, regenerate it with `python notices.py`; a
test fails while it is out of date.
