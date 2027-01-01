# Doroti framework

**English** | [한국어](README.ko.md) · [Project overview](../README.md)

### Build cross-platform UIs in C#, without XAML

Doroti provides a shared widget, layout, painting, semantics, and rendering pipeline for desktop, mobile, and the web. Its Flutter-inspired APIs are developed and maintained directly in C# in `Doroti.Framework.*`.

This guide covers the framework, development environment, application startup, and build tools. For runnable examples and platform launch commands, start with the [sample app guide](../samples/DorotiTestbedApp/README.md).

> [!WARNING]
> Doroti is experimental. APIs and project structure may change, and platform implementations have different levels of validation.

[Requirements](#requirements) · [Build and run](#build-and-run) · [Application development](#application-development) · [Platform configuration](#platform-configuration) · [Framework structure](#framework-structure)

## What the framework provides

- Material and Cupertino widgets, layout, state, painting, and semantics in C#.
- A platform-neutral application library with separate native and Web runners.
- Skia Graphite rendering: Vulkan on Windows, Android, and Linux; Metal on Apple platforms. Web defaults to Ganesh/WebGL2 outside Android and prefers Graphite/Dawn/WebGPU on Android.
- Native hosts for Windows App SDK, optional Windows MAUI, Android, UIKit, AppKit, Mac Catalyst, WebAssembly, and Qt.
- Shared startup, assets, native bindings, templates, and build tooling.

See the [platform implementation table](../README.md#platforms) for the host and renderer used by each target.

## Requirements

### Shared tools and SDK selection

- Install [PowerShell 7](https://learn.microsoft.com/ko-kr/powershell/scripting/install/install-powershell?view=powershell-7.6) on Windows, macOS, or Linux to run repository scripts such as `eng/doroti.ps1`. Start the commands below in PowerShell at the **repository root, `DorotiLab`**.
- **Managed builds, iOS, and the deploy helper.** Use .NET SDK 11.0.100 or a compatible stable patch. The repository root, sample `ios/global.json` files, and deploy helper select this feature band.
- **Builds started under `Doroti/`.** [Doroti/global.json](global.json) prefers a compatible SDK 10.0.400 or later in the .NET 10 series and can select SDK 11 when SDK 10 is unavailable.
- Restore NuGet packages and the workloads for the selected SDK and target. The managed solution builds with the SDK, NuGet restore and Rust.
- **Rust, for building this repository.** Install [rustup](https://rustup.rs). The framework's shaders are generated from WGSL during the build, and the first build compiles the pinned [WGSL compiler](../tools/Doroti.Wgsl/README.md) with `cargo build --locked`. Apps built from the installed `Doroti.App.Sdk` do not need Rust; the SDK carries the compiler.

`dotnet` searches upward from the **current working directory** for `global.json`. Pointing `--project` at an iOS project does not change SDK selection. Run direct iOS commands from `samples/DorotiTestbedApp/ios`, and other platform commands from the repository root. The workspace CLI's `build/run/publish -App ./samples/DorotiTestbedApp -Platform ios` uses the iOS directory automatically.

The iOS default is `net11.0-ios` with MAUI `11.0.10`. The sample workspace `ios` aliases select the Apple Silicon simulator
(`iossimulator-arm64`). Debug and simulator builds use CoreCLR. The deploy helper uses NativeAOT for device Release and supports
`-DotnetVersion 10` for iOS compatibility builds with SDK 10.

Use Xcode 27.2 and .NET 11 workload set `11.0.100.1`. [Official iOS workload release](https://github.com/dotnet/macios/releases/tag/dotnet-11.0.1xx-xcode27.2.11039)

### Platform prerequisites

Prepare the tools for the selected platform. Workload names identify .NET installation components; native SDKs and system libraries must also be installed.

| Platform / RID | Build host | .NET SDK / workload | Additional tools and runtime requirements |
| --- | --- | --- | --- |
| Windows App SDK (default) / `win-x64` | Windows x64 | 10 / no separate MAUI workload | Visual Studio MSBuild, MSVC **v145** C++ toolset, Windows SDK **10.0.26100.0**. The default Vulkan presenter requires a Vulkan 1.2 driver, D3D12 external-memory sharing, and DXGI/DirectComposition support. Acrylic requires Windows 11 24H2 or later. |
| Windows MAUI (optional) / `win-x64` | Windows x64 | 10 / `maui-windows` | Windows SDK and MAUI Windows build tools. Select the declared `-Platform windows-maui` sample alias. |
| macOS AppKit / `osx-arm64` | Apple Silicon Mac | 10 / `macos` | **macOS 14 or later**, a full Xcode installation compatible with the workload, and Metal support. Xcode also builds the app-owned Swift/Objective-C binding. |
| Mac Catalyst / `maccatalyst-arm64` | Apple Silicon Mac | 10 / `maui-maccatalyst` | A full Xcode installation compatible with the workload, the Mac Catalyst SDK, and Metal support. This is a separate runner from AppKit. |
| Android / `android-arm64`, `android-x64` | Windows or macOS | 10 or 11 / `maui-android` | Android SDK Platforms, Build Tools, Platform Tools (`adb`), and **OpenJDK 17–21**. Install the SDK required by the .NET workload plus **API 34** for the native bridge. Use an Android 7.0/API 24 or later device or an emulator with the matching ABI and Vulkan 1.2 support. |
| iOS / `ios-arm64`, `iossimulator-arm64`, `iossimulator-x64` | macOS + Xcode | 11 / `maui-ios` | A full Xcode installation compatible with the workload and the iOS SDK. Simulators need the matching Simulator runtime; devices need **iOS 15 or later**, a signing certificate, and a provisioning profile. Release NativeAOT targets `ios-arm64`. |
| Linux Qt / `linux-x64` | Linux x64 | 10 / no separate MAUI workload | Default Quick: **Qt 6.6 or later** Core/Gui/Widgets/Quick/Qml/QuickControls2 and runtime QML modules. Testbed WebView additionally requires **Qt 6.8 or later** WebEngineQuick/WebChannel. Also **CMake 3.24 or later**, a C/C++20 compiler, `pkg-config`, Wayland client development files, `wayland-scanner`, Vulkan headers, and fontconfig. Runtime requires `wayland` or `xcb` QPA and Vulkan 1.2. See the [native host guide](../packages/platforms/qt/native/README.md) for comparison backends. |
| Web / `browser-wasm` | Windows, macOS, or Linux | 10 / `wasm-tools` or 11 / `wasm-tools-net10` for the default `net10.0` target | Android prefers WebGPU when available; other platforms use WebGL2. The Testbed's main-owned runtime also requires WASM threads and COOP/COEP isolation. Explicit `worker-direct-webgpu` requires a hardware WebGPU adapter. |

Windows App SDK 2.4 is restored through NuGet and deployed with the target; a separate machine-wide Windows App Runtime installation is not required. The Android native bridge uses the repository's Gradle 8.10.2 wrapper and AGP 8.6.1. Set `JAVA_HOME` to a supported JDK and add `adb` to `PATH`. On Apple hosts, check the selected Xcode with `xcode-select -p` and `xcodebuild -version`.

Linux also accepts software Vulkan devices such as llvmpipe when they satisfy the API requirements. Web runners restore `Microsoft.TypeScript.MSBuild` 7.0.1; application builds do not require Node, npm, or Bun.

### Check installations and restore workloads

Build the managed solution with `dotnet build ./Doroti/Doroti.Editor.slnx`. Use `Doroti.Product.slnx` to work on Windows App SDK projects and platform runners with their required tools.

```powershell
# Repository root: check the selected SDK
dotnet --version
dotnet workload list
pwsh -File ./Doroti/eng/doroti.ps1 doctor -App ./samples/DorotiTestbedApp -Platform windows -Scope target

# macOS AppKit example: substitute the runner for the current host
dotnet workload restore ./samples/DorotiTestbedApp/macos/DorotiTestbedApp.MacOS.csproj

# iOS: check and restore from the directory that selects SDK 11
Push-Location ./samples/DorotiTestbedApp/ios
dotnet --version
dotnet workload --info
Pop-Location
```

`workload restore` prepares .NET workloads for the selected SDK. Install external tools separately. Use `doctor` with `-App` and `-Platform` to check prerequisites; `-Scope managed|target|native|tools|full` selects the checks. Missing or incomplete prerequisites produce a nonzero exit code.

See [Testbed run instructions](../samples/DorotiTestbedApp/README.md#material-sample-mode) for platform commands. The `reference/flutter-master` checkout is needed only for explicit Flutter comparisons; prepare it when needed with `pwsh -File ./Doroti/eng/prepare-flutter-sdk.ps1`.

## Build and run

Run the following from the **repository root, `DorotiLab`**, after preparing the tools for your platform:

```powershell
pwsh -File ./Doroti/eng/doroti.ps1 doctor -App ./samples/DorotiTestbedApp -Platform windows -Scope target

$env:DOROTI_TESTBED_MODE = 'sample'
pwsh -File ./Doroti/eng/doroti.ps1 run -App ./samples/DorotiTestbedApp -Platform windows
```

`run` builds before launching. Windows uses Windows App SDK/`HwndExactCpp` by default; select `-Platform windows-maui` for the independent MAUI runner. Select `android`, `ios`, `macos`, `maccatalyst`, `linux`, or `web` with `-Platform` for other targets. Their prerequisites and device options are covered in the [sample app guide](../samples/DorotiTestbedApp/README.md#run-by-platform).

Release app DLL obfuscation with Obfuscar is optional and supports ReadyToRun publishing. NativeAOT and Mono/WebAssembly AOT paths are excluded.
Windows and Linux Qt runners support `PublishSingleFile=true` with untrimmed JIT or individual ReadyToRun output. See the [carousel publish examples](../samples/DorotiCarouselApp/README.md#데스크톱-단일-실행-파일-게시).

### CLI coverage

`describe -App <workspace> -Platform all` reports declared provider aliases, host restrictions, supported operations and development transport. `build`, `run`, `publish` and `dev` require a declared alias and provider support; `dev` requires Debug. Configuration/device/template services are provided by extensions, and unsupported services fail explicitly. The built-in template is installed with `dotnet new` and supports `--design widgets|material|cupertino`.

Select the TFM, RID, backend and profile in `doroti-workspace.json`; use direct runner/MSBuild commands for other supported build profiles. Android Debug Mono development uses the provider's Python/ADB adapter. Apple Debug development uses packaged Python adapters for AppKit, Catalyst, iOS simulators and the declared iPhone Mono LAN/CoreCLR USB profiles. Apple development support is experimental and needs verification with the selected SDK and device. See the [VS Code guide](../tools/vscode-doroti/README.md#hot-reload) for development targets and connection requirements.

Local package candidates use [release-candidate.py](eng/release-candidate.py) with independent version arguments.

### Local release candidates

From a Windows build host, create independent core/provider packages and an isolated NuGet-only template consumer:

```powershell
python Doroti/eng/run-with-timeout.py --timeout 1200 python Doroti/eng/release-candidate.py --targets windows web --design widgets
```

The defaults are core `0.4.2-beta`, Material/Cupertino `1.0.0-alpha.1`, and each selected provider's manifest version. Override them with `--core-version`, `--material-version`, `--cupertino-version`, and repeated `--provider-version PROVIDER=VERSION`. `--workspace` selects a workspace v2 manifest; targets must be declared aliases available on the build host, with one profile per provider per run.

Candidates go to a fresh `Doroti/artifacts/release/<version>-<id>/` directory unless `--output` is supplied. `candidate.json` records evaluated versions, package/payload hashes, publish profiles and runtime results. `--build-root` must stay under `Doroti/artifacts`; investigation logs/consumers live under `Doroti/artifacts/release-candidate/`. Existing nonempty candidate directories are rejected. These local outputs are disposable under the [storage policy](eng/LOCAL_STORAGE.md).

Candidates record runtime as `notVerified`. Run the published application on its intended host to check runtime behavior.

## Application development

### Startup

Create the widget entrypoint with your root widget:

```csharp
new Doroti.Framework.DorotiWidgetEntrypoint(() => new MyApp())
```

`MyApp` is your application's root widget. The entrypoint attaches it and requests the first frame automatically; no manual `scheduleFrameCallback` or `scheduleForcedFrame` call is needed. An optional second `Func<Task>` argument prepares resources, such as fonts, before root creation. Completion returns to the owning view's event loop; detaching or shutting down prevents a pending initialization from attaching the root.

### Themes

Material uses Material 3. Use `ThemeData` to configure the theme and `Typography.Create` or `CreateMaterial2021` for typography.

To follow system dark mode, provide `theme` and `darkTheme` to `MaterialApp` with `themeMode: ThemeMode.system`. Build palettes with `ColorScheme.CreateFromSeed` and `Brightness.light`/`Brightness.dark`; widgets read them through `Theme.of(context).colorScheme`. See the [complete theme example](../samples/DorotiTestbedApp/README.md#system-dark-mode-and-color-palettes).

### Shaders

Write an effect in WGSL and the build makes the rest. The Material template has one: `assets/shaders/aurora.wgsl` with its definition `aurora.effect.json`. Every definition under `assets/shaders/` is compiled during `dotnet build`, and the app gets a C# binding named after the effect:

```csharp
var program = await AuroraShader.Load();
var shader = program.fragmentShader();
AuroraShader.SetUSize(shader, bounds.width, bounds.height);
AuroraShader.SetUPhase(shader, phase);
```

There is no SkSL file to keep, no asset entry to add to `application-manifest*.json`, and no hash to update: change the `.wgsl` and build. An app made from the installed SDK needs no extra tool. Choose a Skia paint or image filter for anything drawn with the UI, and a standalone GPU effect when a host's own pipeline must run it; the [WGSL compiler guide](../tools/Doroti.Wgsl/README.md) covers both, the WGSL that is not accepted, and the build errors.

### App icons

Samples and new templates use the Doroti app icon by default. See [app icon defaults and overrides](branding/README.md#앱의-기본-아이콘) to replace or disable it for an application.

### Native bindings

Android, iOS, AppKit macOS, and Mac Catalyst runners each reference an app-owned native binding. Android uses `AndroidGradleProject`; Apple uses `XcodeProject`. The .NET runner owns the final application and builds the binding with its selected profile. Open Android native workspaces in Android Studio and Apple workspaces in Xcode; the provider CLI does not expose `native doctor/build/open/add` commands.

## Platform configuration

### Windows

| Setting | Behavior |
| --- | --- |
| `DOROTI_WINDOWS_PRESENTER` | `Vulkan` by default |
| `DOROTI_WINDOWS_GPU_PREFERENCE` | `NoPreference` by default; `LowPowerPreference` or `HighPerformancePreference` applies to Vulkan |
| `DOROTI_WINDOWS_VULKAN_DEVICE` | Select a Vulkan device by its exact name or a unique name fragment |

The default path renders through Graphite/Vulkan and presents through D3D12/DXGI DirectComposition on the same adapter. There is no automatic presenter fallback. Native PlatformView raster slices retain their D3D11 drawing API.

### Web

Release **publish** uses Mono WASM AOT by default and is the recommended path for
runtime checks. The first AOT publish takes longer and can produce larger WASM files.
The [deployment helper](../helpers/deploy-helper/README.md#web) publishes and serves the result:

```powershell
pwsh -NoProfile -File ./helpers/deploy-helper/deploy-web.ps1 -App Testbed
```

Accept the marked Web build defaults with Enter to target .NET 10 with Release / AOT / threaded.
Use `-Mode Mono` for an explicit non-AOT comparison. `Ctrl+C` stops the server and helper.
Ordinary `run -Configuration Release` uses build output and does not run the AOT publish output.

Opt in to a dual deployment with `-p:DorotiWebExecutionMode=auto`, or publish only
`compatible` for hosts without COOP/COEP. The loader selects one Mono runtime
before startup; compatible uses a non-shared render Worker and WebGL2. Existing
single threaded publishing remains the build default. SDK 11/net10 and the opt-in
`DorotiWebTargetFramework=net11.0` are qualified separately. The latter is currently
probe-only and rejected by default (DOROTIWEB050); CoreCLR WASM is not supported.
The 2026-11-16 final runtime matrix and same-cache transition each passed 12/12.
The automated performance gates failed, and physical-device and hardware-performance
qualification remains open.
See [execution profiles and migration](../packages/platforms/web/README.md#execution-profiles-opt-in)
and the [archived validation matrix](../history/26/11/12/web-execution-modes-summary.md#2026-11-16-최종-기능-검증).

| Renderer | Requirements |
| --- | --- |
| `worker-direct-webgl` (default outside Android) | Ganesh/WebGL2; also supports an independent Worker runtime |
| `worker-direct-webgpu` (preferred on Android) | Graphite/Dawn, `runtimeLocation: "main"`, WASM threads, COOP/COEP isolation, hardware WebGPU adapter |

Omitted, `auto`, and unknown renderer values prefer WebGPU on Android and WebGL2 on Windows, iOS/iPadOS, macOS, and other platforms. Before startup, Android auto selects WebGL2 if the runtime/origin is unsuitable or the WebGPU API/adapter is unavailable. Explicit renderer overrides are preserved. Device/context initialization failures after this preflight do not trigger a backend retry. Both paths transfer the visible canvas once. Loader `started` waits for managed readiness and the first admitted canvas commit; it does not measure display scanout.

Application bootstrap code lives in `web/src/**/*.ts`; framework Web code lives in `../packages/platforms/web/Doroti.Host.Web/Web/*.ts`. `Microsoft.TypeScript.MSBuild` compiles both into runner-local `obj` directories, and publishing includes the resulting JavaScript. Node, npm, Bun, and a bundler are not required. Testbed and templates preload the same-origin fallback font and use the import-mapped `dotnet.js`. See [Web renderer options](../samples/DorotiTestbedApp/README.md#web-renderers-and-measurement-options).

### Linux Debian packages

On Debian 13 amd64, Linux Qt publish supports `-PackageFormat deb -Output <directory>`.
The profile publishes a self-contained, untrimmed Release JIT application and packages
an application-private Qt 6.12 runtime, launcher, desktop entry, icon and license notices.
WebEngine 6.140 is bundled by default; a separate local engine `.deb` can be installed
alongside the app without operating an APT repository. Explicit SDK prefixes are
required; runtime files are discovered automatically unless an optional reviewed
`doroti-sdk.json` inventory is supplied. See the [runtime guide](../packages/platforms/qt/qt-runtime.md). Configure
an explicit `DorotiDebPackageId`, maintainer, description and copyright file in the Linux
runner; see the [Qt packaging guide](../packages/platforms/qt/README.md#debian-packages)
for metadata, version rules and requirements. Omit `-PackageFormat` for existing directory
publish. Install/update with `sudo apt install ./<app>.deb`; remove with `sudo apt remove
<package-id>` or `sudo apt purge <package-id>`. User XDG data is retained. Local `.deb`
distribution does not enable automatic updates. Check installation and GUI behavior on the intended target host.
The launcher chooses native Wayland or xcb from the session and preserves explicit
settings. Qt 6.12 runtime behavior on Debian 13 Wayland/xcb remains unverified on target hardware.

### Window appearance

`DorotiViewConfiguration.appearance` controls the backdrop and titlebar independently. `unified` is the default titlebar style; `solid` selects a separate titlebar. Use Acrylic on Windows App SDK and Qt, with an optional macOS override for Acrylic or Liquid Glass.

On Windows 11 24H2 or later, request `new WindowBackdropOptions(WindowBackdropMode.acrylic)` without an experimental flag. The Material sample already requests Acrylic. App content must be transparent or translucent for the effect to be visible; omitted backdrop options and `system` remain opaque.

<details>
<summary>Compatibility with earlier Acrylic settings</summary>

`experimentalAcrylic` uses the same Acrylic implementation. `DOROTI_DEMO_EXPERIMENTAL_ACRYLIC=1` reproduces the legacy sample mode. Runtime kind/theme/tint/luminosity updates and state queries retain the `doroti/windows/experimental-acrylic` platform channel for compatibility.

</details>

## Framework structure

| Module | Responsibility |
| --- | --- |
| `Doroti.Framework.*` | Foundation, scheduling, services, animation, gestures, layout, painting, semantics, widgets, Material, and Cupertino |
| `Doroti.Runtime`, `Doroti.Ui`, `Doroti.Hosting` | Runtime support and shared startup, builder, and view contracts |
| `Doroti.App.Sdk` | Platform-neutral `net10.0` application assembly, shared assets, and the WGSL compiler that generates an app's shaders |
| `Doroti.Runner.Sdk` | Target runner validation, native/Web bootstrap, and plugin registration |
| `Doroti.Skia.Rendering`, `Doroti.Skia.RuntimeEffects` | Shared GPU rendering, scenes, text, images, effects generated from WGSL, and runtime-effect compilation |
| `Doroti.Host.WindowsAppSdk` + `.Native` | Managed framework integration and native C++ window/input handling |
| `Doroti.Host.Maui` | Android, UIKit, AppKit, Mac Catalyst, and optional Windows MAUI adapters |
| `Doroti.Host.Web` | Worker/canvas startup, input, accessibility, and resources |
| `Doroti.Host.Qt` | Qt 6 `QQuickWindow` (default), C ABI bridge, input, IME, desktop services, and accessibility |
| `Doroti.Target.*` | Platform-specific package composition and deployment |

Features and fixes belong directly in the owning framework, runtime, renderer, or host project. Update consumers when shared contracts change. The Dart-to-C# compiler and pinned Flutter checkout remain optional import and behavior-comparison tools; they do not overwrite maintained framework source and are not required for ordinary builds.

## Platform support

Host, renderer, and build-mode support varies by target. Signing, store distribution, input methods, accessibility, and performance require checks on the intended device and configuration.

Native controls and WebView have host-specific composition constraints. Frame textures support CPU RGBA, Android Surface/AHB, and Windows D3D11 inputs. Web textures accept Canvas/video/frame GPU input on WebGPU or explicit WebGL. iOS/macOS Metal and Linux DMA-BUF camera adapters require runtime verification before use.

## Development and repository layout

| Path | Contents |
| --- | --- |
| [`src/`](src/) | Shared framework, runtime, rendering, tooling, and SDK |
| [`../packages/`](../packages/README.md) | Material/Cupertino implementations and platform host/target providers |
| [`templates/`](templates/) | `doroti-app` application workspace template |
| [`eng/`](eng/) | Build, run, packaging, and diagnostic scripts |
| [`../tools/`](../tools/) | Repository developer tools |
| [`../tools/Doroti.DartToCSharp/`](../tools/Doroti.DartToCSharp/) | Optional Dart/Flutter import compiler |

Keep generated tool output under `.doroti/` or `artifacts/`. Retained milestone records belong in `../history/`. Compiler-owned `.g.cs` files are not compiled into `src/Doroti.Framework.*`. Repository JSON uses `System.Text.Json`.

## License

Doroti uses the [BSD 3-Clause License](../LICENSE). See [third-party notices](THIRD-PARTY-NOTICES.md) for source and package attribution.
