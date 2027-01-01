# Doroti

**English** | [한국어](README.ko.md)

### Cross-platform UIs in C#, without XAML

Doroti is an experimental UI framework built with C# and .NET. Write widgets, layouts, and UI behavior directly in C#, and share application code across desktop, mobile, and the web.

Doroti brings familiar Flutter-inspired Material and Cupertino APIs together with a shared rendering pipeline built on SkiaSharp and native platform integration. Its framework code is developed and maintained directly in C#.

[Get started](#get-started) · [Platforms](#platforms) · [Documentation](#documentation)

> [!WARNING]
> Doroti is under active development. APIs, behavior, and project structure may change without backward-compatibility guarantees. Platform maturity varies.

## Highlights

- **C# throughout your UI** — define widgets, layout, state, and interactions without XAML.
- **Shared application code** — keep your UI in a platform-neutral library with separate runners for each target.
- **Material and Cupertino widgets** — build on Flutter-inspired APIs implemented and maintained in C#.
- **SkiaSharp-based GPU rendering** — access Skia Graphite from C# through SkiaSharp, using Vulkan, Metal, or WebGPU depending on the platform.
- **Image and backdrop filters** — Gaussian and progressive/variable blur, matrix transforms, dilation/erosion, saturation/color filters, and your own effects. Effects are written in WGSL; the build turns each one into a Skia paint or filter, a standalone GPU effect, or both. See the [WGSL compiler guide](tools/Doroti.Wgsl/README.md).
- **Native integration** — platform hosts connect the UI to windows, input, text entry, clipboard, and accessibility services.
- **A sample app and templates** — explore `DorotiTestbedApp` and the `doroti-app` project template.

## Platforms

Doroti shares its widget, layout, painting, and semantics layers across platforms. Each host supplies the native integration and GPU surface.

| Platform | Native host | Doroti implementation | Default rendering backend |
| --- | --- | --- | --- |
| Windows (default) | Windows App SDK, C++ child HWND (`HwndExactCpp`) | `Doroti.Host.WindowsAppSdk` + native C++ host | Skia Graphite / Vulkan |
| Windows (optional) | .NET MAUI / WinUI | `Doroti.Host.Maui` | Skia Graphite / Vulkan |
| Android | .NET MAUI / Android native views | `Doroti.Host.Maui` | Skia Graphite / Vulkan |
| iOS | .NET MAUI / UIKit | `Doroti.Host.Maui` | Skia Graphite / Metal |
| macOS | Native AppKit / MetalKit (`MTKView`) | AppKit adapter in `Doroti.Host.Maui` | Skia Graphite / Metal |
| Mac Catalyst | .NET MAUI / UIKit (Mac Catalyst) | `Doroti.Host.Maui` | Skia Graphite / Metal |
| Web | .NET WebAssembly, render Worker / canvas | `Doroti.Host.Web` | Desktop/iOS: Ganesh/WebGL2; Android: Graphite/Dawn/WebGPU preferred |
| Linux | Qt 6 `QQuickWindow`, native C ABI bridge | `Doroti.Host.Qt` | Skia Graphite / Vulkan; Qt owns device/presentation |

Web auto selection prefers WebGL2 on desktop/iOS and WebGPU on Android, with initial fallback when available. Explicit `dorotiRenderer=worker-direct-webgl` or `worker-direct-webgpu` overrides auto selection. Runtime graphics loss requires a fresh endpoint; see the [Web configuration guide](Doroti/README.md#web).

## Get started

The sample application is the starting point for exploring Doroti. Prepare these dependencies on the build host:

- **Windows, macOS, and Linux:** Install [PowerShell 7](https://learn.microsoft.com/ko-kr/powershell/scripting/install/install-powershell?view=powershell-7.6) to run the repository scripts.
- **.NET SDK.** .NET 11.0.100 or a compatible patch can build the managed solution and is the default SDK for the deploy helper and iOS.
- **Platform tools:** The default Windows runner needs the Windows C++ build tools in the [platform prerequisites](Doroti/README.md#platform-prerequisites). See that guide for workloads and native tools for other targets.
- **Rust, for building this repository:** Install [rustup](https://rustup.rs). Doroti's shaders are written in WGSL and generated during the build, so the first build compiles the pinned [WGSL compiler](tools/Doroti.Wgsl/README.md) with `cargo build --locked`. Apps created from the installed SDK and template do not need Rust: `Doroti.App.Sdk` carries the compiler.

After cloning, run `dotnet build ./Doroti/Doroti.Editor.slnx` from the repository root to build the managed solution. Run the Windows sample from the same directory.

```powershell
git clone https://github.com/Dynaruid/DorotiLab.git
cd DorotiLab

pwsh -File ./Doroti/eng/doroti.ps1 doctor -App ./samples/DorotiTestbedApp -Platform windows -Scope target

$env:DOROTI_TESTBED_MODE = 'sample'
pwsh -File ./Doroti/eng/doroti.ps1 run -App ./samples/DorotiTestbedApp -Platform windows
```

The command builds and launches the default Windows App SDK runner. Follow the [sample app guide](samples/DorotiTestbedApp/README.md) for Android, iOS, macOS, Mac Catalyst, Linux, and Web commands, or the [framework guide](Doroti/README.md) for build and publish options.

To publish and launch a Windows Release Native AOT build, use the [Windows deploy helper](helpers/deploy-helper/README.md#windows-native-aot).

```powershell
pwsh -NoProfile -File ./helpers/deploy-helper/deploy-windows.ps1 -App Testbed
```

For Web runtime checks, use the [publish and preview helper](helpers/deploy-helper/README.md#web).
Accept the marked defaults with Enter to target .NET 10 with Release / Mono WASM AOT / threaded. With SDK 11, install the `wasm-tools-net10` workload.

```powershell
pwsh -NoProfile -File ./helpers/deploy-helper/deploy-web.ps1 -App Testbed
```

Release AOT is the recommended default; the first publish takes longer. The helper
opens the browser and serves the published app until `Ctrl+C` stops both server and helper.
Choose `-WebAction tunnel` for public HTTPS sharing or `-WebAction build` to publish files and exit. [Web deploy helper](helpers/deploy-helper/README.md#web)

## How it works

Doroti owns the widget and render trees. Platform hosts provide native services and a GPU surface, while the shared framework handles layout, painting, and UI state.

```text
C# application
      ↓
Doroti widgets, layout, and state
      ↓
Shared rendering pipeline
      ↓
Platform host + GPU surface
```

Flutter is the behavior reference for the Material and Cupertino APIs. Doroti maintains its own C# implementation in `Doroti.Framework.*`; it does not embed the Flutter runtime in a WebView.

The Dart-to-C# compiler is an optional source import and behavior-comparison tool.

## Documentation

| Guide | Contents |
| --- | --- |
| [Framework guide](Doroti/README.md) | SDKs, workloads, build commands, packaging, and host configuration |
| [Sample app guide](samples/DorotiTestbedApp/README.md) | Platform launch commands, sample screens, renderer options, and troubleshooting |
| [Cupertino sample](samples/DorotiCupertinoApp2/README.md) | Cupertino components, profile input, and appearance settings on Windows / Web |
| [Custom carousel sample](samples/DorotiCarouselApp/README.md) | Five customizable carousel demos with snapping, looping, transforms, and controllers |
| [Widget localization](Doroti/docs/localization/widget-packages.md) | Opt-in Widgets, Cupertino and Material translations and locale selection |
| [ARB localization generator](tools/Doroti.Localization.Generator/README.md) | Typed app resources, plural rules and .NET formatting |
| [iOS / Android / Web / Windows helper](helpers/deploy-helper/README.md) | Mobile install and launch, Web Release AOT previews, and Windows Native AOT publish and launch |
| [Dart-to-C# compiler](tools/Doroti.DartToCSharp/README.md) | Optional source import and migration tooling |
| [WGSL compiler](tools/Doroti.Wgsl/README.md) | Writing effects in WGSL: Skia paints and filters, standalone GPU effects, project integration, and diagnostics |

## Project status

Doroti is a personal, experimental project. The platform table describes implemented hosts and rendering defaults, not uniform production readiness.

GPU compatibility, input methods, accessibility, performance, signing, and store distribution depend on the target platform and configuration. Consult the [framework guide](Doroti/README.md#platform-support) before choosing a target.

## Repository layout

| Path | Contents |
| --- | --- |
| [`Doroti/src/`](Doroti/src/) | Shared framework, runtime, rendering, tooling, and SDK |
| [`packages/`](packages/README.md) | Independent Material/Cupertino packages and platform providers |
| [`samples/DorotiTestbedApp/`](samples/DorotiTestbedApp/) | Shared sample application and platform runners |
| [`Doroti/templates/`](Doroti/templates/) | `dotnet new doroti-app` template |
| [`Doroti/eng/`](Doroti/eng/) | Build, run, packaging, and diagnostic tools |
| [`tools/Doroti.DartToCSharp/`](tools/Doroti.DartToCSharp/) | Optional Dart-to-C# compiler |

## Feedback and contributions

Doroti is a personal hobby project that I build for fun. As a result, I may not be able to actively review or merge pull requests.

Ideas and bug reports are welcome, as are forks that use Doroti to experiment or explore new directions. When reporting a problem, include the platform, .NET SDK version, rendering backend, and steps to reproduce it.

## License

Doroti is licensed under the [BSD 3-Clause License](LICENSE). See [third-party notices](Doroti/THIRD-PARTY-NOTICES.md) for upstream attribution.
