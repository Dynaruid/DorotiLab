# Doroti WebView 탐색·JavaScript·합성 개선 요약

2026-11-30 기준 **부분 완료(`PARTIAL`)**. Testbed의 **Material → WebView**에서 앱이 요청한 문서가 준비될 때까지 기다리고, 그 문서에서 JavaScript 실행과 페이지 함수 호출을 마칠 수 있도록 공통 컨트롤러와 플랫폼 어댑터를 수정했다. Windows·Android·Chromium·Qt/Linux에서 플랫폼별 지원 범위를 실행 검증했다. Apple은 공유 소스의 참조 컴파일까지 통과했고 WKWebView 실행 검증이 남았다.

## 공통 컨트롤러와 페이지 통신

- **문서 준비(WV-06)** — `NavigateAndWaitAsync()`와 `WaitForDocumentAsync()`가 탐색 요청 ID와 활성 문서 세대를 반환한다. 앵커 이동처럼 문서가 유지되면 진행 중인 호출도 유지한다. 다른 탐색이 요청을 대체하거나 실패·중단·취소·시간 초과·해제가 발생하면 해당 대기를 종료한다. [WebViewController](../../../../Doroti/src/Doroti.Framework.Services/WebViewController.cs)
- **JavaScript 결과(WV-07)** — 형식 지정 평가에서 JSON 값, 명시적 `null`, `undefined`를 구별하고 AOT에서는 `JsonTypeInfo<T>`로 결과를 읽는다. 앱은 호스트의 Promise 대기 지원 여부를 조회하고 스크립트 예외, 직렬화 실패, 문서 교체를 구분할 수 있다. [공통 WebView 계약](../../../../Doroti/src/Doroti.Ui/WebViewContracts.cs)
- **양방향 호출(WV-08)** — 앱 페이지가 `BridgeReady`를 알리면 C#이 `CallPageAsync()`로 등록된 함수에 설정을 보내고 비동기 응답을 받는다. 출처·문서 세대·요청 ID를 대조해 이전 문서의 늦은 응답을 폐기한다. Testbed에서 정상 응답, 페이지 오류, 호출 도중 탐색을 확인했다. 문서 시작 시점의 스크립트 등록은 첫 스크립트보다 먼저 설정을 전달해야 하는 앱을 위한 후속 항목으로 남겼다. [Testbed WebView](../../../../samples/DorotiTestbedApp/src/MaterialSample/WebViewSample.cs)

## 플랫폼별 구현과 검증

| 대상 | 2026-11-30에 확인한 범위 |
| --- | --- |
| Windows App SDK·MAUI (WV-01·02) | 두 runner의 WebView2에서 앵커와 같은 문서의 뒤로·앞으로 이동 후 JS를 실행했다. 연속 탐색에서는 이전 요청의 늦은 종료 후에도 새 문서를 유지했다. GPU 프로세스 종료 후 JS 사용, 메인 렌더러 종료 후 새로고침, 브라우저 프로세스 종료 후 컨트롤러 재생성과 입력·포커스 복귀를 확인했다. |
| Android (WV-03) | API 33·36·37 에뮬레이터에서 기존 콜백 경로를, API 37.2의 WebView 149에서 AndroidX 탐색 리스너 경로를 실행했다. API 37·37.2에서 연속 탐색·302 리다이렉트·같은 URL 새로고침·중단·오류 후 복귀를 확인했다. 37.2에서는 네이티브 탐색 ID 12~21이 각각 한 번만 종료됐다. |
| Web (WV-04) | Chromium의 `threaded`·`compatible` 모드에서 동일 출처 문서와 교차 출처 iframe을 왕복했다. iframe의 표시 성공을 확인할 수 없는 경우를 상태에 반영하고, 현재 문서에 따라 JS·새로고침 버튼을 갱신했다. 포커스, 숨김 후 문서 유지, Promise 결과와 페이지 호출도 확인했다. |
| Qt/Linux | Qt 6.10.2·QtWebEngine Chromium 134에서 로컬 HTML과 manifest에 등록한 앱 페이지를 열었다. Qt는 등록된 앱 콘텐츠의 페이지 발신 메시지를 지원하며, C#에서 페이지 함수 호출과 Promise 대기는 기능 조회에서 미지원으로 보고한다. |
| Apple (WV-09·10) | 탐색 객체가 없는 콜백 처리, 커밋 전 실패 시 기존 문서·브리지 유지, 문서와 독립적인 프로필 삭제, 콘텐츠 프로세스 복구와 Promise 대기를 구현했다. macOS·Mac Catalyst·iOS의 .NET 10 참조 컴파일을 경고·오류 없이 통과했다. |

## Web 혼합 합성의 선택 (WV-05)

Windows의 Chrome 158 호환 모드와 Radeon 780M에서 WebView 0·1·4개 장면을 각각 두 차례 비교했다. WebView 4개를 스크롤했을 때 RGBA 전송을 GPU `ImageBitmap` 전송으로 바꾸면 **DOM 적용 시간 p95가 3.5~4.0ms에서 0.6ms로** 줄었다. 같은 장면의 패널 이동에서는 DOM 커밋 간격 p95가 50.0~50.4ms에서 53.0~53.7ms로 늘었다. 입력에 따라 결과가 달랐고 하드웨어 한 조합에서 측정했으므로 **기본 전송은 RGBA로 유지**하고 GPU 캡처가 가능한 환경의 계측 옵션으로 `ImageBitmap`을 남겼다. 두 지표 모두 브라우저 내부 측정값이다. [합성 비교 스크립트](../../../../packages/platforms/web/tests/measure-webview-composition.mjs)

## 남은 Apple 실행 검증

당시 Windows 작업 환경에서는 Xcode와 Apple 실행 기기에 접근할 수 없었다. macOS AppKit, Mac Catalyst, iOS Simulator, 실제 iPhone에서 다음 동작을 확인해야 한다. Catalyst와 iOS의 검증 경로는 UIKit Graphite Metal이다. [Apple 공유 세션](../../../../packages/platforms/maui/Doroti.Host.Maui/AppleWebViewSession.cs) · [Testbed 실행 안내](../../../../samples/DorotiTestbedApp/README.ko.md)

1. 페이지 호출을 대기시킨 뒤 앵커·`pushState`·뒤로/앞으로 캐시 복원·커밋 전 실패를 일으켜 문서 세대와 브리지가 올바른 페이지를 가리키는지 확인한다. 탐색 객체가 없거나 콜백이 늦게 오는 경우도 포함한다.
2. Promise 완료·거부와 탐색·취소·해제 후 늦은 응답을 확인한다. 전용 프로필에서는 데이터 삭제와 탐색·취소·해제를 겹쳐 WebKit의 실제 완료와 대조한다.
3. 콘텐츠 프로세스를 종료해 대기 요청이 한 번만 끝나는지 확인하고, **Recover WebView**로 복구한 뒤 탐색·JS·브리지를 다시 실행한다.

검증 소스 기준은 `9dc284e5`와 당시 작업 변경분이다. 플랫폼별 빌드·provider 버전, APK 해시, 성능 측정 전체 표가 담긴 원문은 `git show 4f8124f3:work.md`로 열 수 있다.
