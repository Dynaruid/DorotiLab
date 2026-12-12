# Thin ice

[English](README.md) · [플랫폼별 검증과 측정 기록](../../history/26/12/13/thin-ice.md)

이 시제품에서는 복어 Pip을 건드리거나 연못 일지로 스크롤해 **Bubble stream**을 켤 수 있습니다. 다음 버전은 [Vesper 랜턴](../../work.md)으로 기획했습니다. 투명한 포인터 리스너가 입력을 관찰하고 40 × 24 격자의 열을 WGSL 배경 효과에 전달합니다. 설정 패널은 얼음 밖에 있고 창이 좁아지면 아래로 내려갑니다.

![마지막 서리와 조작부 조정 전의 Windows 시제품](screenshots/pip-windows.png)

## Windows에서 실행하기

저장소 루트에서 PowerShell 7을 사용합니다. [global.json](../../global.json)에 맞는 .NET SDK, [Windows C++ 빌드 도구와 SDK](../../Doroti/README.ko.md), Python 3, rustup과 Rust 1.95.0을 준비하세요. Vulkan을 지원하는 Windows x64 환경이 필요합니다. App SDK는 저장소의 [WGSL 컴파일러](../../tools/Doroti.Wgsl/README.md)를 `tools/Doroti.Wgsl/target/debug`에서 찾습니다. 앱 빌드가 Cargo를 실행하지 않으므로 모든 플랫폼에서 처음 한 번은 컴파일러를 직접 빌드하세요.

```powershell
python Doroti/eng/run-with-timeout.py --timeout 1200 cargo build --locked --manifest-path tools/Doroti.Wgsl/Cargo.toml
python Doroti/eng/run-with-timeout.py --timeout 1200 dotnet build samples/DorotiIceApp/windowsappsdk/DorotiIceApp.WindowsAppSdk.csproj -c Release
& ./samples/DorotiIceApp/windowsappsdk/bin/Release/net10.0-windows10.0.19041.0/win-x64/DorotiIceApp.WindowsAppSdk.exe
```

실행 전에 `$env:DOROTI_WINDOWS_GRAPHITE='0'`을 설정하면 얼음 없이 연못 페이지가 열리고 패널에 렌더러와 미지원 사유가 표시됩니다. `Remove-Item Env:DOROTI_WINDOWS_GRAPHITE`로 기본 설정을 복원합니다.

## 조작

- 드래그하면 페이지가 스크롤되면서 얼음이 녹습니다. 같은 자리를 550ms 동안 누르면 금이 갑니다. 광원은 마우스를 따라가고 터치에서는 고정됩니다.
- **Thickness**가 0이면 효과 패스를 건너뜁니다. **Frost**로 서리와 흐림을 조절합니다. **Refreeze**를 0으로 두면 녹은 자국과 **Melt all** 상태를 유지합니다. **Refreeze all**은 균열을 남기고 격자만 초기화합니다.
- Tab과 Shift+Tab으로 이동하고 방향키로 슬라이더를 조절합니다. Enter로 버튼과 스위치를 조작합니다. **Crack center**로 가운데에 금을 내고 **Clear cracks**로 지웁니다.
- Low·Medium·High는 서리 샘플 1·5·9개와 최근 균열 2·4·8개를 사용합니다. High에서 색 번짐이 추가됩니다. Android는 Low, Windows는 Medium, Web은 High로 시작합니다. 설정은 창을 닫을 때 초기화됩니다.
- **Bubble stream**은 처음에 꺼져 있습니다. 동작 줄이기 설정에서는 얼음 전환을 즉시 끝내고 진행 표시를 정지합니다. 얼음 변화가 끝나면 ticker도 멈춥니다.

## Web

Node.js와 .NET 10 WebAssembly 빌드 워크로드(SDK 11에서는 `wasm-tools-net10`)를 준비합니다.

```powershell
python Doroti/eng/run-with-timeout.py --timeout 1200 dotnet publish samples/DorotiIceApp/web/DorotiIceApp.Web.csproj -c Release -p:RunAOTCompilation=false -p:DorotiWebExecutionMode=threaded -p:DorotiCompilationMode=Mono -o temp/ice-web
node packages/platforms/web/tests/serve-publish.mjs temp/ice-web/wwwroot
```

출력 중 `"isolated":true`인 로컬 주소에 `/?dorotiRenderer=worker-direct-webgl` 또는 `/?dorotiRenderer=worker-direct-webgpu`를 붙여 엽니다. 스레드 실행에는 격리 헤더가 필요합니다. Ctrl+C로 서버를 종료합니다.

## Android

[플랫폼 안내](../../Doroti/README.ko.md)에 따라 Android 워크로드, Android SDK와 JDK 17을 준비하고 ARM64 디버그 APK를 빌드합니다.

```powershell
python Doroti/eng/run-with-timeout.py --timeout 1200 dotnet build samples/DorotiIceApp/android/DorotiIceApp.Android.csproj -r android-arm64 -c Debug
```

서명된 APK는 `android/bin/android-arm64/Debug/net10.0-android/android-arm64/`에 생성됩니다. 실기기 검증은 보류했습니다.

[Roboto 라이선스](assets/fonts/LICENSE.roboto.txt) · [셰이더](assets/shaders/ice.wgsl) · [CPU 상태](src/Ice/IceField.cs)
