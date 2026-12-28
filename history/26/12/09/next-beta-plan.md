# Doroti 다음 베타 계획 요약

원본 `plan.md` · 검토 2026-12-09 KST · 저장소 기준 `5074e9f6` · core `0.4.1-beta` · 보관 2026-12-28 KST

**다음 베타에서 먼저 풀 문제를 세 가지로 잡았다: 새 앱이 샘플과 같은 의존성으로 실행되는지, Web에서 입력이 제때 화면에 반영되는지, 다국어 텍스트를 실제 기기에서 정확하게 편집하고 읽을 수 있는지.** 계획한 M1~M5는 같은 날 구현하고 검증했다. 결과는 [항목별 판정과 재현](next-beta-results.md), [실측값](next-beta-measurements.json)에 있다. 다음 버전 번호와 정식 지원 플랫폼은 이 계획에서 정하지 않았다.

## Flutter · Tauri와 비교한 위치

Flutter **3.50.2 stable**(위젯 · 텍스트 · 개발 도구)과 Tauri **core 2.13.0**(OS 서비스 · 플러그인 · 데스크톱 배포)을 기준으로 삼았다. 세 프레임워크의 성능 순위는 측정하지 않았다.

| 영역 | Doroti에 있는 것 | 남은 격차 |
| --- | --- | --- |
| 위젯 · 스크롤 | Material · Cupertino, 고정 헤더, sliver, 캐러셀. Flutter 참조 리비전 `56b8e1a8` | Flutter 3.50.2의 `SliverClipRect` · `SliverClipRRect`에 해당하는 공개 위젯이 없다. |
| 텍스트 · 접근성 | ARB 생성기, HarfBuzz 조판(`DorotiShapedParagraphs=true`), 증분 시맨틱스. 기본 빌드는 단순 글자 폭 경로 | RTL 혼합, 조합 문자, 이모지에서 화면 위치 · 캐럿 · 낭독 범위의 일치. 실제 iPhone VoiceOver와 Galaxy TalkBack |
| 프레임 · 개발 도구 | Windows · Android · Web의 대상별 계측, VS Code 확장 | 느린 프레임 하나를 골라 단계별로 보려면 대상마다 도구가 다르다. |
| Web 실행 | threaded, compatible, 게시 때 둘을 담는 auto | 긴 입력 지연. 그래픽 손실 뒤 편집 · 포커스 상태 |
| 플랫폼 기능 · 플러그인 | 창, 탐색 복원, 파일 선택, URL 열기, WebView. 패키지 플러그인은 ID · 채널 · RID · ABI를 검사 | 앱 작성자가 대상별 지원과 취소 · 거부 · 미지원 처리를 알 수 있는 외부 패키지 예제 |
| 구조 · 배포 | core · 디자인 · provider 독립 버전, NuGet 소비 앱 후보 생성기, Windows NativeAOT 게시, Linux `.deb` | 후보 생성기가 생성 뒤 프로젝트를 고친다. 서명과 깨끗한 OS 설치는 별도 인수 |

WebView는 플랫폼마다 기대할 수 있는 범위가 다르다. Qt는 페이지 함수 호출과 Promise 대기가 미지원이고, Apple은 참조 컴파일까지만 확인된 상태였다([WebView 기록](../../11/30/webview-improvements-summary.md)).

## 성능에서 남아 있던 문제

| 조건 | 당시 기록 | 계획한 다음 작업 |
| --- | --- | --- |
| Web Testbed, headless Chromium, WebGL2, SwiftShader | compatible 입력→commit p95 **195.4~217.8ms**(Release/AOT 중앙값), main 입력→Worker 전달 p95 **133.6~145.0ms**. threaded 변경판 새 브라우저 paint p95 **+16.27%** | 입력 수신→Worker 수신→프레임 예약→paint→commit을 같은 입력 ID로 추적한다. 첫 조사 대상은 휠 입력 묶음의 응답 대기(`PointerMoveAdmission`과 `input-ack`)다. |
| Galaxy S25, Android ARM64 Release | Record Box 상세 플링 뒤 600ms의 표시 간격 p95 **33.3→8.3ms**. 홈 Cover Slider 경유 첫 진입 **최장 74.9ms** | 상세 플링은 회귀 장면으로 두고 홈 첫 진입의 긴 프레임 원인을 찾는다. |
| Windows x64 Release CPU, 영문 문단 리사이즈 | HarfBuzz 경로의 표본당 관리 할당 **16,025→1,361바이트** | 첫 다국어 프레임, 입력 중 표시 간격, 배포 크기를 함께 본다. |

비교는 같은 커밋 · Release · 기기 · 해상도 · 주사율 · 렌더러를 고정하고 기존판과 후보를 번갈아 잰다. Flutter · Tauri와의 수치 비교는 Windows 한 대의 같은 목록 · 썸네일 · 텍스트 입력 화면으로 한정하기로 했다.

## 의존성 후보 (2026-12-09 확인)

| 묶음 | 저장소 → 후보 |
| --- | --- |
| .NET SDK · WebAssembly | 루트 SDK `11.0.100` → 11.0.101, Web CI `10.0.403` → 10.0.405, Web 런타임 `10.0.15` → 10.0.16, 실험 net11 `11.0.0` → 11.0.1 |
| Windows App SDK · WebView2 | 중앙 선언 `1.8.260921001`, 호스트 · 템플릿 `2.4.0`, 샘플 `2.6.5` → **2.7.2**. WebView2 SDK `1.0.4314.35` → 1.0.4370.26. **첫 정리 대상** |
| SkiaSharp · HarfBuzzSharp | `4.158.0 / 15.0.0` → 4.159.0 / 15.0.0.100 |
| MAUI · AndroidX · AppKit | MAUI `10.0.130`, iOS net11 `11.0.10` → 11.0.20. AndroidX WebKit `1.17.1` → 1.18.0. AppKit 어댑터는 `preview.12` 고정 |
| Android 네이티브 브리지 | AGP `8.6.1`, Gradle `8.10.2`, `compileSdk=34` → AGP 9.5.3, Gradle 9.6.0, JDK 17 |
| Linux Qt | Qt 6.12.0 / WebEngine 6.140.0. Qt 6.12.1이 배포됨 |

Silk.NET.Vulkan 2.23.0과 Microsoft.TypeScript.MSBuild 7.0.1은 이미 최신 안정판이었다. 렌더러와 런타임을 한 후보에서 함께 바꾸지 않고 묶음 단위로 올리고 되돌린다.

## 실행 순서와 결과

M1~M3이 우선 범위였다. 결과 칸은 [next-beta-results.md](next-beta-results.md)의 2026-12-09 판정이다.

| 순서 | 할 일과 완료 판정 | 결과 |
| --- | --- | --- |
| **M1 · 의존성과 생성 앱** | Windows provider가 버전 원본을 소유한다. 후보 생성기에 생성 직후 프로젝트를 고치지 않는 소비자 검사를 더한다. 빈 NuGet 캐시에서 만든 Material 앱의 NativeAOT 게시본이 첫 창과 WebView를 띄운다. | 통과 |
| **M2 · Web 입력과 프레임 비용** | compatible 입력→commit **p95 100ms 이하**, threaded 동일 조건 **p95 회귀 10% 이내** | 미달. compatible 123.9~148.7ms, threaded paint p95 +41.1~54.6%(SwiftShader) |
| **M3 · 다국어 편집과 접근성** | Testbed 편집 화면에 한글 조합 · 재변환, 아랍어와 숫자 혼합, ZWJ 이모지 선택. 같은 UTF-16 범위를 paint · caret · 선택 · 시맨틱스까지 추적 | 부분 통과. Windows 한글 IME 조합, Android 스크롤 뒤 TalkBack 포커스, 영문 조판 CPU p95가 남음 |
| **M4 · 위젯과 개발 경험** | sliver 클리핑 이식, VS Code에서 느린 프레임의 단계별 시간 조회 | 통과 |
| **M5 · 외부 플러그인과 배포** | 파일 선택으로 패키지 작성→NuGet 설치→기능 조회→호출 · 취소 예제. Windows 설치 번들 하나 | 기능 통과. 서명과 클린 환경 업그레이드는 미검증 |

Web 기본 모드 변경, HarfBuzz 조판 기본 활성화, 서명된 Windows 업그레이드는 이 결과에 따라 보류했다. iOS는 사용자 요청으로 생략했다.

각 후보에는 소스 커밋, core · 디자인 · provider 버전, 실제 SDK · TFM · RID · 렌더러, 수행한 명령과 측정 장면을 남기고, 결과는 소스 확인 · 자동 검사 · 실기기 관찰 · 미검증으로 구분하기로 했다. 테스트 명령마다 20분 제한을 둔다.

영역별 근거 링크와 의존성 묶음의 호환성 조건이 담긴 원문은 `git show 0d33d3c0:plan.md`로 볼 수 있다.
