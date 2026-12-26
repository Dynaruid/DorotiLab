# Doroti Custom Carousel Sample

[gskinnerTeam/flutter_custom_carousel](https://github.com/gskinnerTeam/flutter_custom_carousel)의 예제 앱을 Doroti C#으로 옮긴 독립 예제 앱입니다.
캐러셀은 Doroti.CustomCarousel을, 상태 바인딩은 Doroti.Riverpod를 사용합니다. [Doroti.CustomCarousel](../../packages/Doroti.CustomCarousel/README.md) · [Doroti.Riverpod](../../packages/Doroti.Riverpod/README.md)

## 코드 구조

- Models는 데모 목록, 사진, 토핑, 카드, 계좌, 앨범 데이터를 정의합니다. [CarouselCatalog.cs](src/Models/CarouselCatalog.cs)
- ViewModels는 화면 전환과 항목 선택, 사진 상세, 토핑, 셔플 상태를 관리합니다. [GalleryViewModel.cs](src/ViewModels/GalleryViewModel.cs) · [DemoViewModel.cs](src/ViewModels/DemoViewModel.cs)
- Views는 화면과 애니메이션을 렌더링하고 각 캐러셀 컨트롤러의 수명을 관리합니다. [CarouselGallery.cs](src/Views/CarouselGallery.cs)
- Provider는 앱과 데모 범위의 ViewModel을 연결합니다. 갤러리 선택은 데모에서 돌아올 때 복원되며, 데모 상태는 다시 열 때 초기화됩니다. [CarouselProviders.cs](src/CarouselProviders.cs)

## 사용법

홈의 미리보기를 세로로 드래그하거나 ↑/↓ 또는 하단 선택 표시로 선택한 뒤 **Open**을 누릅니다.
홈 왼쪽 위의 **Carousel Gallery** 버튼을 누르면 앱 정보와 실행 환경(호스트, 런타임, 렌더러)을 보여 주는 다이얼로그가 열립니다. [AppInfoDialog.cs](src/Views/AppInfoDialog.cs)
미리보기와 데모는 뷰포트를 채웁니다. 제목과 조작부는 화면 가장자리의 반투명 블러 패널에 배치되며 시스템 안전 영역을 따릅니다.
각 데모에서 터치·마우스 드래그와 해당 축의 스크롤 입력을 사용합니다.
가로 데모는 일반 세로 휠, 수평 wheel/trackpad 입력 또는 Shift+wheel을 사용할 수 있습니다.

| 데모 | 동작 |
| --- | --- |
| Cover Slider | 세 개의 가로 루프 목록. 사진을 누르면 상세 보기 |
| Circular Menu | 원형 배치, 거리별 scale/blur. 선택된 토핑을 눌러 버거에서 추가·제거 |
| Card Deck | 비루프 카드 덱, sticky snapping, Previous/Next와 Shuffle |
| Digital Wallet | 카드가 가로 스와이프를 따라 움직이며 왼쪽으로 밀면 다음 계좌가 나타납니다. 선택한 계좌의 잔액을 표시합니다 |
| Record Box | 세로 루프, 깊이 방향으로 이어지는 9장 앨범과 원근 기울기. 드러난 앨범 가장자리를 눌러 선택 |

Record Box의 홈 미리보기는 표지 9장을 미리 합성한 투명 WebP 한 장을 사용합니다. 표시 폭과 화면 배율에 맞춰 64px 단위로 디코딩하고, 화면 크기가 바뀌면 새 이미지가 준비될 때까지 이전 이미지를 표시합니다. 상세 화면에서는 각 앨범을 개별적으로 그립니다.

앨범이나 배치·명암을 수정한 뒤에는 저장소 루트에서 `dotnet run --project samples/DorotiCarouselApp/tools/RecordPreview -c Release`를 실행해 미리보기를 다시 생성합니다.

## 실행

저장소 루트 `DorotiLab`에서 실행합니다.
[global.json](../../global.json)에 지정된 .NET SDK와 대상 플랫폼의 빌드 도구가 필요합니다.
WebAssembly 빌드에는 `wasm-tools` 워크로드가 필요합니다.

```powershell
# Windows App SDK
pwsh -File Doroti/eng/doroti.ps1 run --app samples/DorotiCarouselApp --platform windows

# Windows MAUI
pwsh -File Doroti/eng/doroti.ps1 run --app samples/DorotiCarouselApp --platform windows-maui

# Windows MAUI Release 게시 및 실행
pwsh -NoProfile -File ./helpers/deploy-helper/deploy.ps1 -Platform windows-maui -App Carousel

# Web 기본·권장 Release AOT 게시와 로컬 미리보기
pwsh -NoProfile -File ./helpers/deploy-helper/deploy-web.ps1 -App Carousel
```

### Web Release 게시

Web 실행 확인은 Release Mono WASM AOT를 기본·권장으로 사용합니다.
[배포 helper](../../helpers/deploy-helper/README.md#web)가 게시·임시 서버·브라우저 열기를 함께 처리합니다.
메뉴에서 Enter로 .NET 10 / Release / AOT / threaded를 선택합니다. 첫 AOT 게시에는 시간이 더 걸립니다.

기본값은 net10/threaded입니다. helper의 `-WebExecutionMode auto`를 선택하면
두 variant를 함께 게시하고 비격리 HTTPS 호스팅에서는 compatible을 선택합니다.
단일 compatible은 `-WebExecutionMode compatible`을 사용합니다. run/watch의
모드를 바꿀 때는 rebuild·서버 재시작·page reload가 필요합니다. compatible Hot Reload와
실제 Safari/모바일 성능 인수 상태는 [Web 가이드](../../packages/platforms/web/README.md)를 확인하세요.

```powershell
pwsh -NoProfile -File ./helpers/deploy-helper/deploy-web.ps1 -App Carousel -Port 5226
```

브라우저가 자동으로 열리며 `http://127.0.0.1:5226`에 직접 접속할 수도 있습니다.
WASM threads에 필요한 COOP/COEP 헤더를 제공하며 `Ctrl+C`로 서버와 helper를 함께 종료합니다.
non-AOT 비교는 `-Mode Mono`로 명시합니다. 빠른 Debug 개발은
`dotnet run --project samples/DorotiCarouselApp/web/DorotiCarouselApp.Web.csproj -c Debug`를 사용합니다.

워크스페이스는 `windows`, `windows-maui`, `web`, `android`, `ios`, `linux`, `macos`, `maccatalyst`를 선언합니다.
다른 플랫폼은 해당 호스트와 SDK에서 같은 CLI의 `--platform` 값을 바꿔 실행합니다.
예: `pwsh -File Doroti/eng/doroti.ps1 run --app samples/DorotiCarouselApp --platform android`.

## 플랫폼별 빌드와 옵션

아래는 **저장소 루트의 PowerShell**에서 실행하는 직접 .NET 명령입니다. 대상 OS와 빌드 케이스에 맞는 명령을 선택하세요. `build`는 컴파일, `publish`는 배포 산출물 생성입니다. 기기 설치·실행은 별도이며 공용 앱 `.csproj` 대신 플랫폼 러너를 지정합니다.

`dotnet`을 실행한 위치에서 적용되는 `global.json`이 SDK를 선택합니다. 런타임·난독화 같은 MSBuild 옵션은 아래 `dotnet` 명령에 전달합니다. [플랫폼 도구 준비](../../Doroti/README.ko.md)

### 기본 빌드와 Release 기본값

| 플랫폼 | 빌드 호스트 / RID | Debug 빌드 | 직접 빌드의 Release 기본값 |
| --- | --- | --- | --- |
| Windows App SDK | Windows / `win-x64` | `dotnet build ./samples/DorotiCarouselApp/windowsappsdk/DorotiCarouselApp.WindowsAppSdk.csproj -c Debug` | CoreCLR JIT |
| Windows MAUI | Windows / `win-x64` | `dotnet build ./samples/DorotiCarouselApp/windows/DorotiCarouselApp.Windows.csproj -c Debug` | CoreCLR JIT |
| Android | Windows, macOS / `android-arm64`, `android-x64` | `dotnet build ./samples/DorotiCarouselApp/android/DorotiCarouselApp.Android.csproj -c Debug -r android-arm64` | Mono profiled AOT (ARM64) |
| iOS | macOS + Xcode / `ios-arm64`, `iossimulator-arm64`, `iossimulator-x64` | `dotnet build ./samples/DorotiCarouselApp/ios/DorotiCarouselApp.iOS.csproj -c Debug -r iossimulator-arm64 -p:DorotiCompilationMode=Mono -p:PublishAot=false` | Mono / .NET 10 / `iossimulator-arm64` |
| Linux Qt | Linux x64 + Qt / `linux-x64` | `dotnet build ./samples/DorotiCarouselApp/linux/DorotiCarouselApp.Linux.csproj -c Debug -r linux-x64` | CoreCLR JIT |
| macOS AppKit | Apple Silicon Mac + Xcode / `osx-arm64` | `dotnet build ./samples/DorotiCarouselApp/macos/DorotiCarouselApp.MacOS.csproj -c Debug -r osx-arm64` | CoreCLR JIT |
| Mac Catalyst | Apple Silicon Mac + Xcode / `maccatalyst-arm64` | `dotnet build ./samples/DorotiCarouselApp/macos/DorotiCarouselApp.MacCatalyst.csproj -c Debug -r maccatalyst-arm64` | Mono AOT |
| Web | Windows, macOS, Linux + `wasm-tools` / `browser-wasm` | `dotnet build ./samples/DorotiCarouselApp/web/DorotiCarouselApp.Web.csproj -c Debug` | Mono WASM AOT (`publish`) |

Windows MAUI 빌드에는 .NET 10 SDK의 `maui-windows` 워크로드가 필요합니다.

Android x64 에뮬레이터는 `-r android-x64`, Intel Mac의 iOS 시뮬레이터는 `-r iossimulator-x64`로 바꿉니다. iOS Release NativeAOT에는 아래 별도의 .NET 11 **publish** 절차를 사용하세요.

### 데스크톱 단일 실행 파일 게시

Windows App SDK는 `PublishSingleFile=true`를 지원합니다. Linux Qt 6.12 번들은
교체 가능한 공유 라이브러리를 포함하는 폴더 게시를 사용합니다. 다음 명령 전에
Qt SDK와 재배포 inventory를 구성하세요.

```powershell
# Windows: single EXE, .NET/Windows App SDK self-contained
dotnet publish ./samples/DorotiCarouselApp/windowsappsdk/DorotiCarouselApp.WindowsAppSdk.csproj -c Release -p:PublishSingleFile=true -o ./temp/publish/carousel-windows
# Linux: Qt publication requires a reviewed Qt 6.12 SDK runtime; use directory output
dotnet publish ./samples/DorotiCarouselApp/linux/DorotiCarouselApp.Linux.csproj -c Release --self-contained true -p:DorotiBuildQtNative=true -o ./temp/publish/carousel-linux
```

단일 실행 파일은 실행 시 DLL과 콘텐츠를 추출합니다. ReadyToRun/난독화 옵션도 함께
사용할 수 있으며, 트리밍·NativeAOT는 지원하지 않습니다. macOS AppKit·Mac Catalyst는
현재 .NET Apple SDK의 제한으로 `.app` 게시를 사용합니다.

### 데스크톱 JIT, ReadyToRun, 난독화

대상 플랫폼에서 원하는 게시 케이스 하나를 실행합니다. 각 러너에 선언된 RID를 사용합니다.

#### Windows App SDK

```powershell
# Release JIT
dotnet publish ./samples/DorotiCarouselApp/windowsappsdk/DorotiCarouselApp.WindowsAppSdk.csproj -c Release -p:PublishReadyToRun=false -p:DorotiObfuscate=false
# Release JIT + Obfuscar
dotnet publish ./samples/DorotiCarouselApp/windowsappsdk/DorotiCarouselApp.WindowsAppSdk.csproj -c Release -p:PublishReadyToRun=false -p:DorotiObfuscate=true
# Release ReadyToRun
dotnet publish ./samples/DorotiCarouselApp/windowsappsdk/DorotiCarouselApp.WindowsAppSdk.csproj -c Release -p:PublishReadyToRun=true -p:DorotiObfuscate=false
# Release ReadyToRun + Obfuscar
dotnet publish ./samples/DorotiCarouselApp/windowsappsdk/DorotiCarouselApp.WindowsAppSdk.csproj -c Release -p:PublishReadyToRun=true -p:DorotiObfuscate=true
```

#### Linux Qt

```powershell
# Release JIT
dotnet publish ./samples/DorotiCarouselApp/linux/DorotiCarouselApp.Linux.csproj -c Release -p:PublishReadyToRun=false -p:DorotiObfuscate=false
# Release JIT + Obfuscar
dotnet publish ./samples/DorotiCarouselApp/linux/DorotiCarouselApp.Linux.csproj -c Release -p:PublishReadyToRun=false -p:DorotiObfuscate=true
# Release ReadyToRun
dotnet publish ./samples/DorotiCarouselApp/linux/DorotiCarouselApp.Linux.csproj -c Release -p:PublishReadyToRun=true -p:DorotiObfuscate=false
# Release ReadyToRun + Obfuscar
dotnet publish ./samples/DorotiCarouselApp/linux/DorotiCarouselApp.Linux.csproj -c Release -p:PublishReadyToRun=true -p:DorotiObfuscate=true
```

#### macOS AppKit

```powershell
# Release JIT
dotnet publish ./samples/DorotiCarouselApp/macos/DorotiCarouselApp.MacOS.csproj -c Release -p:PublishReadyToRun=false -p:DorotiObfuscate=false
# Release JIT + Obfuscar
dotnet publish ./samples/DorotiCarouselApp/macos/DorotiCarouselApp.MacOS.csproj -c Release -p:PublishReadyToRun=false -p:DorotiObfuscate=true
# Release ReadyToRun
dotnet publish ./samples/DorotiCarouselApp/macos/DorotiCarouselApp.MacOS.csproj -c Release -p:PublishReadyToRun=true -p:DorotiObfuscate=false
# Release ReadyToRun + Obfuscar
dotnet publish ./samples/DorotiCarouselApp/macos/DorotiCarouselApp.MacOS.csproj -c Release -p:PublishReadyToRun=true -p:DorotiObfuscate=true
```

Mac Catalyst의 Release Mono AOT는 `dotnet build ./samples/DorotiCarouselApp/macos/DorotiCarouselApp.MacCatalyst.csproj -c Release -r maccatalyst-arm64`로 빌드합니다. 이 Mono 경로는 Obfuscar 적용 대상에서 제외합니다. 이 저장소의 NativeAOT 프로필은 iOS 실기기용이므로 위 데스크톱 러너에 `PublishAot=true`를 추가하지 않습니다.

### Android Mono, JIT, AOT, CoreCLR

.NET 10 기본 ARM64 Release는 Mono profiled AOT입니다. 아래 JIT/R2R 케이스는 Mono AOT와 profiled AOT를 **모두** 끕니다. `DorotiCompilationMode=Mono`는 Android의 공용 프로필 이름이며, 실제 런타임은 `UseMonoRuntime`으로 선택합니다.

```powershell
# .NET 10 / Mono profiled AOT: Obfuscar is skipped
dotnet build ./samples/DorotiCarouselApp/android/DorotiCarouselApp.Android.csproj -c Release -r android-arm64 `
    -p:UseMonoRuntime=true -p:RunAOTCompilation=true `
    -p:AndroidEnableProfiledAot=true -p:PublishReadyToRun=false `
    -p:AndroidPackageFormats=apk

# .NET 10 / Mono JIT + Obfuscar
dotnet build ./samples/DorotiCarouselApp/android/DorotiCarouselApp.Android.csproj -c Release -r android-arm64 `
    -p:DorotiCompilationMode=Mono -p:PublishAot=false `
    -p:RunAOTCompilation=false -p:AndroidEnableProfiledAot=false `
    -p:AndroidPackageFormats=apk -p:UseMonoRuntime=true `
    -p:PublishReadyToRun=false -p:DorotiObfuscate=true
# .NET 10 / experimental CoreCLR JIT + Obfuscar
dotnet build ./samples/DorotiCarouselApp/android/DorotiCarouselApp.Android.csproj -c Release -r android-arm64 `
    -p:DorotiCompilationMode=Mono -p:PublishAot=false `
    -p:RunAOTCompilation=false -p:AndroidEnableProfiledAot=false `
    -p:AndroidPackageFormats=apk -p:UseMonoRuntime=false `
    -p:PublishReadyToRun=false -p:DorotiObfuscate=true
```

.NET 11 CoreCLR JIT/R2R는 해당 SDK의 Android/MAUI 워크로드를 설치한 뒤 사용합니다. 모든 샘플에서 저장소의 공용 SDK 선택 폴더를 사용하며, 아래 프로젝트 경로는 이동한 폴더 기준입니다. SDK 선택과 원래 폴더 복귀를 위해 `Push-Location`/`try`/`finally` 블록 전체를 복사합니다. 아래 두 빌드 중 필요한 케이스를 선택하고, 난독화를 끄려면 `DorotiObfuscate=false`로 바꿉니다.

```powershell
Push-Location ./samples/DorotiCupertinoApp2/android/sdk/net11
try {
    dotnet --version
    # .NET 11 / CoreCLR JIT + Obfuscar
    dotnet build ../../../../DorotiCarouselApp/android/DorotiCarouselApp.Android.csproj -c Release -r android-arm64 `
        -p:DorotiCompilationMode=Mono -p:PublishAot=false `
        -p:RunAOTCompilation=false -p:AndroidEnableProfiledAot=false `
        -p:AndroidPackageFormats=apk -p:DorotiAndroidTargetFramework=net11.0-android `
        -p:DorotiAndroidMauiVersion=11.0.10 -p:MauiVersion=11.0.10 `
        -p:UseMonoRuntime=false -p:PublishReadyToRun=false `
        -p:DorotiObfuscate=true
    # .NET 11 / CoreCLR ReadyToRun + Obfuscar
    dotnet build ../../../../DorotiCarouselApp/android/DorotiCarouselApp.Android.csproj -c Release -r android-arm64 `
        -p:DorotiCompilationMode=Mono -p:PublishAot=false `
        -p:RunAOTCompilation=false -p:AndroidEnableProfiledAot=false `
        -p:AndroidPackageFormats=apk -p:DorotiAndroidTargetFramework=net11.0-android `
        -p:DorotiAndroidMauiVersion=11.0.10 -p:MauiVersion=11.0.10 `
        -p:UseMonoRuntime=false -p:PublishReadyToRun=true `
        -p:DorotiObfuscate=true
} finally { Pop-Location }
```

기기 선택·빌드·설치·실행은 [공용 배포 도구](../../helpers/deploy-helper/README.md)에 `-App Carousel`을 지정하면 됩니다.

```powershell
# .NET 10 / Release / Mono Profiled AOT
pwsh -NoProfile -File ./helpers/deploy-helper/deploy-android.ps1 -App Carousel
# .NET 11 / Release / CoreCLR ReadyToRun
pwsh -NoProfile -File ./helpers/deploy-helper/deploy-android.ps1 -App Carousel -DotnetVersion 11
```

### iOS 시뮬레이터와 실기기 NativeAOT

```powershell
pwsh -NoProfile -File ./helpers/deploy-helper/deploy-ios.ps1 -App Carousel -Target simulator
pwsh -NoProfile -File ./helpers/deploy-helper/deploy-ios.ps1 -App Carousel -Target device
```

샘플의 `ios` 폴더에서 .NET 11을 선택합니다. 시뮬레이터는 CoreCLR로 빌드하고, 실기기 Release NativeAOT를 게시할 때는 로컬 서명 값을 지정합니다.

```powershell
Push-Location ./samples/DorotiCarouselApp/ios
try {
    dotnet build DorotiCarouselApp.iOS.csproj -c Debug -r iossimulator-arm64
    dotnet publish DorotiCarouselApp.iOS.csproj -c Release -r ios-arm64 `
        -p:DorotiCompilationMode=NativeAot `
        '-p:CodesignKey=YOUR_CERTIFICATE_SHA1' '-p:CodesignProvision=YOUR_PROFILE_UUID'
} finally { Pop-Location }
```

Mono 호환 빌드는 배포 도구에서 `-DotnetVersion 10`을 지정합니다.

### Web AOT, 비 AOT, 난독화, HTTPS 공유

아래 게시 명령 중 하나를 선택합니다. `dotnet run -c Release`는 WASM AOT 게시를 대신하지 않습니다. 게시물을 제공할 때는 WASM threads에 필요한 COOP/COEP 헤더를 설정하는 서버를 사용합니다.

```powershell
# Release WASM AOT: Obfuscar is skipped
dotnet publish ./samples/DorotiCarouselApp/web/DorotiCarouselApp.Web.csproj -c Release -p:RunAOTCompilation=true -o ./samples/DorotiCarouselApp/.doroti/publish/web
# Release without WASM AOT or obfuscation
dotnet publish ./samples/DorotiCarouselApp/web/DorotiCarouselApp.Web.csproj -c Release -p:RunAOTCompilation=false -p:DorotiObfuscate=false -o ./samples/DorotiCarouselApp/.doroti/publish/web
# Release without WASM AOT + Obfuscar
dotnet publish ./samples/DorotiCarouselApp/web/DorotiCarouselApp.Web.csproj -c Release -p:RunAOTCompilation=false -p:DorotiObfuscate=true -o ./samples/DorotiCarouselApp/.doroti/publish/web
python Doroti/eng/serve-isolated-web.py ./samples/DorotiCarouselApp/.doroti/publish/web/wwwroot --port 5226
```

브라우저에서 `http://127.0.0.1:5226`을 엽니다. Docker Desktop이 준비되어 있으면 [Quick Tunnel](../../helpers/deploy-helper/cloudflared/README.md)로 HTTPS 공유도 가능합니다.

```powershell
# Default Release WASM AOT
pwsh -NoProfile -File ./helpers/deploy-helper/deploy-tunnel.ps1 start -App ./samples/DorotiCarouselApp
# Non-AOT Release
pwsh -NoProfile -File ./helpers/deploy-helper/deploy-tunnel.ps1 start -App ./samples/DorotiCarouselApp -DisableAot
# Non-AOT Release + Obfuscar
pwsh -NoProfile -File ./helpers/deploy-helper/deploy-tunnel.ps1 start -App ./samples/DorotiCarouselApp -DisableAot -Obfuscate
```

`-DisableAot`·`-Obfuscate`는 `-SkipPublish`와 함께 사용할 수 없습니다.

### 옵션 조합과 난독화 범위

| 케이스 | Obfuscar |
| --- | --- |
| Debug / Hot Reload | 항상 제외 |
| Release JIT / 비 AOT Web | `DorotiObfuscate=true`일 때 적용 |
| Release ReadyToRun | IL 난독화 후 R2R 컴파일 |
| Mono AOT / profiled AOT / WASM AOT / iOS NativeAOT / Mac Catalyst Mono | 제외 |

난독화의 기본값은 꺼짐이며, 공용 앱 DLL의 내부 이름만 변경하고 공개 API는 유지합니다. `-p:DorotiObfuscarHideStrings=true`로 문자열 숨김을 추가하고 `-p:DorotiObfuscarRules=obfuscar-rules.xml`로 공용 앱 폴더 기준 예외 파일을 선택할 수 있습니다. 난독화 게시에 `--no-build`는 사용할 수 없습니다.

서로 다른 SDK·RID·런타임의 산출물을 따로 보관하려면 명령에 `--artifacts-path ./Doroti/artifacts/<고유-케이스-이름>`을 추가합니다. `mapping.xml`과 원본 PDB는 내부 분석 자료로 보관하고 배포하지 않습니다.

## 소스와 라이선스

원본 사진과 카드 이미지는 `assets/images/`에 있으며 공통 앱 DLL에 내장됩니다.
탐색·셔플 버튼은 [Doroti.Icons.Material](../../packages/Doroti.Icons.Material/README.md)의 아이콘을 사용합니다.
`Doroti.Material`이 아이콘 패키지를 참조하며, 폰트는 각 View에서 처음 사용할 때 자동 등록됩니다.
Release 빌드·게시에서는 사용한 글리프만 남기고, 아이콘 패키지의 라이선스도 출력에 포함합니다.
원본 BSD 3-Clause 라이선스는
[assets/LICENSE.flutter_custom_carousel](assets/LICENSE.flutter_custom_carousel)에 있습니다.
앱과 각 참조 라이브러리가 등록한 고지는 빌드·게시 출력의 `licenses/`에 포함됩니다.
Qt 고지는 Linux Qt 러너에서만 추가합니다. 단일 파일 게시도 실행 파일과 `licenses/`를
함께 배포합니다.
애니메이션 효과는 Doroti의 Transform/Opacity/ImageFiltered 조합을 사용합니다.
원본 shimmer/tint, Hero 전환과 지갑 거래 목록은 이 예제에 포함하지 않습니다.

Linux runtime publication uses an explicit Qt 6.12.0 Framework SDK and independent
WebEngine 6.140.0 SDK for this WebView-enabled sample. Set the SDK prefixes and
provide reviewed source/notice inventories as described in the
[Qt runtime guide](../../packages/platforms/qt/qt-runtime.md). WebEngine is bundled
by default. A separate engine/app `.deb` pair can be installed together with APT
without operating an engine repository. Single-file Qt publication is explicitly
unsupported by this bundle profile.
