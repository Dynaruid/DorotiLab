# Doroti

[English](README.md) | **한국어**

### XAML 없이 C#으로 만드는 크로스 플랫폼 UI

Doroti는 C#과 .NET으로 개발하는 실험적인 UI 프레임워크입니다. 위젯, 레이아웃, UI 동작을 C# 코드로 직접 작성하고, 데스크톱·모바일·웹에서 애플리케이션 코드를 공유할 수 있습니다.

Flutter에서 익숙한 Material·Cupertino API에 SkiaSharp 기반의 공통 렌더링 파이프라인과 플랫폼별 네이티브 연동을 제공합니다. 프레임워크 코드는 C#으로 직접 개발하고 유지보수합니다.

[시작하기](#시작하기) · [플랫폼별 구현](#플랫폼별-구현) · [문서](#문서)

> [!WARNING]
> Doroti는 활발히 개발 중인 실험적 프로젝트입니다. API, 동작, 프로젝트 구조는 하위 호환성 보장 없이 변경될 수 있으며, 플랫폼별 완성도에는 차이가 있습니다.

## 주요 특징

- **C#으로 작성하는 UI** — XAML 없이 위젯, 레이아웃, 상태와 상호작용을 정의합니다.
- **애플리케이션 코드 공유** — 플랫폼 중립 라이브러리에 UI를 작성하고, 각 플랫폼의 실행 프로젝트에서 사용합니다.
- **Material·Cupertino 위젯** — Flutter에서 익숙한 API를 C#으로 구현하고 유지보수합니다.
- **SkiaSharp 기반 GPU 렌더링** — C#에서 SkiaSharp를 통해 Skia Graphite를 사용하며, 플랫폼에 따라 Vulkan, Metal, WebGPU로 렌더링합니다.
- **이미지·배경 필터** — Gaussian·Progressive/Variable 블러, 행렬 변환, 팽창·침식, 채도·색상 필터와 직접 만든 효과를 제공합니다. 효과는 WGSL로 작성하며, 빌드가 Skia 페인트·필터나 독립 GPU 효과로 만듭니다. [WGSL 컴파일러 가이드](tools/Doroti.Wgsl/README.md)를 참고하세요.
- **네이티브 연동** — 플랫폼 호스트가 창, 입력, 텍스트 입력, 클립보드, 접근성 서비스를 연결합니다.
- **샘플 앱과 템플릿** — `DorotiTestbedApp`과 `doroti-app` 프로젝트 템플릿으로 구성을 살펴볼 수 있습니다.

## 플랫폼별 구현

위젯, 레이아웃, 페인팅, 시맨틱스 계층은 플랫폼 간에 공유합니다. 각 호스트는 네이티브 연동과 GPU 렌더링 표면을 제공합니다.

| 플랫폼 | 네이티브 호스트 | Doroti 구현체 | 기본 렌더링 백엔드 |
| --- | --- | --- | --- |
| Windows (기본) | Windows App SDK, C++ 자식 HWND (`HwndExactCpp`) | `Doroti.Host.WindowsAppSdk` + 네이티브 C++ 호스트 | Skia Graphite / Vulkan |
| Windows (선택) | .NET MAUI / WinUI | `Doroti.Host.Maui` | Skia Graphite / Vulkan |
| Android | .NET MAUI / Android 네이티브 뷰 | `Doroti.Host.Maui` | Skia Graphite / Vulkan |
| iOS | .NET MAUI / UIKit | `Doroti.Host.Maui` | Skia Graphite / Metal |
| macOS | 네이티브 AppKit / MetalKit (`MTKView`) | `Doroti.Host.Maui`의 AppKit 어댑터 | Skia Graphite / Metal |
| Mac Catalyst | .NET MAUI / UIKit (Mac Catalyst) | `Doroti.Host.Maui` | Skia Graphite / Metal |
| Web | .NET WebAssembly, 렌더링 Worker / canvas | `Doroti.Host.Web` | desktop/iOS: Ganesh/WebGL2, Android: Graphite/Dawn/WebGPU 우선 |
| Linux | Qt 6 `QQuickWindow`, 네이티브 C ABI 브리지 | `Doroti.Host.Qt` | Skia Graphite / Vulkan, Qt가 장치·표시 소유 |

Web 자동 선택은 desktop/iOS에서 WebGL2, Android에서 WebGPU를 우선하며 초기 fallback 조건을 평가합니다. `dorotiRenderer=worker-direct-webgl` 또는 `worker-direct-webgpu`로 명시 선택할 수 있습니다. 실행 중 graphics loss는 새 endpoint가 필요합니다. [Web 설정 가이드](Doroti/README.ko.md#web)를 참고하세요.

## 시작하기

샘플 앱으로 Doroti를 살펴볼 수 있습니다. 빌드 호스트에 다음 의존성을 준비하세요:

- **Windows·macOS·Linux 공통:** 저장소 스크립트 실행용 [PowerShell 7](https://learn.microsoft.com/ko-kr/powershell/scripting/install/install-powershell?view=powershell-7.6)을 설치합니다.
- **.NET SDK.** .NET 11.0.100 계열 SDK로 관리 코드 솔루션을 빌드할 수 있습니다. 배포 도구와 iOS도 이 SDK를 기본으로 사용합니다.
- **플랫폼별 도구:** 기본 Windows runner에는 [플랫폼별 준비 사항](Doroti/README.ko.md)의 Windows C++ 빌드 도구가 필요합니다. 다른 대상의 workload와 네이티브 도구도 해당 안내를 참고하세요.
- **저장소 빌드용 Rust:** [rustup](https://rustup.rs)을 설치합니다. Doroti의 셰이더는 WGSL로 작성하고 빌드할 때 생성하므로, 첫 빌드에서 버전이 고정된 [WGSL 컴파일러](tools/Doroti.Wgsl/README.md)를 `cargo build --locked`로 만듭니다. 설치한 SDK와 템플릿으로 만든 앱에는 Rust가 필요하지 않습니다. `Doroti.App.Sdk`에 컴파일러가 들어 있습니다.

관리 코드 솔루션을 빌드하려면 저장소 루트에서 `dotnet build ./Doroti/Doroti.Editor.slnx`를 실행합니다. Windows 샘플은 저장소를 복제한 뒤 루트에서 다음과 같이 실행합니다.

```powershell
git clone https://github.com/Dynaruid/DorotiLab.git
cd DorotiLab

pwsh -File ./Doroti/eng/doroti.ps1 doctor -App ./samples/DorotiTestbedApp -Platform windows -Scope target

$env:DOROTI_TESTBED_MODE = 'sample'
pwsh -File ./Doroti/eng/doroti.ps1 run -App ./samples/DorotiTestbedApp -Platform windows
```

이 명령은 기본 Windows App SDK 실행 프로젝트를 빌드하고 실행합니다. Android, iOS, macOS, Mac Catalyst, Linux, Web 실행 방법은 [샘플 앱 가이드](samples/DorotiTestbedApp/README.ko.md), 빌드·배포 옵션은 [프레임워크 가이드](Doroti/README.ko.md)를 참고하세요.

Windows Release Native AOT 게시본을 실행하려면 [Windows 배포 helper](helpers/deploy-helper/README.md#windows-native-aot)를 사용합니다.

```powershell
pwsh -NoProfile -File ./helpers/deploy-helper/deploy-windows.ps1 -App Testbed
```

Web 실행 확인은 [게시·미리보기 helper](helpers/deploy-helper/README.md#web)를 사용합니다.
메뉴에서 Enter를 누르면 .NET 10 대상에 Release / Mono WASM AOT / threaded 설정을 사용합니다. SDK 11에서는 `wasm-tools-net10` 워크로드가 필요합니다.

```powershell
pwsh -NoProfile -File ./helpers/deploy-helper/deploy-web.ps1 -App Testbed
```

Release AOT를 기본·권장으로 사용하며 첫 게시에는 시간이 더 걸립니다.
helper가 브라우저와 게시본 서버를 열고, `Ctrl+C`로 서버와 helper를 함께 종료합니다.
공개 HTTPS로 공유하려면 `-WebAction tunnel`, 게시만 하려면 `-WebAction build`를 지정합니다. [Web 배포 도우미](helpers/deploy-helper/README.md#web)

## 동작 구조

Doroti가 위젯 트리와 렌더 트리를 관리합니다. 플랫폼 호스트는 네이티브 서비스와 GPU 렌더링 표면을 제공하고, 공통 프레임워크는 레이아웃, 페인팅, UI 상태를 처리합니다.

```text
C# 애플리케이션
      ↓
Doroti 위젯, 레이아웃, 상태
      ↓
공통 렌더링 파이프라인
      ↓
플랫폼 호스트 + GPU 렌더링 표면
```

Material·Cupertino API의 동작은 Flutter를 참고합니다. 실제 구현은 `Doroti.Framework.*`의 C# 코드로 유지보수하며, Flutter 런타임을 WebView에 넣어 실행하는 방식은 아닙니다.

Dart-to-C# 컴파일러는 필요한 소스를 가져오거나 동작을 비교하는 선택적 도구입니다.

## 문서

| 가이드 | 내용 |
| --- | --- |
| [프레임워크 가이드](Doroti/README.ko.md) | SDK, 워크로드, 빌드 명령, 패키징, 호스트 설정 |
| [샘플 앱 가이드](samples/DorotiTestbedApp/README.ko.md) | 플랫폼별 실행, 샘플 화면, 렌더러 옵션, 문제 해결 |
| [Cupertino 샘플](samples/DorotiCupertinoApp2/README.md) | Windows / Web의 Cupertino 위젯, 프로필 입력, 테마 설정 |
| [Custom Carousel 샘플](samples/DorotiCarouselApp/README.md) | 스냅·루프·변형 효과·컨트롤러를 사용하는 다섯 캐러셀 데모 |
| [위젯 현지화](Doroti/docs/localization/widget-packages.md) | Widgets, Cupertino, Material 번역 패키지와 로케일 선택 |
| [ARB 현지화 생성기](tools/Doroti.Localization.Generator/README.md) | 타입이 지정된 앱 리소스, 복수형, .NET 포맷 |
| [iOS / Android / Web / Windows 도구](helpers/deploy-helper/README.md) | 모바일 설치·실행, Web Release AOT 미리보기 및 Windows Native AOT 게시·실행 |
| [Dart-to-C# 컴파일러](tools/Doroti.DartToCSharp/README.ko.md) | 선택적 소스 가져오기 및 마이그레이션 도구 |
| [WGSL 컴파일러](tools/Doroti.Wgsl/README.md) | WGSL 효과 작성: Skia 페인트·필터, 독립 GPU 효과, 프로젝트 연동, 진단 |

## 프로젝트 상태

Doroti는 개인이 개발하는 실험적 프로젝트입니다. 플랫폼 표는 구현된 호스트와 기본 렌더링 구성을 나타내며, 모든 플랫폼이 동일한 수준으로 제품 사용을 준비했다는 의미는 아닙니다.

GPU 호환성, 입력기, 접근성, 성능, 서명과 스토어 배포는 플랫폼과 구성에 따라 다릅니다. 사용할 플랫폼을 선택하기 전에 [프레임워크 가이드](Doroti/README.ko.md#플랫폼-지원-범위)를 확인하세요.

## 저장소 구성

| 경로 | 내용 |
| --- | --- |
| [`Doroti/src/`](Doroti/src/) | 공통 프레임워크, 런타임, 렌더링, 도구, SDK |
| [`packages/`](packages/README.md) | 독립 Material·Cupertino 패키지와 플랫폼 provider |
| [`samples/DorotiTestbedApp/`](samples/DorotiTestbedApp/) | 공통 샘플 앱과 플랫폼별 실행 프로젝트 |
| [`Doroti/templates/`](Doroti/templates/) | `dotnet new doroti-app` 템플릿 |
| [`Doroti/eng/`](Doroti/eng/) | 빌드, 실행, 패키징, 진단 도구 |
| [`tools/Doroti.DartToCSharp/`](tools/Doroti.DartToCSharp/) | 선택적 Dart-to-C# 컴파일러 |

## 피드백과 기여

Doroti는 개인적으로 즐기며 만들고 있는 취미 프로젝트입니다. 그래서 Pull Request를 적극적으로 검토하거나 병합하기는 어려울 수 있습니다.

아이디어와 버그 제보를 환영하며, Doroti를 바탕으로 직접 실험하거나 새로운 방향으로 발전시키는 포크도 환영합니다. 문제를 제보할 때는 플랫폼, .NET SDK 버전, 렌더링 백엔드와 재현 방법을 함께 알려주세요.

## 라이선스

Doroti는 [BSD 3-Clause 라이선스](LICENSE)를 따릅니다. 외부 소스와 패키지의 저작권 표기는 [서드파티 고지](Doroti/THIRD-PARTY-NOTICES.md)를 참고하세요.
