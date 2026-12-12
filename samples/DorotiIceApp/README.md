# Thin ice

[한국어](README.ko.md) · [Platform results and timings](../../history/26/12/13/thin-ice.md)

This prototype features Pip the pufferfish. Tap the pond, scroll to the log or switch on **Bubble stream**. The [Vesper storm lantern design](../../work.md) is planned for the next version. A translucent pointer listener feeds a 40 × 24 heat grid to a single WGSL backdrop pass. The controls sit outside the filtered viewport and move below it on narrow screens.

![Windows prototype before the last frost and controls adjustments](screenshots/pip-windows.png)

## Run on Windows

Use PowerShell 7 from the repository root. Install the SDK in [global.json](../../global.json), the [Windows C++ build tools and SDK](../../Doroti/README.md), Python 3 and Rust via rustup with toolchain 1.95.0. Use a Vulkan-capable Windows x64 host. The App SDK looks for the repository [WGSL compiler](../../tools/Doroti.Wgsl/README.md) under `tools/Doroti.Wgsl/target/debug`. Build it once before building any runner. The app build does not invoke Cargo.

```powershell
python Doroti/eng/run-with-timeout.py --timeout 1200 cargo build --locked --manifest-path tools/Doroti.Wgsl/Cargo.toml
python Doroti/eng/run-with-timeout.py --timeout 1200 dotnet build samples/DorotiIceApp/windowsappsdk/DorotiIceApp.WindowsAppSdk.csproj -c Release
& ./samples/DorotiIceApp/windowsappsdk/bin/Release/net10.0-windows10.0.19041.0/win-x64/DorotiIceApp.WindowsAppSdk.exe
```

To check fallback behavior, set `$env:DOROTI_WINDOWS_GRAPHITE='0'` before launching the executable. The panel shows the backend and reason, and the guide works without ice. Remove the override with `Remove-Item Env:DOROTI_WINDOWS_GRAPHITE` to return to the default.

## Controls

- Drag to scroll and melt. Hold still for 550 ms to fracture the ice. The light follows a mouse. Touch keeps the light fixed.
- **Thickness** at zero bypasses the pass. **Frost** changes blur and whitening. Set **Refreeze** to zero to preserve a trail or keep **Melt all** active. **Refreeze all** resets the grid without clearing cracks.
- Tab or Shift+Tab moves focus. Use arrows on sliders and Enter on buttons and switches. **Crack center** and **Clear cracks** also work without a pointer.
- Low, Medium and High use 1, 5 and 9 frost samples and retain the last 2, 4 and 8 cracks. High adds color dispersion. Android starts on Low, Windows on Medium and Web on High. Settings last until the window closes.
- Bubble stream starts off. Reduced motion skips ice transitions and keeps the stream still. The ice ticker stops once the surface settles.

## Web

Install Node.js and the .NET 10 WebAssembly build workload (`wasm-tools-net10` on SDK 11).

```powershell
python Doroti/eng/run-with-timeout.py --timeout 1200 dotnet publish samples/DorotiIceApp/web/DorotiIceApp.Web.csproj -c Release -p:RunAOTCompilation=false -p:DorotiWebExecutionMode=threaded -p:DorotiCompilationMode=Mono -o temp/ice-web
node packages/platforms/web/tests/serve-publish.mjs temp/ice-web/wwwroot
```

Use the local URL marked `"isolated":true`. Append `/?dorotiRenderer=worker-direct-webgl` or `/?dorotiRenderer=worker-direct-webgpu`. The threaded runtime requires isolation headers. Stop the server with Ctrl+C.

## Android

Install the Android workload, Android SDK and JDK 17 following the [platform guide](../../Doroti/README.md). Build the ARM64 debug APK with

```powershell
python Doroti/eng/run-with-timeout.py --timeout 1200 dotnet build samples/DorotiIceApp/android/DorotiIceApp.Android.csproj -r android-arm64 -c Debug
```

The signed package is under `android/bin/android-arm64/Debug/net10.0-android/android-arm64/`. Physical device testing is pending.

[Roboto license](assets/fonts/LICENSE.roboto.txt) · [Shader](assets/shaders/ice.wgsl) · [CPU state](src/Ice/IceField.cs)
