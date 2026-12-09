# Doroti 다음 베타 작업 결과와 현재 상태

**2026-12-09 19:14 KST 기준.** M1~M5의 구현과 측정 기록은 `main`의 `78b2d3c2`에 반영됐다. 작업 시작 커밋은 `1252b14c`다. Windows 생성 앱과 공개 위젯·개발 도구는 계획의 인수 기준을 통과했다. Web 기본 모드 변경, HarfBuzz 조판 기본 활성화, 서명된 Windows 업그레이드에는 아래 조건이 남아 있다. [작업 계획](../../../../plan.md) · [측정값과 환경](next-beta-measurements.json)

| 계획 항목 | 인수 상태 | 확인한 결과 | 남은 조건 |
| --- | --- | --- | --- |
| M1 생성 앱과 의존성 | 통과 | 빈 NuGet 캐시에서 생성한 Windows Material NativeAOT 앱의 첫 창과 Testbed WebView2의 문서 제목을 확인했다. net10 Web 두 모드는 입력·commit·종료 검사를 통과했다. | — |
| M2 입력과 프레임 | 성능 목표 미달 | compatible 입력→commit p95는 123.9~148.7ms였다. threaded paint p95는 SwiftShader에서 41.1~54.6% 늘었다. | compatible p95 100ms 이하, threaded 동일 조건 p95 회귀 10% 이내 |
| M3 다국어 입력과 접근성 | 부분 통과 | Android Gboard의 한글 조합·삭제, 세 UTF-16 선택 범위, Windows Narrator의 편집 필드 발화를 확인했다. | Windows 한글 IME 조합·재변환, Android 스크롤 후 TalkBack 포커스·발화, 영문 조판 CPU p95 회귀 10% 이내 |
| M4 위젯과 계측 | 통과 | 외부 NuGet 앱에서 직선·둥근 sliver 클립의 그리기·히트 테스트·시맨틱스 경계를 확인했다. 실제 VS Code에서 실행 중인 Testbed 프레임의 UI·paint·표시 응답 시간을 조회했다. | — |
| M5 파일 선택과 배포 | 기능 통과 · 배포 부분 검증 | 파일 선택·취소·미지원 결과를 구분했고 MSIX 후보를 생성했다. | 서명 인증서와 클린 Windows 환경에서 이전 버전 설치·업그레이드·사용자 데이터 보존 검증 |

## 후보 패키지와 검증 환경

후보 버전은 core·Windows provider `0.4.1-beta`, Material·Cupertino `1.0.0-alpha.1`이다. 상태를 갱신하면서 아래 두 로컬 패키지의 크기와 SHA-256을 다시 확인했다. 모두 기존 측정 기록과 일치했다. 실행·성능 판정은 아래에 기록한 12월 9일 인수 실행을 기준으로 한다.

| 파일 | 크기 | 검증 범위 |
| --- | ---: | --- |
| `MaterialApp-0.4.1.5.msix` | 64,942,609바이트 | 서명 전 Windows x64 설치 후보. NativeAOT 게시본의 실행을 확인했다. |
| `doroti-testbed_0.4.1-1_amd64.deb` | 284,467,868바이트 | 별도 Debian 13 환경에 설치해 Qt WebView 문서를 xcb와 Wayland 양쪽에서 열었다. |

모바일 인수에는 사용자 요청대로 Pixel 5 Android 13 API 33 x86_64 에뮬레이터를 사용했다. Galaxy·iPhone 실기기와 iOS 시뮬레이터는 이번 범위에서 제외했다.

작업 중 C 드라이브에서 빌드 산출물과 중복 NuGet 캐시 26.1GiB를 정리했다. 작업 종료 시 여유 공간은 C 42.4GiB, D 250.7GiB였다. 문서 갱신 시점의 여유 공간은 **C 31.6GiB, D 250.7GiB**다.

## Windows 생성 앱과 배포

Windows App SDK 2.7.2와 WebView2 SDK 1.0.4370.26을 provider에서 결정한다. C++ 빌드는 복원된 패키지 그래프에서 Foundation·InteractiveExperiences·Runtime을 찾는다. 빈 NuGet 캐시에서 생성 앱과 Testbed가 같은 Windows 그래프와 두 네이티브 DLL SHA-256을 사용하는지 확인했다. 생성한 Material `net10.0-windows10.0.19041.0/win-x64` 앱은 SDK 11.0.101에서 NativeAOT로 게시했다. Testbed가 띄운 실제 WebView2 자식 프로세스에서 로컬 문서의 제목을 읽었다. 설치된 Edge WebView2 런타임은 158.0.4370.61이다.

파일 선택 예제는 기능 조회 후 선택된 파일의 이름과 크기를 읽고 grant를 해제한다. 사용자 취소는 `Selection cancelled.`, 6바이트 파일 선택은 `picker-accept.txt (6 bytes)`였다. 같은 NuGet의 handler를 file picker 기능이 없는 호스트에 연결하면 조회값은 false이고 pick 결과는 unsupported, 파일은 0개였다. MSIX 0.4.1.5는 64,942,609바이트이며 SHA-256은 `4e7d679941d68aca0812b3ffb0c1490eff5c9ec347c8e9e59c6f5dc556f61d93`다. 서명 인증서와 클린 Windows VM을 확보하지 못해 이전 버전 설치, 서명 신뢰, LocalState 보존은 인수하지 않았다. 서명된 두 패키지가 준비된 환경용 검사 명령을 제공한다. [생성·설치 명령](../../../../Doroti/docs/windows-candidate.md)

## Web과 Android 프레임

Web은 SDK 10.0.405, WASM/ASP.NET 런타임 10.0.16, 같은 Testbed 장면, 1180×760에서 비교했다. Chromium 158.0.8127.18에서 네 변형을 교대로 실행했다. 각 셀은 3회 실행별 p95의 중앙값이다. 작업 ID로 입력 전송, Worker 수신·dispatch, 프레임 요청, paint, canvas commit을 연결했다.

| 그래픽 장치와 캐시 | compatible 입력→commit 이전 → 후보 | 후보 전송→Worker 수신 | threaded paint p95 변화 |
| --- | ---: | ---: | ---: |
| SwiftShader, 새 브라우저 | 159.5 → 139.1 | 77.9 | +41.1% |
| SwiftShader, 재로드 | 168.2 → 148.7 | 46.0 | +54.6% |
| Radeon 780M D3D11, 새 브라우저 | 130.9 → 134.2 | 41.0 | +8.0% |
| Radeon 780M D3D11, 재로드 | 129.7 → 123.9 | 37.5 | −12.7% |

compatible 휠은 앞 묶음의 ACK를 기다리지 않고 전송한다. 후보 메인 전송 대기 p95는 0.1ms, Worker 수신 후 dispatch 대기는 0.0~0.1ms였다. 위 표에서 남은 지연 중 크게 관찰된 구간은 전송에서 Worker 수신까지다. 후보에는 전송 경계 계측이 추가돼 있어 threaded 변화의 원인을 단일 변경으로 확정할 수 없다. 각 단계의 p95는 서로 다른 입력에서 나올 수 있다. 두 게시본의 빌드 ID, 첫 프레임, 전송량, 힙과 commit 간격도 측정 파일에 남겼다.

SDK 11.0.101·Mono 11.0.1의 net11 Debug dual publish와 브라우저 smoke를 수행했다. 별도 pthread probe에서 기본 풀의 preload 대기는 시간 초과, 풀 크기 16에서는 owner 진입과 종료를 확인했다. net11 제품 기본값에는 기존 `DOROTIWEB050` 제한을 유지한다.

Pixel 5 AVD, Android 13 API 33 x86_64에서 Carousel Release APK를 실행했다. Record Box 홈 첫 진입 후 600ms에 관측된 표시 간격은 두 개로 최장 132.3ms였다. 상세 플링 손을 뗀 뒤 첫 600ms는 32개, p95 32.5ms, 최장 34.4ms였다. 별도 Perfetto 실행에서 홈 최장 113.9ms 동안 앱 메인 스레드가 CPU를 사용한 시간은 106.0ms였고 Choreographer의 doFrame 하나가 98.5ms였다. 같은 실행의 상세 플링 최장 34.8ms에서 메인 스레드 실행 시간은 26.2ms였다. 이미지 디코딩의 개별 비용은 이 trace에서 식별되지 않았다.

## 다국어 편집과 조판

Testbed에서 같은 UTF-16 오프셋을 편집 상태, 캐럿 사각형, 선택 영역의 paint 상자, 시맨틱스 텍스트 런까지 추적했다. Android에서 한글은 [0, 2), 아랍어+숫자는 [9, 18), 👩‍💻는 [21, 26)였다. ZWJ 이모지 5코드 단위는 하나의 런으로 노출됐다.

Gboard 두벌식에서 `한 → 한글 → 한그 → 한글`과 공백 확정 뒤 조합 범위 해제를 확인했다. TalkBack을 켠 에뮬레이터의 오디오와 로컬 자동 전사에서 편집 안내의 “Compose Korean, move with tab”을 확인했다. 스크롤 뒤 두 번째 편집 노드에는 정확한 값이 있었지만, TalkBack과 함께 실행한 UiAutomation의 접근성 포커스 요청은 false였고 1초 뒤에도 focused=false였다. 이 필드의 스크롤 후 발화는 확인하지 못했다.

Windows 기본 텍스트 상자는 같은 두벌식 키와 IMM 설정으로 `한`을 조합했다. Doroti에서는 포커스와 열린 입력 컨텍스트, 한글 변환 모드 1을 확인했지만 WM_KEYDOWN과 WM_CHAR만 도착했고 표시값은 `gks`였다. 키 처리와 포커스 경로를 바꾼 진단 빌드에서도 조합이 시작되지 않아 해당 변경은 반영하지 않았다. Windows 한국어 조합·재변환은 인수 실패다. Narrator는 포커스를 옮기자 두 번째 편집 필드와 한글 내용을 읽었다. Testbed가 전면에 있는 동안 Narrator 프로세스 트리의 오디오 9.98초를 캡처하고 한국어 모델로 로컬 전사했다. 아랍어 전체와 이모지의 정확한 발음은 확인하지 못했다.

동일 폰트·논리 CPU 하나, Windows x64 Release, 5회 준비 후 25회 측정했다. 짧은 영문 반복 레이아웃의 shaped p95는 Skia 4.158에서 1.8µs, 4.159에서 2.3µs였다. 줄바꿈 영문 폭 변경은 4.7→6.9µs, 텍스트 교체는 159.2→154.5µs, retained paint는 19.6→19.4µs였다. 10% 예산 초과 항목이 있다. [전체 CPU 및 할당값](next-beta-measurements.json)

| Windows x64 지표 | 기본 | HarfBuzz 조판 |
| --- | ---: | ---: |
| 렌더러 NuGet 압축 바이트 | 145,981 | 1,037,590 |
| 렌더러 관리 DLL 바이트 | 311,808 | 1,518,592 |
| 추가 HarfBuzz·SkiaSharp.HarfBuzz 관리 및 네이티브 DLL 바이트 | 0 | 2,822,176 |
| 다국어 화면 첫 visible present 중앙값 | 2,160.7ms | 1,998.8ms |
| 같은 다국어 값이 UIA로 관찰된 중앙값 | 2,206.9ms | 2,034.1ms |

첫 화면은 같은 Release JIT Testbed를 각각 3회 교대로 실행한 결과다. 첫 visible present 후 편집 필드의 UTF-16 값도 확인했다. 이 작은 표본으로 시작 성능 개선을 판정하지 않았다. SkiaSharp 4.159.0, HarfBuzzSharp 15.0.0.100을 사용했다. AndroidX WebKit은 1.18.0, Android 브리지는 AGP 9.5.3·Gradle 9.6.0이다. 생성한 외부 Material 앱의 AAR→.NET binding→서명된 Debug APK(59,540,231바이트)를 빌드하고 API 33에 설치해 Increment와 번들 리소스를 확인했다. net10 MAUI는 10.0.130이며 iOS MAUI와 AppKit preview 승격은 제외했다.

## Windows 동일 장면 비교

Windows 11 Pro 빌드 26300, 2560×1600 165Hz 디스플레이에서 같은 JPEG를 쓰는 100행 목록과 편집 필드를 각각 빌드하고 720×1000 물리 픽셀에서 문자 5개와 휠 12개를 보냈다. 실행 순서를 회전한 3회 중앙값이다. p95 간격은 DWM 동기화 뒤 캡처한 목록 영역의 픽셀이 바뀐 시각으로 계산했다. 휠 보간 방식과 화면 샘플 간격이 결과에 포함되므로 이 수치로 앱의 내부 프레임 속도를 추정할 수 없다. [장면 소스와 측정 명령](../../../../Doroti/eng/benchmarks/windows-list/README.md)

| Windows Release | 첫 썸네일 ms | 변화 간격 p95 ms | 관찰된 변화 수 | 앱 / 자식 포함 작업 집합 MiB | 심볼 제외 배포 바이트 |
| --- | ---: | ---: | ---: | ---: | ---: |
| Doroti NativeAOT | 558.9 | 97.1 | 23 | 235.8 / 235.8 | 164,512,807 |
| Flutter 3.50.2 | 842.3 | 109.6 | 12 | 291.1 / 291.1 | 27,487,750 |
| Tauri 2.13.0 | 439.8 | 12.6 | 97 | 27.6 / 387.6 | 9,092,096 |

Tauri NSIS는 2,019,181바이트다. 시스템에 이미 설치된 WebView2 런타임은 배포 바이트에서 제외했다. 자식 포함 작업 집합은 프로세스별 합계이므로 공유 페이지가 중복될 수 있다. 각 앱은 로컬 패키지에서 실행했으며 다운로드 시간은 측정하지 않았다.

## 공개 위젯, 도구 및 Qt

Flutter 3.50.2의 공개 sliver 클립을 포팅하고 Testbed 고정 헤더 아래 목록에 연결했다. 외부 NuGet 예제에서 두 스크롤 위치의 paint 경계, 모서리 히트, 시맨틱스 경계를 검사한다. Windows의 느린 프레임은 같은 프레임 ID로 UI 큐, 관리 작업, resume, paint와 네이티브 표시 응답 대기를 보고한다. 예를 들어 Testbed 프레임 4는 총 839.01ms, UI 작업 711.95ms, paint 34.76ms, paint 종료→present 응답 90.92ms였다. 별도 VS Code Extension Development Host에서 사전 빌드한 Testbed의 라이브 로그를 연결해 프레임 19를 선택했다. 출력 패널에서 총 89.86ms, UI 대기 0.08ms, UI 작업 1.06ms, resume 0.03ms, paint 71.48ms, 표시 응답 대기 17.15ms를 한 번에 조회했다. 음수 표식은 미계측으로 표시한다. [외부 앱 예제](../../../../samples/SliverClipProbe/Program.cs) · [VS Code 명령](../../../../tools/vscode-doroti/README.md)

Qt Framework 6.12.1과 해당 Framework용 WebEngine 6.140.0을 고정했다. Debian 13 빌드 환경에서 만든 amd64 DEB를 별도 Debian 13 환경에 설치했다. Xvfb/xcb와 headless Weston/Wayland 각각에서 번들 QtCore·WebEngineCore·플랫폼 플러그인이 로드되고 실제 Chromium 문서 제목이 `Doroti WebView sample`임을 확인했다. DEB SHA-256은 `28d210bd7a710f22cd8552f23b839f590781d018e04d457a1313ebc3931911b5`다.

## 재현

Windows 후보의 입력 소스 해시는 `de76ac323d69d93e0beafbad4e68580bf517d962ab3fc52cdcb29f6c7ee25f43`이다. 각 테스트 명령의 제한은 1,200초다. 디스크 정리 이후에도 남아야 하는 숫자는 이 문서와 측정 JSON에 보관한다.

```powershell
python Doroti/eng/release-candidate.py --targets windows --design material --pristine-windows
pwsh -File packages/platforms/web/tests/run-contract-tests.ps1
pwsh -File packages/platforms/web/tests/build-contracts.ps1
python Doroti/eng/run-with-timeout.py node packages/platforms/web/tests/browser-smoke.mjs $wwwroot
python Doroti/eng/run-with-timeout.py python Doroti/eng/check-android-multilingual.py --serial emulator-5554 --output ranges.json
python Doroti/eng/run-with-timeout.py python Doroti/eng/measure-android-record-box.py --serial emulator-5554 --output record-box.json
python Doroti/eng/run-with-timeout.py pwsh -File Doroti/eng/measure-windows-multilingual.ps1 -DefaultExecutable $defaultExe -ShapedExecutable $shapedExe -Output frames.json
```
