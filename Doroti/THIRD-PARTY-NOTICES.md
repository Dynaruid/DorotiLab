# Third-party notices

Doroti is independently implemented. Reference checkouts are not runtime dependencies. Any source that is selected for adaptation must also appear in the source and provenance manifests before it can enter a product project.

## Flutter

- Upstream: https://github.com/flutter/flutter
- Pinned R3 API baseline: `56b8e1a851a594b1a154f8ea93270807dab22b9a`
- Use: read-only API and behavior reference
- License: BSD 3-Clause; see [the retained license](LICENSES/Flutter-LICENSE.md). The optional reference checkout is prepared separately.
- Copyright: Copyright 2014 The Flutter Authors

## Flutter widget translations

- Source: Widgets, Cupertino and Material ARBs at the R3 revision above.
- Use: localized strings and locale-specific layout data in the optional `Doroti.Localizations.*` packages.
- License: BSD 3-Clause; see [the retained license](LICENSES/Flutter-LICENSE.md).
- Source checksums and adaptations: [widget-provenance.json](docs/localization/widget-provenance.json).

## Riverpod

`Doroti.Riverpod` uses Riverpod as a reference for its provider and widget APIs.
The package retains Riverpod's MIT license and copyright notice. [Riverpod notice](../packages/Doroti.Riverpod/THIRD-PARTY-NOTICES.md)

## CLDR cardinal plural rules

- Unicode CLDR 49, revision `96e54b273d2da4ec6fbad350ba19ff23fa24a588`.
- Source: https://github.com/unicode-org/cldr/blob/96e54b273d2da4ec6fbad350ba19ff23fa24a588/common/supplemental/plurals.xml
- Use: 39 groups of cardinal conditions for plain decimal input in `Doroti.Intl/CardinalPluralRules.cs`.
- License: Unicode-3.0; see [the retained license](LICENSES/Unicode-3.0.txt).
- Source and license hashes and the regeneration command: [plural-provenance.json](src/Doroti.Intl/data/plural-provenance.json).

## Unicode paragraph analysis

- Avalonia 12.2.0 at revision `5d9e6d1b0e87337f74f233bead580db186412357` supplies the Unicode 17.0.0 bidirectional, grapheme, word, and line break algorithms and tables. [Avalonia MIT license](LICENSES/Avalonia-MIT.txt)
- The imported files retain the Six Labors and Topten Software Apache-2.0 notices and the original attribution in the trie code. [Apache 2.0 terms](LICENSES/material-color-utilities-Apache-2.0.txt)
- ICU 79.1 supplies word lists for Thai, Lao, Khmer and Burmese. Doroti preserves the dictionary notices and deduplicates, sorts and compresses the entries for its managed segmenter. [ICU 79.1 license](LICENSES/ICU-79.1-LICENSE.txt) · [Thai attribution](LICENSES/Thai-dictionary-NOTICE.txt) · [Lao attribution](LICENSES/Lao-dictionary-NOTICE.txt) · [Khmer attribution](LICENSES/Khmer-dictionary-NOTICE.txt) · [Burmese attribution](LICENSES/Burmese-dictionary-NOTICE.txt)
- Doroti adapts the Unicode source namespace and access modifiers, fixes UAX #9 N0 and BD16, and applies the analyzed positions in the opt-in Skia renderer. [Pinned input hashes and changes](docs/localization/paragraph-unicode-provenance.json)

## Flutter rounded superellipse paths

- Upstream: Flutter engine `lib/web_ui/lib/rsuperellipse_param.dart`, revision `35e669cfa38f3f66d1a743486c1ddceed23f0841`
- Adapted file: `src/Doroti.Skia.Rendering/SkiaRSuperellipsePath.cs`
- Copyright 2013 The Flutter Authors; BSD 3-Clause, reproduced in [LICENSES/Flutter-LICENSE.md](LICENSES/Flutter-LICENSE.md).
- Changes: C# Skia path construction, radius normalization, roundoff guard and a shared contour for painting and clipping.
- The former `validation/fcr7-material-widget/mac-menu-source-provenance.json` was retired with the validation tree. The adapted source header and retained license remain in the current checkout; the historical provenance manifest is not an available current receipt.

## Material color image extraction

- Upstream behavior: https://github.com/material-foundation/material-color-utilities, Dart package `material_color_utilities 0.13.0`
- C# Wu source: https://github.com/albi005/MaterialColorUtilities/blob/v0.3.0/MaterialColorUtilities/Quantize/QuantizerWu.cs
- Adapted files: `../packages/Doroti.Material/src/MaterialImageQuantizerWu.cs`, `../packages/Doroti.Material/src/MaterialImageColorRuntime.cs`
- Copyright 2021 Google LLC; Copyright 2021-2022 project contributors
- License: Apache-2.0, reproduced in [LICENSES/material-color-utilities-Apache-2.0.txt](LICENSES/material-color-utilities-Apache-2.0.txt)
- Changes: 64-bit histogram moments, floating-point squared sums, Dart centroid rounding, pinned five-iteration Wsmeans initialization and score filtering/hue separation, explicit RGBA-to-ARGB conversion.
- `PaletteRandom` adapts seeded Dart VM Random from `sdk/lib/_internal/vm/lib/math_patch.dart`; Copyright 2012, the Dart project authors, BSD-3-Clause, reproduced in [LICENSES/dart-BSD-3-Clause.txt](LICENSES/dart-BSD-3-Clause.txt).
- The former `validation/image-pipeline/source-provenance.json` was retired with the validation tree. Current adapted source headers and retained licenses identify attribution; the historical hash manifest is no longer available in the active tree. NuGet `MaterialColorUtilities 0.3.0` supplies Lab/HCT color math.

## Web development server dependencies

- `Yarp.ReverseProxy 2.3.0` (Microsoft, MIT) forwards HTTP and WebSocket requests.
- `Microsoft.AspNetCore.Components.WebAssembly.Server 10.0.11` (Microsoft, MIT) supplies development debugging support and its debug-proxy dependencies.
- The development server uses ordinary NuGet `PackageReference` entries and is built locally in the application's development cache. `Doroti.Tool.Web` distributes the server project and C# sources; it does not repackage these external binaries. NuGet retains the upstream package license metadata and notices. These dependencies are not browser runtime assets.
- Upstream licenses: [YARP](https://github.com/dotnet/yarp/blob/v2.3.0/LICENSE.txt), [ASP.NET Core](https://github.com/dotnet/aspnetcore/blob/v10.0.11/LICENSE.txt).

## SkiaSharp

- Upstream: https://github.com/mono/SkiaSharp
- Packages: `SkiaSharp` and platform native assets `4.158.0`; public Graphite Vulkan, Metal and Dawn APIs are used. Silk.NET supplies standard Vulkan dispatch; no custom Skia binary is redistributed
- Use: GPU surface implementation behind the Windows App SDK, MAUI, AppKit, Web, and Linux/Qt hosts
- License: MIT; reference [license text](LICENSES/SkiaSharp-LICENSE.txt) and [native third-party notices](LICENSES/SkiaSharp-Native-THIRD-PARTY-NOTICES.txt) are retained verbatim from the pinned official Win32 NuGet archive. External NuGet package licenses are not automatically collected into Doroti build/publish output or repackaged by the common library rules.

## Silk.NET

- Upstream: https://github.com/dotnet/Silk.NET
- Packages: `Silk.NET.Direct3D11`, `Silk.NET.Direct3D12`, `Silk.NET.DXGI`, `Silk.NET.Direct3D11.Extensions.D3D11On12`, and the existing Vulkan packages, version 2.23.0
- Use: generated native graphics bindings; `Doroti.Graphics.DirectX` owns Windows COM references and uses the binding-independent SkiaSharp Direct3D API
- License: MIT; package license metadata is preserved by NuGet restore. Doroti does not collect a separate copy from the package cache.

## Microsoft Windows App SDK

- Upstream: https://github.com/microsoft/windowsappsdk
- Package: `Microsoft.WindowsAppSDK` 2.4.0 for the Windows App SDK host (the repository-wide central version is overridden by this host)
- Use: AppWindow, self-contained Windows App Runtime bootstrap/runtime, and native metadata used by the `HwndExactCpp` target
- License: Microsoft Windows App SDK package license terms; the restored `license.txt` and licenses for included Microsoft components govern use and redistribution

## Wayland background-effect protocol

- Upstream: https://gitlab.freedesktop.org/wayland/wayland-protocols
- Use: vendored `ext-background-effect-v1.xml` client protocol description for compositor blur negotiation
- License: MIT; the copyright and permission notice are preserved in each vendored XML file

## Linux Qt host

- Upstream: https://www.qt.io/ and https://code.qt.io/
- Use: dynamically linked system Qt 6 runtime modules for Linux windows, Quick controls and optional WebEngine/WebChannel.
- Selected license: LGPL-3.0 for the LGPL-capable Qt modules; GPL-only runtime modules and static Qt linkage are rejected by the native CMake policy.
- Qt WebEngine also includes Chromium and third-party code under their respective licenses: https://doc.qt.io/qt-6/qtwebengine-licensing.html
- Reference notices and license texts: [`packages/platforms/qt/native/licenses/`](../packages/platforms/qt/native/licenses/). The Qt host registers its notices for `licenses/doroti-linux/`; the optional GStreamer adapter adds LGPL-2.1 only when enabled. Single-file releases keep the license folder beside the executable. Qt/GStreamer binaries and vendor-specific third-party notices must be handled separately if bundled.

## Optional Linux GStreamer adapter

- Upstream: https://gstreamer.freedesktop.org/
- Use: optional dynamically linked GStreamer 1.24+ core/app/video/allocators libraries and restricted raw camera/GPU plugins. Disabled by default.
- Selected license: LGPL-2.1-or-later. Actual plugin and transitive dependency builds require separate review; a plugin's LGPL metadata alone does not certify its linked dependencies.
- The adapter accepts only its limited plugin list from a dedicated directory. It does not enable libav/x264/x265 or automatic playback plugins.

Distribution packaging must reproduce the applicable notice and license text for every promoted third-party source.


## DorotiTestbedApp Material sample adaptation

`samples/DorotiTestbedApp/src/MaterialSample/` adapts the local Flutter Material sample
in `reference/flutter_sample_app` (Flutter team, BSD-3-Clause). The original
copyright headers and license are retained in `LICENSE.flutter` in that directory.
The local Image demo and its WebP resource are the already retained reference extension.

`packages/Doroti.Icons.Material/assets/MaterialIcons.otf` is copied from the pinned
local Flutter SDK `bin/cache/artifacts/material_fonts/materialicons-regular.otf`.
Its pinned SDK license (CC BY 4.0) is retained alongside it as `LICENSE.materialicons.txt`.
The Roboto regular/medium/bold fonts come from the same SDK directory; their
Apache-2.0 license is retained as `LICENSE.roboto.txt`.

`packages/Doroti.Icons.Cupertino/assets/CupertinoIcons.ttf` and its adjacent
`CupertinoIcons.LICENSE` retain the Cupertino icon assets previously bundled by DorotiCupertinoApp2 (MIT).
Both icon packages retain the source fonts; build-time subsets are derived outputs.
Their bundled build tools use Mono.Cecil 0.11.6 (MIT); its notice is retained in
`tools/Doroti.IconTools/LICENSE.Mono.Cecil.txt` and included in both icon packages.
